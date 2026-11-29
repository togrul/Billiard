using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The one way the game loads a picture by its Resources path ("DesignArt/card-cue_x", "Felts/table_xezer"):
    /// the server's current copy on disk (a fix or a new item, RemoteArt) → the app's own (Resources) → in the Editor
    /// the RemoteArt folder (the pictures tools/content.py moved out of the build) → an older copy on disk → for a
    /// picture the server has: a download, with a placeholder for the UI that turns into the picture (fade-in) when
    /// it arrives. Offline and never downloaded: the placeholder stays; nothing throws.
    /// </summary>
    public static class ArtLoader
    {
        /// <summary>The picture, or null if it is not here yet (it is then on its way, when the server has it).</summary>
        public static Texture2D Load(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Texture2D t = RemoteArt.Get(path);
            if (t != null) return t;
            t = Resources.Load<Texture2D>(path);
            if (t != null)
            {
                if (RemoteArt.Knows(path)) RemoteArt.Request(path);   // the server has a newer one: next time
                return t;
            }
#if UNITY_EDITOR
            t = FromProject(path);
            if (t != null) return t;
#endif
            return RemoteArt.Cached(path);   // asks for the current one too
        }

        /// <summary>
        /// For the UI: the picture, or for one the server has but this phone not yet, a placeholder of its shape that is
        /// filled with the picture (and fades in) when it arrives. Null only for a picture nobody has.
        /// </summary>
        public static Texture2D LoadOrPlaceholder(string path)
        {
            Texture2D t = Load(path);
            if (t != null) return t;
            return RemoteArt.Knows(path) ? RemoteArt.Placeholder(path) : null;
        }

        public static bool IsPlaceholder(Texture t) { return RemoteArt.IsPlaceholder(t); }

        /// <summary>Is there such a picture (here, or on the server)? Downloads nothing.</summary>
        public static bool Exists(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (RemoteArt.Knows(path) || Resources.Load<Texture2D>(path) != null) return true;
#if UNITY_EDITOR
            if (FromProject(path) != null) return true;
#endif
            return false;
        }

        /// <summary>Downloads the picture in the background (when nothing on screen is waiting).</summary>
        public static void Prefetch(string path)
        {
            if (!string.IsNullOrEmpty(path) && RemoteArt.IsRemoteOnly(path) && RemoteArt.Get(path) == null) RemoteArt.Prefetch(path);
        }

        /// <summary>Every picture of an item: its art and card, cue skin, drawn felt, ball set, animated sheet.</summary>
        public static void PrefetchItem(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            string art = id.Replace('.', '-');
            Prefetch("DesignArt/" + art);
            Prefetch("DesignArt/card-" + art);
            Prefetch("CueSkins/" + id);
            Prefetch("Felts/" + id);
            Prefetch("AnimatedArt/" + id);
            if (id.StartsWith("balls_"))
                for (int i = 0; i < 22; i++) Prefetch("BallSets/" + id + "/ball_" + i.ToString("00"));
        }

        /// <summary>What the player owns is what they will wear in a match, even offline later: fetch it early.</summary>
        public static void PrefetchOwned()
        {
            foreach (string id in Me.Owned.Keys) PrefetchItem(id);
            foreach (string id in Me.Loadout.Values) PrefetchItem(id);
        }

#if UNITY_EDITOR
        static readonly Dictionary<string, Texture2D> Project = new Dictionary<string, Texture2D>();

        /// <summary>In the Editor (make shots, design-check, play mode) the moved pictures load from the project.</summary>
        static Texture2D FromProject(string path)
        {
            Texture2D t;
            if (Project.TryGetValue(path, out t)) return t;
            foreach (string ext in new[] { ".png", ".jpg" })
            {
                t = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/RemoteArt/" + path + ext);
                if (t != null) break;
            }
            Project[path] = t;
            return t;
        }
#endif

        // ---------------------------------------------------------------- arrival on screen

        static bool _hooked;
        static readonly Dictionary<Texture2D, Texture2D> _changed = new Dictionary<Texture2D, Texture2D>();   // before → now
        static readonly HashSet<Texture2D> _fade = new HashSet<Texture2D>();
        static bool _flushQueued;

        /// <summary>Hooks the screens to RemoteArt (once; MatchGame calls it at start, the first load would too).</summary>
        public static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            RemoteArt.Updated += OnUpdated;
        }

        static ArtLoader() { Hook(); }

        static void OnUpdated(string path, Texture2D before, Texture2D now, bool wasPlaceholder)
        {
            if (before == null || now == null) return;
            _changed[before] = now;
            if (wasPlaceholder) _fade.Add(now);
            if (_flushQueued) return;
            _flushQueued = true;
            if (RemoteArt.Runner != null) RemoteArt.Runner.StartCoroutine(FlushSoon()); else Flush();
        }

        static IEnumerator FlushSoon()
        {
            yield return null;   // several pictures arriving together: one walk over the screens
            Flush();
        }

        /// <summary>
        /// Every element showing a picture that just arrived: repaint (its size may have changed), point it at the new
        /// texture if it is a new object, and let a placeholder's picture fade in.
        /// </summary>
        static void Flush()
        {
            _flushQueued = false;
            if (_changed.Count == 0) return;
            var changed = new Dictionary<Texture2D, Texture2D>(_changed);
            var fade = new HashSet<Texture2D>(_fade);
            _changed.Clear(); _fade.Clear();
            foreach (UIDocument doc in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                if (doc == null || doc.rootVisualElement == null) continue;
                doc.rootVisualElement.Query<VisualElement>().ForEach(e =>
                {
                    Texture2D shown = null;
                    StyleBackground bg = e.style.backgroundImage;
                    if (bg.keyword == StyleKeyword.Undefined) shown = bg.value.texture;
                    var flip = e as Animated.Flipbook;
                    if (flip != null) shown = flip.Sheet;
                    Texture2D now;
                    if (shown == null || !changed.TryGetValue(shown, out now)) return;
                    if (now != shown)
                    {
                        if (flip != null) flip.Sheet = now; else e.style.backgroundImage = new StyleBackground(now);
                    }
                    e.MarkDirtyRepaint();
                    if (fade.Contains(now)) FadeIn(e);
                });
            }
        }

        static void FadeIn(VisualElement e)
        {
            StyleFloat own = e.style.opacity;
            float to = own.keyword == StyleKeyword.Undefined ? own.value : e.resolvedStyle.opacity;
            if (to <= 0.01f) return;
            Tween.Run(220f, t => e.style.opacity = to * t, Tween.EaseOut, 0f, () =>
            {
                if (own.keyword == StyleKeyword.Undefined) e.style.opacity = own.value; else e.style.opacity = StyleKeyword.Null;
            });
        }
    }
}
