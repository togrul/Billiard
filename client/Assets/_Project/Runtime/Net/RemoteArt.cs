using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace Kiy
{
    /// <summary>
    /// Pictures from the server (server Content.cs): the store items' art the app does not carry (tools/content.py moves
    /// it out of Resources into RemoteArt and lists it in Resources/remote-art.txt) and every new or fixed picture the
    /// admin panel uploads. Paths are the Resources paths without extension ("DesignArt/card-cue_x").
    ///
    /// At start the phone reads http(s)://&lt;server&gt;/content/manifest.json (path → hash). Nothing big is fetched then:
    /// a picture comes down the first time something asks for it (<see cref="Request"/>, newest first, three at a time)
    /// and stays on disk (persistentDataPath/content) until the server's hash changes. Offline, the last manifest (or the
    /// built-in list) and the files on disk are used; what is not there yet stays a placeholder (ArtLoader).
    ///
    /// First-launch budget: only what a screen shows is fetched (<see cref="Request"/>). Background fetches
    /// (<see cref="Prefetch"/>: the server's new items, what the player owns) wait until the player has finished a match
    /// and the phone is on Wi-Fi / an unmetered network; until then they are only remembered. Every download is logged
    /// with the session's running total ("[KIY] content +…").
    /// Use <see cref="ArtLoader"/> to load pictures; this class only knows the server and the disk.
    /// </summary>
    public static class RemoteArt
    {
        [Serializable] class ManifestCache { public string version; public List<string> paths = new List<string>(); public List<string> hashes = new List<string>(); }

        const int Parallel = 3;
        const float RetryAfter = 30f;   // seconds before a failed picture is asked for again

        static string _base, _dir;
        static MonoBehaviour _runner;
        static bool _init, _started, _synced;
        static readonly Dictionary<string, string> Files = new Dictionary<string, string>();    // "DesignArt/card-x" → "DesignArt/card-x.png"
        static readonly Dictionary<string, string> Hashes = new Dictionary<string, string>();   // file → hash wanted (manifest, else the built-in list)
        static readonly HashSet<string> BuiltInList = new HashSet<string>();                     // files tools/content.py moved out of the app
        static readonly Dictionary<string, Vector2Int> Sizes = new Dictionary<string, Vector2Int>();
        static readonly Dictionary<string, string> OnDisk = new Dictionary<string, string>();   // file → hash of the copy on disk ("" none)
        static readonly Dictionary<string, Texture2D> Loaded = new Dictionary<string, Texture2D>();   // file → texture (kept up to date in place)
        static readonly HashSet<Texture> Placeholders = new HashSet<Texture>();
        static readonly List<string> Pending = new List<string>();                                 // files to fetch (Next picks)
        static readonly HashSet<string> Busy = new HashSet<string>();
        static readonly Dictionary<string, float> Failed = new Dictionary<string, float>();
        static readonly HashSet<string> Gone = new HashSet<string>();                            // 404: not on this server
        static int _running;

        /// <summary>How many files came down this session (for the log and tests).</summary>
        public static int Downloaded { get; private set; }

        /// <summary>Bytes those files took (the first-launch budget is measured with it).</summary>
        public static long DownloadedBytes { get; private set; }

        const string PlayedKey = "kiy.art.played";
        static readonly HashSet<string> Deferred = new HashSet<string>();   // background fetches waiting for Wi-Fi after a first match

        /// <summary>A match has been played on this phone (ever): background fetches may now start, on an unmetered network.</summary>
        public static void MatchPlayed()
        {
            if (PlayerPrefs.GetInt(PlayedKey, 0) != 1) { PlayerPrefs.SetInt(PlayedKey, 1); PlayerPrefs.Save(); }
            Pump();
        }

        /// <summary>
        /// May pictures nobody is looking at come down now? Only after a first match and on Wi-Fi / Ethernet
        /// (Unity's "local area network": not metered mobile data).
        /// </summary>
        public static bool BackgroundAllowed
        {
            get { return PlayerPrefs.GetInt(PlayedKey, 0) == 1 && Application.internetReachability == NetworkReachability.ReachableViaLocalAreaNetwork; }
        }

        /// <summary>Raised on the main thread when new pictures arrived (screens built after this show them).</summary>
        public static event Action Arrived;

        /// <summary>
        /// A picture came down: its path, the texture that showed until now (a placeholder, an older copy, or null), the
        /// one to show now (usually the same object, filled in place, so everything using it updates by itself) and
        /// whether the one before was a placeholder.
        /// </summary>
        public static event Action<string, Texture2D, Texture2D, bool> Updated;

        /// <summary>The coroutine host (the game), or null before <see cref="Start"/>.</summary>
        public static MonoBehaviour Runner { get { return _runner; } }

        /// <summary>ws://host:8787/ws → http://host:8787, wss://host/ws → https://host.</summary>
        public static string HttpBase(string wsUrl)
        {
            if (string.IsNullOrEmpty(wsUrl)) return null;
            string u = wsUrl.StartsWith("wss://") ? "https://" + wsUrl.Substring(6) : wsUrl.StartsWith("ws://") ? "http://" + wsUrl.Substring(5) : wsUrl;
            if (u.EndsWith("/ws")) u = u.Substring(0, u.Length - 3);
            return u.TrimEnd('/');
        }

        public static void Start(MonoBehaviour runner, string wsUrl)
        {
            Init();
            if (_started) return;
            _started = true;
            _runner = runner;
            _base = HttpBase(wsUrl);
            if (_base != null && runner != null) runner.StartCoroutine(Sync());
        }

        /// <summary>The manifest was read (or could not be): downloads may start, with the server's current hashes.</summary>
        static void Synced()
        {
            _synced = true;
            Pump();
        }

        /// <summary>The built-in list and the last manifest; safe to call any time (a screen may ask before Start).</summary>
        static void Init()
        {
            if (_init) return;
            _init = true;
            _dir = Path.Combine(Application.persistentDataPath, "content");
            ReadBuiltInList();
            ReadCachedManifest();
        }

        // ---------------------------------------------------------------- what is known

        /// <summary>Does the server have (or will it have) this picture? Then it is worth a placeholder.</summary>
        public static bool Knows(string key)
        {
            Init();
            string file;
            return key != null && Files.TryGetValue(key, out file) && !Gone.Contains(file);
        }

        /// <summary>Is this one of the pictures the app does not carry (rather than a server's fix of a built-in one)?</summary>
        public static bool IsRemoteOnly(string key)
        {
            Init();
            string file;
            return key != null && Files.TryGetValue(key, out file) && BuiltInList.Contains(file);
        }

        public static bool IsPlaceholder(Texture t) { return t != null && Placeholders.Contains(t); }

        /// <summary>The server's current picture for this path if it is on disk, else null (the built-in one is used).</summary>
        public static Texture2D Get(string key)
        {
            Init();
            string file;
            if (key == null || !Files.TryGetValue(key, out file)) return null;
            return Fresh(file) ? LoadFile(file, false) : null;
        }

        /// <summary>Any copy on disk, even one the server has since changed (better than a placeholder), or null.</summary>
        public static Texture2D Cached(string key)
        {
            Init();
            string file;
            if (key == null || !Files.TryGetValue(key, out file)) return null;
            if (!Fresh(file)) Request(key);
            return DiskHash(file) != "" ? LoadFile(file, false) : null;
        }

        /// <summary>
        /// A stand-in the size and shape of the real picture (a faint rounded card); when the picture comes down it is
        /// filled in place. Asks for the picture.
        /// </summary>
        public static Texture2D Placeholder(string key)
        {
            Init();
            string file;
            if (key == null || !Files.TryGetValue(key, out file)) return null;
            Texture2D t;
            if (Loaded.TryGetValue(file, out t) && t != null) return t;
            Vector2Int size;
            if (!Sizes.TryGetValue(file, out size)) size = new Vector2Int(128, 128);
            t = MakePlaceholder(file, size);
            Loaded[file] = t;
            Placeholders.Add(t);
            Request(key);
            return t;
        }

        /// <summary>Downloads the picture soon (newest request first) unless it is on disk and current.</summary>
        public static void Request(string key) { Enqueue(key, true); }

        /// <summary>Downloads the picture when nothing more urgent is waiting.</summary>
        public static void Prefetch(string key) { Enqueue(key, false); }

        /// <summary>A small text file of the content (AnimatedArt/animated.json) from disk, or null.</summary>
        public static string Text(string file)
        {
            Init();
            try
            {
                string full = Path.Combine(_dir, file);
                return Hashes.ContainsKey(file) && File.Exists(full) ? File.ReadAllText(full) : null;
            }
            catch (Exception) { return null; }
        }

        // ---------------------------------------------------------------- disk

        static string Key(string file) { int dot = file.LastIndexOf('.'); return dot > 0 ? file.Substring(0, dot) : file; }

        static string HashFile(string file) { return Path.Combine(_dir, file + ".hash"); }

        static string DiskHash(string file)
        {
            string h;
            if (OnDisk.TryGetValue(file, out h)) return h;
            try { h = File.Exists(Path.Combine(_dir, file)) && File.Exists(HashFile(file)) ? File.ReadAllText(HashFile(file)).Trim() : ""; }
            catch (Exception) { h = ""; }
            OnDisk[file] = h;
            return h;
        }

        static bool Fresh(string file)
        {
            string want;
            return Hashes.TryGetValue(file, out want) && want != "" && DiskHash(file) == want;
        }

        /// <summary>UI pictures need no mip maps; table, ball and cue textures do (they are seen small and at angles).</summary>
        static bool Is3D(string file)
        {
            return file.StartsWith("Felts/") || file.StartsWith("Table3D/") || file.StartsWith("BallSets/") || file.StartsWith("CueSkins/");
        }

        static void Dress(Texture2D t, string file)
        {
            t.name = file;
            if (file.StartsWith("Table3D/")) t.wrapMode = TextureWrapMode.Repeat;
            else if (file.StartsWith("BallSets/")) { t.wrapModeU = TextureWrapMode.Repeat; t.wrapModeV = TextureWrapMode.Clamp; }
            else t.wrapMode = TextureWrapMode.Clamp;
            if (Is3D(file)) { t.filterMode = FilterMode.Trilinear; t.anisoLevel = 4; }
            else t.filterMode = FilterMode.Bilinear;
        }

        /// <summary>The file on disk as a texture (the same object every time; refreshed in place when it changes).</summary>
        static Texture2D LoadFile(string file, bool reload)
        {
            Texture2D t;
            bool have = Loaded.TryGetValue(file, out t) && t != null;
            if (have && !reload && !Placeholders.Contains(t)) return t;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(Path.Combine(_dir, file)); }
            catch (Exception) { return have && !Placeholders.Contains(t) ? t : null; }
            Texture2D before = have ? t : null;
            bool wasPlaceholder = before != null && Placeholders.Contains(before);
            Texture2D now = Fill(before, bytes, file);
            if (now == null) return before != null && !wasPlaceholder ? before : null;
            Loaded[file] = now;
            if (before != null)
            {
                if (now == before || !wasPlaceholder) Placeholders.Remove(before);
                if (now == before) Placeholders.Remove(now);
                if (Updated != null) Updated(Key(file), before, now, wasPlaceholder);
            }
            return now;
        }

        /// <summary>Puts the image into the texture already handed out (so every user updates); a new one if it cannot.</summary>
        static Texture2D Fill(Texture2D into, byte[] bytes, string file)
        {
            if (into != null)
            {
                try
                {
                    if (into.LoadImage(bytes, true)) { Dress(into, file); return into; }
                }
                catch (Exception) { }
            }
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, Is3D(file));
                if (!tex.LoadImage(bytes, true)) { UnityEngine.Object.Destroy(tex); return null; }   // true: no CPU copy kept
                Dress(tex, file);
                return tex;
            }
            catch (Exception e)
            {
                Debug.Log("[KIY] content " + file + ": " + e.Message);
                return null;
            }
        }

        static Texture2D MakePlaceholder(string file, Vector2Int size)
        {
            // at most 128 on the long side, never 64 or less on both (UI Toolkit would copy it into its atlas and never
            // see it change), the real picture's proportions so layouts that read the size come out right
            float s = 128f / Mathf.Max(1, Mathf.Max(size.x, size.y));
            int w = Mathf.Clamp(Mathf.RoundToInt(size.x * s), 4, 128), h = Mathf.Clamp(Mathf.RoundToInt(size.y * s), 4, 128);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            float r = Mathf.Min(w, h) * 0.14f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // a rounded card, a touch lighter in the middle: reads as "a picture goes here" on the dark screens
                    float dx = Mathf.Max(0f, Mathf.Max(r - x - 0.5f, x + 0.5f - (w - r))), dy = Mathf.Max(0f, Mathf.Max(r - y - 0.5f, y + 0.5f - (h - r)));
                    float edge = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    float u = x / (float)w - 0.5f, v = y / (float)h - 0.5f;
                    float glow = 1f - Mathf.Clamp01(Mathf.Sqrt(u * u + v * v) * 1.6f);
                    px[y * w + x] = new Color32(245, 237, 222, (byte)(edge * (14f + 12f * glow)));
                }
            t.SetPixels32(px);
            t.Apply(false, false);
            Dress(t, file);
            t.name = "placeholder " + file;
            return t;
        }

        // ---------------------------------------------------------------- lists

        /// <summary>Resources/remote-art.txt (tools/content.py sync): "path hash width height" per line.</summary>
        static void ReadBuiltInList()
        {
            var list = Resources.Load<TextAsset>("remote-art");
            if (list == null) return;
            foreach (string raw in list.text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split(' ');
                if (p.Length < 2) continue;
                Remember(p[0], p[1]);
                BuiltInList.Add(p[0]);
                int w, h;
                if (p.Length >= 4 && int.TryParse(p[2], out w) && int.TryParse(p[3], out h)) Sizes[p[0]] = new Vector2Int(w, h);
            }
        }

        static void ReadCachedManifest()
        {
            try
            {
                string path = Path.Combine(_dir, "manifest.cache.json");
                if (!File.Exists(path)) return;
                var c = JsonUtility.FromJson<ManifestCache>(File.ReadAllText(path));
                for (int i = 0; i < c.paths.Count && i < c.hashes.Count; i++) Remember(c.paths[i], c.hashes[i]);
            }
            catch (Exception) { }
        }

        static void Remember(string file, string hash)
        {
            Files[Key(file)] = file;
            Hashes[file] = hash;
        }

        // ---------------------------------------------------------------- network

        static void Enqueue(string key, bool urgent)
        {
            Init();
            string file;
            if (key == null || !Files.TryGetValue(key, out file)) return;
            if (Fresh(file) || Busy.Contains(file) || Gone.Contains(file)) return;
            if (!urgent && !BackgroundAllowed) { if (!Wanted.ContainsKey(file)) Deferred.Add(file); return; }
            Deferred.Remove(file);
            float at;
            if (Failed.TryGetValue(file, out at) && Time.realtimeSinceStartup - at < RetryAfter) return;
            // what the newest screen asked for goes first, in the order it asked (top of the page first); prefetches last
            int frame = urgent ? Time.frameCount : -1, had;
            if (Wanted.TryGetValue(file, out had))
            {
                if (frame <= had) return;
                Pending.Remove(file);
            }
            Wanted[file] = frame;
            Pending.Add(file);
            Pump();
        }

        static readonly Dictionary<string, int> Wanted = new Dictionary<string, int>();   // queued file → frame it was asked in (-1: prefetch)

        static string Next()
        {
            int best = -1, bestFrame = int.MinValue;
            for (int i = 0; i < Pending.Count; i++)
            {
                int f = Wanted[Pending[i]];
                if (f > bestFrame) { bestFrame = f; best = i; }
            }
            string file = Pending[best];
            Pending.RemoveAt(best);
            Wanted.Remove(file);
            return file;
        }

        static void Pump()
        {
            // the background ones held back so far, once allowed (after a first match, on Wi-Fi)
            if (Deferred.Count > 0 && _synced && BackgroundAllowed)
            {
                var later = new List<string>(Deferred);
                Deferred.Clear();
                foreach (string file in later) Enqueue(Key(file), false);
            }
            // nothing goes out before the manifest was asked for (its hashes may be newer than the ones known now)
            while (_synced && _base != null && _runner != null && _running < Parallel && Pending.Count > 0)
            {
                string file = Next();
                if (Fresh(file)) continue;
                _running++;
                Busy.Add(file);
                _runner.StartCoroutine(Fetch(file));
            }
        }

        static IEnumerator Fetch(string file)
        {
            string hash = Hashes.ContainsKey(file) ? Hashes[file] : "";
            using (UnityWebRequest req = UnityWebRequest.Get(_base + "/content/" + file + "?h=" + hash))
            {
                req.timeout = 30;
                yield return req.SendWebRequest();
                _running--;
                Busy.Remove(file);
                if (req.result != UnityWebRequest.Result.Success)
                {
                    if (req.responseCode == 404) Gone.Add(file); else Failed[file] = Time.realtimeSinceStartup;
                    Pump();
                    yield break;
                }
                bool saved = false;
                try
                {
                    string full = Path.Combine(_dir, file);
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    File.WriteAllBytes(full + ".part", req.downloadHandler.data);
                    if (File.Exists(full)) File.Delete(full);
                    File.Move(full + ".part", full);
                    File.WriteAllText(HashFile(file), hash);
                    OnDisk[file] = hash;
                    Failed.Remove(file);
                    saved = true;
                }
                catch (Exception e) { Debug.Log("[KIY] content save " + file + ": " + e.Message); Failed[file] = Time.realtimeSinceStartup; }
                if (saved)
                {
                    Downloaded++;
                    long bytes = req.downloadHandler.data != null ? req.downloadHandler.data.LongLength : 0;
                    DownloadedBytes += bytes;
                    Debug.Log("[KIY] content +" + file + " " + bytes + " B (session: " + Downloaded + " files, " + DownloadedBytes + " B)");
                    // a texture already handed out (placeholder or older copy) is filled now; others load when asked
                    if (Loaded.ContainsKey(file)) LoadFile(file, true);
                    else if (Updated != null) Updated(Key(file), null, null, false);
                    if (Arrived != null) Arrived();
                }
            }
            Pump();
        }

        static IEnumerator Sync()
        {
            string text;
            using (UnityWebRequest req = UnityWebRequest.Get(_base + "/content/manifest.json"))
            {
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Synced(); yield break; }   // offline: keep the cached manifest
                text = req.downloadHandler.text;
            }
            var fresh = new Dictionary<string, string>();
            string version = "";
            try
            {
                var root = MiniJson.Obj(MiniJson.Parse(text));
                object v, f;
                if (root.TryGetValue("version", out v)) version = v as string ?? "";
                if (root.TryGetValue("files", out f))
                    foreach (var kv in MiniJson.Obj(f)) fresh[kv.Key] = kv.Value as string ?? "";
            }
            catch (Exception) { Synced(); yield break; }

            // what the server no longer has is forgotten (the built-in picture comes back); the app's own list stays
            // known (a server not yet synced answers 404 and the placeholder stays)
            var keep = new List<string>();
            foreach (var kv in Files) if (BuiltInList.Contains(kv.Value) && !fresh.ContainsKey(kv.Value)) keep.Add(kv.Value);
            var builtInHash = new Dictionary<string, string>();
            foreach (string file in keep) builtInHash[file] = Hashes[file];
            Files.Clear(); Hashes.Clear(); Gone.Clear();
            foreach (var kv in builtInHash) Remember(kv.Key, kv.Value);
            var cache = new ManifestCache { version = version };
            foreach (var kv in fresh) { Remember(kv.Key, kv.Value); cache.paths.Add(kv.Key); cache.hashes.Add(kv.Value); }
            try
            {
                Directory.CreateDirectory(_dir);
                File.WriteAllText(Path.Combine(_dir, "manifest.cache.json"), JsonUtility.ToJson(cache));
            }
            catch (Exception) { }

            // fetched now: only every picture already on screen that changed, and the small layout files (animated.json).
            // The server's other additions (new store items) come down in the background later (Wi-Fi, after a first
            // match) or when a screen asks; the store's bulk art waits until a screen asks for it.
            foreach (var kv in fresh)
            {
                if (Loaded.ContainsKey(kv.Key) || kv.Key.EndsWith(".json")) Request(Key(kv.Key));
                else if (!BuiltInList.Contains(kv.Key)) Prefetch(Key(kv.Key));
            }
            Debug.Log("[KIY] content manifest " + version + ": " + fresh.Count + " files");
            Synced();
        }
    }
}
