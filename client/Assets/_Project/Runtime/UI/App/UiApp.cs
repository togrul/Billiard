using System;
using System.Collections.Generic;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Kiy
{
    /// <summary>
    /// The game's interface: one UI Toolkit panel in the design's 390×844 frame (HANDOFF §3.1), the designed
    /// screens shown one at a time, and a notice line on top. Links in the designs are reported to the game,
    /// which either acts on them (queue, buy, …) or lets the screen change.
    /// </summary>
    public sealed class UiApp
    {
        public readonly UIDocument Doc;
        readonly Dictionary<string, DesignView> _views = new Dictionary<string, DesignView>();
        readonly VisualElement _toast;
        readonly Notice _notice;
        /// <summary>Pages drawn by code (road, achievements, quests, cup) and celebrations sit here, above the designed screens.</summary>
        public readonly VisualElement Layer;
        readonly List<VisualElement> _pages = new List<VisualElement>();

        public DesignView Current { get; private set; }

        /// <summary>(screen the link is on, link target, link text). Return true when the game handled it.</summary>
        public Func<string, string, string, bool> Link;

        /// <summary>A screen was put up (fresh or again): time to fill it with live data.</summary>
        public event Action<DesignView> Shown;

        public UiApp(GameObject host)
        {
            // the asset made by the scene builder carries the text-shaping data; a fresh one is the fallback (tests)
            PanelSettings asset = Resources.Load<PanelSettings>("KiyPanel");
            var settings = asset != null ? Object.Instantiate(asset) : ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("KiyTheme");
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int((int)DesignView.FrameW, (int)DesignView.FrameH);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.sortingOrder = 10;
            Doc = host.AddComponent<UIDocument>();
            Doc.panelSettings = settings;

            // the notice: a glass card that drops in at the top (Notice)
            _notice = new Notice();
            _toast = _notice.Root;

            Layer = new VisualElement { name = "layer", pickingMode = PickingMode.Ignore };
            Layer.style.position = Position.Absolute;
            Layer.style.left = 0; Layer.style.top = 0; Layer.style.right = 0; Layer.style.bottom = 0;
        }

        /// <summary>Opens a page on top (it slides in from the right, HANDOFF §7).</summary>
        public void Push(VisualElement page)
        {
            _pages.Add(page);
            Layer.Add(page);
            Layer.pickingMode = PickingMode.Ignore;
            Tween.Run(Tokens.MotionBase, t => page.style.translate = new Translate(Length.Percent((1f - t) * 100f), 0), Tween.EaseOut);
        }

        /// <summary>Closes the top page (or all of them).</summary>
        public void Pop(bool all = false)
        {
            while (_pages.Count > 0)
            {
                VisualElement page = _pages[_pages.Count - 1];
                _pages.RemoveAt(_pages.Count - 1);
                Tween.Run(Tokens.MotionBase, t => page.style.translate = new Translate(Length.Percent(t * 100f), 0), Tween.EaseOut, 0f, () => page.RemoveFromHierarchy());
                if (!all) break;
            }
        }

        public bool PageOpen { get { return _pages.Count > 0; } }

        bool _pagesHidden;

        /// <summary>
        /// The item page is a designed screen, under the page layer: pages opened over the store (shelves, bundles)
        /// step aside while it is up and come back, scrolled where they were, when any other screen shows.
        /// </summary>
        public void HidePages()
        {
            _pagesHidden = true;
            foreach (VisualElement p in _pages) p.style.display = DisplayStyle.None;
        }
        public VisualElement TopPage { get { return _pages.Count > 0 ? _pages[_pages.Count - 1] : null; } }

        /// <summary>The language changed: designed screens are built again from their designs.</summary>
        public void Rebuild()
        {
            string screen = Current != null ? Current.Screen : null;
            _views.Clear();
            Current = null;
            if (screen != null) Show(screen);
        }

        public DesignView View(string screen)
        {
            DesignView v;
            if (_views.TryGetValue(screen, out v)) return v;
            v = DesignView.Load(screen);
            v.Navigate += (target, label) =>
            {
                Haptics.Play(Haptics.Kind.Light);
                bool handled = Link != null && Link(screen, target, label);
                if (!handled && !string.IsNullOrEmpty(target) && target != "#") Show(target);
            };
            _views[screen] = v;
            return v;
        }

        // ---------------------------------------------------------------- screen changes (HANDOFF §7)

        enum Move { Forward, Modal, Tab }

        /// <summary>Bottom-nav destinations swap with a cross-fade; VS and the item page rise; everything else slides in from the right.</summary>
        static Move MoveTo(string from, string to)
        {
            if (to == "KiyDetal" || to == "VS") return Move.Modal;
            bool Tab(string s) { return s == "Lobbi" || s == "Liqalar" || s == "Turnirler" || s == "Magaza" || s == "KlubPass" || s == "ProfilOtagi"; }
            if (Tab(to) && (from == null || Tab(from) || from == "KiyDetal" || from == "Netice" || from == "Ayarlar" || from == "Dostlar" || from == "Rejimler" || from == "GununZerbesi")) return Move.Tab;
            return Move.Forward;
        }

        DesignView _leaving;
        Move _move;
        float _moveT = 1f, _moveLength;

        public DesignView Show(string screen)
        {
            DesignView v = View(screen);
            if (_pagesHidden && screen != "KiyDetal")
            {
                _pagesHidden = false;
                foreach (VisualElement p in _pages) p.style.display = DisplayStyle.Flex;
            }
            if (Current != v)
            {
                VisualElement root = Doc.rootVisualElement;
                if (_leaving != null) { _leaving.Root.RemoveFromHierarchy(); Settle(_leaving); }
                Settle(v);
                root.Clear();
                // the old screen stays underneath until the new one has arrived (screens are opaque)
                bool animate = Current != null && Current.Screen != "Splash";
                if (animate) { _leaving = Current; root.Add(Current.Root); }
                root.Add(v.Root);
                root.Add(Layer);
                root.Add(_toast);
                if (animate)
                {
                    _move = MoveTo(Current.Screen, screen);
                    _moveLength = (_move == Move.Tab ? Tokens.MotionFast : Tokens.MotionBase) / 1000f;
                    _moveT = 0f;
                    Pose(v, 0f);
                }
                Current = v;
            }
            if (Shown != null) Shown(v);
            return v;
        }

        static void Settle(DesignView v)
        {
            v.Root.style.opacity = 1f;
            v.Root.style.translate = new Translate(0, 0);
        }

        void Pose(DesignView v, float t)
        {
            float e = 1f - (1f - t) * (1f - t) * (1f - t);   // easeOut (cubic)
            switch (_move)
            {
                case Move.Tab: v.Root.style.opacity = e; break;
                case Move.Modal:
                    v.Root.style.opacity = e;
                    v.Root.style.translate = new Translate(0, (1f - e) * 48f);
                    break;
                default:
                    v.Root.style.translate = new Translate(Length.Percent((1f - e) * 100f), 0);
                    break;
            }
        }

        void Animate(float dt)
        {
            if (_moveT >= 1f || Current == null) return;
            _moveT = Mathf.Min(1f, _moveT + dt / Mathf.Max(0.01f, _moveLength));
            Pose(Current, _moveT);
            if (_moveT >= 1f)
            {
                Settle(Current);
                if (_leaving != null) { _leaving.Root.RemoveFromHierarchy(); _leaving = null; }
            }
        }

        public bool IsOn(string screen) { return Current != null && Current.Screen == screen; }

        public void Toast(string text, float seconds = 2.4f)
        {
            Toast(text, Notice.Guess(text), seconds);
        }

        public void Toast(string text, Notice.Kind kind, float seconds = 2.4f)
        {
            string shown = Loc.T(text);
            // a longer line stays a little longer, so it can be read
            _notice.Show(shown, Mathf.Max(seconds, 1.6f + shown.Length * 0.035f), kind);
        }

        public void Tick(float dt)
        {
            Animate(dt);
            Tween.Tick(dt);
            _notice.Tick(dt);
        }

        /// <summary>A pointer position (pixels, origin bottom left) in panel coordinates (the design frame, origin top left).</summary>
        public Vector2 ToPanel(Vector2 screen)
        {
            Rect r = Doc.rootVisualElement.layout;
            return new Vector2(screen.x / Screen.width * r.width, (Screen.height - screen.y) / Screen.height * r.height);
        }

        public bool Over(VisualElement e, Vector2 screen, float pad = 0f)
        {
            if (e == null || e.resolvedStyle.display == DisplayStyle.None) return false;
            Rect r = e.worldBound;
            r.xMin -= pad; r.yMin -= pad; r.xMax += pad; r.yMax += pad;
            return r.Contains(ToPanel(screen));
        }

        /// <summary>Panel units to screen pixels (for render textures the size of an element).</summary>
        public float PixelsPerUnit
        {
            get { float w = Doc.rootVisualElement.layout.width; return w > 0f ? Screen.width / w : 1f; }
        }
    }

    /// <summary>A ring that runs down: the shot clock round a player's avatar (HANDOFF §5.5, §6 Matç).</summary>
    public sealed class Arc : VisualElement
    {
        float _fraction;
        Color _color = Tokens.Gold;
        public float Width = 2.5f;

        public Arc()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void Set(float fraction, Color color)
        {
            fraction = Mathf.Clamp01(fraction);
            if (Mathf.Abs(fraction - _fraction) < 0.002f && color == _color) return;
            _fraction = fraction; _color = color;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext ctx)
        {
            if (_fraction <= 0f) return;
            Rect r = contentRect;
            var p = ctx.painter2D;
            p.strokeColor = _color;
            p.lineWidth = Width;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            float start = -90f, end = -90f + 360f * _fraction;
            p.Arc(r.center, Mathf.Min(r.width, r.height) / 2f - Width / 2f, start, end);
            p.Stroke();
        }
    }
}
