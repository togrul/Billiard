using System;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Həftənin zərbəsi on the Günün zərbəsi screen: the same layout, goal and table (DailyShot with the week's puzzle),
    /// then the week's own words: the days left, my tries (no limit), what a solver gets, and a strip under the table
    /// with the leaderboard, the share of players who solved it and, once solved, sharing. On the daily screen the same
    /// strip is the way into the week's contest.
    /// </summary>
    public static partial class Screens
    {
        const float WsStripTop = 697f, WsStripH = 24f;

        static readonly string[] MonthsShort = { "yan", "fev", "mar", "apr", "may", "iyn", "iyl", "avq", "sen", "okt", "noy", "dek" };

        /// <summary>"23–29 noy": the week's days (the Monday the server sent and the Sunday after it).</summary>
        public static string WeekRange(string week)
        {
            DateTime monday;
            if (!DateTime.TryParseExact(week ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out monday)) return "";
            DateTime sunday = monday.AddDays(6);
            string Month(DateTime d) { return Loc.Lang == "az" ? MonthsShort[d.Month - 1] : d.ToString("MMM", new System.Globalization.CultureInfo(Loc.Lang == "tr" ? "tr-TR" : Loc.Lang == "ru" ? "ru-RU" : "en-GB")); }
            return monday.Month == sunday.Month ? monday.Day + "–" + sunday.Day + " " + Month(sunday) : monday.Day + " " + Month(monday) + " – " + sunday.Day + " " + Month(sunday);
        }

        /// <summary>"2 gün 4 saat qalıb" / "5 saat qalıb" / "40 dəq qalıb".</summary>
        public static string WeekLeft(int seconds)
        {
            int d = seconds / 86400, h = seconds / 3600 % 24, m = seconds / 60 % 60;
            if (d > 0) return Loc.F("{0} gün {1} saat qalıb", d, h);
            if (h > 0) return Loc.F("{0} saat qalıb", h);
            return Loc.F("{0} dəq qalıb", Mathf.Max(1, m));
        }

        /// <summary>The weekly contest on the daily screen. <paramref name="board"/> opens the leaderboard, <paramref name="share"/> shares a solve.</summary>
        public static void WeeklyShot(DesignView v, double now, Action board, Action share)
        {
            WeeklyShotInfo w = Weekly.Info;
            DailyShotInfo d = Weekly.AsPuzzle() ?? new DailyShotInfo { weekly = true };
            DailyShot(v, null, d);
            v.Show(9, false);   // no streak: one puzzle a week
            if (w == null) { WsStrip(v, null); return; }

            v.SetText("№ 214 · 28 NOYABR", (WeekRange(w.week) + " · " + WeekLeft(Weekly.SecondsLeft(now))).ToLocaleUpper());
            v.SetText("Cəhd", w.solved ? Loc.F("{0} cəhddə həll etdin", w.solveAttempts) : Loc.F("Cəhd: {0} · limitsiz", w.attempts));
            Label tries = v.Text("Cəhd");
            if (tries != null) { tries.style.width = 220; tries.style.whiteSpace = WhiteSpace.NoWrap; }
            v.SetText("+150", "+" + Num(w.solverChalk));
            v.SetText("×1.6", "");
            v.SetText("Zərbəni qur", w.solved ? Loc.T("Həll olundu · Liderlər") : Loc.T("Zərbəni qur"));
            Label bl = v.Text("Zərbəni qur");
            if (bl != null && bl.parent != null) bl.parent.style.opacity = 1f;

            // under the table: leaderboard (with my place), how many solved it, share once solved
            VisualElement strip = WsStrip(v, null);
            if (strip == null) return;
            float x = 0f;
            string lead = w.solved && w.rank > 0 ? Loc.T("Liderlər") + " · " + Pages.Place(w.rank) : Loc.T("Liderlər");
            x += WsChip(strip, x, lead, true, board) + 6f;
            x += WsChip(strip, x, Loc.F("{0}% həll edib", w.Percent) + " · " + Loc.F("{0} oyunçu", Num(w.players)), false, board) + 6f;
            if (w.solved && share != null) WsChip(strip, x, Loc.T("Paylaş") + " ↗", true, share);
        }

        /// <summary>On the daily screen: the week's contest in one line, a tap opens it.</summary>
        public static void WeeklyEntry(DesignView v, Action open)
        {
            WeeklyShotInfo w = Weekly.Info;
            VisualElement strip = WsStrip(v, w == null ? null : open);
            if (strip == null || w == null) return;
            string text = "★ " + Loc.T("Həftənin zərbəsi") + " · " + Prog.GameName(w.game) + " · "
                + (w.solved ? Pages.Place(w.rank) : Loc.F("{0}% həll edib", w.Percent)) + "  ›";
            WsChip(strip, 0, text, true, open, 390f - 2f * Tokens.SpaceScreenX);
        }

        /// <summary>The strip's row under the table, emptied (and hidden when there is nothing to put in it).</summary>
        static VisualElement WsStrip(DesignView v, Action any)
        {
            VisualElement root = v.Node(0);
            if (root == null) return null;
            VisualElement row = root.Q("wshot-strip");
            if (row == null)
            {
                row = new VisualElement { name = "wshot-strip", pickingMode = PickingMode.Ignore };
                Kit.Abs(row, Tokens.SpaceScreenX, WsStripTop, 390f - 2f * Tokens.SpaceScreenX, WsStripH);
                root.Add(row);
            }
            row.Clear();
            row.style.display = Weekly.Info != null ? DisplayStyle.Flex : DisplayStyle.None;
            return row;
        }

        /// <summary>A small pill in the strip; returns its width.</summary>
        static float WsChip(VisualElement strip, float x, string text, bool gold, Action tap, float width = -1f)
        {
            float w = width > 0 ? width : Mathf.Clamp(text.Length * 6.4f + 22f, 60f, 200f);
            var chip = new VisualElement();
            Kit.Abs(chip, x, 0, w, WsStripH);
            Kit.Radius(chip, WsStripH / 2f);
            chip.style.backgroundColor = gold ? new Color(0.89f, 0.74f, 0.42f, 0.14f) : new Color(1f, 1f, 1f, 0.05f);
            Kit.Border(chip, 1f, gold ? new Color(0.89f, 0.74f, 0.42f, 0.55f) : new Color(1f, 1f, 1f, 0.1f));
            Label l = Kit.Text(text, 11f, gold ? Tokens.GoldText : Tokens.Ivory2, Kit.Inter(700), TextAnchor.MiddleCenter);
            l.pickingMode = PickingMode.Ignore;
            l.style.overflow = Overflow.Hidden;
            l.style.textOverflow = TextOverflow.Ellipsis;
            Kit.Abs(l, 8, 0, w - 16, WsStripH);
            chip.Add(l);
            if (tap != null) Kit.Tap(chip, tap);
            strip.Add(chip);
            return w;
        }

        /// <summary>Turnirlər's live card when nothing is live: the week's contest (true when it drew it).</summary>
        public static bool WeeklyCard(DesignView v)
        {
            WeeklyShotInfo w = Weekly.Info;
            if (w == null) return false;
            v.SetText("Canlı · Bakı kuboku finalı", Loc.T("Həftənin zərbəsi") + " · " + Prog.GameName(w.game));
            string sub = w.solved
                ? Loc.F("{0} cəhddə həll etdin", w.solveAttempts) + " · " + Pages.Place(w.rank)
                : (w.attempts > 0 ? Loc.F("Cəhd: {0}", w.attempts) + " · " : "") + Loc.F("{0}% həll edib", w.Percent);
            v.SetText("Rauf_8ball – Elvin.cue · 1 240 izləyici", sub);
            return true;
        }
    }
}
