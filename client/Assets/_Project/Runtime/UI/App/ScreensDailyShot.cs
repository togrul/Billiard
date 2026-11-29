using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// 09 Günün zərbəsi: today's puzzles from the server (Prog.DShot) on the designed screen: the number and date, the
    /// streak, a row of the four tables (each with its own puzzle, tries and difficulty), the goal of the picked one, its
    /// layout on the drawn table with the goal pocket lit, the tries left and what a solve pays.
    /// </summary>
    public static partial class Screens
    {
        // the design's nodes (Resources/Design/GununZerbesi.json)
        const int DsCloth = 25, DsTryFirst = 48;
        static readonly int[] DsPocketNode = { 36, 37, 32, 33, 34, 35 };   // TableSpec order: BL, BR, TL, TR, L, R
        static readonly int[] DsHide = { 38, 39, 40, 41, 42, 43, 17, 18, 19, 21, 22 };
        // the table picker sits in the gap between the goal card (ends at 202) and the table (starts at 262)
        const float DsPickTop = 212f, DsPickH = 42f;
        static readonly string[] DsGames = { "8ball", "9ball", "pyramid", "snooker" };

        static readonly string[] PocketNames = { "sol aşağı künc", "sağ aşağı künc", "sol yuxarı künc", "sağ yuxarı künc", "sol yan", "sağ yan" };
        // the accusative ending a number takes in Azerbaijani ("3-ü", "8-i", "6-nı")
        static readonly string[] NumberEnding = { "", "i", "ni", "ü", "ü", "i", "nı", "ni", "i", "u", "u", "i", "ni", "ü", "ü", "i" };
        static readonly string[] Months = { "yanvar", "fevral", "mart", "aprel", "may", "iyun", "iyul", "avqust", "sentyabr", "oktyabr", "noyabr", "dekabr" };
        static readonly string[] SnookerColourNames = { "sarı", "yaşıl", "qəhvəyi", "göy", "çəhrayı", "qara" };
        static readonly Color[] SnookerColours =
        {
            new Color32(0xF2, 0xC9, 0x1E, 255), new Color32(0x1E, 0x8A, 0x4C, 255), new Color32(0x7A, 0x48, 0x22, 255),
            new Color32(0x22, 0x58, 0xC4, 255), new Color32(0xF0, 0x8C, 0xB4, 255), new Color32(0x16, 0x16, 0x16, 255),
        };

        static string Colour(int ball) { return Loc.T(SnookerColourNames[Mathf.Clamp(ball - SnookerRules.Yellow, 0, 5)]); }

        static readonly System.Collections.Generic.Dictionary<Label, float> GoalSize = new System.Collections.Generic.Dictionary<Label, float>();

        /// <summary>The goal in words, as the kind of puzzle asks it: "Bir zərbə ilə 3-ü sol yan luzaya sal, ağ daş masada qalsın."</summary>
        public static string DailyGoal(DailyShotInfo d, bool rich)
        {
            string Hi(string s) { return rich ? "<color=#F0CE83><b>" + s + "</b></color>" : s; }
            string n = Hi(d.target.ToString());
            string pocket = d.pocket >= 0 ? Loc.T(PocketNames[Mathf.Clamp(d.pocket, 0, 5)]) : "";
            switch (d.Kind)
            {
                case PuzzleKind.Combination:
                    return Loc.F("Kombinasiya: ağ daş əvvəl {0} nömrəyə dəysin, o da 9-u {1} luzaya salsın.", Hi(d.via.ToString()), pocket);
                case PuzzleKind.Carom:
                    return Loc.F("Karambol: ağ daş {0} nömrədən sürüşüb 9-u {1} luzaya salsın.", Hi(d.via.ToString()), pocket);
                case PuzzleKind.CalledPocket:
                    return Loc.F("Sifarişli luza: {0} nömrəni {1} luzaya sal. İstənilən daşla vura bilərsən.", n, pocket);
                case PuzzleKind.Svoyak:
                    return Loc.F("Svoyak: vurduğun daş başqa daşa dəyib özü {0} luzaya düşsün.", Hi(pocket));
                case PuzzleKind.Red:
                    return Loc.F("Qırmızını {0} luzaya sal: əvvəl qırmızıya dəy, ağ daş masada qalsın.", Hi(pocket));
                case PuzzleKind.Colour:
                    return Loc.F("Qırmızılar bitib: {0} rəngi {1} luzaya sal.", Hi(Colour(d.target)), pocket);
                case PuzzleKind.Escape:
                    return Loc.F("Snukerdəsən: {0} yolu kəsir. Bortdan qırmızıya dəy, faul etmə.", Hi(Colour(d.via)));
            }
            if (Loc.Lang == "az") return "Bir zərbə ilə " + n + "-" + NumberEnding[Mathf.Clamp(d.target, 0, 15)] + " " + pocket + " luzaya sal, ağ daş masada qalsın.";
            return Loc.F("Bir zərbə ilə {0} nömrəni {1} luzaya sal, ağ daş masada qalsın.", n, pocket);
        }

        /// <summary>The screen. <paramref name="pick"/> switches to another table's puzzle ("9ball", …).
        /// <paramref name="info"/>: another puzzle on the same screen (Həftənin zərbəsi; ScreensWeeklyShot), no picker.</summary>
        public static void DailyShot(DesignView v, Action<string> pick = null, DailyShotInfo info = null)
        {
            DailyShotInfo d = info ?? Prog.DShot;
            foreach (int id in DsHide) v.Show(id, false);
            // an open LiveOps event dresses the day's puzzle with its own title (server DailyShotDto.theme)
            string themed = d != null ? d.ThemeTitle : null;
            v.SetText("Günün zərbəsi", themed ?? Loc.T(info != null && info.weekly ? "Həftənin zərbəsi" : "Günün zərbəsi"));
            DsPicker(v, d, pick);
            VisualElement picker = v.Node(0) != null ? v.Node(0).Q("dshot-tables") : null;
            if (picker != null) picker.style.display = info != null && info.weekly ? DisplayStyle.None : DisplayStyle.Flex;
            if (d == null || d.px.Length == 0 || d.px.Length != d.py.Length || d.on.Length != d.px.Length)
            {
                v.SetText("Bir zərbə ilə", Loc.T("Tapmaca yüklənir…"));
                return;
            }
            GameMode game = d.Game;
            DateTime date = new DateTime(1970, 1, 1).AddDays(d.day);
            string when = Loc.Lang == "az" ? date.Day + " " + Months[date.Month - 1]
                : date.ToString("d MMMM", new System.Globalization.CultureInfo(Loc.Lang == "tr" ? "tr-TR" : Loc.Lang == "ru" ? "ru-RU" : "en-GB"));
            v.SetText("№ 214 · 28 NOYABR", ("№ " + d.number + " · " + when).ToLocaleUpper());
            v.SetText("6 GÜN", Loc.F("{0} GÜN", d.streak));
            if (v.Data(9) != null) v.Show(9, d.streak > 0);

            Label goal = v.Text("Bir zərbə ilə");
            if (goal != null && goal.parent != null)
                foreach (VisualElement other in goal.parent.Children())
                    if (other != goal) other.style.display = DisplayStyle.None;
            if (goal != null)
            {
                goal.enableRichText = true;
                goal.text = DailyGoal(d, true);
                goal.style.whiteSpace = WhiteSpace.Normal;
                goal.style.width = 266;
                // the card holds two lines: a longer goal (the weekly trick shots run to three) gets a smaller size
                string plain = System.Text.RegularExpressions.Regex.Replace(goal.text, "<[^>]+>", "");
                // (userData belongs to DesignView: the design size is kept aside here)
                if (!GoalSize.TryGetValue(goal, out float baseSize))
                    GoalSize.Add(goal, baseSize = goal.style.fontSize.value.value);
                if (baseSize > 0) goal.style.fontSize = plain.Length > 68 ? baseSize * 0.84f : baseSize;
            }

            // the layout on the drawn cloth: the table's metres onto its rectangle (the far end at the top)
            VisualElement cloth = v.Node(DsCloth);
            if (cloth != null)
            {
                VisualElement layer = cloth.Q("dshot-balls");
                if (layer == null)
                {
                    layer = new VisualElement { name = "dshot-balls", pickingMode = PickingMode.Ignore };
                    layer.style.position = Position.Absolute; layer.style.left = 0; layer.style.top = 0; layer.style.right = 0; layer.style.bottom = 0;
                    cloth.Add(layer);
                }
                layer.Clear();
                DNode cn = v.Data(DsCloth);
                float w = cn != null ? cn.w : 262, h = cn != null ? cn.h : 392;
                TableSpec spec = Games.Table(game);
                float hx = spec.HalfWidth.ToFloat(), hy = spec.HalfLength.ToFloat();
                Vector2 At(int i) => new Vector2((new Fx(d.px[i]).ToFloat() / hx * 0.5f + 0.5f) * w, (0.5f - new Fx(d.py[i]).ToFloat() / hy * 0.5f) * h);
                // balls to scale: a pool ball is about 17 px on this cloth, a pyramid ball larger, a snooker ball smaller
                float size = Mathf.Max(10f, 2f * Games.Physics(game).BallRadius.ToFloat() * w / (2f * hx));
                int marked = d.Kind == PuzzleKind.Escape ? d.via : d.target;
                // the line the target should take, faint, to its pocket
                if (d.pocket >= 0 && d.target >= 0 && d.target < d.px.Length)
                {
                    var line = new DashLine(At(d.target), PocketOnCloth(d.pocket, w, h)) { pickingMode = PickingMode.Ignore };
                    line.style.position = Position.Absolute; line.style.left = 0; line.style.top = 0; line.style.width = w; line.style.height = h;
                    layer.Add(line);
                }
                for (int i = 0; i < d.px.Length; i++)
                {
                    if (!d.on[i]) continue;
                    Vector2 p = At(i);
                    if (i == marked || (i == d.via && d.Kind != PuzzleKind.Escape))
                    {
                        // the ball the puzzle is about: a gold ring; the ball to hit first: a fainter one
                        var halo = new VisualElement { pickingMode = PickingMode.Ignore };
                        float hs = size + 8f;
                        Kit.Abs(halo, p.x - hs / 2f, p.y - hs / 2f, hs, hs);
                        Kit.Radius(halo, hs / 2f);
                        Kit.Border(halo, 1.5f, i == marked ? Tokens.Gold : new Color(1f, 1f, 1f, 0.45f));
                        layer.Add(halo);
                    }
                    VisualElement b = PuzzleBall(game, i, size);
                    Kit.Abs(b, p.x - size / 2f, p.y - size / 2f, size, size);
                    layer.Add(b);
                }
            }

            // every pocket plain (the design's two lit ones get the plain picture and size), then a gold ring on the goal
            for (int k = 0; k < 6; k++)
            {
                VisualElement pe = v.Node(DsPocketNode[k]);
                VisualElement plain = v.Node(k >= 4 ? 35 : 33);
                if (pe == null || plain == null) continue;
                VisualElement img = pe.Q("img"), model = plain.Q("img");
                if (img != null && model != null && pe != plain)
                {
                    img.style.backgroundImage = model.style.backgroundImage;
                    img.style.left = model.style.left; img.style.top = model.style.top;
                    img.style.width = model.style.width; img.style.height = model.style.height;
                }
                VisualElement ring = pe.Q("goal-ring");
                if (ring != null) ring.RemoveFromHierarchy();
                if (k != d.pocket) continue;
                ring = new VisualElement { name = "goal-ring", pickingMode = PickingMode.Ignore };
                DNode pn = v.Data(DsPocketNode[k]);
                float ps = pn != null ? pn.w : 28f, rs = ps + 14f;
                Kit.Abs(ring, (ps - rs) / 2f, (ps - rs) / 2f, rs, rs);
                Kit.Radius(ring, rs / 2f);
                Kit.Border(ring, 2f, Tokens.Gold);
                ring.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.89f, 0.74f, 0.42f, 0.45f)));
                pe.style.overflow = Overflow.Visible;
                pe.Add(ring);
                Tween.Run(1600, t => ring.style.opacity = 0.55f + 0.45f * Mathf.Sin(t * Mathf.PI), Tween.Linear, 0, null, ring);
            }

            // tries left: gold bars; used: dark (the design has three; a table with more says the count in words)
            int left = d.solved ? 0 : Mathf.Max(0, d.maxAttempts - d.attempts);
            int bars = d.maxAttempts <= 3 ? d.maxAttempts : 0;
            for (int i = 0; i < 3; i++)
            {
                VisualElement bar = v.Node(DsTryFirst + i);
                if (bar == null) continue;
                bar.style.display = i < bars ? DisplayStyle.Flex : DisplayStyle.None;
                VisualElement img = bar.Q("img");
                if (img != null) img.style.display = DisplayStyle.None;
                DNode bn = v.Data(DsTryFirst);
                bar.style.width = bn != null ? bn.w : 26; bar.style.height = bn != null ? bn.h : 6;
                bool on = i < left;
                bar.style.backgroundImage = on ? new StyleBackground(Kit.Gradient(new Color(0.96f, 0.84f, 0.58f), new Color(0.76f, 0.58f, 0.27f), false)) : new StyleBackground((Texture2D)null);
                bar.style.backgroundColor = on ? Color.clear : new Color(1, 1, 1, 0.1f);
                Kit.Radius(bar, 3);
            }
            // more tries than the design's three bars: the count in words, where the bars were
            v.SetText("Cəhd", d.maxAttempts > 3 ? Loc.F("Cəhd {0}/{1}", left, d.maxAttempts) : Loc.T("Cəhd"));
            Label tries = v.Text("Cəhd");
            if (tries != null) { tries.style.width = d.maxAttempts > 3 ? new StyleLength(120f) : new StyleLength(StyleKeyword.Null); tries.style.whiteSpace = WhiteSpace.NoWrap; }
            v.SetText("+150", "+" + Num(d.chalk));
            v.SetText("×1.6", d.mult > 1.001 ? "×" + d.mult.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "");

            string button = d.solved ? Loc.T("Həll olundu · sabah yenisi") : d.attempts >= d.maxAttempts ? Loc.T("Cəhdlər bitdi · sabah yenisi") : Loc.T("Zərbəni qur");
            v.SetText("Zərbəni qur", button);
            Label bl = v.Text("Zərbəni qur");
            if (bl != null && bl.parent != null) bl.parent.style.opacity = d.Open ? 1f : 0.55f;
        }

        /// <summary>
        /// The four tables in a row: the name, then ✓ once solved, the tries left, and the difficulty as dots. The picked
        /// one has a gold edge. All four are always shown (one puzzle per table per day: the player picks).
        /// </summary>
        static void DsPicker(DesignView v, DailyShotInfo d, Action<string> pick)
        {
            VisualElement root = v.Node(0);
            if (root == null) return;
            VisualElement row = root.Q("dshot-tables");
            if (row == null)
            {
                row = new VisualElement { name = "dshot-tables", pickingMode = PickingMode.Ignore };
                Kit.Abs(row, Tokens.SpaceScreenX, DsPickTop, 390f - 2f * Tokens.SpaceScreenX, DsPickH);
                root.Add(row);
            }
            row.Clear();
            string current = d != null ? d.game : Prog.DShotGame;
            const float gap = 6f;
            float w = (390f - 2f * Tokens.SpaceScreenX - gap * 3f) / 4f;
            for (int i = 0; i < DsGames.Length; i++)
            {
                string g = DsGames[i];
                DailyShotTable t = null;
                if (d != null && d.tables != null) foreach (DailyShotTable x in d.tables) if (x != null && x.game == g) t = x;
                var chip = new VisualElement { name = "chip-" + g };
                Kit.Abs(chip, i * (w + gap), 0, w, DsPickH);
                Kit.Radius(chip, 10f);
                bool on = g == current;
                chip.style.backgroundColor = on ? new Color(0.89f, 0.74f, 0.42f, 0.14f) : new Color(1f, 1f, 1f, 0.05f);
                Kit.Border(chip, on ? 1.5f : 1f, on ? Tokens.Gold : new Color(1f, 1f, 1f, 0.1f));

                Label name = Kit.Text(Prog.GameName(g), 12f, on ? Tokens.Ivory : Tokens.TextMuted, Kit.Inter(700), TextAnchor.MiddleCenter);
                name.pickingMode = PickingMode.Ignore;
                Kit.Abs(name, 0, 4, w, 17);
                chip.Add(name);

                string sub = "";
                if (t != null)
                {
                    string dots = new string('●', Mathf.Clamp(t.difficulty, 1, 3)) + new string('○', 3 - Mathf.Clamp(t.difficulty, 1, 3));
                    sub = t.solved ? "✓ " + dots : t.attempts >= t.maxAttempts ? "– " + dots : (t.maxAttempts - t.attempts) + " · " + dots;
                }
                Label s = Kit.Text(sub, 10f, t != null && t.solved ? Tokens.Gold : Tokens.TextMuted, Kit.Inter(600), TextAnchor.MiddleCenter);
                s.pickingMode = PickingMode.Ignore;
                Kit.Abs(s, 0, 22, w, 14);
                chip.Add(s);

                if (pick != null && !on) Kit.Tap(chip, () => pick(g));
                row.Add(chip);
            }
        }

        /// <summary>A ball of a game as a small disc: pool balls drawn with their numbers' colours, pyramid ivory with the
        /// striker in amber, snooker reds and colours.</summary>
        static VisualElement PuzzleBall(GameMode game, int i, float size)
        {
            Color c;
            if (game == GameMode.Pyramid)
                c = i == Rack.CueBall ? new Color(0.93f, 0.62f, 0.2f) : new Color(0.95f, 0.93f, 0.87f);
            else if (game == GameMode.Snooker)
                c = i == Rack.CueBall ? new Color(0.97f, 0.96f, 0.92f) : SnookerRules.IsRed(i) ? new Color(0.75f, 0.1f, 0.12f) : SnookerColours[Mathf.Clamp(i - SnookerRules.Yellow, 0, 5)];
            else if (i != Rack.CueBall) { var mb = new MatchHud.MiniBall(); mb.Set(i); return mb; }
            else c = new Color(0.95f, 0.93f, 0.87f);

            var b = new VisualElement { pickingMode = PickingMode.Ignore };
            b.style.backgroundImage = new StyleBackground(Kit.Radial(c));
            Kit.Radius(b, size / 2f);
            if (game == GameMode.Pyramid && i != Rack.CueBall)
            {
                Label n = Kit.Text(i.ToString(), Mathf.Max(7f, size * 0.48f), new Color(0.12f, 0.1f, 0.08f), Kit.Inter(700), TextAnchor.MiddleCenter);
                n.pickingMode = PickingMode.Ignore;
                Kit.Abs(n, 0, 0, size, size);
                b.Add(n);
            }
            return b;
        }

        /// <summary>Where a pocket's mouth is on the drawn cloth.</summary>
        static Vector2 PocketOnCloth(int k, float w, float h)
        {
            switch (k)
            {
                case 0: return new Vector2(0, h);
                case 1: return new Vector2(w, h);
                case 2: return new Vector2(0, 0);
                case 3: return new Vector2(w, 0);
                case 4: return new Vector2(-6, h / 2f);
                default: return new Vector2(w + 6, h / 2f);
            }
        }

        /// <summary>A faint dashed line (the design's .aim-d).</summary>
        sealed class DashLine : VisualElement
        {
            readonly Vector2 _a, _b;
            public DashLine(Vector2 a, Vector2 b)
            {
                _a = a; _b = b;
                generateVisualContent += mgc =>
                {
                    var p = mgc.painter2D;
                    p.strokeColor = new Color(0.96f, 0.93f, 0.87f, 0.55f);
                    p.lineWidth = 1.2f;
                    Vector2 d = _b - _a;
                    float len = d.magnitude;
                    if (len < 1f) return;
                    Vector2 u = d / len;
                    for (float t = 0; t < len; t += 7f)
                    {
                        p.BeginPath();
                        p.MoveTo(_a + u * t);
                        p.LineTo(_a + u * Mathf.Min(len, t + 3.5f));
                        p.Stroke();
                    }
                };
            }
        }
    }
}
