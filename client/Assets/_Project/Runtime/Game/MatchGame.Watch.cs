using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>A shared stroke from the server (Shares.cs): the match up to it, and the sharer's look.</summary>
    [Serializable]
    public sealed class WatchInfo
    {
        public string id, game, name, avatar, frame, cue, table, balls, replay;
        public int stroke, potted, views;
        public bool featured;
    }

    /// <summary>
    /// Sharing and watching one stroke. After an online match the result screen offers "Paylaş": the server picks the
    /// player's best stroke and gives a link (copied to the clipboard; kiy://watch/&lt;id&gt; opens it in the game). Watching
    /// plays the stroke on the 3D table again and again, from the table as it stood, until the score is tapped.
    /// "Həftənin zərbəsi" on Turnirlər is the same thing for the week's most watched stroke.
    /// </summary>
    public sealed partial class MatchGame
    {
        WatchInfo _watch;
        Ball[] _watchBefore;
        ReplayEntry _watchEntry;
        float _watchAgainAt = -1f;
        string _lastRoomId;           // the last online match (its id is the replay's): what "Paylaş" shares
        int _shareTries;

        /// <summary>The table and rules just before the shared stroke, played again from the rack.</summary>
        bool BeforeStroke(Replay r, int stroke, out Ball[] balls, out Rules rules)
        {
            TableSpec table = Games.Table(r.Mode);
            PhysicsParams p = Games.Physics(r.Mode);
            balls = r.NewRack(table, p);
            rules = r.NewRules();
            if (stroke < 0 || stroke >= r.Entries.Count || r.Entries[stroke].Kind != ReplayStep.Shot) return false;
            for (int i = 0; i < stroke; i++)
            {
                ReplayEntry e = r.Entries[i];
                if (e.Kind == ReplayStep.Timeout) { rules.Timeout(); continue; }
                if (e.Kind == ReplayStep.Resign) return false;
                if (e.PlaceCue) balls[Rack.CueBall].Pos = new FxVec2(new Fx(e.CueX), new Fx(e.CueY));
                var sim = new ShotSim(table, p, balls);
                sim.Strike(e.Shot);
                sim.RunToRest();
                rules.Resolve(table, p, balls, sim.Events, e.Shot);
            }
            return true;
        }

        void StartWatch(WatchInfo w)
        {
            Replay r;
            try { r = Replay.Read(w.replay); }
            catch (FormatException) { _ui.Toast(Loc.T("Bu zərbəni açmaq olmadı")); return; }
            Ball[] before; Rules rules;
            if (!BeforeStroke(r, w.stroke, out before, out rules)) { _ui.Toast(Loc.T("Bu zərbəni açmaq olmadı")); return; }
            _ui.Pop(true);
            _watch = w;
            _mode = Mode.Practice;
            _spectating = true;            // no controls, nobody's turn to play
            _you = 0;
            UseGame(r.Mode);
            _rules = rules;
            ResetBalls();
            _watchBefore = before;
            _watchEntry = r.Entries[w.stroke];
            _looks.Table(w.table);
            GameBalls(w.balls);
            _myCue = _oppCue = w.cue;
            var look = new System.Collections.Generic.Dictionary<string, string>();
            if (!string.IsNullOrEmpty(w.cue)) look["cue"] = w.cue;
            if (!string.IsNullOrEmpty(w.avatar)) look["avatar"] = w.avatar;
            if (!string.IsNullOrEmpty(w.frame)) look["frame"] = w.frame;
            SetSeatLooks(look, look);
            _seatNames = new[] { w.name ?? "", w.name ?? "" };
            EnterMatch(Loc.F("{0} top bir zərbədə", w.potted), w.name);
            _hud.SetControlsVisible(false);
            _ui.Toast(Loc.T("Paylaşılan zərbə · çıxmaq üçün hesaba toxun"), 3f);
            Track("watch", "game=" + w.game + ";featured=" + (w.featured ? 1 : 0));
            PlayWatchStroke();
        }

        void PlayWatchStroke()
        {
            _watchAgainAt = -1f;
            _balls = (Ball[])_watchBefore.Clone();
            for (int i = 0; i < _drop.Length; i++) _drop[i] = -1f;
            SyncAfterRestore();
            _rules.Turn = _watchEntry.By;
            _shot = _watchEntry.Shot;
            _striker = _shot.Ball >= 0 && _shot.Ball < _balls.Length ? _shot.Ball : Rack.CueBall;
            _shotPlacesCue = _watchEntry.PlaceCue;
            _shotCue = new FxVec2(new Fx(_watchEntry.CueX), new Fx(_watchEntry.CueY));
            if (_shotPlacesCue) _balls[Rack.CueBall].Pos = _shotCue;
            _looks.Cue(_watch.cue);
            _aim = _shot.Angle * (2 * Mathf.PI / FxTrig.FullTurn);
            _aimTarget = float.NaN;
            _power = _shot.Power / 1000f;
            _spin = new Vector2(_shot.SpinX, _shot.SpinY) / 1000f;
            _phase = Phase.Striking;
            _strikeClock = -0.6f;          // a moment to see the table before the cue moves
        }

        /// <summary>The stroke has played out: a breath, then again.</summary>
        void WatchShotDone()
        {
            _sim = null;
            _phase = Phase.Waiting;
            _watchAgainAt = Time.time + 1.8f;
        }

        void TickWatch()
        {
            if (_watch != null && _phase == Phase.Waiting && _watchAgainAt > 0f && Time.time >= _watchAgainAt) PlayWatchStroke();
        }

        void EndWatch()
        {
            _watch = null;
            _spectating = false;
            _watchAgainAt = -1f;
            GoHome();
            _ui.Show("Turnirler");
        }

        /// <summary>"Paylaş" on the result screen: the server keeps the best stroke and answers with its link.</summary>
        void ShareLast()
        {
            if (!Online() || string.IsNullOrEmpty(_lastRoomId)) return;
            _shareTries = 0;
            _net.Send(new Msg { t = "share", code = _lastRoomId });
        }

        void OnShared(Msg m)
        {
            string url = (RemoteArt.HttpBase(_net.Url) ?? "") + m.data;
            Track("share", "game=" + Games.Name(_game));
            // on a phone a picture of the match goes with the link (ShareCard); without one, text and link as before
            if (NativeShare.SupportsImage && _resultCard != null)
            {
                if (_cardBusy) return;
                _cardBusy = true;
                StartCoroutine(ShareCard.Render(_resultCard, _tableRt, path =>
                {
                    _cardBusy = false;
                    SendShare(url, path);
                }));
                return;
            }
            SendShare(url, null);
        }

        void SendShare(string url, string image)
        {
            if (!NativeShare.Share(Loc.T("Kiy-də bu zərbəyə bax"), url, null, image))
                _ui.Toast(Loc.T("Link kopyalandı: göndər, dostun oyunda baxsın"), Notice.Kind.Info, 3f);
        }

        ShareCard.Info _resultCard;   // the last result, for the share picture
        bool _cardBusy;

        /// <summary>The server had not written the match yet when "Paylaş" came: once more a moment later.</summary>
        bool RetryShare(string error)
        {
            if (error != "no_replay" || string.IsNullOrEmpty(_lastRoomId) || _shareTries++ > 0) return false;
            string room = _lastRoomId;
            _ui.Layer.schedule.Execute(() => { if (Online()) _net.Send(new Msg { t = "share", code = room }); }).StartingIn(1500);
            return true;
        }

        /// <summary>kiy://watch/&lt;id&gt;: opens a shared stroke (from a link someone sent).</summary>
        void OnDeepLink(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (GhostLink(url)) return;   // kiy://ghost/<id>: a Ruh duel challenge
            if (OnInviteLink(url)) return;   // kiy://invite/<code>?ref=<handle> (MatchGame.Social)
            const string prefix = "kiy://watch/";
            int at = url.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            string id = at >= 0 ? url.Substring(at + prefix.Length).Trim('/', ' ') : null;
            if (string.IsNullOrEmpty(id)) return;
            _pendingWatch = id;
            if (Online()) { _net.Send(new Msg { t = "watch", code = id }); _pendingWatch = null; }
        }

        string _pendingWatch;   // a link that came before the connection did

        /// <summary>The share pill on the result screen, top right: only after an online match in which this player potted something.</summary>
        void ShareButton(DesignView v)
        {
            VisualElement old = v.Root.Q("share-pill");
            if (old != null) old.RemoveFromHierarchy();
            if (_mode != Mode.Online || _spectating || string.IsNullOrEmpty(_lastRoomId) || _myPots <= 0) return;
            var pill = Kit.Row();
            pill.name = "share-pill";
            Kit.Abs(pill, 390 - Tokens.SpaceScreenX - 104, 58, 104, 36);
            pill.style.justifyContent = Justify.Center;
            Kit.Radius(pill, 18);
            Kit.Border(pill, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.55f));
            pill.style.backgroundColor = new Color(0.067f, 0.063f, 0.067f, 0.85f);
            pill.Add(Kit.Text(Loc.T("Paylaş") + "  ↗", 14, Tokens.GoldHi, Kit.Inter(700), TextAnchor.MiddleCenter));
            Kit.Tap(pill, ShareLast);
            v.Root.Add(pill);
            Tween.FadeIn(pill, Tokens.MotionBase, 0.4f, -6f);
        }
    }
}
