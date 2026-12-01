using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    public enum HudZone { None, Power, Wheel, Spin, Menu, View, Emote }

    /// <summary>
    /// The match screen (design 05b "Matç — klub atmosferi", screen OyunKlub) driven by the game. The designer drew
    /// it as a picture of the club room from above with the HUD on top; the game draws the room and the table in 3D
    /// across the whole screen and keeps the HUD: the two player cards (initial, name, the seven balls still to pot,
    /// a shot clock line under the one to shoot), the score between them (a tap opens the match menu), the power
    /// bar on the right, the turn line, the emote button and the spin ball at the bottom.
    /// </summary>
    public sealed partial class MatchHud
    {
        public const string Screen = "OyunKlub";
        public const float TurnSeconds = 30f;

        readonly UiApp _app;
        public readonly DesignView View;
        public readonly QuickChat Chat;

        readonly VisualElement _leftCard, _rightCard, _stage, _score, _power, _powerFill, _powerHandle, _spin, _spinDot, _emote, _lineL, _lineR;
        readonly Label _leftName, _rightName, _leftInitial, _rightInitial, _status, _info;
        Label _leftScore, _rightScore, _frameCaption;
        readonly MiniBall[] _leftBalls = new MiniBall[7], _rightBalls = new MiniBall[7];
                readonly CardLook _onCard, _offCard;
        readonly DNode _powerNode, _handleNode, _spinNode;
        readonly float _spinRadius;
        int _shot = 1, _secondsShown = -1;
        bool _timing;

        public MatchHud(UiApp app)
        {
            _app = app;
            View = app.View(Screen);

            // the stage: the designer's room picture goes, the 3D room and table are drawn there over the whole screen
            _stage = View.ByClass("stage")[0];
            _stage.Q("img").style.display = DisplayStyle.None;
            Fill(_stage);
            Fill(View.ByClass("vig")[0]);

            // player cards: the gold-edged one is the player to shoot
            _leftCard = View.Around("TOĞRUL", "pl");
            _rightCard = View.Around("NİGAR", "pl");
            // the gold card's picture carries its glow, so it is bigger than the plain one: swap size with picture
            _onCard = CardLook.Of(_leftCard.Q("img"));
            _offCard = CardLook.Of(_rightCard.Q("img"));
            _leftName = View.Text("TOĞRUL"); _rightName = View.Text("NİGAR");
            _leftInitial = View.Text("T"); _rightInitial = View.Text("N");
            foreach (Label l in new[] { _leftName, _rightName })
            {
                l.style.overflow = Overflow.Hidden;
                l.style.textOverflow = TextOverflow.Ellipsis;
            }
            _leftName.style.width = 78;
            // the right card's name ends at its initial: it grows leftwards
            _rightName.style.left = _rightName.style.left.value.value - 30;
            _rightName.style.width = 78;
            _rightName.style.unityTextAlign = TextAnchor.MiddleRight;

            // the balls each side still has to pot: drawn live (the design shows one moment of a match)
            Balls(View.ByClass("mb")[0], _leftBalls);
            Balls(View.ByClass("mb")[1], _rightBalls);

            // the shot clock: a gold line along the bottom of the card of the player to shoot
            View.Show(View.Find(n => n.HasClass("tmr")).id, false);

            // score in frames; a tap on it opens the match menu (leave, resign)
            _score = View.ByClass("sc")[0];
            ScoreBox();

            // power bar (right edge): the fill rises from the bottom, the steel ball rides on top of it
            _powerNode = View.Find(n => n.parent == 0 && n.x > 340 && n.h > 300);
            _power = View.Node(_powerNode.id);
            _powerFill = View.Node(View.Find(n => n.parent == _powerNode.id && n.h > 100 && n.h < 300).id);
            _handleNode = View.Find(n => n.parent == _powerNode.id && n.h < 40);
            _powerHandle = View.Node(_handleNode.id);

            // the turn line at the bottom: what is happening, then the game, frame and seconds left
            _status = View.Text("SƏNİN NÖVBƏN");
            _lineL = View.ByClass("line")[0]; _lineR = View.ByClass("line")[1];
            _info = View.Text("8-TOP · FREYM 3 ·");
            Label secs = View.Text("18"), san = View.Text("SAN");
            secs.parent.style.display = DisplayStyle.None; san.style.display = DisplayStyle.None;
            // one centred line with the seconds in gold (rich text), wide enough for longer translations
            DNode infoRow = View.Data(((DNode)_info.userData).parent);
            _info.style.left = -60; _info.style.width = infoRow.w + 120;
            _info.style.unityTextAlign = TextAnchor.MiddleCenter;
            _info.enableRichText = true;
            _statusWidth = ((DNode)_status.userData).w + 140;
            _status.style.left = StatusLeft; _status.style.width = _statusWidth;
            _status.style.unityTextAlign = TextAnchor.MiddleCenter;

            // spin ball and emote button
            _spinNode = View.Find(n => n.parent == 0 && Mathf.Abs(n.w - 70) < 1 && Mathf.Abs(n.h - 70) < 1);
            _spin = View.Node(_spinNode.id);
            DNode dot = View.Find(n => n.parent == _spinNode.id && n.w < 14);
            _spinDot = View.Node(dot.id);
            _spinRadius = _spinNode.w / 2f;
            DNode emoteNode = View.Find(n => n.parent == 0 && Mathf.Abs(n.w - 42) < 1 && Mathf.Abs(n.h - 42) < 1);
            _emote = View.Node(emoteNode.id);
            // quick phrases and mute: a button of the same size right above the emote button (QuickChat)
            Chat = new QuickChat(app, View.Root, new Rect(emoteNode.x, emoteNode.y - emoteNode.h - 10, emoteNode.w, emoteNode.h),
                card => Local(card == 0 ? _leftCard : _rightCard));

            // ---- the scoreboard: the design's two gold cards and score box give way to one glass capsule (below)
            _leftCard.style.display = DisplayStyle.None;
            _rightCard.style.display = DisplayStyle.None;
            _score.style.display = DisplayStyle.None;
            _board = new VisualElement { name = "scoreboard", pickingMode = PickingMode.Ignore };
            _board.style.position = Position.Absolute;
            _board.style.left = 14; _board.style.right = 14; _board.style.top = 52; _board.style.height = 66;
            _board.style.flexDirection = FlexDirection.Row; _board.style.alignItems = Align.Center;
            _board.style.paddingLeft = 6; _board.style.paddingRight = 6;
            _board.style.backgroundColor = new Color(0.075f, 0.075f, 0.082f, 0.82f);
            Kit.Radius(_board, 33);
            Kit.Border(_board, 0.75f, new Color(1f, 1f, 1f, 0.11f));
            var sheen = new VisualElement { pickingMode = PickingMode.Ignore };
            sheen.style.position = Position.Absolute; sheen.style.left = 60; sheen.style.right = 60; sheen.style.top = 0; sheen.style.height = 1;
            sheen.style.backgroundColor = new Color(1f, 1f, 1f, 0.1f);
            _board.Add(sheen);

            _leftCard = Side(false, out _leftName, out _leftInitial, out _leftRing, _leftBalls);
            _board.Add(_leftCard);
            var middle = new VisualElement { pickingMode = PickingMode.Ignore };
            middle.style.minWidth = 74; middle.style.flexShrink = 0; middle.style.alignItems = Align.Center; middle.style.justifyContent = Justify.Center;
            var digits = Kit.Row();
            digits.pickingMode = PickingMode.Ignore;
            _leftScore = ScoreDigit(); _rightScore = ScoreDigit();
            Label dash = Kit.Text(":", 22, new Color(1f, 1f, 1f, 0.3f), DesignFonts.Get("Satoshi", 900, false), TextAnchor.MiddleCenter);
            dash.style.marginLeft = 5; dash.style.marginRight = 5;
            digits.Add(_leftScore); digits.Add(dash); digits.Add(_rightScore);
            middle.Add(digits);
            _frameCaption = Kit.Text(Loc.F("Freym {0}", 1).ToUpperInvariant(), 9f, new Color(1f, 1f, 1f, 0.42f), DesignFonts.Get("Satoshi", 700, false), TextAnchor.MiddleCenter);
            _frameCaption.style.marginTop = -1;
            _frameCaption.style.letterSpacing = 14f;
            middle.Add(_frameCaption);
            _board.Add(middle);
            _rightCard = Side(true, out _rightName, out _rightInitial, out _rightRing, _rightBalls);
            _board.Add(_rightCard);
            View.Root.Add(_board);

            // ---- the way out, always in sight: a round glass button under the scoreboard's left end
            _exit = new VisualElement { name = "exit", pickingMode = PickingMode.Ignore };
            _exit.style.position = Position.Absolute;
            _exit.style.left = 14; _exit.style.top = 128; _exit.style.width = 34; _exit.style.height = 34;
            _exit.style.backgroundColor = new Color(0.075f, 0.075f, 0.082f, 0.78f);
            Kit.Radius(_exit, 17);
            Kit.Border(_exit, 0.75f, new Color(1f, 1f, 1f, 0.12f));
            var cross = new Glyph(true) { pickingMode = PickingMode.Ignore };
            cross.style.position = Position.Absolute; cross.style.left = 11; cross.style.top = 11; cross.style.width = 12; cross.style.height = 12;
            _exit.Add(cross);
            View.Root.Add(_exit);

            // ---- power: the design's strip filled upwards while the finger pulled down, so people pushed the ball up.
            // Now the knob starts at the top and comes down with the finger, like drawing the cue back.
            foreach (VisualElement c in _power.Children()) c.style.display = DisplayStyle.None;
            _meter = new PowerMeter();
            _meter.style.position = Position.Absolute;
            _meter.style.left = -8; _meter.style.right = -8; _meter.style.top = 0; _meter.style.bottom = 0;
            _power.Add(_meter);
            _power.style.overflow = Overflow.Visible;
            _powerCaption = Kit.Text(Loc.T("ÇƏK"), 9.5f, new Color(1f, 1f, 1f, 0.6f), DesignFonts.Get("Satoshi", 700, false), TextAnchor.MiddleCenter);
            _powerCaption.style.position = Position.Absolute;
            _powerCaption.style.left = -20; _powerCaption.style.right = -20; _powerCaption.style.top = -18; _powerCaption.style.height = 12;
            _powerCaption.style.letterSpacing = 14f;
            _power.Add(_powerCaption);
            _powerPercent = Kit.Text("", 12, Tokens.Ivory, DesignFonts.Get("Satoshi", 900, false), TextAnchor.MiddleCenter);
            _powerPercent.style.position = Position.Absolute;
            _powerPercent.style.right = 34; _powerPercent.style.width = 48; _powerPercent.style.height = 24;
            _powerPercent.style.backgroundColor = new Color(0.075f, 0.075f, 0.082f, 0.86f);
            Kit.Radius(_powerPercent, 12);
            Kit.Border(_powerPercent, 0.75f, new Color(1f, 1f, 1f, 0.14f));
            _powerPercent.style.display = DisplayStyle.None;
            _power.Add(_powerPercent);
            _meter.schedule.Execute(() => { if (_meter.Idle) _meter.MarkDirtyRepaint(); }).Every(33);

            // ---- spin: the ball says what it is (crosshair, the red tip where the cue meets it, a caption);
            // a tap opens the big spin editor
            _spinDot.style.display = DisplayStyle.None;
            _spinGuide = new SpinGuide { Small = true };
            _spinGuide.style.position = Position.Absolute;
            _spinGuide.style.left = 0; _spinGuide.style.top = 0; _spinGuide.style.right = 0; _spinGuide.style.bottom = 0;
            _spin.Add(_spinGuide);
            Label spinCaption = Kit.Text(Loc.T("FIRLANMA"), 9f, new Color(1f, 1f, 1f, 0.6f), DesignFonts.Get("Satoshi", 700, false), TextAnchor.MiddleCenter);
            spinCaption.style.position = Position.Absolute;
            spinCaption.style.left = -20; spinCaption.style.right = -20; spinCaption.style.top = -16; spinCaption.style.height = 12;
            spinCaption.style.letterSpacing = 12f;
            _spin.Add(spinCaption);
            _spin.style.overflow = Overflow.Visible;
            Hand();   // left-hand mode mirrors the controls (MatchHud.Hand.cs)
        }

        // ---------------------------------------------------------------- power and spin

        readonly PowerMeter _meter;
        readonly Label _powerCaption, _powerPercent;
        readonly SpinGuide _spinGuide;
        VisualElement _spinVeil;
        SpinGuide _bigGuide;

        public bool SpinEditorOpen { get { return _spinVeil != null; } }

        /// <summary>
        /// The big spin editor: a large cue ball with its crosshair, the tip where the cue will meet it (drag it), what
        /// each side does, and Sıfırla / Hazır. <paramref name="changed"/> hears every move.
        /// </summary>
        public void OpenSpinEditor(Vector2 spin, System.Action<Vector2> changed)
        {
            if (_spinVeil != null) return;
            var veil = new VisualElement { name = "spin-editor" };
            veil.style.position = Position.Absolute; veil.style.left = 0; veil.style.top = 0; veil.style.right = 0; veil.style.bottom = 0;
            veil.style.backgroundColor = new Color(0, 0, 0, 0.62f);
            veil.style.alignItems = Align.Center; veil.style.justifyContent = Justify.Center;
            var card = new VisualElement();
            card.style.width = 320; card.style.paddingTop = 22; card.style.paddingBottom = 18; card.style.paddingLeft = 20; card.style.paddingRight = 20;
            card.style.alignItems = Align.Center;
            card.style.backgroundColor = new Color(0.075f, 0.075f, 0.082f, 0.96f);
            Kit.Radius(card, 28);
            Kit.Border(card, 0.75f, new Color(1f, 1f, 1f, 0.12f));
            card.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            card.Add(Kit.Text(Loc.T("Fırlanma"), 20, Tokens.Ivory, DesignFonts.Get("Satoshi", 900, false), TextAnchor.MiddleCenter));
            Label hint = Kit.Text(Loc.T("Kiyin topa dəyəcəyi nöqtəni sürüşdür"), 12.5f, new Color(1f, 1f, 1f, 0.55f), Kit.Inter(500), TextAnchor.MiddleCenter);
            hint.style.marginTop = 4;
            card.Add(hint);

            const float size = 220f;
            var stage = new VisualElement();
            stage.style.width = size; stage.style.height = size; stage.style.marginTop = 18; stage.style.marginBottom = 6;
            _bigGuide = new SpinGuide { pickingMode = PickingMode.Ignore, Spin = spin, DrawBall = true };
            _bigGuide.style.position = Position.Absolute; _bigGuide.style.left = 0; _bigGuide.style.top = 0; _bigGuide.style.right = 0; _bigGuide.style.bottom = 0;
            stage.Add(_bigGuide);
            foreach (var mark in new[] { new { t = Loc.T("Üst vint"), x = 0f, y = -1f }, new { t = Loc.T("Alt vint"), x = 0f, y = 1f },
                                          new { t = Loc.T("Sol"), x = -1f, y = 0f }, new { t = Loc.T("Sağ"), x = 1f, y = 0f } })
            {
                Label l = Kit.Text(mark.t, 10.5f, new Color(0.18f, 0.16f, 0.14f, 0.75f), Kit.Inter(700), TextAnchor.MiddleCenter);
                l.style.position = Position.Absolute; l.style.width = 70; l.style.height = 14;
                l.style.left = size / 2f + mark.x * size * 0.36f - 35f; l.style.top = size / 2f + mark.y * size * 0.36f - 7f + (mark.y != 0 ? mark.y * 8f : 0f);
                l.pickingMode = PickingMode.Ignore;
                stage.Add(l);
            }
            System.Action<Vector2> moveTo = local =>
            {
                Vector2 v = new Vector2((local.x - size / 2f) / (size / 2f * 0.72f), -(local.y - size / 2f) / (size / 2f * 0.72f));
                if (v.sqrMagnitude > 1f) v = v.normalized;
                _bigGuide.Spin = v; _bigGuide.MarkDirtyRepaint();
                SetSpin(v);
                changed(v);
            };
            stage.RegisterCallback<PointerDownEvent>(e => { stage.CapturePointer(e.pointerId); moveTo(e.localPosition); e.StopPropagation(); });
            stage.RegisterCallback<PointerMoveEvent>(e => { if (stage.HasPointerCapture(e.pointerId)) moveTo(e.localPosition); });
            stage.RegisterCallback<PointerUpEvent>(e => { if (stage.HasPointerCapture(e.pointerId)) stage.ReleasePointer(e.pointerId); });
            card.Add(stage);

            var buttons = Kit.Row();
            buttons.style.alignSelf = Align.Stretch; buttons.style.marginTop = 14;
            VisualElement reset = Kit.Button(Loc.T("Sıfırla"), "line", () => { _bigGuide.Spin = Vector2.zero; _bigGuide.MarkDirtyRepaint(); SetSpin(Vector2.zero); changed(Vector2.zero); }, 46);
            reset.style.flexGrow = 1; reset.style.flexBasis = 0;
            VisualElement done = Kit.Button(Loc.T("Hazır"), "gold", CloseSpinEditor, 46);
            done.style.flexGrow = 1.3f; done.style.flexBasis = 0; done.style.marginLeft = 10;
            buttons.Add(reset); buttons.Add(done);
            card.Add(buttons);
            veil.Add(card);
            Kit.Tap(veil, CloseSpinEditor);
            View.Root.Add(veil);
            _spinVeil = veil;
            Tween.Pop(card, 340, 0, 0.92f);
        }

        public void CloseSpinEditor()
        {
            if (_spinVeil == null) return;
            VisualElement v = _spinVeil;
            _spinVeil = null;
            v.RemoveFromHierarchy();
        }

        /// <summary>
        /// The pull strip: a glass track, the knob at the top that comes down with the finger, the drawn-back length lit
        /// from gold to ruby, ticks every tenth; while nothing happens three chevrons run downwards to show the way.
        /// </summary>
        sealed class PowerMeter : VisualElement
        {
            float _power;
            bool _dragging;
            public bool Idle { get { return _power <= 0f && !_dragging; } }

            public PowerMeter() { pickingMode = PickingMode.Ignore; generateVisualContent += Draw; }

            public void Set(float power, bool dragging) { _power = power; _dragging = dragging; MarkDirtyRepaint(); }

            public float KnobY { get { Rect r = contentRect; return Track(r).yMin + Knob + (Track(r).height - Knob * 2f) * _power; } }
            const float Knob = 15f, W = 22f;

            static Rect Track(Rect r) { return new Rect(r.center.x - W / 2f, r.yMin, W, r.height); }

            void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                if (r.height <= 0f) return;
                var p = ctx.painter2D;
                Rect t = Track(r);
                // track
                p.fillColor = new Color(0.06f, 0.06f, 0.065f, 0.78f);
                Pill(p, t); p.Fill();
                p.strokeColor = new Color(1f, 1f, 1f, 0.13f); p.lineWidth = 0.75f;
                Pill(p, t); p.Stroke();
                float top = t.yMin + Knob, travel = t.height - Knob * 2f;
                // ticks
                p.strokeColor = new Color(1f, 1f, 1f, 0.12f); p.lineWidth = 1f;
                for (int i = 1; i < 10; i++)
                {
                    float y = top + travel * i / 10f;
                    p.BeginPath(); p.MoveTo(new Vector2(t.xMin + 7f, y)); p.LineTo(new Vector2(t.xMax - 7f, y)); p.Stroke();
                }
                float knobY = top + travel * _power;
                // the drawn-back length: gold, then amber, ruby near full
                if (_power > 0f)
                {
                    const int n = 24;
                    for (int i = 0; i < n; i++)
                    {
                        float a = i / (float)n, b = (i + 1) / (float)n;
                        if (a >= _power) break;
                        float y0 = top + travel * a - (i == 0 ? Knob - 4f : 0f), y1 = top + travel * Mathf.Min(b, _power);
                        Color c = a < 0.6f ? Color.Lerp(Tokens.GoldHi, Tokens.Gold, a / 0.6f) : Color.Lerp(Tokens.Gold, Tokens.Ruby, (a - 0.6f) / 0.4f);
                        p.fillColor = new Color(c.r, c.g, c.b, 0.92f);
                        p.BeginPath();
                        p.MoveTo(new Vector2(t.xMin + 4f, y0)); p.LineTo(new Vector2(t.xMax - 4f, y0));
                        p.LineTo(new Vector2(t.xMax - 4f, y1)); p.LineTo(new Vector2(t.xMin + 4f, y1)); p.ClosePath(); p.Fill();
                    }
                }
                else if (!_dragging)
                {
                    // the way to go: three chevrons running down below the knob
                    float phase = (Time.unscaledTime * 0.9f) % 1f;
                    for (int i = 0; i < 3; i++)
                    {
                        float k = (i / 3f + phase) % 1f;
                        float y = top + 30f + k * 110f;
                        float alpha = Mathf.Sin(k * Mathf.PI) * 0.75f;
                        p.strokeColor = new Color(Tokens.GoldHi.r, Tokens.GoldHi.g, Tokens.GoldHi.b, alpha);
                        p.lineWidth = 2f; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                        p.BeginPath(); p.MoveTo(new Vector2(t.center.x - 5f, y - 3f)); p.LineTo(new Vector2(t.center.x, y + 2f)); p.LineTo(new Vector2(t.center.x + 5f, y - 3f)); p.Stroke();
                    }
                }
                // the knob: an ivory disc with a down chevron
                Vector2 kc = new Vector2(t.center.x, knobY);
                p.fillColor = new Color(0f, 0f, 0f, 0.35f);
                p.BeginPath(); p.Arc(kc + new Vector2(0, 2f), Knob + 1f, 0f, 360f); p.Fill();
                p.fillColor = new Color(0.96f, 0.94f, 0.9f, 1f);
                p.BeginPath(); p.Arc(kc, Knob, 0f, 360f); p.Fill();
                p.strokeColor = new Color(1f, 1f, 1f, 0.9f); p.lineWidth = 1f;
                p.BeginPath(); p.Arc(kc, Knob - 0.5f, 0f, 360f); p.Stroke();
                p.strokeColor = new Color(0.1f, 0.09f, 0.08f, 0.85f); p.lineWidth = 2f; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                p.BeginPath(); p.MoveTo(kc + new Vector2(-5f, -2.5f)); p.LineTo(kc + new Vector2(0f, 2.5f)); p.LineTo(kc + new Vector2(5f, -2.5f)); p.Stroke();
            }

            static void Pill(Painter2D p, Rect r)
            {
                float rad = r.width / 2f;
                p.BeginPath();
                p.Arc(new Vector2(r.center.x, r.yMin + rad), rad, 180f, 360f);
                p.LineTo(new Vector2(r.xMax, r.yMax - rad));
                p.Arc(new Vector2(r.center.x, r.yMax - rad), rad, 0f, 180f);
                p.ClosePath();
            }
        }

        /// <summary>The crosshair over the cue ball and the red tip where the cue will strike (spin is -1..1, up positive).</summary>
        sealed class SpinGuide : VisualElement
        {
            public Vector2 Spin;
            public bool Small, DrawBall;

            public SpinGuide() { pickingMode = PickingMode.Ignore; generateVisualContent += Draw; }

            void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                if (r.width <= 0f) return;
                var p = ctx.painter2D;
                Vector2 c = r.center;
                float rad = Mathf.Min(r.width, r.height) / 2f, reach = rad * 0.72f;
                if (DrawBall)
                {
                    // an ivory cue ball lit from the top left: a soft shadow, then rings from the rim (darker) to the light
                    p.fillColor = new Color(0f, 0f, 0f, 0.35f);
                    p.BeginPath(); p.Arc(c + new Vector2(0, 6f), rad, 0f, 360f); p.Fill();
                    const int steps = 18;
                    for (int i = 0; i < steps; i++)
                    {
                        float k = i / (float)(steps - 1);
                        float rr = rad * (1f - k * 0.92f);
                        Vector2 cc = c + new Vector2(-rad * 0.28f, -rad * 0.3f) * k;
                        p.fillColor = Color.Lerp(new Color(0.72f, 0.69f, 0.63f), new Color(1f, 0.99f, 0.96f), Mathf.Pow(k, 0.7f));
                        p.BeginPath(); p.Arc(cc, rr, 0f, 360f); p.Fill();
                    }
                }
                p.strokeColor = new Color(0.1f, 0.09f, 0.08f, Small ? 0.22f : 0.28f);
                p.lineWidth = Small ? 0.8f : 1.2f;
                p.BeginPath(); p.MoveTo(c + new Vector2(-reach, 0)); p.LineTo(c + new Vector2(reach, 0)); p.Stroke();
                p.BeginPath(); p.MoveTo(c + new Vector2(0, -reach)); p.LineTo(c + new Vector2(0, reach)); p.Stroke();
                p.BeginPath(); p.Arc(c, reach, 0f, 360f); p.Stroke();
                p.BeginPath(); p.Arc(c, reach * 0.5f, 0f, 360f); p.Stroke();
                Vector2 tip = c + new Vector2(Spin.x, -Spin.y) * reach;
                float d = Small ? 5f : 11f;
                p.fillColor = new Color(0f, 0f, 0f, 0.25f);
                p.BeginPath(); p.Arc(tip + new Vector2(0, 1.2f), d + 1f, 0f, 360f); p.Fill();
                p.fillColor = new Color(0.86f, 0.2f, 0.22f, 1f);
                p.BeginPath(); p.Arc(tip, d, 0f, 360f); p.Fill();
                p.strokeColor = Color.white; p.lineWidth = Small ? 1.2f : 2f;
                p.BeginPath(); p.Arc(tip, d, 0f, 360f); p.Stroke();
            }
        }

        // ---------------------------------------------------------------- scoreboard

        readonly VisualElement _board, _exit;
        readonly Arc _leftRing, _rightRing;

        /// <summary>
        /// One half of the scoreboard: the avatar in a ring (the ring is the shot clock), the name and the seven balls
        /// still to pot. The right half is the mirror of the left.
        /// </summary>
        VisualElement Side(bool right, out Label name, out Label initial, out Arc ring, MiniBall[] balls)
        {
            var side = new VisualElement { pickingMode = PickingMode.Ignore };
            side.style.flexGrow = 1; side.style.flexBasis = 0; side.style.height = 54;
            side.style.flexDirection = right ? FlexDirection.RowReverse : FlexDirection.Row;
            side.style.alignItems = Align.Center;
            side.style.paddingLeft = 6; side.style.paddingRight = 6;
            Kit.Radius(side, 27);

            var holder = new VisualElement { pickingMode = PickingMode.Ignore };
            holder.style.width = 44; holder.style.height = 44; holder.style.flexShrink = 0;
            ring = new Arc { Width = 2.5f };
            ring.style.position = Position.Absolute; ring.style.left = 0; ring.style.top = 0; ring.style.right = 0; ring.style.bottom = 0;
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.position = Position.Absolute; track.style.left = 0; track.style.top = 0; track.style.right = 0; track.style.bottom = 0;
            Kit.Radius(track, 22);
            Kit.Border(track, 2.5f, new Color(1f, 1f, 1f, 0.08f));
            holder.Add(track);
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.position = Position.Absolute; box.style.left = 5; box.style.top = 5; box.style.width = 34; box.style.height = 34;
            box.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f);
            box.style.alignItems = Align.Center; box.style.justifyContent = Justify.Center;
            Kit.Radius(box, 17);
            box.style.overflow = Overflow.Hidden;
            initial = Kit.Text("?", 16, Tokens.Ivory, DesignFonts.Get("Satoshi", 900, false), TextAnchor.MiddleCenter);
            box.Add(initial);
            holder.Add(box);
            holder.Add(ring);
            side.Add(holder);

            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.style.flexShrink = 1; words.style.flexGrow = 1;
            words.style.marginLeft = right ? 0 : 9; words.style.marginRight = right ? 9 : 0;
            words.style.alignItems = right ? Align.FlexEnd : Align.FlexStart;
            name = Kit.Text("", 15, Tokens.Ivory, DesignFonts.Get("Satoshi", 700, false), right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
            name.style.overflow = Overflow.Hidden; name.style.textOverflow = TextOverflow.Ellipsis;
            name.style.maxWidth = 92;
            words.Add(name);
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.width = 7 * 10 - 2; row.style.height = 8; row.style.marginTop = 6;
            for (int i = 0; i < 7; i++)
            {
                var b = new MiniBall();
                b.style.position = Position.Absolute;
                b.style.left = i * 10; b.style.top = 0; b.style.width = 8; b.style.height = 8;
                row.Add(b);
                balls[i] = b;
            }
            words.Add(row);
            side.Add(words);
            return side;
        }

        static Label ScoreDigit()
        {
            Label l = Kit.Text("0", 28, Tokens.Ivory, DesignFonts.Get("Satoshi", 900, false), TextAnchor.MiddleCenter);
            l.style.minWidth = 14;
            return l;
        }

        /// <summary>The player to shoot: their half lit, name bright; the other half quiet.</summary>
        void Lit(VisualElement side, Label name, bool on)
        {
            name.style.color = on ? Tokens.Ivory : new Color(Tokens.Ivory.r, Tokens.Ivory.g, Tokens.Ivory.b, 0.5f);
            side.style.opacity = on ? 1f : 0.82f;
            if (side == _leftCard) _leftOn = on; else _rightOn = on;
        }

        bool _leftOn, _rightOn;

        /// <summary>No clock running: the player to shoot wears a full gold ring, the other none.</summary>
        void IdleRings()
        {
            _leftRing.Set(_leftOn ? 1f : 0f, Tokens.Gold);
            _rightRing.Set(_rightOn ? 1f : 0f, Tokens.Gold);
        }

        /// <summary>An x (close) drawn with two strokes.</summary>
        sealed class Glyph : VisualElement
        {
            public Glyph(bool cross) { generateVisualContent += Draw; }

            void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                float w = contentRect.width, h = contentRect.height;
                p.strokeColor = new Color(1f, 1f, 1f, 0.9f);
                p.lineWidth = 1.8f; p.lineCap = LineCap.Round;
                p.BeginPath(); p.MoveTo(new Vector2(1, 1)); p.LineTo(new Vector2(w - 1, h - 1)); p.Stroke();
                p.BeginPath(); p.MoveTo(new Vector2(w - 1, 1)); p.LineTo(new Vector2(1, h - 1)); p.Stroke();
            }
        }

        /// <summary>
        /// The score between the cards: the design's digits are drawn by the browser on its own baseline, and the game's
        /// text engine set them low with the dash riding high. Rebuilt as one centred row (digit, gold dash, digit) on
        /// the box's middle, with the frame in small gold capitals under it.
        /// </summary>
        void ScoreBox()
        {
            foreach (VisualElement c in _score.Children()) if (c.name != "img") c.style.display = DisplayStyle.None;
            var row = new VisualElement { name = "score-row", pickingMode = PickingMode.Ignore };
            row.style.position = Position.Absolute;
            row.style.left = 0; row.style.right = 0; row.style.top = 9; row.style.height = 30;
            row.style.flexDirection = FlexDirection.Row; row.style.justifyContent = Justify.Center; row.style.alignItems = Align.Center;
            _leftScore = Digit(); _rightScore = Digit();
            var dash = new VisualElement { pickingMode = PickingMode.Ignore };
            dash.style.width = 9; dash.style.height = 1.5f; dash.style.marginLeft = 6; dash.style.marginRight = 6;
            dash.style.backgroundColor = Tokens.Gold;
            row.Add(_leftScore); row.Add(dash); row.Add(_rightScore);
            _score.Add(row);
            _frameCaption = Kit.Text(Loc.F("FREYM {0}", 1), 7.5f, new Color(Tokens.GoldText.r, Tokens.GoldText.g, Tokens.GoldText.b, 0.75f), Kit.Inter(600), TextAnchor.MiddleCenter);
            _frameCaption.style.position = Position.Absolute;
            _frameCaption.style.left = 0; _frameCaption.style.right = 0; _frameCaption.style.bottom = 9; _frameCaption.style.height = 10;
            _frameCaption.style.letterSpacing = 18f;   // the design's 0.2em capitals (the text engine counts in hundredths of the size)
            _score.Add(_frameCaption);
        }

        static Label Digit()
        {
            Label l = Kit.Text("0", 25, Tokens.Ivory, Kit.Serif(false, 600), TextAnchor.MiddleCenter);
            l.style.minWidth = 16; l.style.height = 30;
            return l;
        }

        struct CardLook
        {
            public StyleBackground Picture;
            public float Left, Top, Width, Height;

            public static CardLook Of(VisualElement img)
            {
                return new CardLook
                {
                    Picture = img.style.backgroundImage,
                    Left = img.style.left.value.value, Top = img.style.top.value.value,
                    Width = img.style.width.value.value, Height = img.style.height.value.value,
                };
            }

            public void ApplyTo(VisualElement img)
            {
                img.style.backgroundImage = Picture;
                img.style.left = Left; img.style.top = Top; img.style.width = Width; img.style.height = Height;
            }
        }

        static void Fill(VisualElement e)
        {
            e.style.left = 0; e.style.top = 0; e.style.right = 0; e.style.bottom = 0;
            e.style.width = StyleKeyword.Auto; e.style.height = StyleKeyword.Auto;
            VisualElement img = e.Q("img");
            if (img != null) { img.style.width = Length.Percent(100); img.style.height = Length.Percent(100); img.style.left = 0; img.style.top = 0; }
        }

        void Balls(VisualElement row, MiniBall[] into)
        {
            foreach (VisualElement child in row.Children()) child.style.display = DisplayStyle.None;
            for (int i = 0; i < 7; i++)
            {
                var b = new MiniBall();
                b.style.position = Position.Absolute;
                b.style.left = i * 11; b.style.top = 0; b.style.width = 9; b.style.height = 9;
                row.Add(b);
                into[i] = b;
            }
        }

        static VisualElement Clock(VisualElement card, bool right)
        {
            var line = new VisualElement { name = "shot-clock", pickingMode = PickingMode.Ignore };
            line.style.position = Position.Absolute;
            line.style.bottom = 4; line.style.height = 2;
            if (right) line.style.right = 8; else line.style.left = 8;
            line.style.width = 0;
            line.style.backgroundColor = Tokens.Gold;
            Kit.Radius(line, 1);
            card.Add(line);
            return line;
        }

        /// <summary>Where the 3D room and table are shown: the whole screen.</summary>
        public VisualElement Table { get { return _stage; } }

        // ---------------------------------------------------------------- players

        public void SetNames(string you, string opponent)
        {
            _leftName.text = you ?? ""; _rightName.text = opponent ?? "";
            _leftInitial.text = Initial(you); _rightInitial.text = Initial(opponent);
            _leftScore.text = "0"; _rightScore.text = "0";
        }

        /// <summary>The players' animated pictures (slot "avatar") in the monogram squares of their cards; none: the initial.</summary>
        public void SetAvatars(string you, string opponent)
        {
            Mono(_leftInitial, you);
            Mono(_rightInitial, opponent);
        }

        static void Mono(Label initial, string picture)
        {
            if (initial == null || initial.parent == null) return;
            VisualElement box = initial.parent;
            float d = box.style.width.value.value;
            if (d <= 0) d = 32;
            box.style.overflow = Overflow.Visible;
            Screens.AvatarPicture(box, initial, d, picture, 0.94f);
        }

        static string Upper(string s) { return string.IsNullOrEmpty(s) ? "" : s.ToLocaleUpper(); }

        static string Initial(string name) { return string.IsNullOrEmpty(name) ? "?" : Upper(name.Substring(0, 1)); }

        /// <param name="you">which seat in the rules belongs to this device</param>
        GameMode _gameMode = GameMode.EightBall;

        /// <summary>The game on the table: its name in the info line, and what the cards show.</summary>
        public void SetGame(GameMode mode)
        {
            _gameMode = mode;
            _frameCaption.text = Loc.F("Freym {0}", 1).ToUpperInvariant();
            ShowShot();
        }

        string GameCaps
        {
            get { return Loc.T(_gameMode == GameMode.NineBall ? "9-TOP" : _gameMode == GameMode.Pyramid ? "PİRAMİDA" : _gameMode == GameMode.Snooker ? "SNUKER" : "8-TOP"); }
        }

        static string SnookerCaps(int on)
        {
            switch (on)
            {
                case 1: return "QIRMIZI";
                case 0: return "RƏNGLİ";
                case SnookerRules.Yellow: return "SARI";
                case SnookerRules.Green: return "YAŞIL";
                case SnookerRules.Brown: return "QƏHVƏYİ";
                case SnookerRules.Blue: return "GÖY";
                case SnookerRules.Pink: return "ÇƏHRAYI";
                default: return "QARA";
            }
        }

        public void Refresh(Rules rules, Ball[] balls, int you)
        {
            if (rules.Mode != GameMode.EightBall)
            {
                // 9-ball: no groups, the ball to hit first under the score; pyramid: the score is the points, to 8
                myTurnLit(rules, you);
                foreach (MiniBall b in _leftBalls) b.style.opacity = 0f;
                foreach (MiniBall b in _rightBalls) b.style.opacity = 0f;
                if (rules.Mode == GameMode.Snooker)
                {
                    // the points, and under them the ball on and what the table still holds
                    var sn = (SnookerRules)rules;
                    _leftScore.text = rules.Score[you].ToString();
                    _rightScore.text = rules.Score[1 - you].ToString();
                    _frameCaption.text = rules.Winner >= 0 ? Loc.F("Freym {0}", 1).ToUpperInvariant()
                        : Loc.T(SnookerCaps(sn.BallOn(balls))) + " · " + Loc.F("{0} QALIB", sn.PointsLeft(balls));
                }
                else if (rules.Mode == GameMode.Pyramid)
                {
                    _leftScore.text = rules.Score[you].ToString();
                    _rightScore.text = rules.Score[1 - you].ToString();
                    _frameCaption.text = Loc.F("{0} XALA QƏDƏR", PyramidRules.ToWin);
                }
                else
                {
                    int lowest = NineBallRules.Lowest(balls);
                    _frameCaption.text = lowest > 0 && rules.Winner < 0 ? Loc.F("HƏDƏF · {0}", lowest) : Loc.F("Freym {0}", 1).ToUpperInvariant();
                    if (rules.Winner >= 0)
                    {
                        _leftScore.text = rules.Winner == you ? "1" : "0";
                        _rightScore.text = rules.Winner == you ? "0" : "1";
                    }
                }
                ClearTimers();
                return;
            }
            myTurnLit(rules, you);
            Row(_leftBalls, rules.Groups[you], balls, false);
            Row(_rightBalls, rules.Groups[1 - you], balls, true);
            if (rules.Winner >= 0)
            {
                _leftScore.text = rules.Winner == you ? "1" : "0";
                _rightScore.text = rules.Winner == you ? "0" : "1";
            }
            ClearTimers();
        }

        /// <summary>The balls still on the table first (the design's left card), the potted ones as empty rings; mirrored on the right.</summary>
        void myTurnLit(Rules rules, int you)
        {
            bool myTurn = rules.Turn == you && rules.Winner < 0;
            Lit(_leftCard, _leftName, myTurn);
            Lit(_rightCard, _rightName, !myTurn && rules.Winner < 0);
        }

        static void Row(MiniBall[] row, BallGroup g, Ball[] balls, bool mirrored)
        {
            var left = new System.Collections.Generic.List<int>();
            if (g != BallGroup.None)
                for (int i = 0; i < 7; i++) { int b = g == BallGroup.Stripes ? i + 9 : i + 1; if (balls[b].OnTable) left.Add(b); }
            int empty = 7 - left.Count;
            for (int i = 0; i < 7; i++)
            {
                int k = mirrored ? i - empty : i;
                row[i].Set(k >= 0 && k < left.Count ? left[k] : 0);
                row[i].style.opacity = g == BallGroup.None ? 0.55f : 1f;
            }
        }

        /// <summary>Shot clock of a card (0 = you, 1 = opponent): 1 is full, 0 is out of time; the last five seconds are ruby.</summary>
        public void SetTimer(int card, float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            Color c = fraction * TurnSeconds <= 5f ? Tokens.Ruby : Tokens.Gold;
            (card == 0 ? _leftRing : _rightRing).Set(fraction, c);
            (card == 0 ? _rightRing : _leftRing).Set(0f, c);
            int secs = Mathf.CeilToInt(fraction * TurnSeconds);
            if (secs != _secondsShown || !_timing)
            {
                _secondsShown = secs;
                _timing = true;
                string gold = fraction * TurnSeconds <= 5f ? "#F0776D" : "#F0CE83";
                _info.text = GameCaps + " · " + Loc.F("FREYM {0}", 1) + " · <color=" + gold + "><b>" + secs + "</b></color> " + Loc.T("SAN");
            }
        }

        /// <summary>
        /// The server's shot clock on a card (0 = you, 1 = opponent): <paramref name="fraction"/> of the ring left, the seconds
        /// left before the turn is lost, and whether the time bank is running (amber, "EHTİYAT"); the last five seconds are ruby.
        /// <paramref name="bankSeconds"/> is the shooter's bank still untouched, shown as "+N" while the shot's own time runs.
        /// </summary>
        public void SetClock(int card, float fraction, float secondsLeft, bool bank, int bankSeconds)
        {
            fraction = Mathf.Clamp01(fraction);
            // ruby only when the turn is really about to be lost: the bank running out, or a shot with no bank behind it
            bool warn = secondsLeft <= 5f && (bank || bankSeconds <= 0);
            Color c = warn ? Tokens.Ruby : bank ? Tokens.Amber : Tokens.Gold;
            (card == 0 ? _leftRing : _rightRing).Set(fraction, c);
            (card == 0 ? _rightRing : _leftRing).Set(0f, c);
            int secs = Mathf.CeilToInt(Mathf.Max(0f, secondsLeft));
            string col = warn ? "#F0776D" : bank ? "#F2B45A" : "#F0CE83";
            string text = GameCaps + " · " + (bank ? Loc.T("EHTİYAT") : Loc.F("FREYM {0}", 1)) + " · <color=" + col + "><b>" + secs + "</b></color> " + Loc.T("SAN")
                + (!bank && bankSeconds > 0 ? " · +" + bankSeconds : "");
            if (text != _clockText || !_timing)
            {
                _clockText = text;
                _timing = true;
                _info.text = text;
            }
        }
        string _clockText;

        public void ClearTimers()
        {
            IdleRings();
            _timing = false;
            ShowShot();
        }

        public void SetStatus(string text)
        {
            string t = Upper(Loc.T(text));
            _status.text = t;
            // a long line ("TOP ƏLDƏDİR: AĞ TOPU SÜRÜŞDÜR", translations) shrinks to stay clear of the emote and phrase buttons
            DNode sn = (DNode)_status.userData;
            _status.style.whiteSpace = WhiteSpace.NoWrap;
            _status.style.left = StatusLeft; _status.style.width = _statusWidth;
            if (sn.font != null && sn.font.size > 0f)
            {
                DesignView.FitLabel(_status, sn.font.size, StatusMaxWidth);
                // too long even at the smallest size ("QIRIŞ · RƏNGLİ DAŞI XƏTTİN ARXASINDA SÜRÜŞDÜR"): two lines in the same column
                float now = _status.resolvedStyle.fontSize > 0f ? _status.resolvedStyle.fontSize : sn.font.size;
                float need = t.Length > 0 ? _status.MeasureTextSize(t, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x : 0f;
                if (need * sn.font.size * 0.7f / now > StatusMaxWidth)
                {
                    _status.style.whiteSpace = WhiteSpace.Normal;
                    _status.style.width = StatusMaxWidth;
                    _status.style.left = StatusLeft + (_statusWidth - StatusMaxWidth) / 2f;
                }
            }
            // the gold rules either side of the status fit a short line only
            bool rules = t.Length > 0 && t.Length <= 12;
            _lineL.style.display = rules ? DisplayStyle.Flex : DisplayStyle.None;
            _lineR.style.display = rules ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The widest the centred status line may run: the gap between the screen edge and the button column.</summary>
        const float StatusMaxWidth = 200f;
        const float StatusLeft = -70f;   // the status label runs 70 past each side of its design box, centred
        float _statusWidth;

        public void SetShotCount(int shot) { _shot = shot; if (!_timing) ShowShot(); }

        void ShowShot() { _info.text = GameCaps + " · " + Loc.F("FREYM {0} · ZƏRBƏ {1}", 1, _shot); }

        public void Toast(string text) { _app.Toast(text); }

        // ---------------------------------------------------------------- controls

        public HudZone ZoneAt(Vector2 screen)
        {
            if (_emoteTray != null && _app.Over(_emoteTray, screen, 4)) return HudZone.Emote;
            if (Chat.Over(screen)) return HudZone.View;   // its own taps
            if (_app.Over(_power, screen, 18)) return HudZone.Power;
            if (_app.Over(_spin, screen, 8)) return HudZone.Spin;
            if (_emote.resolvedStyle.display != DisplayStyle.None && _app.Over(_emote, screen, 6)) return HudZone.Emote;
            if (_app.Over(_exit, screen, 8)) return HudZone.Menu;
            if (_viewButton != null && _viewButton.panel != null && _app.Over(_viewButton, screen, 6)) return HudZone.View;
            return HudZone.None;
        }

        public string DebugBounds() { return "power " + _power.worldBound + " table " + _stage.worldBound + " root " + _app.Doc.rootVisualElement.layout; }

        public bool OverTable(Vector2 screen) { return _app.Over(_stage, screen); }

        /// <summary>A pointer position as a point of the 3D picture (0..1, origin bottom left, like a camera viewport).</summary>
        public Vector2 TableViewport(Vector2 screen)
        {
            Rect r = _stage.worldBound;
            Vector2 p = _app.ToPanel(screen);
            return new Vector2((p.x - r.xMin) / r.width, 1f - (p.y - r.yMin) / r.height);
        }

        float Inner { get { return _powerNode.h - 6f; } }

        /// <summary>Length of the power bar in screen pixels: a full pull is this long.</summary>
        public float PowerTravelPixels { get { return Inner * 0.9f * _app.PixelsPerUnit; } }

        /// <summary>The bar fills from the bottom; the steel ball sits on top of the fill (design: 55% shown).</summary>
        public void SetPower(float power, bool dragging)
        {
            power = Mathf.Clamp01(power);
            _meter.Set(power, dragging);
            _powerCaption.style.opacity = power > 0f ? 0f : 1f;
            bool show = dragging && power > 0.01f;
            _powerPercent.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show)
            {
                _powerPercent.text = Mathf.RoundToInt(power * 100f) + "%";
                _powerPercent.style.top = _meter.KnobY - 12f;
                _powerPercent.style.color = power > 0.85f ? Tokens.Ruby : Tokens.Ivory;
            }
        }

        /// <summary>Finger position on the spin ball as -1..1 on both axes (up is positive).</summary>
        public Vector2 SpinFromScreen(Vector2 screen)
        {
            Rect r = _spin.worldBound;
            Vector2 p = _app.ToPanel(screen);
            var v = new Vector2((p.x - r.center.x) / (_spinRadius * 0.72f), -(p.y - r.center.y) / (_spinRadius * 0.72f));
            return v.sqrMagnitude > 1f ? v.normalized : v;
        }

        public void SetSpin(Vector2 spin)
        {
            _spinGuide.Spin = spin;
            _spinGuide.MarkDirtyRepaint();
        }

        /// <summary>The design has no fine-aim wheel: a drag on the floor round the table does fine aiming instead.</summary>
        public void ScrollWheel(float turns) { }

        public void SetControlsVisible(bool visible)
        {
            float a = visible ? 1f : 0.28f;
            _power.style.opacity = a; _spin.style.opacity = a;
        }

        // ---------------------------------------------------------------- emotes (kiy-cosmetics-handoff §3.8)

        VisualElement _emoteTray;
        string[] _emoteIds;
        System.Action<string> _emoteSend;
        float _emoteReadyAt;
        const float EmoteCooldown = 10f, EmoteShown = 2.5f;

        /// <summary>The round button at the bottom: opens the four worn emotes; hidden for spectators.</summary>
        public void SetEmotes(string[] ids, System.Action<string> send)
        {
            _emoteIds = ids; _emoteSend = send;
            _emote.style.display = ids != null && ids.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            CloseTray();
        }

        /// <summary>The emote button was tapped (MatchGame passes the tap on).</summary>
        public void EmotePressed(Vector2 screen)
        {
            if (_emoteTray != null && _app.Over(_emoteTray, screen, 4)) return;   // the tray's own bubbles take the tap
            if (_emoteTray != null) { CloseTray(); return; }
            if (_emoteIds == null || _emoteIds.Length == 0) return;
            if (Time.unscaledTime < _emoteReadyAt) { _app.Toast(Loc.F("{0} san sonra", Mathf.CeilToInt(_emoteReadyAt - Time.unscaledTime))); return; }
            _emoteTray = new VisualElement { name = "emote-tray" };
            _emoteTray.style.position = Position.Absolute;
            // above the button, its right edge over the spin ball
            Rect b = Local(_emote);
            _emoteTray.style.right = View.Root.layout.width - b.xMax - 50; _emoteTray.style.bottom = View.Root.layout.height - b.y + 10;
            _emoteTray.style.paddingLeft = 8; _emoteTray.style.paddingRight = 8; _emoteTray.style.paddingTop = 8; _emoteTray.style.paddingBottom = 2;
            _emoteTray.style.backgroundColor = new Color(0.03f, 0.035f, 0.03f, 0.94f);
            Kit.Radius(_emoteTray, 16);
            Kit.Border(_emoteTray, 1, new Color(0.89f, 0.74f, 0.42f, 0.45f));
            foreach (string id in _emoteIds)
            {
                CatalogEntry e = Catalog.Get(id);
                if (e == null) continue;
                VisualElement bubble = StorePages.Emote(e, 220, 34);
                bubble.style.marginBottom = 6;
                string pick = id;
                Kit.Tap(bubble, () => { CloseTray(); _emoteReadyAt = Time.unscaledTime + EmoteCooldown; _emoteSend(pick); });
                _emoteTray.Add(bubble);
            }
            View.Root.Add(_emoteTray);
            Tween.FadeIn(_emoteTray, 160, 0, 6);
        }

        void CloseTray()
        {
            if (_emoteTray != null) _emoteTray.RemoveFromHierarchy();
            _emoteTray = null;
        }

        /// <summary>An emote said by the player on the left (0) or right (1) card: a bubble under the card for 2.5 s.</summary>
        public void ShowEmote(int card, string id)
        {
            CatalogEntry e = Catalog.Get(id);
            if (e == null || Chat.Hides(card)) return;   // muted (this match) or "Rəqib mesajlarını gizlət"
            VisualElement bubble = StorePages.Emote(e, 200, 34);
            bubble.style.position = Position.Absolute;
            bubble.pickingMode = PickingMode.Ignore;
            Rect c = Local(card == 0 ? _leftCard : _rightCard);
            bubble.style.top = c.yMax + 8;
            if (card == 0) bubble.style.left = c.x + 4; else bubble.style.right = View.Root.layout.width - c.xMax + 4;
            View.Root.Add(bubble);
            Tween.Pop(bubble, 360, 0, 0.7f);
            Tween.Run(260, k => bubble.style.opacity = 1f - k, Tween.Linear, EmoteShown * 1000f, () => bubble.RemoveFromHierarchy());
            Haptics.Play(Haptics.Kind.Light);
        }

        Rect Local(VisualElement e)
        {
            Rect w = e.worldBound, r = View.Root.worldBound;
            return new Rect(w.x - r.x, w.y - r.y, w.width, w.height);
        }

        // ---------------------------------------------------------------- camera view

        VisualElement _viewButton;

        // where the controls are on the panel (the tutorial points at them)
        public Rect? PowerRect { get { return Bounds(_power); } }
        public Rect? SpinRect { get { return Bounds(_spin); } }
        public Rect? ViewRect { get { return Bounds(_viewButton); } }
        static Rect? Bounds(VisualElement e) { return e != null && e.panel != null && e.worldBound.width > 0 ? e.worldBound : (Rect?)null; }
        Label _viewLabel;
        System.Action _viewTap;

        /// <summary>A small pill under the right card: the camera view, a tap changes it.</summary>
        public void SetViewButton(string label, System.Action tap)
        {
            if (_viewButton == null)
            {
                _viewButton = new VisualElement { name = "view-button" };
                _viewButton.style.position = Position.Absolute;
                // the same round glass as the exit button opposite it, under the scoreboard's right end
                _viewButton.style.right = 14; _viewButton.style.top = 128; _viewButton.style.height = 34;
                _viewButton.style.paddingLeft = 12; _viewButton.style.paddingRight = 14;
                _viewButton.style.flexDirection = FlexDirection.Row; _viewButton.style.alignItems = Align.Center;
                _viewButton.style.backgroundColor = new Color(0.075f, 0.075f, 0.082f, 0.78f);
                Kit.Radius(_viewButton, 17);
                Kit.Border(_viewButton, 0.75f, new Color(1f, 1f, 1f, 0.12f));
                var eye = new CameraGlyph { pickingMode = PickingMode.Ignore };
                eye.style.width = 16; eye.style.height = 12; eye.style.marginRight = 7;
                _viewButton.Add(eye);
                _viewLabel = Kit.Text("", 12.5f, new Color(1f, 1f, 1f, 0.88f), Kit.Inter(600));
                _viewButton.Add(_viewLabel);
                View.Root.Add(_viewButton);
                Kit.Tap(_viewButton, () => { if (_viewTap != null) _viewTap(); });
            }
            _viewTap = tap;
            _viewLabel.text = label;
        }

        /// <summary>The 3D picture's height in screen pixels (two-finger panning moves the table by this scale).</summary>
        public float TablePixels { get { return _stage.worldBound.height * _app.PixelsPerUnit; } }

        /// <summary>A little camera drawn with lines (the design has no icon for it).</summary>
        sealed class CameraGlyph : VisualElement
        {
            public CameraGlyph() { generateVisualContent += Draw; }

            void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                float w = contentRect.width, h = contentRect.height;
                p.strokeColor = new Color(1f, 1f, 1f, 0.85f);
                p.lineWidth = 1.6f;
                p.BeginPath();
                p.MoveTo(new Vector2(1, 3)); p.LineTo(new Vector2(w * 0.68f, 3)); p.LineTo(new Vector2(w * 0.68f, h - 1)); p.LineTo(new Vector2(1, h - 1)); p.ClosePath();
                p.Stroke();
                p.BeginPath();
                p.MoveTo(new Vector2(w * 0.68f, h * 0.45f)); p.LineTo(new Vector2(w - 1, 2)); p.LineTo(new Vector2(w - 1, h)); p.LineTo(new Vector2(w * 0.68f, h * 0.75f));
                p.Stroke();
            }
        }

        /// <summary>
        /// One of the small balls on a player card (design .b at 9px): the ball's colour, a white band for a stripe,
        /// a highlight; 0 draws the empty ring of a potted ball (.eo).
        /// </summary>
        public sealed class MiniBall : VisualElement
        {
            static readonly Color[] Colours =
            {
                new Color32(0xF3, 0xEC, 0xDE, 255), new Color32(0xEA, 0xB4, 0x21, 255), new Color32(0x25, 0x52, 0xBC, 255), new Color32(0xC9, 0x29, 0x2C, 255),
                new Color32(0x5C, 0x2B, 0x88, 255), new Color32(0xE8, 0x70, 0x2A, 255), new Color32(0x1C, 0x7C, 0x44, 255), new Color32(0x7B, 0x20, 0x24, 255),
                new Color32(0x14, 0x14, 0x14, 255),
            };
            int _ball = -1;

            public MiniBall() { pickingMode = PickingMode.Ignore; generateVisualContent += Draw; }

            public void Set(int ball) { if (ball != _ball) { _ball = ball; MarkDirtyRepaint(); } }

            void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                float r = Mathf.Min(contentRect.width, contentRect.height) / 2f;
                Vector2 c = new Vector2(r, r);
                if (_ball <= 0)
                {
                    // a potted ball: an empty ring in the card's gold
                    p.strokeColor = new Color(1f, 1f, 1f, 0.24f);
                    p.lineWidth = 1f;
                    p.BeginPath(); p.Arc(c, r - 0.5f, 0f, 360f); p.Stroke();
                    return;
                }
                bool stripe = _ball > 8;
                Color colour = Colours[stripe ? _ball - 8 : _ball];
                Disc(p, c, r, stripe ? Colours[0] : colour);
                if (stripe)
                {
                    // the band across the middle: the circle between y = ±0.5r, as one closed outline
                    p.fillColor = colour;
                    p.BeginPath();
                    const int n = 10;
                    float a = Mathf.Asin(0.5f);
                    for (int i = 0; i <= n; i++) { float t = Mathf.Lerp(-a, a, i / (float)n); Point(p, c, r, t, i == 0); }
                    for (int i = 0; i <= n; i++) { float t = Mathf.PI + Mathf.Lerp(-a, a, i / (float)n); Point(p, c, r, t, false); }
                    p.ClosePath();
                    p.Fill();
                }
                // a fine dark rim and the lamp's highlight up and to the left (the design's .b gradients)
                p.strokeColor = new Color(0f, 0f, 0f, 0.35f);
                p.lineWidth = 0.6f;
                p.BeginPath(); p.Arc(c, r - 0.3f, 0f, 360f); p.Stroke();
                Disc(p, c + new Vector2(-r * 0.3f, -r * 0.36f), r * 0.24f, new Color(1f, 1f, 1f, 0.8f));
            }

            static void Disc(Painter2D p, Vector2 c, float r, Color colour)
            {
                p.fillColor = colour;
                p.BeginPath(); p.Arc(c, r, 0f, 360f); p.ClosePath(); p.Fill();
            }

            static void Point(Painter2D p, Vector2 c, float r, float angle, bool first)
            {
                var q = c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
                if (first) p.MoveTo(q); else p.LineTo(q);
            }
        }
    }
}
