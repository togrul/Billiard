using System;

namespace Kiy
{
    /// <summary>Həftənin zərbəsi (server WeeklyShotDto): the week's hard puzzle, my tries, and how the field is doing.</summary>
    [Serializable]
    public sealed class WeeklyShotInfo
    {
        public string week = "", game = "8ball", kind = "pot", result = "";
        public int target, pocket, via = -1, difficulty = 3;
        public long[] px = new long[0], py = new long[0];
        public bool[] on = new bool[0];
        public int attempts, solveAttempts, rank, players, solvers, secondsLeft, solverChalk, topPrizes;
        public bool solved;
        public double solveRate;

        public int Percent { get { return (int)Math.Round(solveRate * 100); } }
    }

    [Serializable] public sealed class WeeklyRow { public int rank, attempts; public string name, avatar, frame, handle, country; public bool me; }

    /// <summary>The contest's table in one scope (server WeeklyBoardDto).</summary>
    [Serializable]
    public sealed class WeeklyBoard
    {
        public string week, scope, label;
        public WeeklyRow[] top = new WeeklyRow[0];
        public int myRank, solvers, players;
    }

    /// <summary>
    /// The weekly contest on the phone. It plays on the Günün zərbəsi screen and 3D puzzle flow: <see cref="Mode"/> says
    /// which of the two the screen shows, and <see cref="AsPuzzle"/> gives the week's puzzle in the daily puzzle's shape.
    /// </summary>
    public static class Weekly
    {
        public static WeeklyShotInfo Info;
        public static WeeklyBoard Board;
        public static double ReceivedAt;      // GameClient.Now when Info came (for the countdown)
        public static string Scope = "global";
        /// <summary>The Günün zərbəsi screen shows the week's puzzle (set when it is opened from a weekly card).</summary>
        public static bool Mode;
        public static event Action Changed;

        public static void Set(WeeklyShotInfo info, double now)
        {
            Info = info; ReceivedAt = now;
            if (Changed != null) Changed();
        }

        public static void SetBoard(WeeklyBoard board)
        {
            Board = board;
            if (board != null && !string.IsNullOrEmpty(board.scope)) Scope = board.scope;
            if (Changed != null) Changed();
        }

        public static int SecondsLeft(double now) { return Info == null ? 0 : Math.Max(0, Info.secondsLeft - (int)(now - ReceivedAt)); }

        /// <summary>The week's puzzle as the daily screen and the 3D puzzle play it (tries without a limit).</summary>
        public static DailyShotInfo AsPuzzle()
        {
            WeeklyShotInfo w = Info;
            if (w == null) return null;
            DateTime monday;
            int day = DateTime.TryParseExact(w.week, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out monday)
                ? (int)(monday - new DateTime(1970, 1, 1)).TotalDays : 0;
            return new DailyShotInfo
            {
                day = day, number = 0, target = w.target, pocket = w.pocket, via = w.via, difficulty = w.difficulty,
                attempts = w.attempts, maxAttempts = 9999, solved = w.solved, chalk = w.solverChalk, mult = 1,
                px = w.px ?? new long[0], py = w.py ?? new long[0], on = w.on ?? new bool[0], game = w.game, kind = w.kind,
                result = w.result, weekly = true,
            };
        }
    }
}
