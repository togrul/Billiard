using System.Text.Json;
using Kiy.Core;

namespace Kiy.Server.Cluster;

/// <summary>
/// What several game servers must agree on (ADR 0004): the ranked queues, friend codes, who is online where,
/// which server hosts a player's room, the watchable rooms, and messages between servers.
/// <see cref="MemoryBackplane"/> keeps it all in this process (one server, the default);
/// <see cref="RedisBackplane"/> shares it through Redis. Calls are synchronous: the lobby makes them under its lock,
/// and a Redis round trip on the same network is far below a tick.
/// </summary>
public interface IBackplane : IDisposable
{
    /// <summary>This server's name in the cluster.</summary>
    string Instance { get; }

    /// <summary>False: one server, nothing leaves the process and the lobby behaves exactly as without a cluster.</summary>
    bool Shared { get; }

    // ---------------------------------------------------------------- ranked queue (one per game)

    /// <summary>Queues a session. Already waiting for the same game: keeps its place. For another game: moves there, the wait starts over.</summary>
    void Enqueue(QueueEntry e);

    void Dequeue(string sessionKey);

    /// <summary>
    /// Takes out every pair of the same game and the same kind (new players only meet new players) whose rating gap fits the window of both (window + perSecond × seconds waited), scanning in queue order.
    /// Atomic: two servers pairing at once never hand out the same entry. Entries of dead servers are dropped.
    /// <paramref name="rating"/> (in-process only) gives a session's current rating; Redis uses the one stored at queue time.
    /// </summary>
    List<(QueueEntry A, QueueEntry B)> Pair(DateTimeOffset now, int window, int perSecond, Func<QueueEntry, int> rating = null);

    /// <summary>Takes out this server's entries that have waited at least <paramref name="after"/> (newest first): they get a practice bot.</summary>
    List<QueueEntry> TakeWaiting(string instance, DateTimeOffset now, TimeSpan after);

    int QueueCount { get; }

    // ---------------------------------------------------------------- friend codes

    /// <summary>False when the code is taken.</summary>
    bool AddCode(FriendCode c);

    /// <summary>Takes the code for the joiner. Null when there is no such code or it is the joiner's own (then it stays).</summary>
    FriendCode TakeCode(string code, string joinerKey);

    void RemoveCodes(string sessionKey);

    // ---------------------------------------------------------------- presence and rooms

    /// <summary>The player is now online here with this session; returns where they were before (null: offline).</summary>
    Presence SetOnline(string playerId, Presence at);

    /// <summary>Offline, unless a newer session took over meanwhile.</summary>
    void SetOffline(string playerId, string sessionKey);

    /// <summary>Where the player is online (null: nowhere, or on a server that died).</summary>
    Presence Where(string playerId);

    /// <summary>This server hosts the room; the players' sockets may be anywhere.</summary>
    void SetRoom(string roomId, IReadOnlyList<string> playerIds);

    void ClearRoom(string roomId, IReadOnlyList<string> playerIds);

    /// <summary>The live server hosting this player's room, or null.</summary>
    string RoomHostOf(string playerId);

    /// <summary>The live server hosting this room, or null.</summary>
    string RoomHost(string roomId);

    /// <summary>This server's watchable rooms (replaces the previous list).</summary>
    void SetLive(List<LiveEntry> rows);

    /// <summary>The watchable rooms of the other live servers.</summary>
    List<LiveEntry> Live();

    /// <summary>False once the server stopped beating (crashed or shut down). This server is always alive to itself.</summary>
    bool IsAlive(string instance);

    // ---------------------------------------------------------------- tournaments (ADR 0004 §9)

    /// <summary>
    /// A tournament (a quick cup gathering per game, a running cup, the daily cup's registration, a Grand Prix final) has one owner:
    /// the same lease as a room's host, valid while the owner's heartbeat lives. Atomic: takes the key when nobody owns it or its owner
    /// died, and returns the live owner after the call (this server, or the one that holds it).
    /// </summary>
    string Claim(string key);

    /// <summary>The live owner of the key, or null (nobody, or its owner died).</summary>
    string Owner(string key);

    /// <summary>
    /// Saves the tournament's state for a server that may have to take it over (null deletes it, the lease stays).
    /// False when this server no longer owns the key: another one took it over, this one must stop running it.
    /// </summary>
    bool Save(string key, string state);

    /// <summary>The saved state, or null.</summary>
    string Load(string key);

    /// <summary>Gives the lease up and deletes the state (only when this server holds it).</summary>
    void Drop(string key);

    /// <summary>Keys with a saved state whose owner died: another server takes them over.</summary>
    List<string> Orphans();

    // ---------------------------------------------------------------- messages between servers

    /// <summary>To one server, or to every other one (null). Messages from one server to another arrive in order.</summary>
    void Send(string instance, ClusterMsg m);

    /// <summary>A message from another server (never on the sender's lock).</summary>
    event Action<ClusterMsg> Received;
}

/// <summary>Picks the backplane from configuration: Redis:Connection empty (the default) = one server in memory.</summary>
public static class Backplane
{
    public static IBackplane Create(IConfiguration config, ILoggerFactory logs)
    {
        string conn = config["Redis:Connection"];
        if (string.IsNullOrWhiteSpace(conn)) return new MemoryBackplane();
        string instance = config["Redis:Instance"];
        if (string.IsNullOrWhiteSpace(instance)) instance = Environment.MachineName + "-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(3)).ToLowerInvariant();
        int ttlMs = config.GetValue("Redis:HeartbeatMs", 10_000);
        return new RedisBackplane(conn, config["Redis:Prefix"] ?? "kiy:", instance, logs.CreateLogger<RedisBackplane>(), ttlMs);
    }

    internal static readonly JsonSerializerOptions Json = new() { IncludeFields = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
}

/// <summary>What another server needs to seat a player: the account as the server holding their socket sees it.</summary>
public sealed class PlayerCard
{
    public string Id, Name, Cue, Table, Balls, Country, City;
    public int Rating, Wins, Losses;
    public string[] Loadout;
    public int[][] Games;                    // [game, rating, wins, losses]
    public Dictionary<string, int> Mastery;

    public static PlayerCard Of(Player p) => new()
    {
        Id = p.Id, Name = p.Name, Cue = p.Cue, Table = p.Table, Balls = p.Balls, Country = p.Country, City = p.City,
        Rating = p.Rating, Wins = p.Wins, Losses = p.Losses, Loadout = p.Loadout,
        Games = p.Games.Select(g => new[] { (int)g.Key, g.Value.rating, g.Value.wins, g.Value.losses }).ToArray(),
        Mastery = new Dictionary<string, int>(p.Mastery),
    };

    public void ApplyTo(Player p)
    {
        p.Name = Name; p.Cue = Cue; p.Table = Table; p.Balls = Balls; p.Country = Country ?? ""; p.City = City ?? "";
        p.Rating = Rating; p.Wins = Wins; p.Losses = Losses; p.Loadout = Loadout ?? Array.Empty<string>();
        p.Games.Clear();
        foreach (int[] g in Games ?? Array.Empty<int[]>()) p.Games[(GameMode)g[0]] = (g[1], g[2], g[3]);
        p.Mastery.Clear();
        foreach (var (k, v) in Mastery ?? new Dictionary<string, int>()) p.Mastery[k] = v;
    }
}

/// <summary>One session waiting in a ranked queue.</summary>
public sealed class QueueEntry
{
    public string Key, Instance;     // the session and the server holding its socket
    public int Game;                 // GameMode
    public int Rating;               // the game's rating when queued
    public bool Newbie;              // fewer than progression.json newPlayers.matches online matches: paired only with other new players
    public DateTimeOffset At;
    public long AtMs;                // At in Unix milliseconds (read by the Redis scripts)
    public PlayerCard Player;

    public QueueEntry() { }

    public QueueEntry(Session s, GameMode game, DateTimeOffset at, string instance)
    {
        Key = s.Key; Instance = instance; Game = (int)game; Rating = s.Player.RatingFor(game);
        At = at; AtMs = at.ToUnixTimeMilliseconds(); Player = PlayerCard.Of(s.Player);
    }
}

/// <summary>A friend duel code waiting for the friend.</summary>
public sealed class FriendCode
{
    public string Code, Key, Instance;   // the creator's session and server
    public int Game;
    public string PlayerId;
}

public sealed class Presence
{
    public string Instance, Key;
    public Presence() { }
    public Presence(string instance, string key) { Instance = instance; Key = key; }
    public override string ToString() => Instance + "|" + Key;
    public static Presence Parse(string s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        int bar = s.IndexOf('|');
        return bar < 0 ? null : new Presence(s[..bar], s[(bar + 1)..]);
    }
}

/// <summary>A watchable room as the live list shows it; <see cref="Rank"/> orders rooms of all servers together.</summary>
public sealed class LiveEntry
{
    public string Instance;
    public long Rank;
    public LiveRoomDto Row;
}

/// <summary>A cup as its owner saves it (<see cref="IBackplane.Save"/>): enough for another server to go on with it.</summary>
public sealed class CupState
{
    public string Id, GrandPrix;
    public int Size, Round, Game;
    public bool Daily, Finished;
    public long OpenedMs;
    public List<CupSeatState> Entries = new();
    public int[] Alive;                  // indexes into Entries: the current round in bracket order
    public string[] Absent;              // Grand Prix finalists not there at the start (paid the last place)
}

public sealed class CupSeatState
{
    public PlayerCard Player;            // null for a practice opponent
    public string Name, Cue, Table, Balls;
    public string[] Loadout;
    public int Rating, BotLevel, Place;
    public bool Out;
}

/// <summary>The daily cup's registration (owner: the "daily" key) and the cup it started last.</summary>
public sealed class DailySignup
{
    public long AtMs;                    // 0: nobody registered
    public List<PlayerCard> Players = new();
    public string Running;               // the id of the daily cup being played, or null
}

/// <summary>A Grand Prix final waiting for its start (owner: "gp:" + weekend).</summary>
public sealed class FinalPlan
{
    public string Weekend;
    public long AtMs;
    public List<string> Ids = new();
    public List<PlayerCard> Cards = new();   // the finalists' accounts, for seating those whose socket is on another server
}

/// <summary>A message between servers. T says what it is; the other fields are used as that type needs.</summary>
public sealed class ClusterMsg
{
    public string T, From;
    public string Key;          // a session key
    public string Text;         // a wire message, an error code
    public string Id;           // a player or room id
    public PlayerCard Player;
    public QueueEntry A, B;
    public int Game;
    public bool Flag;
}
