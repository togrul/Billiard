using System;
using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// "Ruh dueli" on the 3D table. Playing a run: the table and the rules (Kiy.Core.SoloRules, always this player's turn)
    /// come from the server; each stroke is animated here, sent as "ghost_shot", and the server's table replaces ours
    /// (ADR 0002: only the server counts). Watching a run: its strokes (a replay from the server) played one after another
    /// from the seeded rack. The page with the duels is GhostPages.
    /// </summary>
    public sealed partial class MatchGame
    {
        GhostRunInfo _ghostRun;        // my run on the table (null otherwise)
        string _ghostId;               // the duel a "ghost_play" was asked for: its answer opens the table
        bool _ghostPlayAsked;
        string _ghostEnded;            // the duel whose run just ended (a link challenge is then sent)
        Replay _ghostReplay;           // a run being watched
        int _ghostStep, _ghostToken;
        string _pendingGhost;          // a kiy://ghost link that came before the connection
        double _ghostListAsked = -100;

        void GhostInit()
        {
            GhostPages.Net = _net;
            GhostPages.Init(_ui, m => { if (Online()) { if (m.t == "ghost_create" || m.t == "ghost_random") GhostAsked = true; _net.Send(m); } }, GhostPlay, GhostWatch);
        }

        /// <summary>The player asked for a new duel: its answer starts the run at once.</summary>
        bool GhostAsked;

        void GhostReset()
        {
            _ghostRun = null;
            _ghostReplay = null;
            _ghostPlayAsked = false;
            _ghostToken++;
        }

        /// <summary>Connected: a link that was waiting, and the duels (the lobby pill).</summary>
        void GhostOnline()
        {
            if (_pendingGhost != null) { GhostAsked = true; _net.Send(new Msg { t = "ghost_open", code = _pendingGhost }); _pendingGhost = null; }
            _net.Send(new Msg { t = "ghost_list" });
            _ghostListAsked = GameClient.Now;
        }

        void GhostLobby(DesignView v)
        {
            GhostPages.LobbyPill(v);
            if (_net.Status == GameClient.Link.Online && GameClient.Now - _ghostListAsked > 20)
            {
                _ghostListAsked = GameClient.Now;
                _net.Send(new Msg { t = "ghost_list" });
            }
        }

        /// <summary>kiy://ghost/&lt;id&gt;: a challenge someone sent.</summary>
        bool GhostLink(string url)
        {
            const string prefix = "kiy://ghost/";
            int at = url.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return false;
            string id = url.Substring(at + prefix.Length).Trim('/', ' ');
            if (string.IsNullOrEmpty(id)) return true;
            if (_net.Status == GameClient.Link.Online) { GhostAsked = true; _net.Send(new Msg { t = "ghost_open", code = id }); }
            else _pendingGhost = id;
            return true;
        }

        void GhostPlay(string id)
        {
            if (!Online()) return;
            _ghostId = id;
            _ghostPlayAsked = true;
            _net.Send(new Msg { t = "ghost_play", code = id });
        }

        void GhostWatch(string id, int seat, string name)
        {
            if (!Online()) return;
            _net.Send(new Msg { t = "ghost_watch", code = id, by = seat });
        }

        /// <summary>The Ruh duel's messages (and its errors); false for anything else.</summary>
        bool GhostHandle(Msg m)
        {
            switch (m.t)
            {
                case "ghost_list":
                    if (string.IsNullOrEmpty(m.data)) return true;
                    GhostPages.List = JsonUtility.FromJson<GhostListInfo>(m.data);
                    GhostPages.Refresh();
                    if (_ui.IsOn("Lobbi")) GhostPages.LobbyPill(_ui.Current);
                    return true;
                case "friends":
                    if (!string.IsNullOrEmpty(m.data)) GhostPages.Friends = JsonUtility.FromJson<FriendListInfo>(m.data).friends ?? new FriendInfo[0];
                    GhostPages.Refresh();
                    return true;
                case "ghost":
                    if (!string.IsNullOrEmpty(m.data)) OnGhost(JsonUtility.FromJson<GhostDuelInfo>(m.data));
                    return true;
                case "ghost_run":
                {
                    if (string.IsNullOrEmpty(m.data)) return true;
                    GhostRunInfo r = JsonUtility.FromJson<GhostRunInfo>(m.data);
                    if (_ghostPlayAsked && r.id == _ghostId)
                    {
                        _ghostPlayAsked = false;
                        if (r.done) _ui.Toast(Loc.T("Bu duel üçün oyunun artıq bitib"));
                        else StartGhostRun(r);
                    }
                    else if (_ghostRun != null && r.id == _ghostRun.id) GhostAnswer(r);
                    return true;
                }
                case "ghost_replay":
                    StartGhostReplay(m);
                    return true;
                case "error":
                    return GhostError(m.error);
            }
            return false;
        }

        bool GhostError(string code)
        {
            string text;
            switch (code)
            {
                case "too_many_ghosts": text = "Açıq çağırışların çoxdur: əvvəlkiləri bitir"; break;
                case "not_friend": text = "Bu oyunçu dostun deyil"; break;
                case "no_ghost": text = "Bu duel tapılmadı"; break;
                case "ghost_closed": text = "Bu duel bağlanıb"; break;
                case "ghost_waiting": text = "Rəqib hələ oynamayıb"; break;
                case "ghost_play_first": text = "Əvvəl özün oyna"; break;
                case "ghost_done": text = "Bu duel üçün oyunun artıq bitib"; break;
                case "ghost_no_run": text = "Bu oyunçu hələ oynamayıb"; break;
                case "bad_game": text = "Ruh dueli 8-top və 9-top ilədir"; break;
                case "bad_shot":
                    if (_ghostRun == null) return false;
                    GhostPlay(_ghostRun.id);   // our table went out of step: take the server's again
                    return true;
                default: return false;
            }
            GhostAsked = false;
            _ui.Toast(Loc.T(text));
            return true;
        }

        void OnGhost(GhostDuelInfo d)
        {
            // keep the list in step (the lobby pill, the page)
            GhostListInfo list = GhostPages.List ?? new GhostListInfo { items = new GhostDuelInfo[0] };
            var items = new List<GhostDuelInfo>(list.items ?? new GhostDuelInfo[0]);
            int at = items.FindIndex(x => x.id == d.id);
            if (at >= 0) items[at] = d; else items.Insert(0, d);
            list.items = items.ToArray();
            GhostPages.List = list;
            GhostPages.Refresh();
            if (_ui.IsOn("Lobbi")) GhostPages.LobbyPill(_ui.Current);

            if (GhostAsked)
            {
                // the player's own request: a new challenge (or an opened link) starts their run
                GhostAsked = false;
                if (d.myTurn && (d.me == null || !d.me.done)) { GhostPlay(d.id); return; }
                if (!GhostPages.IsOpen) GhostPages.Open();
                return;
            }
            if (_ghostEnded == d.id)
            {
                _ghostEnded = null;
                if (d.kind == "link" && d.status == "open" && (d.them == null || string.IsNullOrEmpty(d.them.name))) GhostPages.Share(d);
                else if (d.kind == "friend" && d.status == "open") _ui.Toast(Loc.F("Çağırış göndərildi: {0}", d.them != null ? d.them.name : ""));
                else if (d.status == "done") _ui.Toast(GhostResultText(d), Notice.Kind.Info, 3f);
                return;
            }
            // news from the other side, only shown in the menus
            if (_phase != Phase.Home) return;
            if (d.status == "done") _ui.Toast(GhostResultText(d), Notice.Kind.Info, 3f);
            else if (d.myTurn && d.me != null && !d.me.played && d.them != null) _ui.Toast(Loc.F("{0} səni Ruh duelinə çağırır", d.them.name), Notice.Kind.Info, 3f);
        }

        static string GhostResultText(GhostDuelInfo d)
        {
            string who = d.them != null ? d.them.name : "";
            string r = d.result == "win" ? Loc.F("Ruh dueli: {0} ilə qalib gəldin", who) : d.result == "loss" ? Loc.F("Ruh dueli: {0} qalib gəldi", who) : Loc.F("Ruh dueli: {0} ilə heç-heçə", who);
            return d.reward > 0 ? r + " · " + Loc.F("+{0} Təbaşir", d.reward) : r;
        }

        // ---------------------------------------------------------------- playing my run

        void StartGhostRun(GhostRunInfo r)
        {
            GhostReset();
            _ui.Pop(true);
            GameMode g = Games.Parse(r.game);
            _mode = Mode.Practice;
            _spectating = false;
            _lastWasPractice = false;
            _you = 0;
            UseGame(g);
            _rules = new SoloRules(g, r.maxStrokes);
            ResetBalls();
            ApplyGhostRun(r);
            ApplyMyLooks();
            _myCue = _oppCue = Me.Equipped("cue");
            SetSeatLooks(new Dictionary<string, string>(Me.Loadout), new Dictionary<string, string>(Me.Loadout));
            EnterMatch(Loc.T("Ruh dueli"));
            _ghostRun = r;
            BeginTurn();
            GhostStatus();
            if (r.strokes == 0) _hud.Toast(Loc.T(g == GameMode.NineBall ? "Hər zərbədə əvvəl ən kiçik topa dəy · bütün topları sal" : "Bütün topları sal · az zərbə, az faul"));
            Track("ghost_play", "game=" + r.game);
        }

        void ApplyGhostRun(GhostRunInfo r)
        {
            for (int i = 0; i < _balls.Length && i < r.px.Length; i++)
                _balls[i] = new Ball { Pos = new FxVec2(new Fx(r.px[i]), new Fx(r.py[i])), OnTable = r.on[i], Pocket = -1 };
            var solo = (SoloRules)_rules;
            solo.BallInHand = r.ballInHand;
            solo.BreakShot = r.breakShot;
            solo.Strokes = r.strokes;
            solo.Fouls = r.fouls;
            solo.LastFoul = (Foul)r.foul;
            solo.Turn = 0;
            solo.Winner = r.done ? 0 : -1;
            SyncAfterRestore();
        }

        void GhostStatus()
        {
            if (_ghostRun == null || _rules.BallInHand) return;
            _hud.SetStatus(Loc.F("{0}/{1} top · zərbə {2}/{3}", _ghostRun.cleared, _ghostRun.total, _ghostRun.strokes + 1, _ghostRun.maxStrokes));
        }

        /// <summary>The balls stopped. A run: shown at once, sent to the server, whose table follows. A watched run: the next stroke.</summary>
        bool GhostEndShot()
        {
            if (_ghostReplay != null) { GhostReplayStrokeDone(); return true; }
            if (_ghostRun == null || _mode != Mode.Practice) return false;
            _rules.Resolve(_spec, _p, _balls, _sim.Events, _shot);
            _sim = null;
            SyncAfterRestore();
            _phase = Phase.Waiting;
            _hud.SetControlsVisible(false);
            _hud.SetStatus(Loc.T("Yoxlanılır…"));
            if (!Online()) { GoHome(); return true; }   // the run waits on the server; it resumes from its last stroke
            var m = new Msg { t = "ghost_shot", code = _ghostRun.id, hasCue = _shotPlacesCue, cueX = _shotCue.X.Raw, cueY = _shotCue.Y.Raw };
            m.SetShot(_shot);
            _net.Send(m);
            return true;
        }

        void GhostAnswer(GhostRunInfo r)
        {
            _ghostRun = r;
            ApplyGhostRun(r);
            _hud.Refresh(_rules, _balls, _you);
            switch ((Foul)r.foul)
            {
                case Foul.Scratch: _hud.Toast(Loc.T("Faul: ağ top luzaya düşdü")); break;
                case Foul.NoHit: _hud.Toast(Loc.T("Faul: heç bir topa dəymədi")); break;
                case Foul.WrongBall: _hud.Toast(Loc.T("Faul: əvvəl başqa topa dəydi")); break;
                default: if (r.potted > 0) Haptics.Play(Haptics.Kind.Success); break;
            }
            if (!r.done) { BeginTurn(); GhostStatus(); return; }
            _phase = Phase.Over;
            _ghostEnded = r.id;
            _hud.SetStatus(Loc.F("Bitdi: {0}/{1} top · {2} zərbə · {3} faul", r.cleared, r.total, r.strokes, r.fouls));
            int token = _ghostToken;
            _hud.Table.schedule.Execute(() =>
            {
                if (token != _ghostToken) return;
                GoHome();
                GhostPages.Open();
            }).StartingIn(2600);
        }

        // ---------------------------------------------------------------- watching a run

        void StartGhostReplay(Msg m)
        {
            Replay r;
            try { r = Replay.Read(m.data); }
            catch (FormatException) { _ui.Toast(Loc.T("Bu oyunu açmaq olmadı")); return; }
            if (!SoloRun.Supports(r.Mode)) return;
            GhostReset();
            _ui.Pop(true);
            _mode = Mode.Practice;
            _spectating = false;
            _you = 0;
            UseGame(r.Mode);
            _rules = new SoloRules(r.Mode, 0);
            ResetBalls(r.RackSeed);
            ApplyMyLooks();
            _myCue = _oppCue = Me.Equipped("cue");
            SetSeatLooks(new Dictionary<string, string>(Me.Loadout), new Dictionary<string, string>(Me.Loadout));
            EnterMatch(m.name ?? "");
            _hud.SetControlsVisible(false);
            _hud.SetEmotes(null, null);      // a watched run has nobody to talk to: no emotes, phrases as for a spectator
            _hud.Chat.Begin(true, null);
            _ghostReplay = r;
            _ghostStep = 0;
            _phase = Phase.Waiting;
            _ui.Toast(Loc.F("{0}: oyunun təkrarı · çıxmaq üçün hesaba toxun", m.name ?? ""), 3f);
            GhostNextLater(900);
            Track("ghost_watch", "game=" + Games.Name(r.Mode));
        }

        /// <summary>
        /// X on the match screen in a Ruh duel: back to the duel page it came from, not the lobby. A watched run can be
        /// left at any moment (nothing is sent); my own run only between strokes, as any practice table.
        /// </summary>
        bool GhostMenuPressed()
        {
            if (_ghostReplay == null && _ghostRun == null) return false;
            if (_ghostReplay == null && (_phase == Phase.Rolling || _phase == Phase.Striking)) return true;
            GoHome();
            GhostPages.Open();
            return true;
        }

        void GhostNextLater(long ms)
        {
            int token = _ghostToken;
            _hud.Table.schedule.Execute(() => { if (token == _ghostToken) GhostNextStroke(); }).StartingIn(ms);
        }

        void GhostNextStroke()
        {
            if (_ghostReplay == null) return;
            while (_ghostStep < _ghostReplay.Entries.Count && _ghostReplay.Entries[_ghostStep].Kind != ReplayStep.Shot) _ghostStep++;
            var solo = (SoloRules)_rules;
            if (_ghostStep >= _ghostReplay.Entries.Count || solo.Done)
            {
                _hud.SetStatus(Loc.F("Son: {0} top · {1} zərbə · {2} faul", SoloRules.Cleared(_balls), solo.Strokes, solo.Fouls));
                int token = _ghostToken;
                _hud.Table.schedule.Execute(() => { if (token != _ghostToken) return; GoHome(); GhostPages.Open(); }).StartingIn(2600);
                return;
            }
            ReplayEntry e = _ghostReplay.Entries[_ghostStep++];
            _shot = e.Shot;
            _striker = Rack.CueBall;
            _shotPlacesCue = e.PlaceCue;
            _shotCue = new FxVec2(new Fx(e.CueX), new Fx(e.CueY));
            if (_shotPlacesCue) { _balls[Rack.CueBall].Pos = _shotCue; SyncAfterRestore(); }
            _aim = _shot.Angle * (2 * Mathf.PI / FxTrig.FullTurn);
            _aimTarget = float.NaN;
            _power = _shot.Power / 1000f;
            _spin = new Vector2(_shot.SpinX, _shot.SpinY) / 1000f;
            _hud.SetStatus(Loc.F("Zərbə {0}", solo.Strokes + 1));
            _hud.SetShotCount(solo.Strokes + 1);   // the line under the table counts the watched strokes too
            _phase = Phase.Striking;
            _strikeClock = -0.5f;
        }

        void GhostReplayStrokeDone()
        {
            _rules.Resolve(_spec, _p, _balls, _sim.Events, _shot);
            _sim = null;
            SyncAfterRestore();
            _hud.Refresh(_rules, _balls, _you);
            _phase = Phase.Waiting;
            GhostNextLater(900);
        }
    }
}
