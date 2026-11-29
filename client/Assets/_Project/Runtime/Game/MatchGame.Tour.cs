using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// "Bakı turu" matches: practice-style matches on the phone against a named master. Next to the animated table runs a
    /// <see cref="TourMatch"/> started from the same seed: it chooses the master's strokes, keeps the player's, counts
    /// visits and fouls for the stars, and its stroke list is what a win claims (the server plays it again from the seed).
    /// The phone's own table and the shadow are checked against each other after every stroke.
    /// </summary>
    public sealed partial class MatchGame
    {
        TourMatch _tour;          // the match being played (null: not a tour match)
        TourMaster _tourLast;     // the master of the last tour match (a rematch plays them again)
        bool _tourBroken;         // the shadow and the table parted: the match cannot be claimed
        string _tourSent;         // the key of the claim waiting for the server's answer
        bool _tourClaimable;      // the match is played from a seed the server issued (else its win counts only on this phone)

        /// <summary>Starts a tour match against a master.</summary>
        void StartTour(TourMaster master)
        {
            _ui.Pop(true);
            _tourLast = master;
            UseGame(master.Game);
            _mode = Mode.Practice;
            _lastWasPractice = false;
            _you = TourMatch.PlayerSeat;
            _rules = Games.NewRules(_game);
            // the server chooses the rack: its seed for this master (issued with the tour state, kept for offline play)
            string key = TourProgress.SeedFor(master.Id);
            ulong seed = 0;
            _tourClaimable = key != null && ulong.TryParse(key, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out seed) && seed != 0;
            if (!_tourClaimable)
            {
                seed = NewTourSeed();   // no seed from the server yet: played, but not claimed
                if (_net.Status == GameClient.Link.Online) _net.Send(new Msg { t = "tour_seed", code = master.Id });
            }
            _tour = new TourMatch(master, seed);
            _tourBroken = false;
            _rng = new Rng(seed);   // not used by the master: its moves come from the shadow match
            ResetBalls(_tour.RackSeed);
            ApplyMyLooks();
            _looks.Table(TourPage.VenueTable(master.Venue));   // the venue's own table, whatever the player wears
            _myCue = Me.Equipped("cue");
            _oppCue = Catalog.DefaultFor("cue");
            SetSeatLooks(new Dictionary<string, string>(Me.Loadout), new Dictionary<string, string>());
            EnterMatch(Loc.T(master.Name));
            BeginTurn();
            TourVenue venue = TourCatalog.Venue(master.Venue);
            _hud.Toast(Loc.T(venue.City) + " · " + Loc.T(venue.Club) + " · " + Loc.T(TourPage.GameName(master.Game)));
        }

        static ulong NewTourSeed()
        {
            ulong s = (ulong)System.DateTime.UtcNow.Ticks * 6364136223846793005UL;
            s ^= (ulong)(uint)Random.Range(int.MinValue, int.MaxValue) << 17;
            s ^= (ulong)SystemInfo.deviceUniqueIdentifier.GetHashCode();
            return s == 0 ? 1UL : s;
        }

        /// <summary>The master's move, from the shadow match.</summary>
        BotDecision TourDecide()
        {
            if (!_tourBroken && _tour.MasterToPlay) return _tour.DecideMaster();
            // the shadow went its own way: the master still plays, in its style, on the table as shown
            return Bot.Choose(_spec, _p, _balls, _rules, _tour.Master.Style, ref _rng);
        }

        /// <summary>A stroke has rolled out on the table (before the rules see it): the shadow plays it too.</summary>
        void TourStroke(int shooter)
        {
            if (_tour == null || _tourBroken) return;
            bool ok = true;
            if (shooter == TourMatch.PlayerSeat) ok = _tour.PlayPlayer(new TourShot(_shot, _shotPlacesCue, _shotCue));
            else _tour.PlayMaster(_botDecision);
            if (!ok || _tour.LastHash != _sim.Hash())
            {
                _tourBroken = true;
                Debug.LogWarning("tour: the table and the shadow match parted at stroke " + _tour.Strokes + (ok ? " (hash)" : " (illegal stroke)"));
            }
        }

        /// <summary>The tour match is over: stars recorded, a win queued to be claimed, the result screen with the stars.</summary>
        void TourOver(bool won, string why)
        {
            TourMatch m = _tour;
            _tour = null;
            bool counted = !_tourBroken && m.Rules.Winner == (won ? TourMatch.PlayerSeat : TourMatch.MasterSeat);
            int stars = counted && won ? m.Stars : 0;
            TourClaim claim = stars > 0 && _tourClaimable ? new TourClaim
            {
                master = m.Master.Id, key = m.Seed.ToString("x16"), shots = TourMatch.WriteShots(m.PlayerShots), winner = m.Rules.Winner, stars = stars,
            } : null;
            int before = TourProgress.Total;
            if (counted) TourProgress.Record(m.Master, stars, claim);
            ShowResult(won, why + " · " + Loc.T(m.Master.Name), 0, Me.Rating, 0);
            TourPage.Result(_ui.Current, m.Master, stars, won && counted, m.Fouls == 0, m.Visits <= m.Master.ParVisits, _net.Status != GameClient.Link.Online);
            _ui.Current.SetText("Revanş", Loc.T("Yenidən"));
            // a venue opened by this match
            foreach (TourVenue v in TourCatalog.Venues)
            {
                int need = TourProgress.Venue(v.Id).unlockStars;
                if (need > before && need <= TourProgress.Total) { _ui.Toast(Loc.F("{0} açıldı!", Loc.T(v.City))); break; }
            }
            TourSync();
        }

        /// <summary>Is the result screen up that of a tour match?</summary>
        bool OnTourResult { get { return _tourLast != null && _ui.Current != null && _ui.Current.Root.Q("tour-result") != null; } }

        /// <summary>Back from a tour result: the tour map.</summary>
        bool TourBack()
        {
            if (!OnTourResult) return false;
            GoHome();
            TourPage.Open();
            return true;
        }

        /// <summary>A rematch of the last tour match (the same server seed until a win uses it up).</summary>
        bool TourRematch()
        {
            if (!OnTourResult) return false;
            StartTour(_tourLast);
            return true;
        }

        /// <summary>The entry to the tour on the modes screen: a gold pill in the header.</summary>
        void TourEntry(DesignView v)
        {
            VisualElement root = v.Node(0);
            if (root == null || root.Q("tour-entry") != null) return;
            var pill = new VisualElement { name = "tour-entry" };
            Kit.Abs(pill, 390 - Tokens.SpaceScreenX - 132, 60, 132, 36);
            Kit.Radius(pill, 18);
            pill.style.backgroundColor = new Color(0.07f, 0.07f, 0.08f, 0.92f);
            Kit.Border(pill, 1, new Color(0.89f, 0.74f, 0.42f, 0.55f));
            pill.style.flexDirection = FlexDirection.Row;
            pill.style.alignItems = Align.Center;
            pill.style.justifyContent = Justify.Center;
            pill.Add(Kit.Caps("◆  " + Loc.T("Bakı turu"), Tokens.GoldText, 10));
            int pending = TourProgress.Pending.Length;
            pill.Add(Kit.Gap(8));
            pill.Add(new TourPage.StarMark(true, Tokens.Gold) { style = { width = 11, height = 11 } });
            pill.Add(Kit.Gap(3));
            pill.Add(Kit.Text(TourProgress.Total.ToString(), 11, Tokens.Ivory2, Kit.Inter(700)));
            if (pending > 0) pill.Add(Kit.Text(" ·" + pending, 11, Tokens.Amber, Kit.Inter(700)));
            Kit.Tap(pill, TourPage.Open);
            root.Add(pill);
        }

        // ---------------------------------------------------------------- claims

        /// <summary>Online: the tour state is asked for and the oldest unclaimed win is sent (one at a time).</summary>
        void TourHello()
        {
            _tourSent = null;
            if (_net.Status != GameClient.Link.Online) return;
            _net.Send(new Msg { t = "tour" });
            TourSync();
        }

        void TourSync()
        {
            if (_net.Status != GameClient.Link.Online || _tourSent != null) return;
            TourClaim[] pending = TourProgress.Pending;
            if (pending.Length == 0) return;
            TourClaim c = pending[0];
            _tourSent = c.key;
            _net.Send(new Msg { t = "tour_claim", code = c.master, key = c.key, data = c.shots, winner = c.winner, s0 = c.stars });
        }

        void TourMessage(Msg m)
        {
            if (string.IsNullOrEmpty(m.data)) return;
            TourInfo info;
            try { info = JsonUtility.FromJson<TourInfo>(m.data); }
            catch (System.ArgumentException) { return; }
            if (info == null) return;
            TourProgress.FromServer(info);
            if (!string.IsNullOrEmpty(info.result))
            {
                if (info.key == _tourSent) _tourSent = null;
                TourMaster master = TourCatalog.Master(info.master);
                string who = master != null ? Loc.T(master.Name) : "";
                if (info.result == "ok" && (info.reward > 0 || !string.IsNullOrEmpty(info.item)))
                {
                    CatalogEntry prize = string.IsNullOrEmpty(info.item) ? null : Catalog.Get(info.item);
                    string text = prize != null ? Loc.F("Bakı turu: {0} sənindir!", Catalog.LocalName(prize.name, prize.nameEn, prize.nameRu, prize.nameTr))
                        : Loc.F("Bakı turu · {0}: +{1} Təbaşir", who, info.reward);
                    _ui.Toast(text);
                }
                else if (info.result == "invalid") _ui.Toast(Loc.F("Bakı turu · {0}: matç təsdiqlənmədi", who));
                TourSync();
            }
        }
    }
}
