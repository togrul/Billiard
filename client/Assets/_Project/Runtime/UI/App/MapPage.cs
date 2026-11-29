using System;
using System.Collections.Generic;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The career map: the road from level 1 to the last level runs upwards through six regions, one per stage of
    /// the road (progression.json road.stages), each a place of its own: a neighbourhood club, the city hall, Baku
    /// boulevard with the Flame Towers, the old city with the Maiden Tower, the elite club, the hall of legends.
    /// The player's pin stands on the current level; when levels were gained since the map was last seen, the pin
    /// walks the road to its new place, lighting each level it passes. Regions not reached yet are veiled.
    /// </summary>
    public static class MapPage
    {
        const float Width = 390f, Row = 112f, Gate = 170f, Bottom = 150f, TopPad = 260f;
        const string SeenKey = "kiy.map.level";

        sealed class Theme
        {
            public string Place; public Color Top, Bottom, Stone, Accent; public int Art;
        }

        // one look per stage, in road order
        static readonly Theme[] Themes =
        {
            new Theme { Place = "Məhəllə klubu", Top = Hex("#2B1B10"), Bottom = Hex("#120B07"), Stone = Hex("#5A3B22"), Accent = Hex("#F2B45A"), Art = 0 },
            new Theme { Place = "Şəhər zalı",    Top = Hex("#0C2C23"), Bottom = Hex("#06140F"), Stone = Hex("#22503F"), Accent = Hex("#56D3A4"), Art = 1 },
            new Theme { Place = "Bakı bulvarı",  Top = Hex("#0C1C36"), Bottom = Hex("#070F1D"), Stone = Hex("#2C405F"), Accent = Hex("#8DB3FA"), Art = 2 },
            new Theme { Place = "İçərişəhər",    Top = Hex("#22163A"), Bottom = Hex("#0E0A18"), Stone = Hex("#5A4630"), Accent = Hex("#E0B98A"), Art = 3 },
            new Theme { Place = "Elit klub",     Top = Hex("#18140A"), Bottom = Hex("#070605"), Stone = Hex("#2E2716"), Accent = Hex("#E3BC6A"), Art = 4 },
            new Theme { Place = "Əfsanələr zalı", Top = Hex("#2E0B14"), Bottom = Hex("#100307"), Stone = Hex("#4E1624"), Accent = Hex("#FCE9B6"), Art = 5 },
        };

        static Color Hex(string h) { Color c; ColorUtility.TryParseHtmlString(h, out c); return c; }

        static UiApp _ui;
        public static void Init(UiApp ui) { _ui = ui; }

        /// <summary>Levels gained since the map was last opened (the pin will walk them).</summary>
        public static bool HasNews { get { return Prog.State.level > PlayerPrefs.GetInt(SeenKey, 1); } }

        // ---------------------------------------------------------------- layout

        static int Max { get { return Mathf.Max(2, Prog.Road.maxLevel); } }

        static int StageIndex(int level)
        {
            StageDef[] st = Prog.Road.stages;
            int idx = 0;
            for (int i = 0; i < st.Length; i++) if (level >= st[i].from) idx = i;
            return idx;
        }

        static float Height { get { return TopPad + (Max - 1) * Row + (Prog.Road.stages.Length - 1) * Gate + Bottom; } }

        /// <summary>Where a level sits on the map (level 1 at the bottom).</summary>
        static Vector2 Pos(int level)
        {
            float y = Height - Bottom - (level - 1) * Row - StageIndex(level) * Gate;
            float x = Width / 2f + Mathf.Sin(level * 0.9f + 0.6f) * 108f;
            return new Vector2(x, y);
        }

        static float RegionBottom(int stage)
        {
            StageDef[] st = Prog.Road.stages;
            return stage == 0 ? Height : Pos(st[stage].from).y + Gate * 0.78f;
        }

        static float RegionTop(int stage)
        {
            StageDef[] st = Prog.Road.stages;
            return stage + 1 >= st.Length ? 0f : RegionBottom(stage + 1);
        }

        // ---------------------------------------------------------------- the page

        sealed class View
        {
            public ScrollView Scroll;
            public VisualElement Map, Pin;
            public RoadLine Road;
            public readonly Dictionary<int, VisualElement> Nodes = new Dictionary<int, VisualElement>();
            public Label LevelText; public VisualElement Bar;
        }

        public static void Open()
        {
            if (_ui == null) return;
            ProgressInfo s = Prog.State;
            var v = new View();
            var page = new VisualElement { name = "map" };
            page.style.position = Position.Absolute;
            page.style.left = 0; page.style.top = 0; page.style.right = 0; page.style.bottom = 0;
            page.style.backgroundColor = Tokens.Ink;

            v.Scroll = new ScrollView(ScrollViewMode.Vertical);
            v.Scroll.style.position = Position.Absolute;
            v.Scroll.style.left = 0; v.Scroll.style.right = 0; v.Scroll.style.top = 0; v.Scroll.style.bottom = 0;
            v.Scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            v.Scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            v.Scroll.touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic;
            page.Add(v.Scroll);

            int seen = Mathf.Clamp(PlayerPrefs.GetInt(SeenKey, s.level), 1, s.level);
            BuildMap(v, seen);
            v.Scroll.Add(v.Map);
            page.Add(TopBar(v, s));
            page.Add(NextReward(s));

            _ui.Push(page);
            // open on the pin; if levels were gained, walk there
            v.Scroll.schedule.Execute(() =>
            {
                CenterOn(v, Pos(seen).y, false);
                if (seen < s.level) v.Scroll.schedule.Execute(() => Walk(v, seen, s.level)).StartingIn(450);
            }).StartingIn(40);
            PlayerPrefs.SetInt(SeenKey, s.level);
            PlayerPrefs.Save();
        }

        static VisualElement TopBar(View v, ProgressInfo s)
        {
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(bar, 0, 0, Width, 132);
            bar.style.right = 0;
            bar.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.03f, 0.03f, 0.035f, 0f), new Color(0.03f, 0.03f, 0.035f, 0.94f), true));
            VisualElement back = Kit.Back(() => _ui.Pop());
            Kit.Abs(back, Tokens.SpaceScreenX, 58);
            bar.Add(back);
            Label k = Kit.Caps("◆  " + Loc.T("Karyera xəritəsi"), Tokens.GoldText);
            Kit.Abs(k, 76, 58);
            bar.Add(k);
            StageDef stage = Prog.StageAt(s.level);
            string stageName = Loc.T(stage != null ? stage.name : "");
            Label title = Kit.Text(stageName, stageName.Length > 10 ? 20 : 26, Tokens.Ivory, Kit.Serif(true));
            Kit.Abs(title, 76, 72, 156, 40);
            title.style.overflow = Overflow.Hidden;
            bar.Add(title);
            // level and XP to the next one
            var pill = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(pill, 238, 62, 136, 40);
            Kit.Radius(pill, 20);
            pill.style.backgroundColor = new Color(0.07f, 0.07f, 0.08f, 0.9f);
            Kit.Border(pill, 1, new Color(0.89f, 0.74f, 0.42f, 0.45f));
            VisualElement hex = Kit.Hex(s.level.ToString(), 30);
            Kit.Abs(hex, 6, 3);
            pill.Add(hex);
            v.LevelText = Kit.Text(s.need > 0 ? Screens.Num(s.into) + " / " + Screens.Num(s.need) + " XP" : Loc.T("Yolun sonu"), 11, Tokens.Ivory2, Kit.Inter(700));
            Kit.Abs(v.LevelText, 42, 6);
            pill.Add(v.LevelText);
            v.Bar = Kit.Bar(s.need > 0 ? s.into / (float)s.need : 1f, 4f);
            Kit.Abs(v.Bar, 42, 26, 82);
            pill.Add(v.Bar);
            bar.Add(pill);
            return bar;
        }

        /// <summary>A card at the bottom: the next level that pays something special, and how far it is.</summary>
        static VisualElement NextReward(ProgressInfo s)
        {
            MilestoneDef next = null;
            foreach (MilestoneDef m in Prog.Road.milestones) if (m.level > s.level) { next = m; break; }
            var card = Kit.Card(true);
            card.style.position = Position.Absolute;
            card.style.left = Tokens.SpaceScreenX; card.style.right = Tokens.SpaceScreenX; card.style.bottom = 28; card.style.height = 66;
            card.pickingMode = PickingMode.Ignore;
            if (next == null) { card.style.display = DisplayStyle.None; return card; }
            card.Add(RewardBubble(next, 42, true));
            ((VisualElement)card[0]).style.left = 14; ((VisualElement)card[0]).style.top = 12;
            Label cap = Kit.Caps(Loc.T("Növbəti mükafat"), Tokens.GoldText, 9);
            Kit.Abs(cap, 70, 13);
            card.Add(cap);
            Label what = Kit.Text(Prog.RewardText(next.chalk, next.gold, next.item), 14, Tokens.Ivory, Kit.Inter(700));
            Kit.Abs(what, 70, 30, 190, 20);
            what.style.overflow = Overflow.Hidden;
            card.Add(what);
            Label when = Kit.Text(Loc.F("Səviyyə {0}", next.level), 12, Tokens.TextMuted, Kit.Inter(600), TextAnchor.MiddleRight);
            card.Add(when);
            Kit.Abs(when, 250, 22, 86, 20);
            return card;
        }

        // ---------------------------------------------------------------- the map

        static void BuildMap(View v, int pinLevel)
        {
            ProgressInfo s = Prog.State;
            StageDef[] stages = Prog.Road.stages;
            int max = Max;
            float h = Height;
            v.Map = new VisualElement { pickingMode = PickingMode.Ignore };
            v.Map.style.height = h; v.Map.style.width = Width;

            // regions: sky, scenery, name plate at the gate, veil when not reached yet
            var plates = new List<VisualElement>();
            for (int r = 0; r < stages.Length; r++)
            {
                Theme t = Themes[Mathf.Min(r, Themes.Length - 1)];
                float top = RegionTop(r), bottom = RegionBottom(r);
                var band = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(band, 0, top, Width, bottom - top);
                band.style.backgroundImage = new StyleBackground(Kit.Gradient(t.Bottom, t.Top, true));
                v.Map.Add(band);
                // the region's scenery twice: at its far end and again halfway, so no stretch of road is bare
                float bh = bottom - top;
                var scenery = new Scenery(t, bh * 0.5f, 0) { pickingMode = PickingMode.Ignore };
                Kit.Abs(scenery, 0, 0, Width, bh * 0.5f);
                band.Add(scenery);
                var scenery2 = new Scenery(t, bh * 0.5f, 1) { pickingMode = PickingMode.Ignore };
                Kit.Abs(scenery2, 0, bh * 0.5f, Width, bh * 0.5f);
                band.Add(scenery2);
                bool open = s.level >= stages[r].from;
                if (!open)
                {
                    var veil = new VisualElement { pickingMode = PickingMode.Ignore };
                    Kit.Abs(veil, 0, 0, Width, bottom - top);
                    veil.style.backgroundColor = new Color(0.02f, 0.02f, 0.03f, 0.48f);   // what lies ahead shows through
                    band.Add(veil);
                }
                plates.Add(GatePlate(r, stages[r], t, open));
            }

            // the road
            var points = new List<Vector2>();
            for (int lv = 1; lv <= max; lv++) points.Add(Pos(lv));
            v.Road = new RoadLine(points, pinLevel, StoneAt) { pickingMode = PickingMode.Ignore };
            Kit.Abs(v.Road, 0, 0, Width, h);
            v.Map.Add(v.Road);
            foreach (VisualElement plate in plates) v.Map.Add(plate);   // signs stand over the road

            // levels: rewards beside the road, plates on it
            for (int lv = 1; lv <= max; lv++)
            {
                Vector2 p = Pos(lv);
                MilestoneDef m = Prog.MilestoneAt(lv);
                bool right = p.x < Width / 2f;
                if (m != null)
                {
                    VisualElement bubble = RewardBubble(m, 46, lv <= s.level);
                    Kit.Abs(bubble, right ? p.x + 40 : p.x - 86, p.y - 23);
                    v.Map.Add(bubble);
                    Label what = Kit.Text(Prog.RewardText(m.chalk, m.gold, m.item), 11, lv <= s.level ? Tokens.TextMuted : Tokens.Ivory2, Kit.Inter(700), right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                    Kit.Abs(what, right ? p.x + 92 : p.x - 92 - 150, p.y - 9, 150, 18);
                    v.Map.Add(what);
                }
                else
                {
                    VisualElement small = Kit.Amount(Prog.LevelChalk(lv), 0, 11, lv <= s.level ? Tokens.TextMuted2 : Tokens.TextMuted);
                    Kit.Abs(small, right ? p.x + 36 : p.x - 92, p.y - 8);
                    if (!right) { small.style.width = 56; small.style.justifyContent = Justify.FlexEnd; }
                    v.Map.Add(small);
                }
                VisualElement node = Plate(lv, lv <= pinLevel ? 2 : 0, StageIndex(lv) < Themes.Length ? Themes[StageIndex(lv)] : Themes[0]);
                v.Nodes[lv] = node;
                v.Map.Add(node);
            }

            // the pin: the player's avatar standing on the road
            v.Pin = Pin();
            PlacePin(v, Pos(pinLevel));
            v.Map.Add(v.Pin);
            Bob(v.Pin);
        }

        static Color StoneAt(int level) { return Themes[Mathf.Min(StageIndex(level), Themes.Length - 1)].Stone; }

        /// <summary>A level on the road: a coin-like plate. state 0 = ahead, 2 = passed.</summary>
        static VisualElement Plate(int level, int state, Theme t)
        {
            Vector2 p = Pos(level);
            bool stageStart = false;
            foreach (StageDef st in Prog.Road.stages) if (st.from == level && level > 1) stageStart = true;
            float d = stageStart ? 50f : 40f;
            var plate = new VisualElement { pickingMode = PickingMode.Ignore, name = "plate" };
            Kit.Abs(plate, p.x - d / 2f, p.y - d / 2f, d, d);
            Kit.Radius(plate, d / 2f);
            SetPlate(plate, level, state, d, t);
            return plate;
        }

        static void SetPlate(VisualElement plate, int level, int state, float d, Theme t)
        {
            plate.Clear();
            bool passed = state == 2;
            plate.style.backgroundImage = passed ? new StyleBackground(Kit.Radial(new Color(0.86f, 0.68f, 0.33f))) : new StyleBackground((Texture2D)null);
            plate.style.backgroundColor = passed ? Color.clear : new Color(0.06f, 0.06f, 0.07f, 0.92f);
            Kit.Border(plate, passed ? 2f : 1.5f, passed ? Tokens.GoldHi : new Color(t.Accent.r, t.Accent.g, t.Accent.b, 0.45f));
            Label n = Kit.Number(level.ToString(), d * 0.36f, passed ? new Color(0.16f, 0.1f, 0.02f) : Tokens.Ivory2, d - 4, d - 4);
            plate.Add(n);
        }

        static VisualElement RewardBubble(MilestoneDef m, float d, bool taken)
        {
            var b = new VisualElement { pickingMode = PickingMode.Ignore };
            b.style.width = d; b.style.height = d;
            b.style.position = Position.Absolute;
            Kit.Radius(b, d / 2f);
            b.style.backgroundColor = new Color(0.08f, 0.07f, 0.06f, 0.95f);
            Kit.Border(b, 1.5f, taken ? new Color(0.5f, 0.5f, 0.5f, 0.4f) : Tokens.Gold);
            CatalogEntry item = !string.IsNullOrEmpty(m.item) ? Catalog.Get(m.item) : null;
            VisualElement icon;
            if (item != null)
            {
                bool cue = item.slot == "cue";
                icon = Kit.Picture(Catalog.Art(item.id), cue ? d * 1.1f : d * 0.66f, cue ? d * 0.18f : d * 0.6f);
                if (cue) icon.style.rotate = new Rotate(-35);
            }
            else icon = Kit.Icon(m.gold > 0 ? "coin" : "chalk", d * 0.5f);
            icon.style.position = Position.Absolute;
            float iw = icon.style.width.value.value, ih = icon.style.height.value.value;
            icon.style.left = (d - iw) / 2f; icon.style.top = (d - ih) / 2f;
            b.Add(icon);
            if (taken) b.style.opacity = 0.55f;
            else
            {
                var glow = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(glow, -d * 0.4f, -d * 0.4f, d * 1.8f, d * 1.8f);
                glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.99f, 0.85f, 0.45f, 0.3f)));
                b.Insert(0, glow);
            }
            return b;
        }

        static VisualElement GatePlate(int r, StageDef stage, Theme t, bool open)
        {
            float y = r == 0 ? Height - Bottom + 52f : Pos(stage.from).y + Gate * 0.46f;
            var plate = Kit.Card(open);
            Kit.Abs(plate, 54, y - 30, Width - 108, 60);
            plate.pickingMode = PickingMode.Ignore;
            Label cap = Kit.Caps(Loc.F("Bölgə {0}", r + 1) + " · " + Loc.T(stage.name), new Color(t.Accent.r, t.Accent.g, t.Accent.b, 0.95f), 9);
            cap.style.unityTextAlign = TextAnchor.MiddleCenter;
            Kit.Abs(cap, 0, 9, Width - 108, 14);
            plate.Add(cap);
            Label name = Kit.Text(Loc.T(t.Place), 20, open ? Tokens.Ivory : Tokens.TextMuted, Kit.Serif(true), TextAnchor.MiddleCenter);
            Kit.Abs(name, 0, 24, Width - 108, 28);
            plate.Add(name);
            if (!open)
            {
                var lk = new Lock { pickingMode = PickingMode.Ignore };
                Kit.Abs(lk, 16, 20, 14, 18);
                plate.Add(lk);
                Label when = Kit.Text(Loc.F("Səviyyə {0}", stage.from), 10, Tokens.TextMuted, Kit.Inter(700), TextAnchor.MiddleRight);
                Kit.Abs(when, Width - 108 - 90, 22, 76, 16);
                plate.Add(when);
            }
            return plate;
        }

        static VisualElement Pin()
        {
            var pin = new VisualElement { pickingMode = PickingMode.Ignore, name = "pin" };
            pin.style.position = Position.Absolute;
            pin.style.width = 54; pin.style.height = 74;
            var halo = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(halo, -38, -30, 130, 130);
            halo.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.99f, 0.86f, 0.5f, 0.55f)));
            pin.Add(halo);
            var tail = new PinTail { pickingMode = PickingMode.Ignore };
            Kit.Abs(tail, 17, 46, 20, 22);
            pin.Add(tail);
            VisualElement av = Kit.Avatar(Me.Name, 54, Kit.ColorFor(Me.Name), true);
            Kit.Abs(av, 0, 0);
            pin.Add(av);
            return pin;
        }

        /// <summary>The pin's tip touches the level plate.</summary>
        static void PlacePin(View v, Vector2 at)
        {
            v.Pin.style.left = at.x - 27f;
            v.Pin.style.top = at.y - 74f - 6f;
        }

        static void Bob(VisualElement pin)
        {
            Tween.Run(1600, t => pin.style.translate = new Translate(0, -5f * Mathf.Sin(t * Mathf.PI * 2f)), Tween.Linear, 0f,
                () => { if (pin.panel != null) Bob(pin); }, pin);
        }

        static void CenterOn(View v, float y, bool animate)
        {
            float viewH = v.Scroll.layout.height > 1 ? v.Scroll.layout.height : 844f;
            float target = Mathf.Clamp(y - viewH * 0.55f, 0, Mathf.Max(0, Height - viewH));
            if (!animate) { v.Scroll.scrollOffset = new Vector2(0, target); return; }
            float from = v.Scroll.scrollOffset.y;
            Tween.Run(300, t => v.Scroll.scrollOffset = new Vector2(0, Mathf.Lerp(from, target, t)), Tween.EaseOut);
        }

        // ---------------------------------------------------------------- walking to the new level

        /// <summary>The pin walks the road from one level to another; each level it reaches lights up.</summary>
        static void Walk(View v, int from, int to)
        {
            Tween.Cancel(v.Pin);
            List<Vector2> path = v.Road.Between(from, to);
            if (path.Count < 2) return;
            var cum = new float[path.Count];
            for (int i = 1; i < path.Count; i++) cum[i] = cum[i - 1] + Vector2.Distance(path[i - 1], path[i]);
            float total = cum[cum.Length - 1];
            int lit = from;
            float ms = Mathf.Clamp(900f * (to - from), 900f, 4200f);
            float scrollFrom = v.Scroll.scrollOffset.y;
            Tween.Run(ms, t =>
            {
                float d = t * total;
                int i = 1;
                while (i < cum.Length - 1 && cum[i] < d) i++;
                float k = Mathf.InverseLerp(cum[i - 1], cum[i], d);
                Vector2 p = Vector2.Lerp(path[i - 1], path[i], k);
                PlacePin(v, p);
                v.Pin.style.translate = new Translate(0, -10f * Mathf.Abs(Mathf.Sin(t * Mathf.PI * (to - from) * 2f)));   // little hops
                v.Road.Lit = from + (to - from) * t;
                v.Road.MarkDirtyRepaint();
                // keep the pin in view
                float viewH = v.Scroll.layout.height > 1 ? v.Scroll.layout.height : 844f;
                v.Scroll.scrollOffset = new Vector2(0, Mathf.Clamp(p.y - viewH * 0.55f, 0, Mathf.Max(0, Height - viewH)));
                // levels reached on the way light up
                while (lit < to && Vector2.Distance(p, Pos(lit + 1)) < 14f)
                {
                    lit++;
                    LightUp(v, lit);
                }
            }, Tween.EaseInOut, 0f, () =>
            {
                while (lit < to) LightUp(v, ++lit);
                v.Pin.style.translate = new Translate(0, 0);
                Tween.Pop(v.Pin, 520, 0, 0.8f);
                Bob(v.Pin);
                Celebrate.ConfettiBurst(60, 0.8f);
                Haptics.Play(Haptics.Kind.Success);
            }, v.Pin);
        }

        static void LightUp(View v, int level)
        {
            VisualElement node;
            if (!v.Nodes.TryGetValue(level, out node)) return;
            Theme t = Themes[Mathf.Min(StageIndex(level), Themes.Length - 1)];
            SetPlate(node, level, 2, node.style.width.value.value, t);
            Tween.Pop(node, 420, 0, 0.6f);
            Haptics.Play(Haptics.Kind.Light);
        }

        // ---------------------------------------------------------------- drawing

        /// <summary>The road: a dark bed, the region's stone, a dotted middle line, lit gold up to the pin.</summary>
        sealed class RoadLine : VisualElement
        {
            readonly List<Vector2> _levels;
            readonly Func<int, Color> _stone;
            readonly List<Vector2> _samples = new List<Vector2>();
            readonly List<int> _sampleLevel = new List<int>();
            public float Lit;   // fractional level up to which the road is gold

            const int PerSegment = 14;

            public RoadLine(List<Vector2> levels, int lit, Func<int, Color> stone)
            {
                _levels = levels; _stone = stone; Lit = lit;
                for (int i = 1; i < levels.Count; i++)
                {
                    Vector2 a = levels[i - 1], b = levels[i];
                    float midY = (a.y + b.y) / 2f;
                    Vector2 c1 = new Vector2(a.x, midY), c2 = new Vector2(b.x, midY);
                    for (int k = i == 1 ? 0 : 1; k <= PerSegment; k++)
                    {
                        float t = k / (float)PerSegment, u = 1 - t;
                        _samples.Add(u * u * u * a + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * b);
                        _sampleLevel.Add(i + (k == PerSegment ? 1 : 0));   // 1-based level the sample belongs to
                    }
                }
                generateVisualContent += Draw;
            }

            /// <summary>The road's points from one level to another (for the pin's walk).</summary>
            public List<Vector2> Between(int from, int to)
            {
                int a = (from - 1) * PerSegment, b = Mathf.Min(_samples.Count - 1, (to - 1) * PerSegment);
                var list = new List<Vector2>();
                for (int i = a; i <= b; i++) list.Add(_samples[i]);
                return list;
            }

            void Draw(MeshGenerationContext ctx)
            {
                var g = ctx.painter2D;
                g.lineCap = LineCap.Round; g.lineJoin = LineJoin.Round;
                // bed and stone, coloured by region
                Stroke(g, 0, _samples.Count - 1, new Color(0, 0, 0, 0.55f), 26f);
                int start = 0;
                for (int i = 1; i < _samples.Count; i++)
                {
                    bool change = i == _samples.Count - 1 || _stone(_sampleLevel[i]) != _stone(_sampleLevel[start]);
                    if (!change) continue;
                    Stroke(g, start, i, _stone(_sampleLevel[start]), 17f);
                    start = i;
                }
                // lit part
                int litEnd = Mathf.Clamp(Mathf.RoundToInt((Lit - 1f) * PerSegment), 0, _samples.Count - 1);
                if (litEnd > 0)
                {
                    Stroke(g, 0, litEnd, new Color(0.89f, 0.74f, 0.42f, 0.25f), 26f);
                    Stroke(g, 0, litEnd, new Color(0.86f, 0.68f, 0.33f, 1f), 9f);
                }
                // dotted middle line ahead
                g.fillColor = new Color(1f, 0.93f, 0.78f, 0.28f);
                float acc = 0f;
                for (int i = Mathf.Max(1, litEnd); i < _samples.Count; i++)
                {
                    acc += Vector2.Distance(_samples[i - 1], _samples[i]);
                    if (acc < 16f) continue;
                    acc = 0f;
                    g.BeginPath(); g.Arc(_samples[i], 1.8f, 0f, 360f); g.Fill();
                }
            }

            void Stroke(Painter2D g, int a, int b, Color c, float w)
            {
                g.strokeColor = c; g.lineWidth = w;
                g.BeginPath();
                g.MoveTo(_samples[a]);
                for (int i = a + 1; i <= b; i++) g.LineTo(_samples[i]);
                g.Stroke();
            }
        }

        /// <summary>The pin's point under the avatar.</summary>
        sealed class PinTail : VisualElement
        {
            public PinTail() { generateVisualContent += Draw; }

            void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                var g = ctx.painter2D;
                g.fillColor = Tokens.GoldHi;
                g.BeginPath();
                g.MoveTo(new Vector2(r.xMin, r.yMin)); g.LineTo(new Vector2(r.xMax, r.yMin)); g.LineTo(new Vector2(r.center.x, r.yMax));
                g.ClosePath(); g.Fill();
            }
        }

        /// <summary>
        /// Each region's scenery, drawn in soft silhouettes so the road stays readable: lamps and tables, the city
        /// hall, the Flame Towers over the boulevard, the Maiden Tower and the old walls, an art-deco sunburst with a
        /// chandelier, and a trophy under the stars for the legends.
        /// </summary>
        sealed class Scenery : VisualElement
        {
            readonly Theme _t;
            readonly float _h;
            readonly System.Random _rng;

            public Scenery(Theme t, float h, int part) { _t = t; _h = h; _rng = new System.Random(t.Art * 7919 + 17 + part * 104729); generateVisualContent += Draw; }

            float R(float a, float b) { return a + (float)_rng.NextDouble() * (b - a); }

            Color A(float alpha) { return new Color(_t.Accent.r, _t.Accent.g, _t.Accent.b, alpha); }

            void Draw(MeshGenerationContext ctx)
            {
                var g = ctx.painter2D;
                // sparkles everywhere
                for (int i = 0; i < 36; i++)
                {
                    g.fillColor = A(R(0.05f, 0.22f));
                    g.BeginPath(); g.Arc(new Vector2(R(6, Width - 6), R(10, _h - 10)), R(0.8f, 2.2f), 0f, 360f); g.Fill();
                }
                switch (_t.Art)
                {
                    case 0: Lamps(g); Tables(g, 0.10f); break;
                    case 1: Tables(g, 0.16f); Columns(g); break;
                    case 2: Sea(g); FlameTowers(g); BoulevardLamps(g); break;
                    case 3: Moon(g); Walls(g); MaidenTower(g); break;
                    case 4: Sunburst(g); Chandelier(g); break;
                    default: Stars(g); Trophy(g); break;
                }
            }

            // ---- 0: neighbourhood club: hanging lamps with warm cones of light
            void Lamps(Painter2D g)
            {
                for (int i = 0; i < 5; i++)
                {
                    float x = 40 + i * 78 + R(-10, 10), y = 60 + (i % 2) * 260 + R(0, 60);
                    g.strokeColor = A(0.25f); g.lineWidth = 1.2f;
                    g.BeginPath(); g.MoveTo(new Vector2(x, 0)); g.LineTo(new Vector2(x, y)); g.Stroke();
                    g.fillColor = A(0.35f);
                    g.BeginPath(); g.MoveTo(new Vector2(x - 14, y + 12)); g.LineTo(new Vector2(x - 6, y)); g.LineTo(new Vector2(x + 6, y)); g.LineTo(new Vector2(x + 14, y + 12)); g.ClosePath(); g.Fill();
                    g.fillColor = A(0.05f);
                    g.BeginPath(); g.MoveTo(new Vector2(x - 12, y + 12)); g.LineTo(new Vector2(x - 60, y + 190)); g.LineTo(new Vector2(x + 60, y + 190)); g.LineTo(new Vector2(x + 12, y + 12)); g.ClosePath(); g.Fill();
                }
            }

            void Tables(Painter2D g, float alpha)
            {
                for (int i = 0; i < 4; i++)
                {
                    float w = R(70, 96), hh = w * 0.5f, x = (i % 2 == 0) ? R(8, 40) : R(Width - w - 40, Width - w - 8), y = 220 + i * (_h - 380) / 4f;
                    g.fillColor = new Color(0.35f, 0.2f, 0.1f, alpha * 1.6f);
                    RoundRect(g, x - 5, y - 5, w + 10, hh + 10, 6);
                    g.fillColor = new Color(0.07f, 0.45f, 0.3f, alpha * 1.8f);
                    RoundRect(g, x, y, w, hh, 4);
                    g.fillColor = new Color(0, 0, 0, alpha * 3f);
                    foreach (Vector2 pk in new[] { new Vector2(x, y), new Vector2(x + w / 2, y), new Vector2(x + w, y), new Vector2(x, y + hh), new Vector2(x + w / 2, y + hh), new Vector2(x + w, y + hh) })
                    { g.BeginPath(); g.Arc(pk, 3f, 0f, 360f); g.Fill(); }
                }
            }

            // ---- 1: city hall: tall columns at the sides
            void Columns(Painter2D g)
            {
                for (int side = 0; side < 2; side++)
                    for (int i = 0; i < 3; i++)
                    {
                        float x = side == 0 ? 10 + i * 18 : Width - 22 - i * 18;
                        g.fillColor = A(0.06f + 0.02f * i);
                        g.BeginPath(); g.MoveTo(new Vector2(x, 30)); g.LineTo(new Vector2(x + 10, 30)); g.LineTo(new Vector2(x + 10, _h)); g.LineTo(new Vector2(x, _h)); g.ClosePath(); g.Fill();
                    }
            }

            // ---- 2: Baku boulevard: the sea line, the Flame Towers, lamp posts along the shore
            void Sea(Painter2D g)
            {
                float y = 250;
                g.fillColor = A(0.06f);
                g.BeginPath(); g.MoveTo(new Vector2(0, y)); g.LineTo(new Vector2(Width, y)); g.LineTo(new Vector2(Width, y + 140)); g.LineTo(new Vector2(0, y + 140)); g.ClosePath(); g.Fill();
                g.strokeColor = A(0.18f); g.lineWidth = 1f;
                for (int i = 0; i < 6; i++)
                {
                    float wy = y + 16 + i * 20;
                    g.BeginPath(); g.MoveTo(new Vector2(R(10, 120), wy)); g.LineTo(new Vector2(R(160, 380), wy)); g.Stroke();
                }
            }

            void FlameTowers(Painter2D g)
            {
                float baseY = 248;
                Flame(g, 250, baseY, 46, 190, 0.32f);
                Flame(g, 300, baseY, 40, 160, 0.26f);
                Flame(g, 206, baseY, 36, 140, 0.22f);
                // lit windows
                g.fillColor = A(0.35f);
                for (int i = 0; i < 40; i++) { g.BeginPath(); g.Arc(new Vector2(R(200, 320), R(baseY - 150, baseY - 10)), 0.9f, 0f, 360f); g.Fill(); }
            }

            void Flame(Painter2D g, float x, float baseY, float w, float h, float alpha)
            {
                g.fillColor = A(alpha);
                g.BeginPath();
                g.MoveTo(new Vector2(x - w / 2, baseY));
                g.BezierCurveTo(new Vector2(x - w / 2, baseY - h * 0.55f), new Vector2(x - w * 0.15f, baseY - h * 0.8f), new Vector2(x + w * 0.1f, baseY - h));
                g.BezierCurveTo(new Vector2(x + w * 0.45f, baseY - h * 0.7f), new Vector2(x + w / 2, baseY - h * 0.4f), new Vector2(x + w / 2, baseY));
                g.ClosePath(); g.Fill();
            }

            void BoulevardLamps(Painter2D g)
            {
                for (int i = 0; i < 7; i++)
                {
                    float x = 20 + i * 58, y = 430 + (i % 2) * 8;
                    g.strokeColor = A(0.3f); g.lineWidth = 1.5f;
                    g.BeginPath(); g.MoveTo(new Vector2(x, y)); g.LineTo(new Vector2(x, y + 46)); g.Stroke();
                    g.fillColor = A(0.5f);
                    g.BeginPath(); g.Arc(new Vector2(x, y), 3.2f, 0f, 360f); g.Fill();
                    g.fillColor = A(0.07f);
                    g.BeginPath(); g.Arc(new Vector2(x, y), 16f, 0f, 360f); g.Fill();
                }
            }

            // ---- 3: old city: the moon, crenellated walls, the Maiden Tower
            void Moon(Painter2D g)
            {
                g.fillColor = A(0.35f);
                g.BeginPath(); g.Arc(new Vector2(320, 90), 26f, 0f, 360f); g.Fill();
                g.fillColor = _t.Top;
                g.BeginPath(); g.Arc(new Vector2(332, 82), 24f, 0f, 360f); g.Fill();
            }

            void Walls(Painter2D g)
            {
                float y = 300;
                g.fillColor = A(0.12f);
                g.BeginPath(); g.MoveTo(new Vector2(0, y));
                for (float x = 0; x < Width; x += 20) { g.LineTo(new Vector2(x, y)); g.LineTo(new Vector2(x, y - 10)); g.LineTo(new Vector2(x + 10, y - 10)); g.LineTo(new Vector2(x + 10, y)); }
                g.LineTo(new Vector2(Width, y)); g.LineTo(new Vector2(Width, y + 60)); g.LineTo(new Vector2(0, y + 60)); g.ClosePath(); g.Fill();
            }

            void MaidenTower(Painter2D g)
            {
                float x = 90, baseY = 300, w = 62, h = 210;
                g.fillColor = A(0.24f);
                g.BeginPath();
                g.MoveTo(new Vector2(x - w / 2, baseY)); g.LineTo(new Vector2(x - w / 2 + 4, baseY - h));
                for (float cx = x - w / 2 + 4; cx < x + w / 2 - 4; cx += 10) { g.LineTo(new Vector2(cx, baseY - h - 8)); g.LineTo(new Vector2(cx + 5, baseY - h - 8)); g.LineTo(new Vector2(cx + 5, baseY - h)); g.LineTo(new Vector2(cx + 10, baseY - h)); }
                g.LineTo(new Vector2(x + w / 2 - 4, baseY - h)); g.LineTo(new Vector2(x + w / 2, baseY));
                g.ClosePath(); g.Fill();
                // the buttress on its side
                g.fillColor = A(0.18f);
                g.BeginPath(); g.MoveTo(new Vector2(x + w / 2 - 2, baseY)); g.LineTo(new Vector2(x + w / 2 - 2, baseY - h * 0.75f)); g.LineTo(new Vector2(x + w / 2 + 16, baseY - h * 0.68f)); g.LineTo(new Vector2(x + w / 2 + 16, baseY)); g.ClosePath(); g.Fill();
                g.fillColor = A(0.4f);
                for (int i = 0; i < 4; i++) { g.BeginPath(); g.Arc(new Vector2(x - 8 + (i % 2) * 16, baseY - 50 - i * 36), 2f, 0f, 360f); g.Fill(); }
            }

            // ---- 4: elite club: an art-deco sunburst and a chandelier
            void Sunburst(Painter2D g)
            {
                Vector2 c = new Vector2(Width / 2, 300);
                for (int i = 0; i < 24; i++)
                {
                    float a0 = Mathf.PI + i * Mathf.PI / 24f, a1 = a0 + Mathf.PI / 48f;
                    g.fillColor = A(i % 2 == 0 ? 0.08f : 0.03f);
                    g.BeginPath(); g.MoveTo(c);
                    g.LineTo(c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * 320f); g.LineTo(c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * 320f);
                    g.ClosePath(); g.Fill();
                }
                g.strokeColor = A(0.25f); g.lineWidth = 1.2f;
                for (int k = 1; k <= 3; k++) { g.BeginPath(); g.Arc(c, 40f * k, 180f, 360f); g.Stroke(); }
            }

            void Chandelier(Painter2D g)
            {
                Vector2 c = new Vector2(Width / 2, 120);
                g.strokeColor = A(0.3f); g.lineWidth = 1.2f;
                g.BeginPath(); g.MoveTo(new Vector2(c.x, 0)); g.LineTo(c); g.Stroke();
                for (int i = -3; i <= 3; i++)
                {
                    Vector2 end = c + new Vector2(i * 18, 28 - Mathf.Abs(i) * 4);
                    g.BeginPath(); g.MoveTo(c); g.QuadraticCurveTo(c + new Vector2(i * 10, 30), end); g.Stroke();
                    g.fillColor = A(0.55f);
                    g.BeginPath(); g.Arc(end, 2.6f, 0f, 360f); g.Fill();
                    g.fillColor = A(0.06f);
                    g.BeginPath(); g.Arc(end, 12f, 0f, 360f); g.Fill();
                }
            }

            // ---- 5: hall of legends: a field of stars and a trophy
            void Stars(Painter2D g)
            {
                for (int i = 0; i < 70; i++)
                {
                    g.fillColor = A(R(0.15f, 0.5f));
                    g.BeginPath(); g.Arc(new Vector2(R(0, Width), R(0, _h * 0.6f)), R(0.6f, 1.6f), 0f, 360f); g.Fill();
                }
            }

            void Trophy(Painter2D g)
            {
                float x = Width / 2, y = 120;
                g.fillColor = A(0.22f);
                g.BeginPath();
                g.MoveTo(new Vector2(x - 46, y)); g.LineTo(new Vector2(x + 46, y));
                g.BezierCurveTo(new Vector2(x + 46, y + 70), new Vector2(x + 20, y + 92), new Vector2(x + 8, y + 96));
                g.LineTo(new Vector2(x + 8, y + 126)); g.LineTo(new Vector2(x + 34, y + 140)); g.LineTo(new Vector2(x - 34, y + 140)); g.LineTo(new Vector2(x - 8, y + 126)); g.LineTo(new Vector2(x - 8, y + 96));
                g.BezierCurveTo(new Vector2(x - 20, y + 92), new Vector2(x - 46, y + 70), new Vector2(x - 46, y));
                g.ClosePath(); g.Fill();
                g.strokeColor = A(0.22f); g.lineWidth = 6f;
                g.BeginPath(); g.Arc(new Vector2(x - 46, y + 26), 18f, 90f, 270f); g.Stroke();
                g.BeginPath(); g.Arc(new Vector2(x + 46, y + 26), 18f, -90f, 90f); g.Stroke();
            }

            static void RoundRect(Painter2D g, float x, float y, float w, float h, float r)
            {
                g.BeginPath();
                g.MoveTo(new Vector2(x + r, y)); g.LineTo(new Vector2(x + w - r, y)); g.ArcTo(new Vector2(x + w, y), new Vector2(x + w, y + r), r);
                g.LineTo(new Vector2(x + w, y + h - r)); g.ArcTo(new Vector2(x + w, y + h), new Vector2(x + w - r, y + h), r);
                g.LineTo(new Vector2(x + r, y + h)); g.ArcTo(new Vector2(x, y + h), new Vector2(x, y + h - r), r);
                g.LineTo(new Vector2(x, y + r)); g.ArcTo(new Vector2(x, y), new Vector2(x + r, y), r);
                g.ClosePath(); g.Fill();
            }
        }
    }
}
