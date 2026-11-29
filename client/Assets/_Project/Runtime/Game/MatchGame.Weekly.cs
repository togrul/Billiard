using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// Həftənin zərbəsi (server WeeklyShots): one hard puzzle a week, played like the daily one on the Günün zərbəsi
    /// screen and the 3D table (PlayPuzzle with Weekly.AsPuzzle), every try sent to the server as "wshot_try" and judged
    /// there; tries have no limit. Opened from Turnirlər's card or the daily screen's strip; the leaderboard is WeeklyPage;
    /// a solve can be shared with the share card and the phone's share sheet.
    /// </summary>
    public sealed partial class MatchGame
    {
        double _wshotAsked = -100;
        bool _wshotJustSolved;

        /// <summary>Asks for the week's state: when a screen that shows it opens (at most every few seconds), or right away.</summary>
        void AskWeekly(bool now)
        {
            if (_net.Status != GameClient.Link.Online) return;
            if (!now && Weekly.Info != null && GameClient.Now - _wshotAsked < 5) return;
            _wshotAsked = GameClient.Now;
            _net.Send(new Msg { t = "wshot" });
        }

        /// <summary>The daily screen in weekly mode.</summary>
        void OpenWeekly()
        {
            Weekly.Mode = true;
            if (_ui.IsOn("GununZerbesi")) Fill(_ui.Current);
            else _ui.Show("GununZerbesi");
            AskWeekly(true);
        }

        /// <summary>The daily screen's fill when it shows the week's puzzle (false: it is the daily one).</summary>
        bool FillWeekly(Kiy.Design.DesignView v)
        {
            if (!Weekly.Mode) return false;
            Screens.WeeklyShot(v, GameClient.Now, OpenWeeklyBoard, ShareWeekly);
            AskWeekly(false);
            return true;
        }

        void OpenWeeklyBoard()
        {
            if (!Online()) return;
            WeeklyPage.Open(_ui, m => _net.Send(m), () => GameClient.Now, () => { _ui.Pop(); WeeklyButton(); }, ShareWeekly);
        }

        /// <summary>"Zərbəni qur" in weekly mode: the shot, or the leaderboard once solved.</summary>
        void WeeklyButton()
        {
            WeeklyShotInfo w = Weekly.Info;
            if (w == null) { AskWeekly(true); return; }
            if (w.solved) { OpenWeeklyBoard(); return; }
            if (!Online()) return;   // the server plays and counts every try
            DailyShotInfo d = Weekly.AsPuzzle();
            if (d == null || d.px.Length == 0) { AskWeekly(true); return; }
            PlayPuzzle(d);
        }

        void OnWeekly(Msg m)
        {
            if (string.IsNullOrEmpty(m.data)) return;
            if (m.t == "wshot_lb")
            {
                Weekly.SetBoard(JsonUtility.FromJson<WeeklyBoard>(m.data));
                return;
            }
            WeeklyShotInfo info = JsonUtility.FromJson<WeeklyShotInfo>(m.data);
            Weekly.Set(info, GameClient.Now);
            if (_puzzle != null && _puzzle.weekly && !string.IsNullOrEmpty(info.result)) WeeklyResult();
            else if (_ui.IsOn("GununZerbesi")) Fill(_ui.Current);
            else if (_ui.IsOn("Turnirler")) Screens.Tournaments(_ui.Current);   // only the cards: a full fill asks the server again
        }

        /// <summary>The server's verdict on a weekly try, then back to the week's screen.</summary>
        void WeeklyResult()
        {
            WeeklyShotInfo w = Weekly.Info;
            switch (w.result)
            {
                case "solved":
                    Haptics.Play(Haptics.Kind.Success);
                    _hud.SetStatus(Loc.T("Həftənin zərbəsi həll olundu!"));
                    _hud.Toast(Loc.F("{0} cəhddə həll etdin", w.solveAttempts) + " · " + Pages.Place(w.rank));
                    _wshotJustSolved = true;
                    break;
                case "missed":
                    _hud.SetStatus(Loc.T("Alınmadı"));
                    _hud.Toast(Loc.F("Cəhd: {0} · yenə cəhd et", w.attempts));
                    break;
                default:
                    _hud.Toast(Loc.T("Bu həftənin zərbəsini artıq həll etmisən"));
                    break;
            }
            LeavePuzzle(2.2f);
            if (_wshotJustSolved)
                _ui.Layer.schedule.Execute(() =>
                {
                    if (!_wshotJustSolved) return;
                    _wshotJustSolved = false;
                    _ui.Toast(Loc.T("Həll etdin! Paylaş, dostların da sınasın"), Notice.Kind.Info, 3f);
                }).StartingIn(2600);
        }

        /// <summary>A solve on the share sheet: the share card (the table as the solving shot left it) and a line of text.</summary>
        void ShareWeekly()
        {
            WeeklyShotInfo w = Weekly.Info;
            if (w == null || !w.solved) return;
            Track("share", "kind=weekly&game=" + w.game);
            string text = Loc.F("Həftənin zərbəsini {0} cəhddə həll etdim ({1}). Sən neçəyə vurarsan? Kiy", w.solveAttempts, Pages.Place(w.rank));
            var card = new ShareCard.Info
            {
                Won = true, Me = Me.Name, Game = w.game, Title = Loc.T("Həftənin zərbəsi"),
                Stats = new[] { w.solveAttempts.ToString(), Loc.T("CƏHD"), w.rank > 0 ? w.rank.ToString() : "—", Loc.T("YER"), w.Percent + "%", Loc.T("HƏLL EDİB") },
            };
            if (NativeShare.SupportsImage)
            {
                if (_cardBusy) return;
                _cardBusy = true;
                StartCoroutine(ShareCard.Render(card, _tableRt, path =>
                {
                    _cardBusy = false;
                    if (!NativeShare.Share(text, null, text, path)) _ui.Toast(Loc.T("Mətn kopyalandı: dostuna göndər"), Notice.Kind.Info, 3f);
                }));
                return;
            }
            if (!NativeShare.Share(text, null, text)) _ui.Toast(Loc.T("Mətn kopyalandı: dostuna göndər"), Notice.Kind.Info, 3f);
        }
    }
}
