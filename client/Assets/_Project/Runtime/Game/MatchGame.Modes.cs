using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The "Oyna" screen picks the game first, then how to play it. Four tiles at the top (8-top, 9-top, pyramid,
    /// snooker), each a small drawn table with its own cloth and rack; the designed cards under them (ranked duel,
    /// friend duel, practice against the bot) then play the picked game. The pick is remembered between launches.
    /// </summary>
    public sealed partial class MatchGame
    {
        const string PickPref = "kiy.game";
        static readonly GameMode[] PickOrder = { GameMode.EightBall, GameMode.NineBall, GameMode.Pyramid, GameMode.Snooker };

        // design ids on Rejimler: the column of mode cards, its 9-top / pyramid pair, the ranked card's sub line
        const int ModeColumn = 9, OldGamePair = 60;
        const float PickTop = 116f, TileTop = 136f, TileH = 130f, RuleTop = 278f, CardsTop = 308f;

        GameMode _pick = (GameMode)(-1);
        VisualElement _picker;
        Label _pickRule, _rankedSub;
        readonly VisualElement[] _tiles = new VisualElement[4];

        GameMode Pick
        {
            get
            {
                if ((int)_pick < 0)
                {
                    int saved = PlayerPrefs.GetInt(PickPref, (int)GameMode.EightBall);
                    _pick = System.Array.IndexOf(PickOrder, (GameMode)saved) >= 0 ? (GameMode)saved : GameMode.EightBall;
                }
                return _pick;
            }
        }

        static string TileName(GameMode m)
        {
            return m == GameMode.NineBall ? "9-top" : m == GameMode.Pyramid ? "Piramida" : m == GameMode.Snooker ? "Snuker" : "8-top";
        }

        static string TileSub(GameMode m)
        {
            return m == GameMode.NineBall ? "Sürətli" : m == GameMode.Pyramid ? "Rus bilyardı" : m == GameMode.Snooker ? "147 xal" : "Klassik";
        }

        static string RuleLine(GameMode m)
        {
            switch (m)
            {
                case GameMode.NineBall: return "Həmişə ən kiçik nömrəyə dəy, 9-u sal · ~3 dəq";
                case GameMode.Pyramid: return "68 mm daşlar, dar luzalar · 8 xala qədər";
                case GameMode.Snooker: return "Qırmızı, sonra rəngli · bir freym, 147 xal";
                default: return "Tam və ya zolaqlı daşlar, sonda 8 · ~4 dəq";
            }
        }

        /// <summary>Builds the picker once, moves the designed cards under it, then shows the current pick.</summary>
        void GamePicker(DesignView v)
        {
            GameMode pick = Pick;
            _pick = pick;
            VisualElement root = v.Node(0);
            if (root == null) return;
            if (_picker == null || _picker.parent != root)
            {
                v.Show(OldGamePair, false);
                VisualElement column = v.Node(ModeColumn);
                if (column != null) column.style.top = CardsTop;
                _rankedSub = v.Text("8-top · liqa xalı · 25 san zərbə");
                _picker = BuildPicker();
                // under the "searching" bar, which floats over everything
                VisualElement glass = v.ByClass("glass").Count > 0 ? v.ByClass("glass")[0] : null;
                int at = glass != null && glass.parent == root ? root.IndexOf(glass) : root.childCount;
                root.Insert(at, _picker);
                Tween.FadeIn(_picker, Tokens.MotionBase, 0f, 8f);
            }
            ShowPick(false);
        }

        VisualElement BuildPicker()
        {
            var box = new VisualElement { name = "game-picker", pickingMode = PickingMode.Ignore };
            Kit.Abs(box, 0, 0, 390, CardsTop);

            // ◆ OYUN NÖVÜ, the design's section label
            var head = Kit.Row(Align.Center);
            Kit.Abs(head, Tokens.SpaceScreenX, PickTop, 350, 16);
            var diamond = new VisualElement { pickingMode = PickingMode.Ignore };
            diamond.style.width = 6; diamond.style.height = 6;
            diamond.style.backgroundColor = Tokens.Gold;
            diamond.style.rotate = new Rotate(45f);
            head.Add(diamond);
            head.Add(Kit.Gap(9));
            head.Add(Kit.Caps(Loc.T("Oyun növü"), Tokens.GoldText, 11f));
            box.Add(head);

            const float gap = 8f;
            float w = (350f - gap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                GameMode m = PickOrder[i];
                var tile = new VisualElement { name = "tile" };
                Kit.Abs(tile, Tokens.SpaceScreenX + i * (w + gap), TileTop, w, TileH);
                tile.style.alignItems = Align.Center;

                var art = new VisualElement { name = "art", pickingMode = PickingMode.Ignore };
                Kit.Abs(art, (w - 50f) / 2f, 11, 50, 72);
                art.generateVisualContent += ctx => DrawMiniTable(ctx.painter2D, art.contentRect, m);
                tile.Add(art);

                Label name = Kit.Text(Loc.T(TileName(m)), 14f, Tokens.Ivory, Kit.Inter(700), TextAnchor.MiddleCenter);
                name.name = "name";
                Kit.Abs(name, 0, 88, w, 20);
                tile.Add(name);
                Label sub = Kit.Text(Loc.T(TileSub(m)), 11f, Tokens.TextMuted, Kit.Inter(500), TextAnchor.MiddleCenter);
                sub.name = "sub";
                Kit.Abs(sub, 0, 109, w, 15);
                tile.Add(sub);

                if (m == GameMode.Snooker)
                {
                    // the newest game carries a small gold tag in its corner
                    Label isNew = Kit.Text(Loc.T("YENİ"), 8f, new Color(0.141f, 0.090f, 0.020f), Kit.Inter(800), TextAnchor.MiddleCenter);
                    isNew.style.letterSpacing = 12f;
                    isNew.style.backgroundImage = new StyleBackground(Kit.Gradient(Tokens.GoldHi, Tokens.Gold));
                    Kit.Radius(isNew, 5f);
                    Kit.Abs(isNew, w - 33f, 6f, 28f, 13f);
                    isNew.style.paddingBottom = 0;
                    tile.Add(isNew);
                }

                Kit.Tap(tile, () => Choose(m));
                _tiles[i] = tile;
                box.Add(tile);
            }

            _pickRule = Kit.Text("", 13f, Tokens.Ivory2, Kit.Inter(500));
            Kit.Abs(_pickRule, Tokens.SpaceScreenX + 2f, RuleTop, 350, 18);
            box.Add(_pickRule);
            // the rule line opens the game's rules (8-ball: its tutorial)
            _pickRule.pickingMode = PickingMode.Position;
            Kit.Tap(_pickRule, () => { if (_pick == GameMode.EightBall) StartTutorial(); else ShowRules(_pick); });
            return box;
        }

        void Choose(GameMode m)
        {
            if (m == _pick) return;
            _pick = m;
            PlayerPrefs.SetInt(PickPref, (int)m);
            PlayerPrefs.Save();
            ShowPick(true);
        }

        /// <summary>The picked tile goes gold and lifts; the rule line and the ranked card follow it.</summary>
        void ShowPick(bool animate)
        {
            for (int i = 0; i < 4; i++)
            {
                VisualElement tile = _tiles[i];
                if (tile == null) continue;
                bool on = PickOrder[i] == _pick;
                Kit.Sliced(tile, on ? "card-gold" : "card", Tokens.RadiusMd);
                tile.Q("art").style.opacity = on ? 1f : 0.72f;
                tile.Q<Label>("name").style.color = on ? Tokens.GoldHi : Tokens.Ivory2;
                tile.Q<Label>("sub").style.color = on ? Tokens.GoldText : Tokens.TextMuted2;
                if (on && animate) Tween.Pop(tile, 300f, 0f, 0.92f);
            }
            if (_pickRule != null)
            {
                _pickRule.text = Loc.T(RuleLine(_pick)) + "  ›";   // tap: the rules
                if (animate) Tween.FadeIn(_pickRule, Tokens.MotionBase, 0f, 4f);
            }
            // each game has its own rating: show the one this duel plays for
            if (_rankedSub != null) _rankedSub.text = Loc.F("{0} · reytinq {1}", Loc.T(GameTitle(_pick)), Me.RatingFor(_pick));
        }

        // ---------------------------------------------------------------- the small tables

        static readonly Color Pocket = new Color(0.02f, 0.02f, 0.025f, 1f);

        static Color FeltOf(GameMode m)
        {
            switch (m)
            {
                case GameMode.NineBall: return new Color(0.11f, 0.29f, 0.56f, 1f);
                case GameMode.Pyramid: return new Color(0.05f, 0.40f, 0.27f, 1f);
                case GameMode.Snooker: return new Color(0.08f, 0.42f, 0.17f, 1f);
                default: return new Color(0.04f, 0.33f, 0.40f, 1f);
            }
        }

        static void DrawMiniTable(Painter2D p, Rect r, GameMode m)
        {
            // walnut rail with a thin gold line, then the cloth
            RoundRect(p, r, 8f, new Color(0.20f, 0.12f, 0.07f, 1f));
            var line = new Rect(r.x + 1.5f, r.y + 1.5f, r.width - 3f, r.height - 3f);
            p.strokeColor = new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.45f);
            p.lineWidth = 0.7f;
            RoundPath(p, line, 6.5f);
            p.Stroke();
            var f = new Rect(r.x + 5f, r.y + 5f, r.width - 10f, r.height - 10f);
            RoundRect(p, f, 2.5f, FeltOf(m));

            // a soft light in the middle of the cloth
            Color lit = Color.Lerp(FeltOf(m), Color.white, 0.12f);
            lit.a = 0.55f;
            Dot(p, f.center, f.width * 0.42f, lit);

            float pr = m == GameMode.Snooker || m == GameMode.Pyramid ? 2.3f : 2.7f;
            foreach (Vector2 c in new[]
            {
                new Vector2(f.xMin, f.yMin), new Vector2(f.xMax, f.yMin), new Vector2(f.xMin, f.center.y),
                new Vector2(f.xMax, f.center.y), new Vector2(f.xMin, f.yMax), new Vector2(f.xMax, f.yMax),
            })
                Dot(p, c, pr, Pocket);

            float cx = f.center.x;
            switch (m)
            {
                case GameMode.NineBall:
                {
                    Color[] nine =
                    {
                        Ball(1), Ball(2), Ball(3), Ball(4), new Color(0.98f, 0.78f, 0.10f), Ball(5), Ball(6), Ball(7), Ball(8),
                    };
                    int[] rows = { 1, 2, 3, 2, 1 };
                    float br = 2.4f, apex = f.y + f.height * 0.40f;
                    int k = 0;
                    for (int i = 0; i < rows.Length; i++)
                        for (int j = 0; j < rows[i]; j++)
                        {
                            Vector2 at = new Vector2(cx + (j - (rows[i] - 1) / 2f) * br * 2.05f, apex - i * br * 1.8f);
                            bool nineBall = k == 4;
                            Sphere(p, at, br, nine[k++], nineBall);
                        }
                    Sphere(p, new Vector2(cx, f.y + f.height * 0.76f), br, CueWhite, false);
                    break;
                }
                case GameMode.Pyramid:
                {
                    Color ivory = new Color(0.95f, 0.91f, 0.82f, 1f);
                    MiniRack(p, cx, f.y + f.height * 0.44f, 2.45f, i => ivory);
                    Sphere(p, new Vector2(cx, f.y + f.height * 0.76f), 2.6f, new Color(0.98f, 0.86f, 0.55f), false);
                    break;
                }
                case GameMode.Snooker:
                {
                    // baulk line and D at the near end, colours on their spots, the reds behind the pink
                    float baulk = f.yMax - f.height * 0.2065f, d = f.width * 0.16f;
                    p.strokeColor = new Color(1f, 1f, 1f, 0.45f);
                    p.lineWidth = 0.6f;
                    p.BeginPath();
                    p.MoveTo(new Vector2(f.xMin, baulk));
                    p.LineTo(new Vector2(f.xMax, baulk));
                    p.Stroke();
                    p.BeginPath();
                    p.Arc(new Vector2(cx, baulk), d, new Angle(0f, AngleUnit.Degree), new Angle(180f, AngleUnit.Degree));
                    p.Stroke();
                    float br = 1.6f, pink = f.y + f.height * 0.38f;
                    Color red = new Color(0.80f, 0.08f, 0.10f, 1f);
                    MiniRack(p, cx, pink - br * 2.2f, br, i => red);
                    Sphere(p, new Vector2(cx, f.y + f.height * 0.075f), br, new Color(0.07f, 0.07f, 0.08f), false);
                    Sphere(p, new Vector2(cx, pink), br, new Color(0.95f, 0.50f, 0.64f), false);
                    Sphere(p, new Vector2(cx, f.center.y), br, new Color(0.12f, 0.32f, 0.82f), false);
                    Sphere(p, new Vector2(cx, baulk), br, new Color(0.47f, 0.26f, 0.12f), false);
                    Sphere(p, new Vector2(cx - d, baulk), br, new Color(0.10f, 0.50f, 0.25f), false);
                    Sphere(p, new Vector2(cx + d, baulk), br, new Color(0.98f, 0.82f, 0.14f), false);
                    Sphere(p, new Vector2(cx + d * 0.45f, baulk + d * 0.7f), br, CueWhite, false);
                    break;
                }
                default:
                {
                    // solids and stripes mixed, the 8 in the middle of the third row
                    int[] order = { 1, 9, 2, 10, 8, 3, 11, 4, 12, 5, 13, 6, 14, 7, 15 };
                    MiniRack(p, cx, f.y + f.height * 0.44f, 2.4f, i => Ball(order[i]), i => order[i] > 8);
                    Sphere(p, new Vector2(cx, f.y + f.height * 0.76f), 2.5f, CueWhite, false);
                    break;
                }
            }
        }

        static readonly Color CueWhite = new Color(0.97f, 0.96f, 0.93f, 1f);

        /// <summary>Pool ball colours by number (stripes share their solid's colour).</summary>
        static Color Ball(int n)
        {
            switch (n > 8 ? n - 8 : n)
            {
                case 1: return new Color(0.98f, 0.78f, 0.10f);
                case 2: return new Color(0.13f, 0.30f, 0.80f);
                case 3: return new Color(0.86f, 0.14f, 0.12f);
                case 4: return new Color(0.45f, 0.22f, 0.66f);
                case 5: return new Color(0.98f, 0.48f, 0.10f);
                case 6: return new Color(0.10f, 0.55f, 0.28f);
                case 7: return new Color(0.55f, 0.13f, 0.12f);
                default: return new Color(0.06f, 0.06f, 0.07f);
            }
        }

        /// <summary>A 15-ball triangle, apex toward the player, rows going away.</summary>
        static void MiniRack(Painter2D p, float cx, float apex, float br, System.Func<int, Color> colour, System.Func<int, bool> stripe = null)
        {
            int k = 0;
            for (int row = 0; row < 5; row++)
                for (int j = 0; j <= row; j++, k++)
                    Sphere(p, new Vector2(cx + (j - row / 2f) * br * 2.05f, apex - row * br * 1.8f), br, colour(k), stripe != null && stripe(k));
        }

        static void Sphere(Painter2D p, Vector2 c, float r, Color colour, bool stripe)
        {
            Dot(p, c + new Vector2(0.3f, 0.5f), r, new Color(0f, 0f, 0f, 0.35f));   // contact shadow
            if (stripe)
            {
                Dot(p, c, r, CueWhite);
                Dot(p, c, r * 0.62f, colour);
            }
            else Dot(p, c, r, colour);
            Dot(p, c + new Vector2(-r * 0.35f, -r * 0.38f), r * 0.34f, new Color(1f, 1f, 1f, 0.55f));
        }

        static void Dot(Painter2D p, Vector2 c, float r, Color colour)
        {
            p.fillColor = colour;
            p.BeginPath();
            p.Arc(c, r, new Angle(0f, AngleUnit.Degree), new Angle(360f, AngleUnit.Degree));
            p.ClosePath();
            p.Fill();
        }

        static void RoundRect(Painter2D p, Rect r, float rad, Color colour)
        {
            p.fillColor = colour;
            RoundPath(p, r, rad);
            p.Fill();
        }

        static void RoundPath(Painter2D p, Rect r, float rad)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + rad, r.yMin));
            p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), rad);
            p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), rad);
            p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMin), rad);
            p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), rad);
            p.ClosePath();
        }
    }
}
