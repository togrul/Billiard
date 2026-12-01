using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Quick phrases and muting in a match. A round button above the emote button opens a tray: the ready-made phrases
    /// (Kiy.Core.QuickPhrases; no free text, the server relays only the id and each phone shows it in its own language), and two
    /// switches: "mute the opponent" for this match, and "Rəqib mesajlarını gizlət" (kiy.hideOpp), which hides every other
    /// player's emotes and phrases in every match. Both are on this phone only. A spectator sends nothing: their tray holds
    /// only the setting, and with it on they see no bubbles at all.
    /// </summary>
    public sealed class QuickChat
    {
        public const string HideKey = "kiy.hideOpp";
        const float Cooldown = 10f, Shown = 2.6f;

        /// <summary>The setting: other players' emotes and phrases are hidden in every match.</summary>
        public static bool HideAll
        {
            get { return PlayerPrefs.GetInt(HideKey, 0) == 1; }
            set { PlayerPrefs.SetInt(HideKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        readonly UiApp _app;
        readonly VisualElement _root;
        readonly Rect _spot;                  // the button's place on the panel
        readonly Func<int, Rect> _card;       // where a player card (0 left, 1 right) is, for the bubbles
        VisualElement _button, _tray;
        Action<string> _send;
        bool _spectating, _muted, _left;
        float _readyAt;

        /// <summary>The button's left edge: the design's place, or mirrored across the 390-wide frame in left-hand mode.</summary>
        float ButtonX { get { return _left ? 390f - _spot.x - _spot.width : _spot.x; } }

        /// <summary>Left-hand mode (MatchHud.ApplyHand): the button follows the emote button to the other side.</summary>
        public void SetLeftHand(bool left)
        {
            _left = left;
            Close();
            if (_button != null) _button.style.left = ButtonX;
        }

        public QuickChat(UiApp app, VisualElement root, Rect spot, Func<int, Rect> card)
        {
            _app = app; _root = root; _spot = spot; _card = card;
        }

        /// <summary>Muted for this match only (the opponent's emotes and phrases do not show).</summary>
        public bool MutedThisMatch { get { return _muted; } }

        /// <summary>A match starts (or a spectator joins one): the per-match mute starts off.</summary>
        public void Begin(bool spectating, Action<string> send)
        {
            _spectating = spectating;
            _send = send;
            _muted = false;
            Close();
            if (_button == null) Build();
            _button.style.display = DisplayStyle.Flex;
        }

        /// <summary>Whether bubbles of the player on this card (0 left = me, 1 right = the opponent; spectators: either seat) stay hidden.</summary>
        public bool Hides(int card)
        {
            if (_spectating) return HideAll;
            return card == 1 && (HideAll || _muted);
        }

        /// <summary>The button or the open tray is under the finger (the match leaves such a touch to them).</summary>
        public bool Over(Vector2 screen)
        {
            return (_button != null && _button.panel != null && _app.Over(_button, screen, 6)) || (_tray != null && _app.Over(_tray, screen, 4));
        }

        /// <summary>A phrase from the server: a bubble under the speaker's card, in this phone's language.</summary>
        public void Show(int card, string id)
        {
            string az = QuickPhrases.Text(id);
            if (az == null || Hides(card)) return;
            VisualElement bubble = Bubble(Loc.T(az), 200);
            bubble.pickingMode = PickingMode.Ignore;
            bubble.style.position = Position.Absolute;
            Rect c = _card(card);
            bubble.style.top = c.yMax + 52;   // under the emote bubble's place, so both can show at once, and clear of the exit button
            if (card == 0) bubble.style.left = c.x + 4; else bubble.style.right = _root.layout.width - c.xMax + 4;
            _root.Add(bubble);
            Tween.Pop(bubble, 360, 0, 0.7f);
            Tween.Run(260, k => bubble.style.opacity = 1f - k, Tween.Linear, Shown * 1000f, () => bubble.RemoveFromHierarchy());
            Haptics.Play(Haptics.Kind.Light);
        }

        // ---------------------------------------------------------------- the button and the tray

        void Build()
        {
            _button = new VisualElement { name = "phrase-button" };
            _button.style.position = Position.Absolute;
            _button.style.left = ButtonX; _button.style.top = _spot.y; _button.style.width = _spot.width; _button.style.height = _spot.height;
            _button.style.backgroundColor = new Color(0.075f, 0.075f, 0.082f, 0.78f);
            Kit.Radius(_button, _spot.width / 2f);
            Kit.Border(_button, 0.75f, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.35f));
            var glyph = new SpeechGlyph { pickingMode = PickingMode.Ignore };
            glyph.style.position = Position.Absolute;
            float g = _spot.width * 0.5f;
            glyph.style.left = (_spot.width - g) / 2f; glyph.style.top = (_spot.height - g) / 2f; glyph.style.width = g; glyph.style.height = g;
            _button.Add(glyph);
            Kit.Tap(_button, Toggle);
            _root.Add(_button);
        }

        void Toggle()
        {
            if (_tray != null) { Close(); return; }
            _tray = new VisualElement { name = "phrase-tray" };
            _tray.style.position = Position.Absolute;
            // the tray opens above the button, towards the middle of the screen
            if (_left) _tray.style.left = ButtonX - 8;
            else _tray.style.right = _root.layout.width - _spot.xMax - 8;
            _tray.style.bottom = _root.layout.height - _spot.y + 10;
            _tray.style.width = 236;
            _tray.style.paddingLeft = 10; _tray.style.paddingRight = 10; _tray.style.paddingTop = 10; _tray.style.paddingBottom = 6;
            _tray.style.backgroundColor = new Color(0.03f, 0.035f, 0.03f, 0.94f);
            Kit.Radius(_tray, 16);
            Kit.Border(_tray, 1, new Color(0.89f, 0.74f, 0.42f, 0.45f));
            if (!_spectating)
            {
                var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
                wrap.style.flexDirection = FlexDirection.Row;
                wrap.style.flexWrap = Wrap.Wrap;
                foreach (string id in QuickPhrases.Ids)
                {
                    VisualElement b = Bubble(Loc.T(QuickPhrases.Text(id)), 216);
                    b.style.marginRight = 6; b.style.marginBottom = 6;
                    string pick = id;
                    Kit.Tap(b, () => Say(pick));
                    wrap.Add(b);
                }
                _tray.Add(wrap);
                _tray.Add(Switch(Loc.T("Bu matçda rəqibi səssizləşdir"), () => _muted, on => _muted = on));
            }
            _tray.Add(Switch(Loc.T("Rəqib mesajlarını gizlət"), () => HideAll, on => HideAll = on));
            _root.Add(_tray);
            Tween.FadeIn(_tray, 160, 0, 6);
        }

        void Say(string id)
        {
            if (Time.unscaledTime < _readyAt) { _app.Toast(Loc.F("{0} san sonra", Mathf.CeilToInt(_readyAt - Time.unscaledTime))); return; }
            Close();
            _readyAt = Time.unscaledTime + Cooldown;
            if (_send != null) _send(id);
        }

        void Close()
        {
            if (_tray != null) _tray.RemoveFromHierarchy();
            _tray = null;
        }

        static VisualElement Bubble(string text, float maxWidth)
        {
            var b = Kit.Row();
            b.style.height = 32; b.style.paddingLeft = 12; b.style.paddingRight = 12; b.style.maxWidth = maxWidth;
            b.style.backgroundColor = new Color(0.11f, 0.11f, 0.13f, 0.96f);
            Kit.Radius(b, 16);
            Kit.Border(b, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.28f));
            Label t = Kit.Text(text, 13, Tokens.Ivory, Kit.Inter(700));
            t.style.flexShrink = 1; t.style.overflow = Overflow.Hidden; t.style.textOverflow = TextOverflow.Ellipsis;
            b.Add(t);
            return b;
        }

        /// <summary>A line with a small switch (gold on, grey off), as on the settings screen.</summary>
        static VisualElement Switch(string label, Func<bool> get, Action<bool> set)
        {
            var row = Kit.Row();
            row.style.height = 36; row.style.marginTop = 4;
            row.style.borderTopWidth = 1; row.style.borderTopColor = Tokens.Hairline;
            Label l = Kit.Text(label, 12.5f, Tokens.Ivory2, Kit.Inter(600));
            l.style.flexGrow = 1; l.style.flexShrink = 1; l.style.whiteSpace = WhiteSpace.Normal;
            row.Add(l);
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.width = 36; track.style.height = 22; track.style.marginLeft = 8;
            Kit.Radius(track, 11);
            var knob = new VisualElement { pickingMode = PickingMode.Ignore };
            knob.style.position = Position.Absolute;
            knob.style.top = 3; knob.style.width = 16; knob.style.height = 16;
            Kit.Radius(knob, 8);
            track.Add(knob);
            row.Add(track);
            Action paint = () =>
            {
                bool on = get();
                track.style.backgroundColor = on ? Tokens.Gold : new Color(1f, 1f, 1f, 0.09f);
                knob.style.left = on ? 17 : 3;
                knob.style.backgroundColor = on ? Tokens.Ink : new Color(0.62f, 0.61f, 0.6f);
            };
            paint();
            Kit.Tap(row, () => { set(!get()); paint(); });
            return row;
        }

        /// <summary>A speech bubble with three dots, drawn with lines (the design has no icon for it).</summary>
        sealed class SpeechGlyph : VisualElement
        {
            public SpeechGlyph() { generateVisualContent += Draw; }

            void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                float w = contentRect.width, h = contentRect.height;
                p.strokeColor = Tokens.GoldText;
                p.lineWidth = 1.6f;
                p.BeginPath();
                p.MoveTo(new Vector2(w * 0.2f, h * 0.1f));
                p.LineTo(new Vector2(w * 0.8f, h * 0.1f));
                p.ArcTo(new Vector2(w * 0.95f, h * 0.1f), new Vector2(w * 0.95f, h * 0.3f), w * 0.15f);
                p.LineTo(new Vector2(w * 0.95f, h * 0.55f));
                p.ArcTo(new Vector2(w * 0.95f, h * 0.72f), new Vector2(w * 0.8f, h * 0.72f), w * 0.15f);
                p.LineTo(new Vector2(w * 0.42f, h * 0.72f));
                p.LineTo(new Vector2(w * 0.2f, h * 0.92f));
                p.LineTo(new Vector2(w * 0.24f, h * 0.72f));
                p.LineTo(new Vector2(w * 0.2f, h * 0.72f));
                p.ArcTo(new Vector2(w * 0.05f, h * 0.72f), new Vector2(w * 0.05f, h * 0.55f), w * 0.15f);
                p.LineTo(new Vector2(w * 0.05f, h * 0.3f));
                p.ArcTo(new Vector2(w * 0.05f, h * 0.1f), new Vector2(w * 0.2f, h * 0.1f), w * 0.15f);
                p.ClosePath();
                p.Stroke();
                p.fillColor = Tokens.GoldText;
                for (int i = 0; i < 3; i++)
                {
                    p.BeginPath();
                    p.Arc(new Vector2(w * (0.3f + 0.2f * i), h * 0.41f), w * 0.055f, 0f, 360f);
                    p.Fill();
                }
            }
        }
    }
}
