using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The notice at the top of the screen: a dark glass card with a soft shadow, a coloured badge (gold for news,
    /// emerald for something gained, amber for "tap again to confirm", ruby for a problem), a fine sheen along its
    /// top edge and a thin line that runs down with the time left. It drops in with a little spring and lifts away.
    /// </summary>
    public sealed class Notice
    {
        public enum Kind { Info, Success, Confirm, Problem }

        public readonly VisualElement Root;
        readonly VisualElement _card, _sheen, _timer;
        readonly Badge _badge;
        readonly Label _text;
        float _shown = -1f, _length = 1f, _left, _out = 1f, _pulse;

        public Notice()
        {
            Root = new VisualElement { name = "toast", pickingMode = PickingMode.Ignore };
            Root.style.position = Position.Absolute;
            Root.style.left = 16; Root.style.right = 16; Root.style.top = 54;
            Root.style.alignItems = Align.Center;

            var shadow = new Shadow();
            Root.Add(shadow);

            _card = new VisualElement { pickingMode = PickingMode.Ignore };
            _card.style.flexDirection = FlexDirection.Row;
            _card.style.alignItems = Align.Center;
            _card.style.minHeight = 56;
            _card.style.maxWidth = 358;
            _card.style.paddingLeft = 12; _card.style.paddingRight = 18; _card.style.paddingTop = 11; _card.style.paddingBottom = 12;
            _card.style.backgroundColor = new Color(0.067f, 0.063f, 0.067f, 0.97f);
            Radius(_card, 18);
            Border(_card, 1f, new Color(Tokens.GoldHi.r, Tokens.GoldHi.g, Tokens.GoldHi.b, 0.16f));
            _card.style.overflow = Overflow.Hidden;
            shadow.Card = _card;

            _badge = new Badge();
            _badge.style.width = 34; _badge.style.height = 34; _badge.style.flexShrink = 0;
            _badge.style.marginRight = 12;
            _card.Add(_badge);

            _text = new Label { pickingMode = PickingMode.Ignore };
            _text.style.unityFontDefinition = FontDefinition.FromFont(DesignFonts.Get("Inter", 600, false));
            _text.style.fontSize = 14.5f;
            _text.style.color = Tokens.Ivory;
            _text.style.whiteSpace = WhiteSpace.Normal;
            _text.style.unityTextAlign = TextAnchor.MiddleLeft;
            _text.style.flexShrink = 1;
            _text.style.marginTop = 0; _text.style.marginBottom = 0; _text.style.paddingTop = 0; _text.style.paddingBottom = 0;
            _card.Add(_text);

            // the sheen: a short bright line along the top edge, brightest in the middle
            _sheen = new Sheen();
            _sheen.style.position = Position.Absolute;
            _sheen.style.left = 22; _sheen.style.right = 22; _sheen.style.top = 0; _sheen.style.height = 1;
            _card.Add(_sheen);

            // the time left, as a hairline along the bottom
            _timer = new VisualElement { pickingMode = PickingMode.Ignore };
            _timer.style.position = Position.Absolute;
            _timer.style.left = 0; _timer.style.bottom = 0; _timer.style.height = 2;
            _card.Add(_timer);

            Root.Add(_card);
            Root.style.opacity = 0f;
            Root.style.display = DisplayStyle.None;
        }

        public void Show(string text, float seconds, Kind kind)
        {
            bool already = _shown >= 0f && _out >= 1f && _left > 0f;
            _text.text = text;
            Color accent = Accent(kind);
            _badge.Set(kind, accent);
            ((Sheen)_sheen).Color = accent;
            _sheen.MarkDirtyRepaint();
            _timer.style.backgroundColor = new Color(accent.r, accent.g, accent.b, 0.55f);
            Border(_card, 1f, new Color(accent.r, accent.g, accent.b, 0.22f));
            _length = Mathf.Max(0.5f, seconds);
            _left = _length;
            Root.style.display = DisplayStyle.Flex;
            if (already) _pulse = 1f;          // a new line while one is up: a small nod instead of dropping in again
            else { _shown = 0f; _out = 1f; }
        }

        public void Tick(float dt)
        {
            if (_shown < 0f) return;
            float y, scale, opacity;
            if (_left > 0f)
            {
                _left -= dt;
                _shown += dt;
                float t = Mathf.Clamp01(_shown / 0.42f);
                float e = BackOut(t);
                y = (1f - e) * -26f;
                scale = 0.94f + 0.06f * e;
                opacity = Mathf.Clamp01(t * 2.2f);
                _pulse = Mathf.MoveTowards(_pulse, 0f, dt * 5f);
                scale += Mathf.Sin(_pulse * Mathf.PI) * 0.025f;
                _timer.style.width = Length.Percent(100f * Mathf.Clamp01(_left / _length));
                if (_left <= 0f) _out = 0f;
            }
            else
            {
                _out = Mathf.Min(1f, _out + dt / 0.26f);
                float e = _out * _out;
                y = -14f * e;
                scale = 1f - 0.03f * e;
                opacity = 1f - e;
                if (_out >= 1f) { _shown = -1f; Root.style.display = DisplayStyle.None; }
            }
            Root.style.opacity = opacity;
            Root.style.translate = new Translate(0, y);
            Root.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        /// <summary>What a line is about, from its words (the Azerbaijani source and the common translations).</summary>
        public static Kind Guess(string text)
        {
            string s = (text ?? "").ToLowerInvariant();
            foreach (string w in new[] { "təsdiq", "yenə toxun", "confirm", "tap again", "подтверд", "onay" })
                if (s.Contains(w)) return Kind.Confirm;
            foreach (string w in new[] { "çatmır", "olmur", "tapılmadı", "kəsildi", "itirdi", "yoxdur", "qəbul edilmədi", "doludur", "artıq var",
                                         "hazır deyil", "bağlıdır", "bitdi", "olmalıdır", "simvoldur", "ola bilər", "lazımdır",
                                         "not enough", "can't", "cannot", "not found", "lost", "full", "yetersiz", "bulunamadı", "не хватает", "не удалось", "не найден" })
                if (s.Contains(w)) return Kind.Problem;
            foreach (string w in new[] { "sənindir", "taxıldı", "köçürüldü", "bərpa olundu", "qayıtdı", "yazıldın", "həll olunub", "mükafat",
                                         "is yours", "copied", "restored", "senin", "kopyalandı", "твой", "скопирован" })
                if (s.Contains(w)) return Kind.Success;
            if (s.StartsWith("+")) return Kind.Success;
            return Kind.Info;
        }

        static Color Accent(Kind k)
        {
            switch (k)
            {
                case Kind.Success: return Tokens.Emerald;
                case Kind.Confirm: return Tokens.Amber;
                case Kind.Problem: return Tokens.Ruby;
                default: return Tokens.Gold;
            }
        }

        static float BackOut(float t)
        {
            const float c1 = 1.4f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        static void Radius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r; e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
        }

        static void Border(VisualElement e, float w, Color c)
        {
            e.style.borderTopWidth = w; e.style.borderBottomWidth = w; e.style.borderLeftWidth = w; e.style.borderRightWidth = w;
            e.style.borderTopColor = c; e.style.borderBottomColor = c; e.style.borderLeftColor = c; e.style.borderRightColor = c;
        }

        static void RoundRect(Painter2D p, Rect r, float radius)
        {
            radius = Mathf.Min(radius, r.width / 2f, r.height / 2f);
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + radius, r.yMin));
            p.LineTo(new Vector2(r.xMax - radius, r.yMin));
            p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMin + radius), radius);
            p.LineTo(new Vector2(r.xMax, r.yMax - radius));
            p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMax - radius, r.yMax), radius);
            p.LineTo(new Vector2(r.xMin + radius, r.yMax));
            p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMax - radius), radius);
            p.LineTo(new Vector2(r.xMin, r.yMin + radius));
            p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMin + radius, r.yMin), radius);
            p.ClosePath();
        }

        /// <summary>A soft shadow under the card: rounded layers, each a little wider and fainter, a few points lower.</summary>
        sealed class Shadow : VisualElement
        {
            public VisualElement Card;

            public Shadow()
            {
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = 0; style.right = 0; style.top = 0; style.bottom = 0;
                generateVisualContent += Draw;
            }

            void Draw(MeshGenerationContext ctx)
            {
                if (Card == null) return;
                Rect c = Card.layout;
                if (c.width <= 0f) { MarkDirtyRepaint(); return; }
                var p = ctx.painter2D;
                const int layers = 9;
                for (int i = layers; i >= 1; i--)
                {
                    float grow = i * 2.2f;
                    var r = new Rect(c.x - grow, c.y - grow + 7f, c.width + grow * 2f, c.height + grow * 2f);
                    p.fillColor = new Color(0f, 0f, 0f, 0.075f);
                    RoundRect(p, r, 18f + grow);
                    p.Fill();
                }
            }
        }

        sealed class Sheen : VisualElement
        {
            public Color Color = Tokens.Gold;

            public Sheen()
            {
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                if (r.width <= 0f) return;
                var p = ctx.painter2D;
                // brightest in the middle, gone at the ends: short segments of rising and falling alpha
                const int n = 24;
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.Sin((i + 0.5f) / n * Mathf.PI);
                    p.strokeColor = new Color(Color.r, Color.g, Color.b, 0.75f * a * a);
                    p.lineWidth = 1f;
                    p.BeginPath();
                    p.MoveTo(new Vector2(r.width * i / n, 0.5f));
                    p.LineTo(new Vector2(r.width * (i + 1) / n, 0.5f));
                    p.Stroke();
                }
            }
        }

        /// <summary>The round badge: a tinted disc with a fine ring and the kind's sign drawn in the accent colour.</summary>
        public sealed class Badge : VisualElement
        {
            Kind _kind;
            Color _color = Tokens.Gold;

            public Badge()
            {
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            public void Set(Kind kind, Color color) { _kind = kind; _color = color; MarkDirtyRepaint(); }

            void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                if (r.width <= 0f) return;
                var p = ctx.painter2D;
                Vector2 c = r.center;
                float rad = Mathf.Min(r.width, r.height) / 2f;
                // glow, disc, ring
                p.fillColor = new Color(_color.r, _color.g, _color.b, 0.07f);
                p.BeginPath(); p.Arc(c, rad, 0f, 360f); p.Fill();
                p.fillColor = new Color(_color.r, _color.g, _color.b, 0.15f);
                p.BeginPath(); p.Arc(c, rad - 3f, 0f, 360f); p.Fill();
                p.strokeColor = new Color(_color.r, _color.g, _color.b, 0.55f);
                p.lineWidth = 1f;
                p.BeginPath(); p.Arc(c, rad - 3f, 0f, 360f); p.Stroke();

                p.strokeColor = _color; p.fillColor = _color;
                p.lineWidth = 2.2f; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                float s = (rad - 3f) / 14f;   // the signs are drawn for a 28-wide disc
                switch (_kind)
                {
                    case Kind.Success:
                        p.BeginPath();
                        p.MoveTo(c + new Vector2(-5.5f, 0.2f) * s);
                        p.LineTo(c + new Vector2(-1.6f, 4f) * s);
                        p.LineTo(c + new Vector2(5.8f, -4f) * s);
                        p.Stroke();
                        break;
                    case Kind.Problem:
                    case Kind.Confirm:
                        p.BeginPath();
                        p.MoveTo(c + new Vector2(0f, -6f) * s);
                        p.LineTo(c + new Vector2(0f, 1.5f) * s);
                        p.Stroke();
                        p.BeginPath(); p.Arc(c + new Vector2(0f, 5.6f) * s, 1.5f * s, 0f, 360f); p.Fill();
                        break;
                    default:
                        // a small diamond, the game's ornament
                        p.BeginPath();
                        p.MoveTo(c + new Vector2(0f, -5.5f) * s);
                        p.LineTo(c + new Vector2(5.5f, 0f) * s);
                        p.LineTo(c + new Vector2(0f, 5.5f) * s);
                        p.LineTo(c + new Vector2(-5.5f, 0f) * s);
                        p.ClosePath();
                        p.Fill();
                        break;
                }
            }
        }
    }
}
