namespace Kiy.Server;

/// <summary>Timings of the match service. Tests shrink them; production values are the defaults.</summary>
public sealed class GameOptions
{
    /// <summary>0 = the shot clock and time banks of shared/config/shotclock.json; above 0 = the old fixed clock of that many seconds (older tests).</summary>
    public int TurnSeconds { get; set; } = 0;
    public int ReconnectSeconds { get; set; } = 30;
    public double BotAfterSeconds { get; set; } = 8;       // an empty queue hands out a practice opponent after this long
    public double BotThinkSeconds { get; set; } = 2.5;
    public int RatingWindow { get; set; } = 100;           // rating gap accepted at once ...
    public int RatingWindowPerSecond { get; set; } = 40;   // ... and how fast it widens while waiting
    public int TickMs { get; set; } = 200;
    public bool WaitForRoll { get; set; } = true;          // count the time a stroke takes to play out on screen
    public bool LoginBonus { get; set; } = true;           // pay the daily login bonus on the day's first connection
    public bool CloseSeasons { get; set; } = true;         // close finished seasons on a timer (tests call SeasonCloser.Run themselves)
    public int DailyCupDelaySeconds { get; set; }          // dev/test: > 0 starts the daily cup this long after the first registration instead of at the configured hour
    public double EmoteCooldownSeconds { get; set; } = 10; // a player's emotes in a match are at least this far apart
    public string OpenEvents { get; set; } = "";           // dev/test: comma-separated event ids (economy.json "events") treated as open now, e.g. "novruz_week"

    public bool EventForcedOpen(string id) =>
        !string.IsNullOrEmpty(id) && OpenEvents.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(id);
}
