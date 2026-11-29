using System;
using System.Collections.Generic;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    // ---------------------------------------------------------------- what the server sends (Kiy.Server.MomentDto, ReportInfo.moment)

    [Serializable]
    public sealed class MomentQuestInfo
    {
        public int idx, target, from, to, chalk, xp;
        public string kind, text;      // text: the quest's template, "{0}" = target
        public bool done, claimed;     // done: this match finished it
    }

    /// <summary>Every bar and number a finished match moved, before and after; the phone only animates it (ADR 0002).</summary>
    [Serializable]
    public sealed class MomentInfo
    {
        public long xpFrom, xpTo;
        public int levelFrom, levelTo, intoFrom, needFrom, intoTo, needTo;
        public int passFrom, passTo, passIntoFrom, passIntoTo, passPer, passLevels, passSeason;
        public MomentQuestInfo[] quests = new MomentQuestInfo[0];
        public string cue;
        public int cueWinsFrom, cueWinsTo, cueLevelFrom, cueLevelTo, cueNextAt, cueChalk;
        public bool rated;
        public string game = "8ball";
        public int ratingFrom, ratingTo;
        public string leagueFrom, leagueTo;
        public int streakFrom, streakTo;
        public float multFrom = 1f, multTo = 1f;
        public bool streakCounts;
        public int chalk, gold;

        /// <summary>JsonUtility builds an empty object when the server sent none (an older server): level is 1 or more when real.</summary>
        public bool Valid { get { return levelTo > 0; } }
    }

    /// <summary>
    /// The post-match progress moment, the "one more game" hook: over the lower half of the result screen, one row
    /// after another fills — career XP (level-ups), Club Pass tier, each daily quest ticking (finished ones checked
    /// with their reward), the equipped cue's mastery, the rating and league, the streak multiplier — and the
    /// currency counts up last. Rows that do not apply (no rating in a bot game, no streak in a friend game) are left
    /// out. A tap anywhere shows the end at once; "Yenə oyna / Revanş" and "Lobbi" stay under the thumb throughout.
    /// </summary>
    public static class MatchMoment
    {
        const string Name = "match-moment";
        const float Top = 300f, RowsTop = 342f, ButtonsTop = 716f, Step = 520f, RowWidth = 390f - 2 * Tokens.SpaceScreenX;

        /// <summary>Removes a moment left on the result screen (a new result is about to be shown).</summary>
        public static void Close(DesignView v)
        {
            if (v == null) return;
            VisualElement old = v.Root.Q(Name);
            if (old != null) old.RemoveFromHierarchy();
        }

        /// <param name="againLabel">"Yenə oyna", "Revanş" or "Kubok cədvəli" (translated); <paramref name="again"/> is what it does.</param>
        /// <param name="finished">Called once when everything is shown (played out or skipped).</param>
        public static void Show(DesignView v, MomentInfo m, string againLabel, Action again, Action lobby, Action finished)
        {
            if (v == null || m == null || !m.Valid) { if (finished != null) finished(); return; }
            Close(v);
            var seq = new Seq();

            var panel = new VisualElement { name = Name };
            Kit.Abs(panel, 0, Top, 390);
            panel.style.bottom = 0;
            panel.pickingMode = PickingMode.Position;
            // a short fade from the screen above into the panel, then solid ink
            var fade = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(fade, 0, 0, 390, 30);
            fade.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(Tokens.Ink.r, Tokens.Ink.g, Tokens.Ink.b, 0f), Tokens.Ink, true));
            panel.Add(fade);
            var solid = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(solid, 0, 30, 390);
            solid.style.bottom = 0;
            solid.style.backgroundColor = Tokens.Ink;
            panel.Add(solid);

            Label cap = Kit.Caps("◆  " + Loc.T("Matçın qazancı"), Tokens.GoldText);
            Kit.Abs(cap, Tokens.SpaceScreenX, RowsTop - Top - 20f);
            panel.Add(cap);
            Label hint = Kit.Text(Loc.T("Keçmək üçün toxun"), 11, Tokens.TextMuted2, Kit.Inter(500), TextAnchor.MiddleRight);
            Kit.Abs(hint, 170, RowsTop - Top - 22f, 200, 16);
            panel.Add(hint);

            var rows = new ScrollView(ScrollViewMode.Vertical);
            Kit.Abs(rows, Tokens.SpaceScreenX, RowsTop - Top, 390 - 2 * Tokens.SpaceScreenX);
            rows.style.bottom = 844f - ButtonsTop + 10f;
            rows.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            rows.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            rows.touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic;
            panel.Add(rows);

            float at = 250f;   // the result title lands first
            if (m.levelTo > 0) { XpRow(rows, seq, m, at); at += Step; }
            if (m.passPer > 0) { PassRow(rows, seq, m, at); at += Step; }
            if (m.quests != null)
                foreach (MomentQuestInfo q in m.quests) { QuestRow(rows, seq, q, at); at += q.to > q.from ? Step * 0.6f : Step * 0.25f; }
            if (!string.IsNullOrEmpty(m.cue)) { MasteryRow(rows, seq, m, at); at += Step; }
            if (m.rated) { RatingRow(rows, seq, m, at); at += Step; }
            if (m.streakCounts && (m.streakFrom > 0 || m.streakTo > 0)) { StreakRow(rows, seq, m, at); at += Step; }
            if (m.chalk > 0 || m.gold > 0) { CurrencyRow(rows, seq, m, at); at += Step + 300f; }

            // the buttons: there from the start, never wait for the show
            VisualElement go = Kit.Button(againLabel, "gold", () => { seq.Skip(); again?.Invoke(); });
            Kit.Abs(go, Tokens.SpaceScreenX, ButtonsTop - Top, 390 - 2 * Tokens.SpaceScreenX);
            panel.Add(go);
            VisualElement home = Kit.Button(Loc.T("Lobbi"), "line", () => { seq.Skip(); lobby?.Invoke(); }, 46f);
            Kit.Abs(home, Tokens.SpaceScreenX, ButtonsTop - Top + 62f, 390 - 2 * Tokens.SpaceScreenX);
            panel.Add(home);

            bool told = false;
            Action end = () =>
            {
                if (told) return;
                told = true;
                hint.style.display = DisplayStyle.None;
                seq.RunFinals();
                if (finished != null) finished();
            };
            seq.Run(1f, at, _ => { }, null, end);
            seq.Skipped = end;
            // a tap anywhere but the buttons shows the end at once (scrolling the rows does not count)
            panel.RegisterCallback<ClickEvent>(_ => seq.Skip());

            v.Root.Add(panel);
            Tween.FadeIn(panel, Tokens.MotionBase, 120f, 24f);
            Tween.FadeIn(go, Tokens.MotionBase, 200f, 10f);
            Tween.FadeIn(home, Tokens.MotionBase, 260f, 10f);
        }

        // ================================================================ rows

        /// <summary>A row card: icon on the left, title, the value on the right, an optional bar underneath.</summary>
        sealed class Row
        {
            public VisualElement Card, Icon, Bar, Right;
            public Label Title, Value;
        }

        static Row MakeRow(ScrollView rows, VisualElement icon, string title, float height = 52f, bool bar = true, bool emerald = false)
        {
            var r = new Row();
            r.Card = new VisualElement { pickingMode = PickingMode.Ignore };
            r.Card.style.height = height;
            r.Card.style.marginBottom = Tokens.SpaceGap2;
            r.Card.style.flexShrink = 0;
            r.Card.style.backgroundColor = Tokens.Surface2;
            Kit.Radius(r.Card, Tokens.RadiusSm);
            Kit.Border(r.Card, 1f, Tokens.Hairline);
            r.Card.style.opacity = 0f;
            float iconSize = height > 40 ? 30f : 22f;
            if (icon != null)
            {
                r.Icon = icon;
                Kit.Abs(icon, 12, (height - icon.style.height.value.value) / 2f);
                r.Card.Add(icon);
            }
            float left = 12 + iconSize + 12;
            r.Title = Kit.Text(title, height > 40 ? 14f : 13f, Tokens.Ivory, Kit.Inter(height > 40 ? 700 : 600));
            Kit.Abs(r.Title, left, bar && height > 40 ? 9 : 0, RowWidth - left - 110, bar && height > 40 ? 18 : height);
            r.Title.style.overflow = Overflow.Hidden;
            r.Card.Add(r.Title);
            r.Right = new VisualElement { pickingMode = PickingMode.Ignore };
            r.Right.style.position = Position.Absolute;
            r.Right.style.right = 12; r.Right.style.top = 0; r.Right.style.height = bar && height > 40 ? 36 : height;
            r.Right.style.flexDirection = FlexDirection.Row;
            r.Right.style.alignItems = Align.Center;
            r.Value = Kit.Text("", 14, Tokens.GoldText, Kit.Inter(700), TextAnchor.MiddleRight);
            r.Right.Add(r.Value);
            r.Card.Add(r.Right);
            if (bar)
            {
                r.Bar = Kit.Bar(0f, height > 40 ? 6f : 4f, emerald);
                Kit.Abs(r.Bar, left, height > 40 ? 34 : height - 8, RowWidth - left - 12);
                r.Card.Add(r.Bar);
            }
            rows.Add(r.Card);
            return r;
        }

        /// <summary>The row slides in when its turn comes.</summary>
        static void Enter(Seq seq, Row r, float at)
        {
            seq.Run(Tokens.MotionBase, at, t => { r.Card.style.opacity = t; r.Card.style.translate = new Translate(0, (1f - t) * 10f); }, Tween.EaseOut,
                () => Haptics.Play(Haptics.Kind.Light));
        }

        static string Signed(int n) { return (n >= 0 ? "+" : "") + Screens.Num(n); }

        // ---------------------------------------------------------------- career XP and level

        static void XpRow(ScrollView rows, Seq seq, MomentInfo m, float at)
        {
            VisualElement hex = Kit.Hex(m.levelFrom.ToString(), 26);
            Row r = MakeRow(rows, hex, Loc.F("Səviyyə {0}", m.levelFrom));
            Label num = hex.Q<Label>("num");
            r.Value.text = "+0 XP";
            Enter(seq, r, at);
            // position on the road in levels: whole part = level gained, fraction = the bar
            float p0 = Frac(m.intoFrom, m.needFrom), p1 = (m.levelTo - m.levelFrom) + Frac(m.intoTo, m.needTo);
            int xp = (int)(m.xpTo - m.xpFrom), shown = 0;
            float ms = 700f + 450f * (m.levelTo - m.levelFrom);
            Kit.SetBar(r.Bar, p0);
            seq.Run(ms, at + 150f, t =>
            {
                float p = Mathf.Lerp(p0, p1, t);
                int gained = Mathf.Min(m.levelTo - m.levelFrom, Mathf.FloorToInt(p));
                int level = m.levelFrom + gained;
                Kit.SetBar(r.Bar, t >= 1f ? Frac(m.intoTo, m.needTo) : p - gained);
                r.Value.text = Signed(Mathf.RoundToInt(xp * t)) + " XP";
                if (level != shown)
                {
                    bool up = shown != 0;
                    shown = level;
                    num.text = level.ToString();
                    r.Title.text = Loc.F("Səviyyə {0}", level);
                    if (up)
                    {
                        Flash(r.Card);
                        Tween.Pop(hex, 420f, 0f, 0.6f);
                        Haptics.Play(Haptics.Kind.Success);
                    }
                }
            }, Tween.EaseInOut, () =>
            {
                if (m.levelTo > m.levelFrom) { r.Title.text = Loc.F("Yeni səviyyə {0}!", m.levelTo); Celebrate.ConfettiBurst(40, 0.7f); }
            });
            seq.Final(() => { if (m.levelTo > m.levelFrom) r.Title.text = Loc.F("Yeni səviyyə {0}!", m.levelTo); });
        }

        static float Frac(int into, int need) { return need > 0 ? Mathf.Clamp01(into / (float)need) : 1f; }

        // ---------------------------------------------------------------- Club Pass tier

        static void PassRow(ScrollView rows, Seq seq, MomentInfo m, float at)
        {
            VisualElement hex = Kit.Hex(m.passFrom.ToString(), 26, m.passFrom > 0);
            Row r = MakeRow(rows, hex, Loc.F("Klub Pass · pillə {0}", m.passFrom));
            Label num = hex.Q<Label>("num");
            Enter(seq, r, at);
            int per = Mathf.Max(1, m.passPer);
            float p0 = m.passFrom + Frac(m.passIntoFrom, per), p1 = m.passTo + Frac(m.passIntoTo, per);
            if (m.passTo >= m.passLevels) p1 = m.passTo + 1f;   // the top tier shows a full bar
            int shown = m.passFrom;
            Kit.SetBar(r.Bar, p0 - m.passFrom);
            r.Value.text = Screens.Num(m.passIntoFrom) + " / " + Screens.Num(per);
            seq.Run(650f + 400f * (m.passTo - m.passFrom), at + 150f, t =>
            {
                float p = Mathf.Lerp(p0, p1, t);
                int tier = Mathf.Min(m.passTo, Mathf.FloorToInt(p));
                Kit.SetBar(r.Bar, t >= 1f ? (m.passTo >= m.passLevels ? 1f : Frac(m.passIntoTo, per)) : p - tier);
                int into = t >= 1f ? m.passIntoTo : Mathf.RoundToInt((p - tier) * per);
                r.Value.text = Screens.Num(into) + " / " + Screens.Num(per);
                if (tier != shown)
                {
                    shown = tier;
                    num.text = tier.ToString();
                    hex.style.backgroundImage = new StyleBackground(Kit.Art("hex"));
                    num.style.color = new Color(0.118f, 0.07f, 0.016f, 0.85f);
                    r.Title.text = Loc.F("Klub Pass · pillə {0}", tier);
                    Flash(r.Card);
                    Tween.Pop(hex, 420f, 0f, 0.6f);
                    Haptics.Play(Haptics.Kind.Success);
                }
            }, Tween.EaseInOut);
            seq.Final(() => { if (m.passTo > m.passFrom) r.Title.text = Loc.F("Klub Pass · yeni pillə {0}!", m.passTo); });
        }

        // ---------------------------------------------------------------- daily quests

        static void QuestRow(ScrollView rows, Seq seq, MomentQuestInfo q, float at)
        {
            var ring = new VisualElement { pickingMode = PickingMode.Ignore };
            ring.style.width = 20; ring.style.height = 20;
            Kit.Radius(ring, 10);
            bool wasDone = q.from >= q.target;
            Kit.Border(ring, 1.5f, wasDone ? Tokens.Emerald : Tokens.Hairline2);
            if (wasDone) ring.style.backgroundColor = Tokens.Emerald;
            Label tick = Kit.Text("✓", 12, Tokens.Ink, Kit.Inter(800), TextAnchor.MiddleCenter);
            Kit.Abs(tick, 0, 0, 17, 17);
            tick.style.display = wasDone ? DisplayStyle.Flex : DisplayStyle.None;
            ring.Add(tick);
            Row r = MakeRow(rows, ring, Loc.F(q.text ?? "", q.target), 42f, true, wasDone);
            r.Title.style.fontSize = 13;
            r.Title.style.top = 4; r.Title.style.height = 22;
            r.Right.style.height = 30;
            r.Value.style.fontSize = 13;
            r.Value.style.color = wasDone ? Tokens.Emerald : Tokens.Ivory2;
            float span = Mathf.Max(1, q.target);
            Kit.SetBar(r.Bar, q.from / span);
            r.Value.text = Screens.Num(q.from) + " / " + Screens.Num(q.target);
            bool moved = q.to > q.from;
            if (!moved) r.Card.style.opacity = 0f;
            seq.Run(Tokens.MotionBase, at, t => { r.Card.style.opacity = moved ? t : t * 0.6f; r.Card.style.translate = new Translate(0, (1f - t) * 10f); }, Tween.EaseOut,
                () => { if (moved) Haptics.Play(Haptics.Kind.Light); });
            if (!moved) return;
            seq.Run(450f + 60f * Mathf.Min(10, q.to - q.from), at + 120f, t =>
            {
                float v = Mathf.Lerp(q.from, q.to, t);
                Kit.SetBar(r.Bar, v / span);
                r.Value.text = Screens.Num(Mathf.RoundToInt(v)) + " / " + Screens.Num(q.target);
            }, Tween.EaseOut, () => { if (q.done) Haptics.Play(Haptics.Kind.Success); });
            if (!q.done) return;
            // finished by this match: the ring fills, the bar turns emerald and the reward shows
            seq.Run(Tokens.MotionSlow, at + 600f, t =>
            {
                ring.style.backgroundColor = new Color(Tokens.Emerald.r, Tokens.Emerald.g, Tokens.Emerald.b, t);
                Kit.Border(ring, 1.5f, Color.Lerp(Tokens.Hairline2, Tokens.Emerald, t));
                tick.style.display = t > 0.3f ? DisplayStyle.Flex : DisplayStyle.None;
                float s = Mathf.LerpUnclamped(0.6f, 1f, t);
                ring.style.scale = new Scale(new Vector3(s, s, 1f));
                if (t >= 1f && r.Right.childCount == 1)
                {
                    VisualElement fill = r.Bar.Q("fill");
                    if (fill != null) fill.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.055f, 0.42f, 0.29f), Tokens.Emerald));
                    r.Value.style.color = Tokens.Emerald;
                    // the emerald tick and bar already say it is done: with a reward to show, the reward alone fits beside the title
                    bool reward = q.chalk > 0 || q.xp > 0;
                    r.Value.text = reward ? "" : Loc.T("Hazırdır");
                    r.Value.style.display = reward ? DisplayStyle.None : DisplayStyle.Flex;
                    if (q.chalk > 0) r.Right.Add(Kit.Amount(q.chalk, 0, 13));
                    if (q.xp > 0) { r.Right.Add(Kit.Gap(8)); r.Right.Add(Kit.Text("+" + q.xp + " XP", 13, Tokens.GoldText, Kit.Inter(700))); }
                }
            }, Tween.Spring);
        }

        // ---------------------------------------------------------------- the equipped cue's mastery

        static void MasteryRow(ScrollView rows, Seq seq, MomentInfo m, float at)
        {
            CatalogEntry cue = Catalog.Get(m.cue);
            VisualElement hex = Kit.Hex(m.cueLevelFrom.ToString(), 26, m.cueLevelFrom > 0);
            Row r = MakeRow(rows, hex, Loc.T("Kiy ustalığı") + (cue != null ? " · " + Loc.T(cue.name) : ""));
            Label num = hex.Q<Label>("num");
            Enter(seq, r, at);
            int[] levels = Prog.MasteryLevels;
            int Floor(int level) { return level <= 0 || levels.Length == 0 ? 0 : levels[Mathf.Min(level, levels.Length) - 1]; }
            int Ceil(int level) { return level < levels.Length ? levels[level] : 0; }
            float Fill(float wins, int level)
            {
                int lo = Floor(level), hi = Ceil(level);
                return hi <= lo ? 1f : Mathf.Clamp01((wins - lo) / (hi - lo));
            }
            string Text(int wins, int level) { int hi = Ceil(level); return hi > 0 ? Screens.Num(wins) + " / " + Screens.Num(hi) : Loc.T("Maks."); }
            Kit.SetBar(r.Bar, Fill(m.cueWinsFrom, m.cueLevelFrom));
            r.Value.text = Text(m.cueWinsFrom, m.cueLevelFrom);
            if (m.cueWinsTo == m.cueWinsFrom) return;
            seq.Run(600f, at + 150f, t =>
            {
                float w = Mathf.Lerp(m.cueWinsFrom, m.cueWinsTo, t);
                bool up = t >= 1f && m.cueLevelTo > m.cueLevelFrom;
                int level = up ? m.cueLevelTo : m.cueLevelFrom;
                Kit.SetBar(r.Bar, up ? Fill(m.cueWinsTo, m.cueLevelTo) : Fill(Mathf.Min(w, Ceil(m.cueLevelFrom) > 0 ? Ceil(m.cueLevelFrom) : w), m.cueLevelFrom));
                r.Value.text = Text(Mathf.RoundToInt(w), level);
                if (up && num.text != level.ToString())
                {
                    num.text = level.ToString();
                    hex.style.backgroundImage = new StyleBackground(Kit.Art("hex"));
                    num.style.color = new Color(0.118f, 0.07f, 0.016f, 0.85f);
                    r.Title.text = Loc.F("Kiy ustalığı: səviyyə {0}", level);
                    Flash(r.Card);
                    Tween.Pop(hex, 420f, 0f, 0.6f);
                    if (m.cueChalk > 0) { r.Right.Add(Kit.Gap(8)); r.Right.Add(Kit.Amount(m.cueChalk, 0, 13)); }
                }
            }, Tween.EaseOut, () => { if (m.cueLevelTo > m.cueLevelFrom) Haptics.Play(Haptics.Kind.Success); });
        }

        // ---------------------------------------------------------------- rating and league

        static void RatingRow(ScrollView rows, Seq seq, MomentInfo m, float at)
        {
            int delta = m.ratingTo - m.ratingFrom;
            bool eight = m.game == "8ball" || string.IsNullOrEmpty(m.game);
            // the league follows 8-ball (MatchGame.EndOnline); another game shows its own rating only
            LeagueEntry nextFrom, from = Catalog.League(m.ratingFrom, out nextFrom);
            LeagueEntry nextTo, to = Catalog.League(m.ratingTo, out nextTo);
            VisualElement gem = eight && from != null ? Kit.Gem(Array.IndexOf(Catalog.Leagues, from), 26) : Kit.Hex("", 26, false);
            gem.style.height = 30;
            string title = eight && from != null ? Loc.T(from.name) + " " + from.roman + " · " + Loc.F("{0} xal", Screens.Num(m.ratingFrom))
                : Prog.GameName(m.game) + " · " + Loc.F("{0} xal", Screens.Num(m.ratingFrom));
            Row r = MakeRow(rows, gem, title, 52f, eight);
            r.Value.style.color = delta < 0 ? Tokens.Ruby : Tokens.GoldText;
            r.Value.text = delta == 0 ? "±0" : "";
            Enter(seq, r, at);
            float Pos(float rating)
            {
                LeagueEntry n, l = Catalog.League(Mathf.RoundToInt(rating), out n);
                return l == null || n == null ? 1f : Mathf.Clamp01((rating - l.from) / Mathf.Max(1f, n.from - l.from));
            }
            if (r.Bar != null) Kit.SetBar(r.Bar, Pos(m.ratingFrom));
            if (delta == 0) return;
            LeagueEntry shown = from;
            seq.Run(700f, at + 150f, t =>
            {
                float rating = Mathf.Lerp(m.ratingFrom, m.ratingTo, t);
                int now = Mathf.RoundToInt(rating);
                r.Value.text = Signed(Mathf.RoundToInt(delta * t));
                if (!eight) { r.Title.text = Prog.GameName(m.game) + " · " + Loc.F("{0} xal", Screens.Num(now)); return; }
                LeagueEntry n, l = Catalog.League(now, out n);
                if (r.Bar != null) Kit.SetBar(r.Bar, Pos(rating));
                if (l != null) r.Title.text = Loc.T(l.name) + " " + l.roman + " · " + Loc.F("{0} xal", Screens.Num(now));
                if (l != shown && l != null)
                {
                    bool up = shown == null || l.from > shown.from;
                    shown = l;
                    gem.style.backgroundImage = Kit.Gem(Array.IndexOf(Catalog.Leagues, l), 26).style.backgroundImage;
                    Tween.Pop(gem, 520f, 0f, 0.5f);
                    if (up) { Flash(r.Card); Haptics.Play(Haptics.Kind.Success); }
                }
            }, Tween.EaseOut, () =>
            {
                if (eight && to != null && from != null && to != from && m.ratingTo > m.ratingFrom)
                    r.Title.text = Loc.F("Yeni liqa: {0}!", Loc.T(to.name) + " " + to.roman);
            });
        }

        // ---------------------------------------------------------------- the win streak and its multiplier

        static void StreakRow(ScrollView rows, Seq seq, MomentInfo m, float at)
        {
            var pill = new VisualElement { pickingMode = PickingMode.Ignore };
            pill.style.width = 30; pill.style.height = 30;
            Kit.Radius(pill, 15);
            bool hot = m.multTo > 1f;
            pill.style.backgroundImage = new StyleBackground(hot ? Kit.Gradient(new Color(0.86f, 0.33f, 0.16f), Tokens.Amber, true) : Kit.Gradient(Tokens.Surface3, Tokens.Surface3));
            Label flame = Kit.Text(m.streakTo > 0 ? m.streakTo.ToString() : "0", 12, hot ? new Color(0.14f, 0.06f, 0.01f) : Tokens.Ivory2, Kit.Inter(800), TextAnchor.MiddleCenter);
            Kit.Abs(flame, 0, 0, 30, 30);
            pill.Add(flame);
            bool broke = m.streakTo == 0 && m.streakFrom > 0;
            Row r = MakeRow(rows, pill, broke ? Loc.F("Seriya qırıldı ({0} dalbadal idi)", m.streakFrom) : Loc.F("Seriya · {0} dalbadal", m.streakFrom), 44f, false);
            r.Value.style.color = hot ? Tokens.Amber : Tokens.TextMuted;
            r.Value.text = Mult(m.multFrom);
            Enter(seq, r, at);
            seq.Run(500f, at + 150f, t =>
            {
                int s = Mathf.RoundToInt(Mathf.Lerp(m.streakFrom, m.streakTo, t));
                flame.text = s.ToString();
                if (!broke) r.Title.text = Loc.F("Seriya · {0} dalbadal", s);
                r.Value.text = t >= 1f ? Mult(m.multTo) : Mult(m.multFrom);
            }, Tween.EaseOut, () => { if (m.multTo > m.multFrom) { Tween.Pop(pill, 520f, 0f, 0.5f); Haptics.Play(Haptics.Kind.Success); } });
        }

        static string Mult(float x) { return "×" + x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }

        // ---------------------------------------------------------------- the currency, counted up last

        static void CurrencyRow(ScrollView rows, Seq seq, MomentInfo m, float at)
        {
            Row r = MakeRow(rows, Kit.Icon("chalk", 26), Loc.T("Qazanc"), 52f, false);
            r.Card.style.backgroundColor = new Color(0.89f, 0.74f, 0.42f, 0.10f);
            Kit.Border(r.Card, 1f, new Color(0.89f, 0.74f, 0.42f, 0.35f));
            r.Right.Clear();
            Label chalk = null, gold = null;
            if (m.gold > 0)
            {
                r.Right.Add(Kit.Icon("coin", 20)); r.Right.Add(Kit.Gap(5));
                gold = Kit.Text("0", 18, Tokens.Ivory, Kit.Inter(800)); r.Right.Add(gold);
            }
            if (m.gold > 0 && m.chalk > 0) r.Right.Add(Kit.Gap(12));
            if (m.chalk > 0)
            {
                r.Right.Add(Kit.Icon("chalk", 19)); r.Right.Add(Kit.Gap(5));
                chalk = Kit.Text("0", 18, Tokens.Ivory, Kit.Inter(800)); r.Right.Add(chalk);
            }
            Enter(seq, r, at);
            seq.Run(900f, at + 150f, t =>
            {
                if (chalk != null) chalk.text = "+" + Screens.Num(Mathf.RoundToInt(m.chalk * t));
                if (gold != null) gold.text = "+" + Screens.Num(Mathf.RoundToInt(m.gold * t));
            }, Tween.EaseOut, () => { Tween.Pop(r.Right, 420f, 0f, 0.8f); Haptics.Play(Haptics.Kind.Medium); });
        }

        /// <summary>A warm flash over a card (a level, a tier, a league reached).</summary>
        static void Flash(VisualElement card)
        {
            Tween.Run(700f, t => card.style.backgroundColor = Color.Lerp(new Color(0.89f, 0.74f, 0.42f, 0.35f), Tokens.Surface2, t), Tween.EaseOut);
        }

        // ================================================================ a skippable sequence

        /// <summary>
        /// The moment's animations: each one remembers its step so a tap can cancel what is still waiting or running
        /// and show the end state at once (step(1), in the order they were planned). Haptics and confetti of skipped
        /// steps do not fire; final touches registered with <see cref="Final"/> do.
        /// </summary>
        sealed class Seq
        {
            sealed class Job { public object Owner; public Action<float> Step; public bool Over; }
            readonly List<Job> _jobs = new List<Job>();
            readonly List<Action> _finals = new List<Action>();
            bool _skipped;
            public Action Skipped;

            public void Run(float ms, float delay, Action<float> step, Func<float, float> ease = null, Action done = null)
            {
                var j = new Job { Owner = new object(), Step = step };
                _jobs.Add(j);
                Tween.Run(ms, step, ease ?? Tween.EaseOut, delay, () => { j.Over = true; if (!_skipped && done != null) done(); }, j.Owner);
            }

            public void Final(Action a) { _finals.Add(a); }

            /// <summary>The end state's last touches (titles such as "Yeni səviyyə 12!"), once.</summary>
            public void RunFinals()
            {
                foreach (Action a in _finals) a();
                _finals.Clear();
            }

            public void Skip()
            {
                if (_skipped) return;
                _skipped = true;
                bool any = false;
                foreach (Job j in _jobs)
                {
                    if (j.Over) continue;
                    any = true;
                    Tween.Cancel(j.Owner);
                    try { j.Step(1f); } catch (Exception e) { Debug.LogException(e); }
                }
                if (any) Haptics.Play(Haptics.Kind.Light);
                if (Skipped != null) Skipped();
            }
        }
    }
}
