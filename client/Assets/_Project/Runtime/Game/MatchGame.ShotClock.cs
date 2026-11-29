using Kiy.Core;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The online shot clock as the server keeps it (server ShotClock.cs, shared/config/shotclock.json): each shot has its own
    /// time, then the shooter's time bank for the match runs; at zero the turn passes (a time foul). The ring drains over the
    /// shot's own time, then over the bank in amber; the last five seconds are ruby with a haptic tick each second on your turn.
    /// While the opponent aims (their live aim reaches us ~10 times a second) the status says so, so a slow turn on a slow
    /// connection reads as "aiming", not as a frozen opponent.
    /// </summary>
    public sealed partial class MatchGame
    {
        double _shotEndsAt = -1;        // client clock: when the shot's own time runs out (then the bank runs until _deadlineAt)
        float _shotSeconds = 30f;       // length of this turn's own time, for the ring
        float _bankSeconds;             // the shooter's bank when the turn's own time ends, for the ring
        int[] _banks;                   // each seat's bank (ms) as last sent; null from an older server
        int _tickSecond = -1;           // the last warning second ticked
        double _oppAimAt = -100;        // client clock: the opponent's last live aim
        bool _oppAimingShown;

        /// <summary>A server message carrying the clock (match_start, spectate_start, shot, timeout).</summary>
        void ReadClock(Msg m, double receivedAt)
        {
            _deadlineAt = receivedAt + m.deadlineMs / 1000.0;
            _tickSecond = -1;
            _oppAimingShown = false;   // a new turn's status comes from BeginTurn
            if (m.banks != null && m.banks.Length == 2)
            {
                _banks = m.banks;
                _shotEndsAt = receivedAt + m.shotMs / 1000.0;
                // a stroke's message counts its roll first; the ring is the shot's own time
                _shotSeconds = Mathf.Max(1f, (m.shotMs - (m.t == "shot" ? m.rollMs : 0)) / 1000f);
                int shooter = m.turn >= 0 && m.turn < 2 ? m.turn : 0;
                _bankSeconds = m.banks[shooter] / 1000f;
            }
            else
            {
                // an older server: one fixed clock, no bank
                _banks = null;
                _shotEndsAt = _deadlineAt;
                _shotSeconds = Mathf.Max(1f, (m.deadlineMs - (m.t == "shot" ? m.rollMs : 0)) / 1000f);
                _bankSeconds = 0f;
            }
        }

        /// <summary>Every frame while aiming online: the ring, the seconds, the warning tick, the opponent's activity.</summary>
        void UpdateClock()
        {
            double now = GameClient.Now;
            float left = (float)(_deadlineAt - now), own = (float)(_shotEndsAt - now);
            int card = MyTurn ? 0 : 1;
            bool bank = own <= 0f && _bankSeconds > 0f;
            if (!bank) _hud.SetClock(card, own / _shotSeconds, own, false, Mathf.CeilToInt(_bankSeconds));   // the shot's own seconds, the bank shown apart as +N
            else _hud.SetClock(card, left / _bankSeconds, left, true, 0);

            // the last five seconds: a light tap each second (only for the player who has to shoot)
            if (MyTurn && left > 0f && left <= 5f)
            {
                int second = Mathf.CeilToInt(left);
                if (second != _tickSecond) { _tickSecond = second; Haptics.Play(Haptics.Kind.Light); }
            }

            // the opponent's live aim says they are there and playing
            if (!MyTurn && !_spectating && _mode == Mode.Online)
            {
                bool aiming = now - _oppAimAt < 1.5;
                if (aiming != _oppAimingShown)
                {
                    _oppAimingShown = aiming;
                    _hud.SetStatus(aiming ? Loc.F("{0} nişan alır…", _opponentName) : Loc.F("{0} oynayır…", _opponentName));
                }
            }
            else _oppAimingShown = false;
        }

        /// <summary>The opponent's live aim arrived.</summary>
        void OpponentAimed() { _oppAimAt = GameClient.Now; }
    }
}
