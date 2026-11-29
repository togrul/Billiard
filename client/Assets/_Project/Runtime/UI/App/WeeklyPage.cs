using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Həftənin zərbəsi's leaderboard, built in the design's style (Kit): my week (tries, place, the share of players who
    /// solved it, what the close pays), Hamı / Ölkə / Dostlar like the league table, the solvers by fewest tries then
    /// earliest solve, and the most watched shared stroke of the week (the former "shot of the week", tap to watch).
    /// </summary>
    public static class WeeklyPage
    {
        static UiApp _ui;
        static Action<Msg> _send;
        static Func<double> _now;
        static Action _play, _share;

        static readonly string[][] Scopes = { new[] { "global", "Hamı" }, new[] { "country", "Ölkə" }, new[] { "friends", "Dostlar" } };

        /// <param name="play">opens the puzzle (the Günün zərbəsi screen in weekly mode)</param>
        /// <param name="share">shares a solve (share card + NativeShare)</param>
        public static void Open(UiApp ui, Action<Msg> send, Func<double> now, Action play, Action share)
        {
            _ui = ui; _send = send; _now = now; _play = play; _share = share;
            ScrollView body;
            WeeklyShotInfo w0 = Weekly.Info;
            VisualElement page = Kit.Page(w0 != null ? Screens.WeekRange(w0.week) : Loc.T("Hər həftə yeni"), Loc.T("Həftənin"), Loc.T("zərbəsi"), () => _ui.Pop(), out body);
            Action fill = () => { if (page.panel != null || body.childCount == 0) Fill(body); };
            Weekly.Changed += fill;
            page.RegisterCallback<DetachFromPanelEvent>(_ => Weekly.Changed -= fill);
            Fill(body);
            _ui.Push(page);
            _send(new Msg { t = "wshot" });
            _send(new Msg { t = "wshot_lb", code = Weekly.Scope });
            _send(new Msg { t = "shot_week" });
        }

        static void Fill(ScrollView body)
        {
            body.Clear();
            WeeklyShotInfo w = Weekly.Info;
            if (w == null)
            {
                body.Add(Kit.Text(Loc.T("Yüklənir…"), 14, Tokens.TextMuted, Kit.Inter(600)));
                return;
            }
            body.Add(Summary(w));

            // Hamı / Ölkə / Dostlar
            var tabs = Kit.Row();
            tabs.style.marginTop = 22; tabs.style.marginBottom = 6;
            foreach (string[] s in Scopes)
            {
                string scope = s[0];
                tabs.Add(Tab(Loc.T(s[1]), scope == Weekly.Scope, () =>
                {
                    Weekly.Scope = scope;
                    _send(new Msg { t = "wshot_lb", code = scope });
                    Fill(body);
                }));
            }
            body.Add(tabs);

            WeeklyBoard b = Weekly.Board;
            if (b == null || b.scope != Weekly.Scope)
                body.Add(Muted(Loc.T("Yüklənir…")));
            else if (b.top == null || b.top.Length == 0)
                body.Add(Muted(Loc.T("Hələ heç kim həll etməyib. İlk sən ol!")));
            else
            {
                if (b.players > 0) body.Add(Muted(Loc.F("{0} oyunçudan {1} həll edib", Screens.Num(b.players), Screens.Num(b.solvers))));
                int i = 0;
                foreach (WeeklyRow r in b.top) body.Add(Row(r, i++));
                if (b.myRank > b.top.Length) body.Add(Muted(Loc.F("Sənin yerin: {0}", Pages.Place(b.myRank))));
            }

            // the week's most watched shared stroke (Turnirlər showed it before the contest)
            WatchInfo shot = Prog.ShotWeek;
            if (shot != null)
            {
                VisualElement card = Kit.Card();
                card.style.height = 64; card.style.marginTop = 24;
                Label k = Kit.Caps("◆  " + Loc.T("Ən çox baxılan zərbə"), Tokens.GoldText, 10f);
                Kit.Abs(k, 18, 12);
                card.Add(k);
                Label t = Kit.Text(shot.name + " · " + Prog.GameName(shot.game) + " · " + Loc.F("{0} baxış", shot.views), 14, Tokens.Ivory, Kit.Inter(700));
                Kit.Abs(t, 18, 32);
                card.Add(t);
                Label go = Kit.Text("▶", 16, Tokens.Gold, Kit.Inter(700));
                Kit.Abs(go, 316, 22);
                card.Add(go);
                string id = shot.id;
                Kit.Tap(card, () => _send(new Msg { t = "watch", code = id }));
                body.Add(card);
            }
        }

        static VisualElement Summary(WeeklyShotInfo w)
        {
            VisualElement card = Kit.Card(w.solved);
            card.style.height = 150; card.style.marginTop = 6;
            Label game = Kit.Caps("◆  " + Prog.GameName(w.game) + " · " + Screens.WeekLeft(Weekly.SecondsLeft(_now())), Tokens.GoldText, 10f);
            Kit.Abs(game, 18, 14);
            card.Add(game);
            string mine = w.solved ? Loc.F("{0} cəhddə həll etdin", w.solveAttempts) + " · " + Pages.Place(w.rank)
                : w.attempts > 0 ? Loc.F("Cəhd: {0} · hələ həll olunmayıb", w.attempts) : Loc.T("Hələ cəhd etməmisən");
            Label me = Kit.Text(mine, 17, w.solved ? Tokens.GoldHi : Tokens.Ivory, Kit.Inter(800));
            Kit.Abs(me, 18, 34);
            card.Add(me);
            Label rate = Kit.Text(Loc.F("{0}% həll edib", w.Percent) + " · " + Loc.F("{0} oyunçu", Screens.Num(w.players)), 12, Tokens.Ivory2, Kit.Inter(600));
            Kit.Abs(rate, 18, 60);
            card.Add(rate);
            VisualElement bar = Kit.Bar((float)w.solveRate, 5f, true);
            Kit.Abs(bar, 18, 80, 200);
            card.Add(bar);
            string prize = w.topPrizes > 0 ? Loc.F("Hər həll edənə +{0} Təbaşir · ilk {1} yerə kubok", Screens.Num(w.solverChalk), w.topPrizes)
                : Loc.F("Hər həll edənə +{0} Təbaşir", Screens.Num(w.solverChalk));
            Label pz = Kit.Text(prize, 11, Tokens.TextMuted, Kit.Inter(600));
            Kit.Abs(pz, 18, 94);
            card.Add(pz);
            VisualElement act = w.solved
                ? Kit.Button(Loc.T("Paylaş"), "line", () => { if (_share != null) _share(); }, 34)
                : Kit.Button(Loc.T("Zərbəni qur"), "gold", () => { if (_play != null) _play(); }, 34);
            Kit.Abs(act, 18, 110, 150);
            card.Add(act);
            return card;
        }

        static VisualElement Row(WeeklyRow r, int index)
        {
            var row = Kit.Row();
            row.style.height = 48; row.style.marginTop = 6;
            row.style.paddingLeft = 12; row.style.paddingRight = 14;
            Kit.Radius(row, 14);
            row.style.backgroundColor = r.me ? new Color(0.89f, 0.74f, 0.42f, 0.14f) : Tokens.Surface2;
            Kit.Border(row, 1f, r.me ? new Color(0.89f, 0.74f, 0.42f, 0.6f) : Tokens.Hairline2);
            Label n = Kit.Text(r.rank.ToString(), 14, r.rank <= 3 ? Tokens.Gold : Tokens.TextMuted, Kit.Inter(800), TextAnchor.MiddleCenter);
            n.style.width = 28;
            row.Add(n);
            Faces.Set(r.name, r.avatar, r.frame);
            VisualElement av = Kit.Avatar(r.name, 30, Kit.ColorFor(r.name), r.me, r.avatar);
            av.style.marginLeft = 6; av.style.marginRight = 10;
            row.Add(av);
            Label name = Kit.Text(r.name ?? "", 14, r.me ? Tokens.GoldText : Tokens.Ivory, Kit.Inter(r.me ? 800 : 600));
            name.style.flexGrow = 1; name.style.overflow = Overflow.Hidden; name.style.textOverflow = TextOverflow.Ellipsis;
            row.Add(name);
            row.Add(Kit.Text(Loc.F("{0} cəhd", r.attempts), 13, Tokens.Ivory2, Kit.Inter(700), TextAnchor.MiddleRight));
            if (!string.IsNullOrEmpty(r.handle)) Screens.TapVisit(row, r.handle, r.me);
            Tween.FadeIn(row, 200, 25 * Mathf.Min(index, 12));
            return row;
        }

        static VisualElement Tab(string text, bool on, Action tap)
        {
            var chip = new VisualElement();
            chip.style.height = 32; chip.style.paddingLeft = 14; chip.style.paddingRight = 14; chip.style.marginRight = 8;
            chip.style.justifyContent = Justify.Center;
            Kit.Radius(chip, 16);
            if (on) chip.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.99f, 0.91f, 0.71f), new Color(0.85f, 0.66f, 0.31f), true));
            else { chip.style.backgroundColor = Tokens.Surface2; Kit.Border(chip, 1, Tokens.Hairline2); }
            chip.Add(Kit.Text(text, 13, on ? new Color(0.14f, 0.09f, 0.02f) : Tokens.Ivory2, Kit.Inter(700)));
            if (!on) Kit.Tap(chip, tap);
            return chip;
        }

        static Label Muted(string text)
        {
            Label l = Kit.Text(text, 12, Tokens.TextMuted, Kit.Inter(600));
            l.style.marginTop = 10;
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }
    }
}
