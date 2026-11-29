using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// The long aim line: a practice aid for offline matches against the bot only. With it on, the guide draws the
    /// object ball's way and the cue ball's way after contact much further, cushions included (<see cref="AimGuide.Long"/>).
    ///
    /// It must never show online (ranked, friend duels, cups), in the daily shot, in the tutorial or when watching a
    /// replay: the guide asks <see cref="Allowed"/> on every rebuild, so the player's switch alone can never turn it on
    /// there. Online the server still computes every result (ADR 0002); this line is drawing only.
    /// </summary>
    public static class LongAim
    {
        const string PrefKey = "kiy.longAim";

        /// <summary>The player's switch (remembered). Only ever honoured where <see cref="Allowed"/> says so.</summary>
        public static bool Enabled
        {
            get { try { return PlayerPrefs.GetInt(PrefKey, 0) == 1; } catch (System.Exception) { return false; } }
            set { PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>
        /// Where the long line may be drawn: a local match against the bot started from "Məşq" (the practice mode),
        /// on the player's own turn; never online, in the daily shot, the tutorial or a watched replay.
        /// </summary>
        /// <param name="online">the match is played through the server (ranked queue, friend duel, cup)</param>
        /// <param name="offlinePractice">the match was started as offline practice against the bot</param>
        /// <param name="dailyShot">today's puzzle is on the table</param>
        /// <param name="tutorial">the coach is on</param>
        /// <param name="watching">a replay or someone else's match is on the table</param>
        /// <param name="myTurn">the player is the one aiming</param>
        public static bool Allowed(bool online, bool offlinePractice, bool dailyShot, bool tutorial, bool watching, bool myTurn)
        {
            return !online && offlinePractice && !dailyShot && !tutorial && !watching && myTurn;
        }
    }
}
