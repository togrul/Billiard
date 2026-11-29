using System;
using System.Collections.Generic;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Building blocks for the screens the design kit does not draw (career road, achievements, quests, cup,
    /// celebrations). They use the design's own pieces (Resources/DesignArt/kit-*, rendered from kiy.css by
    /// tools/design/art.mjs), its tokens and its fonts, so they sit next to the designed screens unnoticed.
    /// </summary>
    public static class Kit
    {
        public static Font Inter(int weight = 500) { return DesignFonts.Get("Inter", weight, false); }
        public static Font Serif(bool italic = false, int weight = 700) { return DesignFonts.Get("Playfair Display", weight, italic); }

        public static T Abs<T>(T e, float left, float top, float width = -1, float height = -1) where T : VisualElement
        {
            e.style.position = Position.Absolute;
            e.style.left = left; e.style.top = top;
            if (width >= 0) e.style.width = width;
            if (height >= 0) e.style.height = height;
            return e;
        }

        public static Label Text(string text, float size, Color color, Font font = null, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.style.unityFontDefinition = FontDefinition.FromFont(font ?? Inter(500));
            l.style.fontSize = size;
            l.style.color = color;
            l.style.unityTextAlign = align;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.marginLeft = 0; l.style.marginRight = 0; l.style.marginTop = 0; l.style.marginBottom = 0;
            l.style.paddingLeft = 0; l.style.paddingRight = 0; l.style.paddingTop = 0; l.style.paddingBottom = 0;
            // the text engine centres on the whole line (descender included), so centred text sits low: lift it to the optical middle
            if (align == TextAnchor.MiddleCenter) l.style.paddingBottom = Mathf.Round(size * 0.16f * 2f) / 2f;
            return l;
        }

        /// <summary>A number centred in a badge (level, step, count): lining Inter figures, optically centred.</summary>
        public static Label Number(string text, float size, Color color, float width, float height, int weight = 800)
        {
            Label l = Text(text, size, color, Inter(weight), TextAnchor.MiddleCenter);
            Abs(l, 0, 0, width, height);
            l.style.letterSpacing = -2f;   // figures set tight, like the design's numerals
            return l;
        }

        /// <summary>Small capitals with letter spacing, the design's section labels ("◆ MÖVSÜM 3").</summary>
        public static Label Caps(string text, Color color, float size = 11f)
        {
            Label l = Text(text.ToLocaleUpper(), size, color, Inter(700));
            l.style.letterSpacing = 22f;   // .22em, in hundredths of the font size like the designed labels
            return l;
        }

        public static Texture2D Art(string kit) { return ArtLoader.Load("DesignArt/kit-" + kit); }

        /// <summary>A design piece as a nine-slice background (the pictures are drawn at 3x).</summary>
        public static void Sliced(VisualElement e, string kit, float radius)
        {
            e.style.backgroundImage = new StyleBackground(Art(kit));
            int s = Mathf.RoundToInt(radius * 3f) + 3;
            e.style.unitySliceLeft = s; e.style.unitySliceRight = s; e.style.unitySliceTop = s; e.style.unitySliceBottom = s;
            e.style.unitySliceScale = 1f / 3f;
        }

        public static VisualElement Card(bool gold = false)
        {
            var c = new VisualElement();
            Sliced(c, gold ? "card-gold" : "card", Tokens.RadiusMd);
            return c;
        }

        public static void Radius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r; e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
        }

        public static void Border(VisualElement e, float w, Color c)
        {
            e.style.borderTopWidth = w; e.style.borderBottomWidth = w; e.style.borderLeftWidth = w; e.style.borderRightWidth = w;
            e.style.borderTopColor = c; e.style.borderBottomColor = c; e.style.borderLeftColor = c; e.style.borderRightColor = c;
        }

        public static VisualElement Icon(string kit, float size)
        {
            var i = new VisualElement { pickingMode = PickingMode.Ignore };
            i.style.width = size; i.style.height = size;
            i.style.backgroundImage = new StyleBackground(Art(kit));
            i.style.flexShrink = 0;
            return i;
        }

        public static VisualElement Picture(Texture2D tex, float width, float height)
        {
            var i = new VisualElement { pickingMode = PickingMode.Ignore };
            i.style.width = width; i.style.height = height;
            if (tex != null) i.style.backgroundImage = new StyleBackground(tex);
            i.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
            i.style.flexShrink = 0;
            return i;
        }

        /// <summary>A row: icon and amount ("◉ 60"), coin for gold, chalk cube for chalk.</summary>
        public static VisualElement Amount(int chalk, int gold, float size = 15f, Color? color = null)
        {
            var row = Row();
            if (gold > 0) { row.Add(Icon("coin", size + 3)); row.Add(Gap(5)); row.Add(Text(Screens.Num(gold), size, color ?? Tokens.Ivory, Inter(700))); }
            if (gold > 0 && chalk > 0) row.Add(Gap(10));
            if (chalk > 0) { row.Add(Icon("chalk", size + 1)); row.Add(Gap(5)); row.Add(Text(Screens.Num(chalk), size, color ?? Tokens.Ivory, Inter(700))); }
            return row;
        }

        public static VisualElement Row(Align align = Align.Center)
        {
            var r = new VisualElement { pickingMode = PickingMode.Ignore };
            r.style.flexDirection = FlexDirection.Row;
            r.style.alignItems = align;
            return r;
        }

        public static VisualElement Gap(float w, float h = 0)
        {
            var g = new VisualElement { pickingMode = PickingMode.Ignore };
            g.style.width = w; g.style.height = h; g.style.flexShrink = 0;
            return g;
        }

        /// <summary>The design's button (.btn-gold, .btn-line, .btn-dark, .btn-felt): pressed = a little smaller and darker.</summary>
        public static VisualElement Button(string text, string kind, Action onClick, float height = 54f)
        {
            var b = new VisualElement();
            Sliced(b, "btn-" + kind, height >= 50 ? 16f : 12f);
            b.style.height = height;
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.style.paddingLeft = 16; b.style.paddingRight = 16;
            Color c = kind == "gold" ? new Color(0.141f, 0.090f, 0.020f) : kind == "line" ? Tokens.Gold : Tokens.Ivory;
            Label l = Text(text, height >= 50 ? 15f : 13f, c, Inter(700), TextAnchor.MiddleCenter);
            l.name = "label";
            b.Add(l);
            Tap(b, onClick);
            return b;
        }

        /// <summary>Makes an element tappable with the design's press feedback and a light haptic tap.</summary>
        public static void Tap(VisualElement e, Action onClick)
        {
            e.pickingMode = PickingMode.Position;
            e.RegisterCallback<PointerDownEvent>(_ => { e.style.scale = new Scale(new Vector3(0.97f, 0.97f, 1f)); e.style.unityBackgroundImageTintColor = new Color(0.92f, 0.92f, 0.92f); });
            e.RegisterCallback<PointerLeaveEvent>(_ => { e.style.scale = new Scale(Vector3.one); e.style.unityBackgroundImageTintColor = Color.white; });
            e.RegisterCallback<PointerUpEvent>(_ => { e.style.scale = new Scale(Vector3.one); e.style.unityBackgroundImageTintColor = Color.white; });
            e.RegisterCallback<ClickEvent>(ev =>
            {
                ev.StopPropagation();
                Haptics.Play(Haptics.Kind.Light);
                if (onClick != null) onClick();
            });
        }

        /// <summary>The design's progress bar (.bar): dark well, gold fill with a bright tip. Emerald for finished things.</summary>
        public static VisualElement Bar(float fraction, float height = 6f, bool emerald = false)
        {
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.height = height;
            bar.style.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
            Radius(bar, height / 2f);
            var fill = new VisualElement { name = "fill", pickingMode = PickingMode.Ignore };
            fill.style.position = Position.Absolute;
            fill.style.left = 0; fill.style.top = 0; fill.style.bottom = 0;
            Radius(fill, height / 2f);
            fill.style.backgroundImage = new StyleBackground(Gradient(emerald ? new Color(0.055f, 0.42f, 0.29f) : Tokens.GoldLo, emerald ? Tokens.Emerald : Tokens.GoldHi));
            var tip = new VisualElement { name = "tip", pickingMode = PickingMode.Ignore };
            tip.style.position = Position.Absolute;
            tip.style.right = -1; tip.style.top = -2; tip.style.width = 3; tip.style.bottom = -2;
            tip.style.backgroundColor = emerald ? new Color(0.8f, 1f, 0.9f) : new Color(1f, 0.965f, 0.86f);
            Radius(tip, 1.5f);
            fill.Add(tip);
            bar.Add(fill);
            SetBar(bar, fraction);
            return bar;
        }

        public static void SetBar(VisualElement bar, float fraction)
        {
            VisualElement fill = bar.Q("fill");
            if (fill == null) return;
            fraction = Mathf.Clamp01(fraction);
            fill.style.width = Length.Percent(fraction * 100f);
            fill.Q("tip").style.display = fraction > 0.01f ? DisplayStyle.Flex : DisplayStyle.None;
        }

        static readonly Dictionary<string, Texture2D> _gradients = new Dictionary<string, Texture2D>();

        /// <summary>A horizontal gradient texture (cached).</summary>
        public static Texture2D Gradient(Color from, Color to, bool vertical = false)
        {
            string key = ColorUtility.ToHtmlStringRGBA(from) + ColorUtility.ToHtmlStringRGBA(to) + vertical;
            Texture2D t;
            if (_gradients.TryGetValue(key, out t) && t != null) return t;
            const int n = 64;
            t = vertical ? new Texture2D(1, n, TextureFormat.RGBA32, false) : new Texture2D(n, 1, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            for (int i = 0; i < n; i++)
            {
                Color c = Color.Lerp(from, to, i / (n - 1f));
                if (vertical) t.SetPixel(0, n - 1 - i, c); else t.SetPixel(i, 0, c);
            }
            t.Apply();
            _gradients[key] = t;
            return t;
        }

        /// <summary>
        /// What an avatar item draws in a disc of <paramref name="size"/>: its animation, or a still picture in a circle
        /// (an avatar uploaded in the admin's item studio: DesignArt/&lt;id&gt;); null for none or the default monogram,
        /// which is the player's initial.
        /// </summary>
        public static VisualElement AvatarFace(string picture, float size)
        {
            VisualElement anim = Animated.Make(picture, size);
            if (anim != null || string.IsNullOrEmpty(picture)) return anim;
            CatalogEntry e = Catalog.Get(picture);
            if (e == null || e.type != "avatar_pic" || e.isDefault) return null;
            Texture2D t = Catalog.Art(picture);
            if (t == null) return null;
            VisualElement still = Picture(t, size, size);
            still.name = "still";
            still.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
            Radius(still, size / 2f);
            still.style.overflow = Overflow.Hidden;
            return still;
        }

        /// <summary>
        /// An avatar disc with an initial: gold ring for the player and winners, plain for others. With an animated
        /// picture (slot "avatar") the picture plays in the disc instead; the player's own disc wears theirs unasked.
        /// </summary>
        public static VisualElement Avatar(string name, float d, Color bg, bool gold, string picture = null, bool wearFrame = true)
        {
            var av = new VisualElement { pickingMode = PickingMode.Ignore };
            av.style.width = d; av.style.height = d; av.style.flexShrink = 0;
            av.style.backgroundImage = new StyleBackground(Art(gold ? "av-gold" : "av-plain"));
            if (picture == null) picture = Faces.Avatar(name);
            VisualElement anim = AvatarFace(picture, d * 0.91f);
            if (anim != null)
            {
                Abs(anim, d * 0.045f, d * 0.045f, d * 0.91f, d * 0.91f);
                av.Add(anim);
            }
            else
            {
                var disc = new VisualElement { pickingMode = PickingMode.Ignore };
                Abs(disc, d * 0.045f, d * 0.045f, d * 0.91f, d * 0.91f);
                disc.style.backgroundImage = new StyleBackground(Radial(bg));
                Radius(disc, d * 0.455f);
                av.Add(disc);
                Label l = Text(Screens.Initial(name), d * 0.42f, Tokens.Ivory, Serif(), TextAnchor.MiddleCenter);
                Abs(l, 0, 0, d, d);
                av.Add(l);
            }
            if (wearFrame) WearFrame(av, d, Faces.Frame(name));
            return av;
        }

        /// <summary>
        /// A player's frame round an avatar disc of size <paramref name="d"/> (the plain default one is left off: the disc's
        /// own ring is enough in a list). It reaches past the disc; the disc lets it.
        /// </summary>
        public static void WearFrame(VisualElement av, float d, string frameId)
        {
            if (string.IsNullOrEmpty(frameId) || frameId == Catalog.DefaultFor("frame")) return;
            bool moving = Animated.Has(frameId);
            CosmeticStyle st = Catalog.Style(frameId);
            Texture2D ring = moving ? null : Catalog.Art(frameId);
            float hole = moving ? Animated.Hole(frameId) : st != null ? st.hole : 0f;
            if ((!moving && ring == null) || hole <= 0) return;
            float size = d * 0.96f / hole;
            VisualElement r = moving ? Animated.Make(frameId, size) : Picture(ring, size, size);
            if (r == null) return;
            r.name = "frame";
            Abs(r, (d - size) / 2f, (d - size) / 2f, size, size);
            av.style.overflow = Overflow.Visible;
            av.Add(r);
        }

        static readonly Dictionary<string, Texture2D> _radials = new Dictionary<string, Texture2D>();

        /// <summary>A lit sphere in one colour (the design's avatar fill: light top left, dark rim).</summary>
        public static Texture2D Radial(Color c)
        {
            string key = ColorUtility.ToHtmlStringRGB(c);
            Texture2D t;
            if (_radials.TryGetValue(key, out t) && t != null) return t;
            const int n = 64;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            Color hi = Color.Lerp(c, Color.white, 0.3f), lo = Color.Lerp(c, Color.black, 0.4f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x / (n - 1f) - 0.35f, dy = (n - 1 - y) / (n - 1f) - 0.28f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 0.9f;
                    t.SetPixel(x, y, d < 0.55f ? Color.Lerp(hi, c, d / 0.55f) : Color.Lerp(c, lo, (d - 0.55f) / 0.45f));
                }
            t.Apply();
            _radials[key] = t;
            return t;
        }

        static readonly Color[] AvatarColors =
        {
            new Color(0.118f, 0.227f, 0.416f), new Color(0.55f, 0.16f, 0.16f), new Color(0.11f, 0.45f, 0.29f),
            new Color(0.42f, 0.22f, 0.62f), new Color(0.80f, 0.40f, 0.12f), new Color(0.15f, 0.42f, 0.55f),
        };

        public static Color ColorFor(string name)
        {
            int h = 0;
            if (name != null) foreach (char ch in name) h = h * 31 + ch;
            return AvatarColors[(h & 0x7fffffff) % AvatarColors.Length];   // Abs(int.MinValue) stays negative
        }

        /// <summary>A league gem by tier index (0 bronze … 6 grandmaster); achievements use them as medals.</summary>
        public static VisualElement Gem(int tier, float w, bool numeral = false)
        {
            string[] ids = { "bronze", "silver", "gold", "platinum", "diamond", "master", "grandmaster" };
            tier = Mathf.Clamp(tier, 0, ids.Length - 1);
            Texture2D tex = Catalog.Art("league." + ids[tier] + (numeral ? "" : ".small"));
            return Picture(tex, w, w * 1.12f);
        }

        /// <summary>The gold hexagon of the Club Pass and the road, with a number on it.</summary>
        public static VisualElement Hex(string text, float w, bool lit = true)
        {
            var hex = new VisualElement { pickingMode = PickingMode.Ignore };
            hex.style.width = w; hex.style.height = w * 1.12f; hex.style.flexShrink = 0;
            hex.style.backgroundImage = new StyleBackground(Art(lit ? "hex" : "hex-dim"));
            // lining figures (Inter): the serif's old-style digits sit below the middle of the gem
            Label l = Number(text, w < 30 ? w * 0.46f : w * 0.32f, lit ? new Color(0.118f, 0.07f, 0.016f, 0.85f) : Tokens.Ivory2, w, w * 1.12f);
            l.name = "num";
            hex.Add(l);
            return hex;
        }

        /// <summary>The design's round icon button (.ib) with a back chevron.</summary>
        public static VisualElement Back(Action onClick)
        {
            var b = new VisualElement();
            b.style.width = 44; b.style.height = 44;
            b.style.backgroundImage = new StyleBackground(Art("ib"));
            var chevron = new Chevron { pickingMode = PickingMode.Ignore };
            Abs(chevron, 14, 14, 16, 16);
            b.Add(chevron);
            Tap(b, onClick);
            return b;
        }

        /// <summary>A full-screen page in the design's frame: dark backdrop with a warm glow, back button, kicker and serif title.</summary>
        public static VisualElement Page(string kicker, string title, string titleItalic, Action back, out ScrollView body)
        {
            var page = new VisualElement();
            page.style.position = Position.Absolute;
            page.style.left = 0; page.style.top = 0; page.style.right = 0; page.style.bottom = 0;
            page.style.backgroundColor = Tokens.Ink;
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            Abs(glow, -80, -160, 550, 420);
            glow.style.backgroundImage = new StyleBackground(Glow(new Color(0.89f, 0.74f, 0.42f, 0.16f)));
            page.Add(glow);

            VisualElement head = Abs(new VisualElement { pickingMode = PickingMode.Ignore }, 0, 0);
            head.style.right = 0; head.style.height = 128;
            VisualElement backButton = Back(back);
            Abs(backButton, Tokens.SpaceScreenX, 58);
            head.Add(backButton);
            Label k = Caps("◆  " + kicker, Tokens.GoldText);
            Abs(k, 76, 58);
            head.Add(k);
            var titleRow = Row(Align.FlexEnd);
            Abs(titleRow, 76, 74);
            // the title fits the frame: long ones (other languages too) get a smaller size
            int chars = (title ?? "").Length + (titleItalic ?? "").Length;
            float size = chars <= 15 ? 34f : Mathf.Max(22f, 34f * 15f / chars);
            titleRow.Add(Text(title, size, Tokens.Ivory, Serif()));
            if (!string.IsNullOrEmpty(titleItalic)) { titleRow.Add(Gap(8)); titleRow.Add(Text(titleItalic, size, Tokens.Gold, Serif(true))); }
            head.Add(titleRow);
            page.Add(head);

            body = new ScrollView(ScrollViewMode.Vertical);
            body.style.position = Position.Absolute;
            body.style.left = 0; body.style.right = 0; body.style.top = 128; body.style.bottom = 0;
            body.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            body.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            body.contentContainer.style.paddingLeft = Tokens.SpaceScreenX;
            body.contentContainer.style.paddingRight = Tokens.SpaceScreenX;
            body.contentContainer.style.paddingBottom = 40;
            body.touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic;
            page.Add(body);
            return page;
        }

        static readonly Dictionary<string, Texture2D> _glows = new Dictionary<string, Texture2D>();

        /// <summary>A soft round glow (radial alpha falloff) in one colour.</summary>
        public static Texture2D Glow(Color c)
        {
            string key = ColorUtility.ToHtmlStringRGBA(c);
            Texture2D t;
            if (_glows.TryGetValue(key, out t) && t != null) return t;
            const int n = 64;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x / (n - 1f) - 0.5f, dy = y / (n - 1f) - 0.5f;
                    float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) * 2f);
                    float a = (1f - d * d) * (1f - d);
                    t.SetPixel(x, y, new Color(c.r, c.g, c.b, c.a * a));
                }
            t.Apply();
            _glows[key] = t;
            return t;
        }

        public static VisualElement Hairline()
        {
            var h = new VisualElement { pickingMode = PickingMode.Ignore };
            h.style.height = 1;
            h.style.backgroundColor = Tokens.Hairline2;
            return h;
        }
    }

    /// <summary>The back chevron of the design's icon button.</summary>
    public sealed class Chevron : VisualElement
    {
        public Chevron() { generateVisualContent += Draw; }

        void Draw(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            var p = ctx.painter2D;
            p.strokeColor = Tokens.Ivory; p.lineWidth = 2f; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMax - r.width * 0.3f, r.yMin + 1));
            p.LineTo(new Vector2(r.xMin + r.width * 0.3f, r.center.y));
            p.LineTo(new Vector2(r.xMax - r.width * 0.3f, r.yMax - 1));
            p.Stroke();
        }
    }

    /// <summary>
    /// Motion (HANDOFF §8): fast 120 ms for presses, base 220 ms for moves, slow 420 ms for rewards; easeOut and a
    /// spring for rewards. Driven by UiApp.Tick, so animations follow unscaled time and stop with the app.
    /// </summary>
    public static class Tween
    {
        sealed class Job { public float Delay, Length, T; public Action<float> Step; public Func<float, float> Ease; public Action Done; public object Owner; }

        static readonly List<Job> _jobs = new List<Job>();

        public static float EaseOut(float t) { t = 1f - t; return 1f - t * t * t; }
        public static float Linear(float t) { return t; }
        public static float EaseInOut(float t) { return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f; }

        /// <summary>cubic-bezier(0.34, 1.56, 0.64, 1): overshoots a little and settles (rewards).</summary>
        public static float Spring(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float x = t - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        /// <summary>Runs <paramref name="step"/> with 0..1 over <paramref name="ms"/>; <paramref name="owner"/> lets a later call cancel it.</summary>
        public static void Run(float ms, Action<float> step, Func<float, float> ease = null, float delayMs = 0f, Action done = null, object owner = null)
        {
            if (owner != null) Cancel(owner);
            var j = new Job { Delay = delayMs / 1000f, Length = Mathf.Max(0.001f, ms / 1000f), Step = step, Ease = ease ?? EaseOut, Done = done, Owner = owner };
            _jobs.Add(j);
            if (j.Delay <= 0f) step(j.Ease(0f));
        }

        public static void Cancel(object owner) { _jobs.RemoveAll(j => j.Owner == owner); }

        public static void Tick(float dt)
        {
            for (int i = 0; i < _jobs.Count; i++)
            {
                Job j = _jobs[i];
                if (j.Delay > 0f) { j.Delay -= dt; if (j.Delay > 0f) continue; j.Step(j.Ease(0f)); }
                j.T = Mathf.Min(1f, j.T + dt / j.Length);
                try { j.Step(j.Ease(j.T)); }
                catch (Exception e) { Debug.LogException(e); j.T = 1f; }
                if (j.T >= 1f)
                {
                    _jobs.RemoveAt(i--);
                    if (j.Done != null) j.Done();
                }
            }
        }

        // ---------------------------------------------------------------- common moves

        public static void FadeIn(VisualElement e, float ms = 220f, float delay = 0f, float rise = 12f)
        {
            // fades up to the opacity the element was given (a dimmed card stays dimmed)
            // (a set value carries the keyword Undefined; an unset one is Null)
            float target = e.style.opacity.keyword == StyleKeyword.Undefined ? e.style.opacity.value : 1f;
            e.style.opacity = 0f;
            Run(ms, t => { e.style.opacity = t * target; e.style.translate = new Translate(0, (1f - t) * rise); }, EaseOut, delay);
        }

        public static void Pop(VisualElement e, float ms = 420f, float delay = 0f, float from = 0.6f)
        {
            e.style.opacity = 0f;
            Run(ms, t => { e.style.opacity = Mathf.Clamp01(t * 2f); float s = Mathf.LerpUnclamped(from, 1f, t); e.style.scale = new Scale(new Vector3(s, s, 1f)); }, Spring, delay);
        }

        /// <summary>Counts a number up (HANDOFF §8: 400 ms), with an optional prefix such as "+".</summary>
        public static void Count(Label l, int from, int to, float ms = 400f, float delay = 0f, string prefix = "", string suffix = "")
        {
            Run(ms, t => l.text = prefix + Screens.Num(Mathf.RoundToInt(Mathf.Lerp(from, to, t))) + suffix, EaseOut, delay);
        }
    }
}
