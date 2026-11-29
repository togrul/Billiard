using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace Kiy
{
    /// <summary>
    /// Cosmetic art from the server (server Content.cs), so new items and fixed pictures need no app update.
    /// At start the phone reads http(s)://&lt;server&gt;/content/manifest.json (path → hash), downloads every file it lacks
    /// or that changed into persistentDataPath/content, and from then on <see cref="Get"/> returns those pictures in
    /// place of the built-in ones. Paths are the Resources paths without extension ("DesignArt/card-cue_x").
    /// Offline, the last manifest and the files on disk are used; with nothing there the built-in art shows.
    /// </summary>
    public static class RemoteArt
    {
        [Serializable] class Cached { public string version; public List<string> paths = new List<string>(); public List<string> hashes = new List<string>(); }

        static string _base, _dir;
        static readonly Dictionary<string, string> Files = new Dictionary<string, string>();    // "DesignArt/card-x" → "DesignArt/card-x.png"
        static readonly Dictionary<string, string> Hashes = new Dictionary<string, string>();   // file path → hash in the manifest
        static readonly Dictionary<string, Texture2D> Loaded = new Dictionary<string, Texture2D>();
        static bool _started;

        /// <summary>How many files came down this session (for the log and tests).</summary>
        public static int Downloaded { get; private set; }

        /// <summary>Raised on the main thread when new pictures arrived (screens built after this show them).</summary>
        public static event Action Arrived;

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
            if (_started) return;
            _started = true;
            _base = HttpBase(wsUrl);
            _dir = Path.Combine(Application.persistentDataPath, "content");
            ReadCachedManifest();
            if (_base != null) runner.StartCoroutine(Sync());
        }

        /// <summary>The server's picture for this Resources path, or null (then the built-in one is used).</summary>
        public static Texture2D Get(string resourcePath)
        {
            if (resourcePath == null || Files.Count == 0) return null;
            string file;
            if (!Files.TryGetValue(resourcePath, out file)) return null;
            Texture2D t;
            if (Loaded.TryGetValue(file, out t) && t != null) return t;
            string full = Path.Combine(_dir, file);
            if (!File.Exists(full) || HashOnDisk(file) != Hashes[file]) return null;   // not down yet
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = file, wrapMode = TextureWrapMode.Clamp };
                if (!tex.LoadImage(File.ReadAllBytes(full), true)) return null;   // true: no CPU copy kept
                Loaded[file] = tex;
                return tex;
            }
            catch (Exception e)
            {
                Debug.Log("[KIY] content " + file + ": " + e.Message);
                return null;
            }
        }

        static string Key(string file) { int dot = file.LastIndexOf('.'); return dot > 0 ? file.Substring(0, dot) : file; }

        static string HashFile(string file) { return Path.Combine(_dir, file + ".hash"); }

        static string HashOnDisk(string file)
        {
            try { return File.Exists(HashFile(file)) ? File.ReadAllText(HashFile(file)).Trim() : ""; } catch (Exception) { return ""; }
        }

        static void ReadCachedManifest()
        {
            try
            {
                string path = Path.Combine(_dir, "manifest.cache.json");
                if (!File.Exists(path)) return;
                var c = JsonUtility.FromJson<Cached>(File.ReadAllText(path));
                for (int i = 0; i < c.paths.Count && i < c.hashes.Count; i++) Remember(c.paths[i], c.hashes[i]);
            }
            catch (Exception) { }
        }

        static void Remember(string file, string hash)
        {
            Files[Key(file)] = file;
            Hashes[file] = hash;
        }

        static IEnumerator Sync()
        {
            string text;
            using (UnityWebRequest req = UnityWebRequest.Get(_base + "/content/manifest.json"))
            {
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) yield break;   // offline: keep the cached manifest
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
            catch (Exception) { yield break; }

            // what the server no longer has is forgotten (the built-in picture comes back)
            Files.Clear(); Hashes.Clear();
            var cache = new Cached { version = version };
            foreach (var kv in fresh) { Remember(kv.Key, kv.Value); cache.paths.Add(kv.Key); cache.hashes.Add(kv.Value); }
            try
            {
                Directory.CreateDirectory(_dir);
                File.WriteAllText(Path.Combine(_dir, "manifest.cache.json"), JsonUtility.ToJson(cache));
            }
            catch (Exception) { }

            int got = 0;
            foreach (var kv in fresh)
            {
                if (HashOnDisk(kv.Key) == kv.Value && File.Exists(Path.Combine(_dir, kv.Key))) continue;
                using (UnityWebRequest req = UnityWebRequest.Get(_base + "/content/" + kv.Key + "?h=" + kv.Value))
                {
                    req.timeout = 30;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success) continue;
                    try
                    {
                        string full = Path.Combine(_dir, kv.Key);
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        File.WriteAllBytes(full, req.downloadHandler.data);
                        File.WriteAllText(HashFile(kv.Key), kv.Value);
                        Loaded.Remove(kv.Key);
                        got++;
                    }
                    catch (Exception e) { Debug.Log("[KIY] content save " + kv.Key + ": " + e.Message); }
                }
            }
            Downloaded += got;
            if (got > 0)
            {
                Debug.Log("[KIY] content: " + got + " new pictures (manifest " + version + ")");
                if (Arrived != null) Arrived();
            }
        }
    }
}
