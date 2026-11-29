using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    [Serializable] sealed class AnimatedEntry { public string id, kind; public int frames, cols; public float fps, hole; }
    [Serializable] sealed class AnimatedFile { public AnimatedEntry[] entries; }

    /// <summary>
    /// What other players wear round their name, as the server's lists said (leaderboard, club, live matches, cups):
    /// their avatar picture and frame, by name. Every avatar disc of a known player shows them (Kit.Avatar).
    /// </summary>
    public static class Faces
    {
        static readonly Dictionary<string, string> _avatar = new Dictionary<string, string>(), _frame = new Dictionary<string, string>();

        public static void Set(string name, string avatar, string frame)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (avatar != null) _avatar[name] = avatar;
            if (frame != null) _frame[name] = frame;
        }

        /// <summary>"avatar|frame", as the live list and the cups send it.</summary>
        public static void Set(string name, string face)
        {
            if (string.IsNullOrEmpty(face)) return;
            int bar = face.IndexOf('|');
            Set(name, bar < 0 ? face : face.Substring(0, bar), bar < 0 ? null : face.Substring(bar + 1));
        }

        /// <summary>The picture someone wears (this device's player: their own), or null.</summary>
        public static string Avatar(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name == Me.Name) return Me.Equipped("avatar");
            string a;
            return _avatar.TryGetValue(name, out a) && a != "" ? a : null;
        }

        /// <summary>The frame someone wears, or null.</summary>
        public static string Frame(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name == Me.Name) return Me.Equipped("frame");
            string f;
            return _frame.TryGetValue(name, out f) && f != "" ? f : null;
        }
    }

    /// <summary>
    /// The animated avatar pictures and frames (docs/design/kiy-animated, rendered by tools/design/animated.mjs): each a
    /// sprite sheet of one 2 s loop (AnimatedArt/&lt;id&gt;, downloaded: ArtLoader), described in Resources/animated.json and,
    /// for ones added later, in the server's AnimatedArt/animated.json (so a new animated item needs no app update).
    /// </summary>
    public static class Animated
    {
        const string ServerLayout = "AnimatedArt/animated.json";
        static Dictionary<string, AnimatedEntry> _entries;
        static readonly Dictionary<string, Texture2D> _sheets = new Dictionary<string, Texture2D>();

        static Animated()
        {
            // the server's layout came down: read it again
            RemoteArt.Updated += (path, before, now, placeholder) => { if (path + ".json" == ServerLayout) _entries = null; };
        }

        static void Read(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            AnimatedFile f;
            try { f = JsonUtility.FromJson<AnimatedFile>(json); } catch (Exception) { return; }
            if (f == null || f.entries == null) return;
            foreach (AnimatedEntry e in f.entries) if (e != null && !string.IsNullOrEmpty(e.id)) _entries[e.id] = e;
        }

        static AnimatedEntry Entry(string id)
        {
            if (_entries == null)
            {
                _entries = new Dictionary<string, AnimatedEntry>();
                var t = Resources.Load<TextAsset>("animated");
                if (t != null) Read(t.text);
                Read(RemoteArt.Text(ServerLayout));
            }
            AnimatedEntry a;
            return id != null && _entries.TryGetValue(id, out a) ? a : null;
        }

        /// <summary>Has this item a moving picture?</summary>
        public static bool Has(string id) { return Entry(id) != null && ArtLoader.Exists("AnimatedArt/" + id); }

        /// <summary>A frame's hole: the avatar's share of the picture's width (0 for a picture).</summary>
        public static float Hole(string id) { AnimatedEntry e = Entry(id); return e != null ? e.hole : 0f; }

        static Texture2D Sheet(string id)
        {
            Texture2D t;
            if (_sheets.TryGetValue(id, out t) && t != null && !ArtLoader.IsPlaceholder(t)) return t;
            // a placeholder until the sheet is down (filled in place when it comes); asked again until then
            t = ArtLoader.LoadOrPlaceholder("AnimatedArt/" + id);
            _sheets[id] = t;
            return t;
        }

        /// <summary>The item playing, <paramref name="size"/> square (null if it has no moving picture).</summary>
        public static VisualElement Make(string id, float size)
        {
            AnimatedEntry e = Entry(id);
            Texture2D t = e != null ? Sheet(id) : null;
            if (t == null) return null;
            return new Flipbook(t, e.frames, e.cols, e.fps, size);
        }

        /// <summary>A sprite sheet played back in a square: one frame of the sheet at a time, drawn as a textured quad.</summary>
        internal sealed class Flipbook : VisualElement
        {
            Texture2D _tex;

            /// <summary>The sheet (ArtLoader points it at the downloaded one if that is a new texture object).</summary>
            internal Texture2D Sheet { get { return _tex; } set { _tex = value; MarkDirtyRepaint(); } }
            readonly int _frames, _cols, _rows;
            readonly float _fps;
            int _frame = -1;
            IVisualElementScheduledItem _tick;

            public Flipbook(Texture2D tex, int frames, int cols, float fps, float size)
            {
                _tex = tex; _frames = Mathf.Max(1, frames); _cols = Mathf.Max(1, cols); _fps = fps > 0 ? fps : 16f;
                _rows = (_frames + _cols - 1) / _cols;
                name = "anim";
                pickingMode = PickingMode.Ignore;
                style.width = size; style.height = size; style.flexShrink = 0;
                generateVisualContent += Draw;
                RegisterCallback<AttachToPanelEvent>(_ =>
                {
                    if (_tick == null) _tick = schedule.Execute(Step).Every(Mathf.RoundToInt(1000f / _fps));
                    else _tick.Resume();
                });
                RegisterCallback<DetachFromPanelEvent>(_ => { if (_tick != null) _tick.Pause(); });
            }

            void Step()
            {
                int f = (int)(Time.unscaledTime * _fps) % _frames;
                if (f == _frame) return;
                _frame = f;
                MarkDirtyRepaint();
            }

            void Draw(MeshGenerationContext mgc)
            {
                Rect r = contentRect;
                if (r.width <= 0 || r.height <= 0 || _tex == null) return;
                int f = Mathf.Max(0, _frame) % _frames, col = f % _cols, row = f / _cols;
                MeshWriteData m = mgc.Allocate(4, 6, _tex);
                Rect uv = m.uvRegion;
                // the sheet's first row is at its top: v counts from the bottom
                float u0 = uv.x + uv.width * col / _cols, u1 = uv.x + uv.width * (col + 1) / _cols;
                float v1 = uv.y + uv.height * (1f - row / (float)_rows), v0 = uv.y + uv.height * (1f - (row + 1) / (float)_rows);
                if (ArtLoader.IsPlaceholder(_tex)) { u0 = uv.x; u1 = uv.xMax; v0 = uv.y; v1 = uv.yMax; }   // not down yet: the whole stand-in
                Color32 white = new Color32(255, 255, 255, 255);
                m.SetNextVertex(new Vertex { position = new Vector3(r.xMin, r.yMin, Vertex.nearZ), tint = white, uv = new Vector2(u0, v1) });
                m.SetNextVertex(new Vertex { position = new Vector3(r.xMax, r.yMin, Vertex.nearZ), tint = white, uv = new Vector2(u1, v1) });
                m.SetNextVertex(new Vertex { position = new Vector3(r.xMax, r.yMax, Vertex.nearZ), tint = white, uv = new Vector2(u1, v0) });
                m.SetNextVertex(new Vertex { position = new Vector3(r.xMin, r.yMax, Vertex.nearZ), tint = white, uv = new Vector2(u0, v0) });
                m.SetNextIndex(0); m.SetNextIndex(1); m.SetNextIndex(2);
                m.SetNextIndex(0); m.SetNextIndex(2); m.SetNextIndex(3);
            }
        }
    }
}
