using System.Security.Cryptography;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Cluster;

namespace Kiy.Server;

/// <summary>
/// Everyone online, the ranked queues (one per game: 8-ball, 9-ball, pyramid, snooker), friend codes and running rooms.
/// Every game has its own quick cups and rating; the daily cup and the Grand Prix weekend each play one game in turn
/// (progression.json "games"). One lock guards it all:
/// a match is a few messages a minute, so this is far from a bottleneck on one server.
/// The queues, friend codes, presence and the room index live in an <see cref="IBackplane"/>: in this process for one server,
/// in Redis for several (ADR 0004, Lobby.Cluster.cs). With several servers every cup, the daily cup's registration and the Grand Prix
/// final have one owner server that runs them (Lobby.Tournaments.cs).
/// </summary>
public sealed partial class Lobby
{
    private static readonly string[] BotNames = { "Elvin", "Nigar", "Rauf", "Leyla", "Kamran", "Aysel", "Tural", "Günel", "Murad", "Səbinə" };
    private const string Initials = "ABCÇDEFGHİKLMNOPRSŞTUVYZ";
    /// <summary>Letters of friend and club codes: no 0/O, 1/I/L that are easy to misread.</summary>
    public const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private readonly object _gate = new();
    private readonly GameOptions _o;
    private readonly TimeProvider _time;
    private readonly ILogger<Lobby> _log;
    private readonly Economy _econ;
    private readonly ResultQueue _results;
    private readonly Dictionary<string, Session> _online = new();
    private readonly Dictionary<Player, Room> _roomOf = new();
    private readonly List<Room> _rooms = new();
    private readonly Progression _rules;
    private readonly Dictionary<GameMode, QuickCup> _waiting = new();   // one quick cup gathering per game

    /// <summary>The quick cup this player waits in (any game), or null.</summary>
    private QuickCup WaitingOf(Player p) => _waiting.Values.FirstOrDefault(c => c.Of(p) != null);

    /// <summary>Takes the player out of a quick cup still gathering; tells the others; an empty cup is dropped.</summary>
    private void LeaveWaiting(Player p, bool tell = true)
    {
        QuickCup cup = WaitingOf(p);
        if (cup == null || cup.Of(p) is not QuickCup.Entry e) return;
        cup.Entries.Remove(e);
        _cupOf.Remove(p);
        if (cup.Entries.Count == 0) { _waiting.Remove(cup.Game); Cleared(cup); }
        else if (Persist(cup) && tell) TellCup(cup);
    }
    private readonly Dictionary<Player, QuickCup> _cupOf = new();          // quick cups only
    private readonly List<QuickCup> _runningCups = new();                   // quick and daily cups whose bracket is being played
    private readonly List<Player> _dailyRegistered = new();                 // for the next daily cup, in order of registration
    private DateTimeOffset? _dailyAt;                                       // when that cup starts (set by the first registration)
    private readonly Dictionary<Session, Room> _watching = new();           // spectators

    public Lobby(GameOptions o, TimeProvider time, Economy econ, Progression rules, ResultQueue results, IBackplane cluster, Accounts accounts, ILogger<Lobby> log)
    {
        _o = o; _time = time; _econ = econ; _rules = rules; _results = results; _log = log;
        _bp = cluster; _accounts = accounts;
        _bp.Received += OnCluster;
    }

    /// <summary>Sends to everyone online, on every server (the admin panel changed something).</summary>
    public void Broadcast(Msg m)
    {
        BroadcastLocal(m);
        if (_bp.Shared) _bp.Send(null, new ClusterMsg { T = "broadcast", Text = Wire.Write(m) });
    }

    private void BroadcastLocal(Msg m)
    {
        List<Session> all;
        lock (_gate) all = _online.Values.ToList();
        foreach (Session s in all) s.Send(m);
    }

    /// <summary>The player's session on this server; with several servers also the relay of a player seated here (results reach them).</summary>
    public Session SessionOf(string playerId)
    {
        lock (_gate) return _online.TryGetValue(playerId, out Session s) ? s : (_bp.Shared ? RelayOf(playerId) : null);
    }

    /// <summary>The account is being deleted: resign any match and forget the session.</summary>
    public void Remove(Session s)
    {
        lock (_gate)
        {
            if (_roomOf.TryGetValue(s.Player, out Room room)) room.Resign(s);
            else if (RemoteRoomOf(s) is string host) _bp.Send(host, new ClusterMsg { T = "input", Key = s.Key, Text = Wire.Write(new Msg { t = "leave" }) });
            Forget(s);
            if (_bp.Shared) DailyShared(s, join: false);
            else if (_dailyRegistered.Remove(s.Player) && _dailyRegistered.Count == 0) _dailyAt = null;
            if (_online.TryGetValue(s.Player.Id, out Session cur) && cur == s) _online.Remove(s.Player.Id);
        }
    }

    private DateTimeOffset Now => _time.GetUtcNow();
    public int OnlineCount { get { lock (_gate) return _online.Count; } }
    public int RoomCount { get { lock (_gate) return _rooms.Count; } }

    public void Connect(Session s)
    {
        lock (_gate)
        {
            _byKey[s.Key] = s;
            if (_bp.Shared) ConnectShared(s);
            if (_online.TryGetValue(s.Player.Id, out Session old) && old != s)
            {
                Forget(old);
                old.Error("replaced");
                old.Kick();
            }
            _online[s.Player.Id] = s;
            s.Send(new Msg { t = "hello", id = s.Player.Id, name = s.Player.Name, rating = s.Player.Rating, wins = s.Player.Wins, losses = s.Player.Losses, ratings = s.Player.AllRatings() });
            s.Send(new Msg { t = "prices", data = _econ.PricesJson() });
            s.Send(LiveOps.OpenMsg(_econ, _o, s.Player, Now));   // LiveOps events open for this player (their shop)
            if (_roomOf.TryGetValue(s.Player, out Room room)) room.Reattach(s);
            else if (_bp.Shared && AttachRemote(s)) { }
            else if (_cupOf.TryGetValue(s.Player, out QuickCup cup)) s.Send(cup.Describe("cup"));
            else if (RunningDailyOf(s.Player) is QuickCup daily) s.Send(daily.Describe("cup"));
        }
    }

    public void Disconnect(Session s)
    {
        lock (_gate)
        {
            if (_online.TryGetValue(s.Player.Id, out Session cur) && cur == s) _online.Remove(s.Player.Id);
            try
            {
                Forget(s);
                if (_bp.Shared) _bp.SetOffline(s.Player.Id, s.Key);
            }
            catch (Exception e) when (_bp.Shared) { _log.LogError(e, "cluster state of {Player} not cleared (Redis down?)", s.Player.Id); }
            finally { _byKey.Remove(s.Key); }
        }
    }

    /// <summary>Takes the session out of the queue, its friend code and its room seat.</summary>
    private void Forget(Session s)
    {
        StopWatching(s);
        _bp.Dequeue(s.Key);
        _bp.RemoveCodes(s.Key);
        if (_roomOf.TryGetValue(s.Player, out Room room) && room.SeatOf(s) >= 0) room.Detach(s);
        if (_remoteRoom.Count > 0 && _remoteRoom.Remove(s.Key, out string host)) _bp.Send(host, new ClusterMsg { T = "detach", Key = s.Key });
        LeaveWaiting(s.Player);
        if (_bp.Shared) LeaveRemoteCup(s);
    }

    public void Handle(Session s, Msg m)
    {
        lock (_gate)
        {
            _roomOf.TryGetValue(s.Player, out Room room);
            string remote = room == null ? RemoteRoomOf(s) : null;   // the server hosting this player's room, when it is another one
            bool playing = room != null || remote != null;
            if (remote != null && m.t is "shot" or "aim" or "emote" or "phrase" or "leave" or "pong")
            {
                _bp.Send(remote, new ClusterMsg { T = "input", Key = s.Key, Text = Wire.Write(m) });
                return;
            }
            switch (m.t)
            {
                case "queue":
                {
                    if (playing) { s.Error("in_match"); return; }
                    if (RunningDailyOf(s.Player) != null) { s.Error("in_cup"); return; }
                    // queueing again for another game moves the player to that queue (the wait starts over)
                    GameMode game = m.Game;
                    _bp.Enqueue(Queued(s, game));
                    s.Send(new Msg { t = "queued", game = Games.Name(game) });
                    break;
                }
                case "cancel":
                    _bp.Dequeue(s.Key);
                    _bp.RemoveCodes(s.Key);
                    break;
                case "friend_create":
                    if (playing) { s.Error("in_match"); return; }
                    if (RunningDailyOf(s.Player) != null) { s.Error("in_cup"); return; }
                    string newCode = MakeCode(s, m.Game);
                    s.Send(new Msg { t = "friend_code", code = newCode, game = Games.Name(m.Game) });
                    break;
                case "friend_join":
                {
                    if (playing) { s.Error("in_match"); return; }
                    if (RunningDailyOf(s.Player) != null) { s.Error("in_cup"); return; }
                    string key = (m.code ?? "").Trim().ToUpperInvariant();
                    FriendCode invite = _bp.TakeCode(key, s.Key);
                    if (invite == null) { s.Error("code_not_found"); return; }
                    if (invite.Instance != _bp.Instance) { JoinRemote(s, invite); break; }
                    if (!_byKey.TryGetValue(invite.Key, out Session host)) { s.Error("code_not_found"); return; }
                    _bp.Dequeue(s.Key); _bp.Dequeue(host.Key);
                    StartRoom(HumanSeat(host), HumanSeat(s), MatchKind.Friend, game: (GameMode)invite.Game);   // the joiner plays the creator's game
                    break;
                }
                case "cup_join":
                    if (playing) { s.Error("in_match"); return; }
                    if (_cupOf.TryGetValue(s.Player, out QuickCup mine)) { s.Send(mine.Describe("cup")); return; }
                    if (RunningDailyOf(s.Player) != null) { s.Error("in_cup"); return; }
                    _bp.Dequeue(s.Key);
                    // several servers: the gathering of this game may be owned by another one
                    if (_bp.Shared && JoinRemoteCup(s, m.Game)) break;
                    JoinCup(s, m.Game);
                    break;
                case "cup_leave":
                    LeaveWaiting(s.Player);
                    if (_bp.Shared) LeaveRemoteCup(s);
                    break;
                case "daily_join" when _bp.Shared:
                case "daily_leave" when _bp.Shared:
                    DailyShared(s, m.t == "daily_join");
                    break;
                case "daily_join":
                    if (!_dailyRegistered.Contains(s.Player))
                    {
                        if (_dailyRegistered.Count == 0) _dailyAt = NextDailyStart();
                        _dailyRegistered.Add(s.Player);
                    }
                    TellDaily(s);
                    break;
                case "daily_leave":
                    if (_dailyRegistered.Remove(s.Player) && _dailyRegistered.Count == 0) _dailyAt = null;
                    TellDaily(s);
                    break;
                case "live":
                    s.Send(new Msg { t = "live", data = JsonSerializer.Serialize(new LiveDto { rooms = _bp.Shared ? SharedLive().Select(e => e.Row).ToArray() : LiveOrder().Select(LiveRow).ToArray() }, Progress.Json) });
                    break;
                case "spectate" when _bp.Shared:
                    if (playing) { s.Error("in_match"); return; }
                    SpectateShared(s, (m.code ?? "").Trim().ToUpperInvariant());
                    break;
                case "spectate":
                {
                    if (room != null) { s.Error("in_match"); return; }
                    string id = (m.code ?? "").Trim().ToUpperInvariant();
                    Room target = id.Length == 0 ? LiveOrder().FirstOrDefault() : _rooms.FirstOrDefault(r => r.Id == id && !r.Finished);
                    if (target == null) { s.Error("no_live"); return; }
                    StopWatching(s);
                    target.Spectators.Add(s);
                    _watching[s] = target;
                    s.Send(target.SpectateMsg());
                    break;
                }
                case "spectate_leave": StopWatching(s); break;
                // a spectator is in no room of its own, so its shots, aim and leave reach nothing
                case "shot": room?.Shot(s, m); break;
                case "aim": room?.Aim(s, m); break;
                case "pong": room?.Pong(s, m); break;
                case "emote":
                    if (room == null) s.Error("no_match");
                    else room.Emote(s, m);
                    break;
                case "phrase":
                    if (room == null) s.Error("no_match");
                    else room.Phrase(s, m);
                    break;
                case "leave": room?.Resign(s); break;
                default: s.Error("unknown_message"); break;
            }
        }
    }

    public void Tick()
    {
        lock (_gate)
        {
            DateTimeOffset now = Now;
            // pair people whose ratings are close enough; the accepted gap grows while they wait
            foreach (var (a, b) in _bp.Pair(now, _o.RatingWindow, _o.RatingWindowPerSecond, CurrentRating)) StartPair(a, b);
            // a waiting cup starts once it is full or has waited long enough
            foreach (QuickCup gathering in _waiting.Values.ToList())
                if (gathering.Entries.Count > 0 && now - gathering.Opened > TimeSpan.FromSeconds(_rules.Tournaments.quickCup.fillSeconds)) StartCup(gathering);
            // the daily cup at its hour (or, in development, a little after the first registration)
            if (_dailyAt is DateTimeOffset dailyAt && now >= dailyAt) StartDaily();
            if (_gpFinal is { } gpf && now >= gpf.at) StartGrandPrixFinal();
            // nobody suitable: a practice opponent of about the same strength
            foreach (QueueEntry q in _bp.TakeWaiting(_bp.Instance, now, TimeSpan.FromSeconds(_o.BotAfterSeconds)))
            {
                if (!_byKey.TryGetValue(q.Key, out Session s)) continue;
                GameMode game = (GameMode)q.Game;
                StartRoom(HumanSeat(s), QueueBot(s.Player, game), MatchKind.Practice, game: game, fromRankedQueue: true);
            }
            if (_bp.Shared) TickShared();
            foreach (Room room in _rooms.ToList()) room.Tick();
        }
    }

    /// <summary>
    /// A practice opponent of about this strength, showing off a cue, table and balls the store sells;
    /// everything else it wears is the default loadout.
    /// </summary>
    private Seat Bot(int r)
    {
        var seat = new Seat
        {
            Name = BotNames[RandomNumberGenerator.GetInt32(BotNames.Length)],
            Rating = r + RandomNumberGenerator.GetInt32(-40, 41),
            BotLevel = r < 950 ? 0 : (r < 1150 ? 1 : 2),
            Cue = RandomItem("cue"), Table = RandomItem("table"), Balls = RandomItem("balls"),
        };
        seat.Loadout = _econ.Loadout(new Dictionary<string, string> { ["cue"] = seat.Cue, ["table"] = seat.Table, ["balls"] = seat.Balls });
        return seat;
    }

    // ---------------------------------------------------------------- quick cup

    /// <summary>The player joins the quick cup gathering for <paramref name="game"/> (one per game); full, it starts.</summary>
    private void JoinCup(Session s, GameMode game)
    {
        // (several servers: a gathering just taken over may already hold the player)
        if (_cupOf.TryGetValue(s.Player, out QuickCup mine)) { s.Send(mine.Describe("cup")); return; }
        if (!_waiting.TryGetValue(game, out QuickCup gathering))
            _waiting[game] = gathering = new QuickCup(_rules.Tournaments.quickCup.size, Now) { Game = game };
        gathering.Entries.Add(new QuickCup.Entry { Seat = HumanSeat(s) });
        _cupOf[s.Player] = gathering;
        if (!Persist(gathering)) return;
        TellCup(gathering);
        if (gathering.Full) StartCup(gathering);
    }

    private void StartCup(QuickCup cup)
    {
        _waiting.Remove(cup.Game);
        Fill(cup, 0);
        _runningCups.Add(cup);
        if (!Persist(cup)) return;
        Cleared(cup);
        _log.LogInformation("cup {Cup}: {Humans} players", cup.Id, cup.Entries.Count(e => e.Seat.Player != null));
        PlayRound(cup);
    }

    /// <summary>Practice opponents for the empty seats, around the humans' average rating; all names in one cup differ.</summary>
    private void Fill(QuickCup cup, int spread)
    {
        int avg = (int)cup.Entries.Where(e => e.Seat.Player != null).Select(e => e.Seat.Rating).DefaultIfEmpty(1000).Average();
        var used = new HashSet<string>(cup.Entries.Select(e => e.Seat.Name));
        cup.Start(() =>
        {
            Seat bot = Bot(avg + (spread > 0 ? RandomNumberGenerator.GetInt32(-spread, spread + 1) : 0));
            for (int tries = 0; tries < 20 && used.Contains(bot.Name); tries++) bot.Name = BotNames[RandomNumberGenerator.GetInt32(BotNames.Length)];
            // a big cup has more practice opponents than first names: add an initial
            for (int tries = 0; tries < 200 && used.Contains(bot.Name); tries++)
                bot.Name = BotNames[RandomNumberGenerator.GetInt32(BotNames.Length)] + " " + Initials[RandomNumberGenerator.GetInt32(Initials.Length)] + ".";
            used.Add(bot.Name);
            return bot;
        });
    }

    private void PlayRound(QuickCup cup)
    {
        TellCup(cup);
        StartPairs(cup);
    }

    /// <summary>
    /// Starts every pair of the cup's round that is neither decided nor playing. Two practice opponents are decided at once;
    /// a player who has gone forfeits; a player still busy in another match (a ranked game, the other cup) is waited for:
    /// the pair starts when that match ends.
    /// </summary>
    private void StartPairs(QuickCup cup)
    {
        if (cup.Finished || !cup.Started || cup.Abandoned) return;
        // pairs with a player first: their matches start at once; two practice opponents are played out after them
        // (a whole simulated game each, which must not keep a waiting player from their table)
        foreach (var (a, b) in cup.Pairs().OrderBy(p => p.Item1.Seat.Player == null && p.Item2.Seat.Player == null ? 1 : 0).ToList())
        {
            if (cup.Abandoned) return;
            if (a.Out || b.Out || cup.IsPlaying(a, b)) continue;
            Session sa = a.Seat.Player != null ? Reach(a.Seat.Player) : null, sb = b.Seat.Player != null ? Reach(b.Seat.Player) : null;
            bool aGone = a.Seat.Player != null && sa == null, bGone = b.Seat.Player != null && sb == null;
            if (a.Seat.Player == null && b.Seat.Player == null) { CupDecided(cup, a, b, cup.BotPairWinsA(a.Seat, b.Seat)); continue; }
            if (aGone || bGone) { CupDecided(cup, a, b, !aGone); continue; }   // whoever left forfeits
            if (Busy(a.Seat.Player) || Busy(b.Seat.Player)) continue;
            Seat seatA = a.Seat.Player != null ? HumanSeat(sa) : CloneBot(a.Seat), seatB = b.Seat.Player != null ? HumanSeat(sb) : CloneBot(b.Seat);
            Room room = StartRoom(seatA, seatB, MatchKind.Cup, cup, cup.Game);
            cup.Playing(a, b, room);
        }
        if (cup.RoundOver) AdvanceCup(cup);
    }

    // ---------------------------------------------------------------- daily cup

    private DateTimeOffset NextDailyStart() =>
        _o.DailyCupDelaySeconds > 0 ? Now + TimeSpan.FromSeconds(_o.DailyCupDelaySeconds) : LiveOps.CupStart(_rules, _econ, Now);

    /// <summary>The running daily cup this player is still in (not knocked out), or null.</summary>
    private QuickCup RunningDailyOf(Player p) => _runningCups.FirstOrDefault(c => c.Daily && c.Of(p) is { Out: false });

    /// <summary>The daily cup as the phone shows it (also inside ProgressDto).</summary>
    public DailyDto Daily(Player p)
    {
        lock (_gate) return DailyState(p);
    }

    private DailyDto DailyState(Player p)
    {
        if (_bp.Shared && !_owned.Contains(DailyKey)) return DailyElsewhere(p);
        DateTimeOffset at = _dailyAt ?? NextDailyStart();
        QuickCup running = _runningCups.LastOrDefault(c => c.Daily);
        return new DailyDto
        {
            registered = _dailyRegistered.Contains(p), players = _dailyRegistered.Count,
            secondsToStart = (int)Math.Max(0, Math.Ceiling((at - Now).TotalSeconds)),
            running = running != null, playing = RunningDailyOf(p) != null, size = _rules.Tournaments.dailyCup.size,
            code = running?.Id, game = Games.Name(running?.Game ?? LiveOps.CupGame(_rules, _econ, at)),
        };
    }

    private Msg DailyMsg(Player p) => new() { t = "daily", data = JsonSerializer.Serialize(DailyState(p), Progress.Json) };

    /// <summary>Everyone registered (and <paramref name="also"/>) learns the new count.</summary>
    private void TellDaily(Session also = null)
    {
        foreach (Player p in _dailyRegistered) if (Reach(p) is Session s && s != also) s.Send(DailyMsg(p));
        also?.Send(DailyMsg(also.Player));
    }

    private void StartDaily()
    {
        var registered = _dailyRegistered.ToList();
        _dailyRegistered.Clear();
        _dailyAt = null;
        var cup = new QuickCup(_rules.Tournaments.dailyCup.size, Now, daily: true) { Game = LiveOps.CupGame(_rules, _econ, Now) };
        foreach (Player p in registered)
        {
            Session s = Reach(p);
            if (s == null || cup.Full) continue;   // only those online at the start play; past the size, the latest have no seat
            // a seat in the daily cup takes the player out of the ranked queue and out of a quick cup still gathering
            _bp.Dequeue(s.Key);
            LeaveWaiting(p);
            if (_bp.Shared) _bp.Send(null, new ClusterMsg { T = "cup_leave", Id = p.Id });   // a gathering on another server
            cup.Entries.Add(new QuickCup.Entry { Seat = HumanSeat(s) });
        }
        if (cup.Entries.Count > 0)
        {
            Fill(cup, 200);   // spread the bots' strength so the bracket is not a coin toss everywhere
            _runningCups.Add(cup);
            if (_bp.Shared) { _dailyRunning = cup.Id; Persist(cup); }
            _log.LogInformation("daily cup {Cup}: {Humans} players", cup.Id, cup.Entries.Count(e => e.Seat.Player != null));
        }
        PersistDaily();
        foreach (Player p in registered) Reach(p)?.Send(DailyMsg(p));
        if (cup.Entries.Count > 0 && !cup.Abandoned) PlayRound(cup);
    }

    // ---------------------------------------------------------------- the Grand Prix final

    private (string weekend, List<string> ids, DateTimeOffset at)? _gpFinal;
    /// <summary>Finalists who were not online when their final started: paid the last place (GrandPrixPayer).</summary>
    public readonly System.Collections.Concurrent.ConcurrentQueue<(string weekend, string player)> GrandPrixAbsent = new();

    /// <summary>The best of a closed qualifier play a live knock-out at <paramref name="at"/> (once per weekend).</summary>
    /// <param name="cards">several servers: the finalists' accounts (a finalist's socket may be on another server at the start)</param>
    public void ScheduleGrandPrixFinal(string weekend, List<string> finalists, DateTimeOffset at, List<PlayerCard> cards = null)
    {
        lock (_gate)
        {
            if (_gpFinal?.weekend == weekend || _runningCups.Any(c => c.GrandPrix == weekend)) return;
            if (_bp.Shared)
            {
                // one server runs the final; a second call (or another server's) finds it owned
                if (Own(GpKey(weekend)) != _bp.Instance || _gpFinal?.weekend == weekend) return;
                _gpCards = cards;
            }
            _gpFinal = (weekend, finalists, at);
            PersistFinal();
            _log.LogInformation("grand prix {Weekend}: final of {Count} at {At}", weekend, finalists.Count, at);
        }
    }

    /// <summary>When this player's Grand Prix final starts, in seconds (-1: not in one waiting to start).</summary>
    public int GrandPrixFinalIn(string playerId)
    {
        lock (_gate)
        {
            if (_gpFinal is { } f && f.ids.Contains(playerId)) return (int)Math.Max(0, Math.Ceiling((f.at - Now).TotalSeconds));
            return _bp.Shared ? FinalElsewhereIn(playerId) : -1;
        }
    }

    private void StartGrandPrixFinal()
    {
        var (weekend, ids, _) = _gpFinal.Value;
        _gpFinal = null;
        List<PlayerCard> cards = _gpCards;
        _gpCards = null;
        int size = Math.Max(2, _rules.Tournaments.grandPrix.finalSize);
        var cup = new QuickCup(size, Now, daily: true) { GrandPrix = weekend, Game = _rules.GrandPrixGame(weekend) };
        var absent = new List<string>();
        foreach (string id in ids)
        {
            // several servers: a finalist online on another one plays here through a relayed seat
            Session s = _bp.Shared ? ReachId(id, cards) : _online.TryGetValue(id, out Session on) ? on : null;
            if (s == null || cup.Full) { GrandPrixAbsent.Enqueue((weekend, id)); absent.Add(id); continue; }
            _bp.Dequeue(s.Key);
            LeaveWaiting(s.Player);
            if (_bp.Shared) _bp.Send(null, new ClusterMsg { T = "cup_leave", Id = id });
            cup.Entries.Add(new QuickCup.Entry { Seat = HumanSeat(s) });
        }
        if (cup.Entries.Count == 0) { if (_bp.Shared) DropKey(GpKey(weekend)); return; }
        Fill(cup, 150);
        _runningCups.Add(cup);
        if (_bp.Shared)
        {
            cup.Absent = absent.ToArray();
            if (!Persist(cup)) return;
            DropKey(GpKey(weekend));   // the final is a cup of its own now
        }
        _log.LogInformation("grand prix {Weekend} final {Cup}: {Humans} players", weekend, cup.Id, cup.Entries.Count(e => e.Seat.Player != null));
        PlayRound(cup);
    }

    // ---------------------------------------------------------------- spectating

    /// <summary>What can be watched: the Grand Prix final first, the daily final next, then human-vs-human matches by the best rating, then the rest.</summary>
    private List<Room> LiveOrder() => _rooms.Where(r => !r.Finished)
        .OrderByDescending(r => r.Cup?.GrandPrix != null)
        .ThenByDescending(IsDailyFinal)
        .ThenByDescending(r => r.Seats[0].Player != null && r.Seats[1].Player != null)
        .ThenByDescending(r => Math.Max(r.Seats[0].Rating, r.Seats[1].Rating))
        .Take(10).ToList();

    private static string KindName(Room r) =>
        r.Cup?.GrandPrix != null ? "gp_final" : IsDailyFinal(r) ? "daily_final" : r.Kind switch { MatchKind.Cup => "cup", MatchKind.Ranked => "ranked", MatchKind.Friend => "friend", _ => "practice" };

    // ---------------------------------------------------------------- admin panel

    private static Dictionary<string, object> AdminRow(Room r, AdminRoomState st) => new()
    {
        ["id"] = r.Id, ["game"] = Games.Name(r.Game), ["kind"] = KindName(r), ["round"] = r.CupRound, ["startedAt"] = r.Created, ["turn"] = st.Turn, ["shots"] = st.Shots,
        ["spectators"] = r.Spectators.Count, ["finished"] = r.Finished, ["winner"] = r.Winner,
        ["seats"] = r.Seats.Select(s => new { playerId = s.Player?.Id, name = s.Name, rating = s.Rating, bot = s.IsBot, connected = s.IsBot || s.Session != null }).ToList(),
    };

    /// <summary>Everything going on: rooms being played, cups waiting or running, the queue.</summary>
    public object AdminLive()
    {
        lock (_gate)
        {
            var rooms = _rooms.Where(r => !r.Finished).Select(r => AdminRow(r, r.AdminState())).ToList();
            var cups = _runningCups.Concat(_cupOf.Values).Distinct().Where(c => !c.Finished).Select(c => (object)new
            {
                id = c.Id, kind = c.GrandPrix != null ? "gp_final" : c.Daily ? "daily" : "quick", size = c.Size, round = c.Round, rounds = c.Rounds, started = c.Started,
                entries = c.Entries.Select(e => new { playerId = e.Seat.Player?.Id, name = e.Seat.Name, bot = e.Seat.IsBot, @out = e.Out, place = e.Place }).ToList(),
            }).ToList();
            return new { online = _online.Count, queue = _bp.QueueCount, rooms, cups };
        }
    }

    /// <summary>One room's table right now (null when it is gone).</summary>
    public (Dictionary<string, object> row, AdminRoomState state)? AdminRoom(string id)
    {
        lock (_gate)
        {
            Room r = _rooms.FirstOrDefault(x => x.Id == id);
            if (r == null) return null;
            AdminRoomState st = r.AdminState();
            return (AdminRow(r, st), st);
        }
    }

    public int QueueCount { get { lock (_gate) return _bp.QueueCount; } }

    private static bool IsDailyFinal(Room r) => r.Cup is { Daily: true, GrandPrix: null } && r.CupRound == r.Cup.Rounds;

    private static LiveRoomDto LiveRow(Room r) => new()
    {
        id = r.Id, name0 = r.Seats[0].Name, name1 = r.Seats[1].Name, rating0 = r.Seats[0].Rating, rating1 = r.Seats[1].Rating,
        kind = KindName(r), game = Games.Name(r.Game),
        round = r.CupRound, spectators = r.Spectators.Count,
        face0 = Economy.Face(r.Seats[0].Player?.Loadout ?? r.Seats[0].Loadout), face1 = Economy.Face(r.Seats[1].Player?.Loadout ?? r.Seats[1].Loadout),
    };

    private void StopWatching(Session s)
    {
        if (_watching.Remove(s, out Room r)) r.Spectators.Remove(s);
        if (_remoteWatch.Count > 0 && _remoteWatch.Remove(s.Key, out string host)) _bp.Send(host, new ClusterMsg { T = "unwatch", Key = s.Key });
    }

    private static Seat CloneBot(Seat s) => new() { Name = s.Name, Rating = s.Rating, BotLevel = s.BotLevel, Cue = s.Cue, Table = s.Table, Balls = s.Balls, Loadout = s.Loadout };


    private void CupDecided(QuickCup cup, QuickCup.Entry a, QuickCup.Entry b, bool aWon)
    {
        QuickCup.Entry loser = cup.Decide(a, b, aWon);
        // saved before paying: a server taking over pays the decided places again, which the payment keys make a no-op
        if (!Persist(cup)) return;
        CupOut(cup, loser);
    }

    private void CupOut(QuickCup cup, QuickCup.Entry e)
    {
        if (e.Seat.Player == null) return;
        if (_cupOf.TryGetValue(e.Seat.Player, out QuickCup mine) && mine == cup) _cupOf.Remove(e.Seat.Player);
        Reach(e.Seat.Player)?.Send(new Msg { t = "cup_end", code = cup.Id, rating = e.Place, winner = cup.Size });
        _results.Cups.Writer.TryWrite(new CupResult(e.Seat.Player, cup.Id, e.Place, cup.Daily, cup.GrandPrix));
    }

    private void AdvanceCup(QuickCup cup)
    {
        if (cup.Finished || cup.Abandoned) return;
        QuickCup.Entry champion = cup.NextRound();
        if (champion != null)
        {
            _runningCups.Remove(cup);
            if (!Persist(cup)) return;
            TellCup(cup);
            CupOut(cup, champion);
            _log.LogInformation("cup {Cup}: won by {Name}", cup.Id, champion.Seat.Name);
            CupOver(cup);
            return;
        }
        if (!Persist(cup)) return;
        PlayRound(cup);
    }

    private void TellCup(QuickCup cup)
    {
        Msg m = cup.Describe("cup");
        // everyone who played in it follows the bracket to the end, unless they have joined another cup since
        foreach (QuickCup.Entry e in cup.Entries)
        {
            if (e.Seat.Player == null) continue;
            if (!cup.Daily)
            {
                if (_cupOf.TryGetValue(e.Seat.Player, out QuickCup c) && c != cup) continue;
                if (!_cupOf.ContainsKey(e.Seat.Player) && !cup.Started) continue;   // left while it was still gathering
            }
            Reach(e.Seat.Player)?.Send(m);
        }
    }

    private static Seat HumanSeat(Session s) => new()
    {
        Player = s.Player, Session = s, Name = s.Player.Name, Rating = s.Player.Rating,
        Cue = s.Player.Cue, Table = s.Player.Table, Balls = s.Player.Balls, Loadout = s.Player.Loadout,
    };

    private string RandomItem(string slot)
    {
        var pool = _econ.Items.Values.Where(i => i.slot == slot && !i.earnOnly && !i.bundleOnly).Select(i => i.id).ToList();
        return pool[RandomNumberGenerator.GetInt32(pool.Count)];
    }

    private Room StartRoom(Seat a, Seat b, MatchKind kind, QuickCup cup = null, GameMode game = GameMode.EightBall, bool fromRankedQueue = false)
    {
        // the seats show the rating of the game being played
        if (a.Player != null) a.Rating = a.Player.RatingFor(game);
        if (b.Player != null) b.Rating = b.Player.RatingFor(game);
        // the cue's mastery shows on it, to both players
        foreach (Seat seat in new[] { a, b })
            if (seat.Player != null && seat.Cue != null) seat.CueLevel = _rules.MasteryLevel(seat.Player.Mastery.TryGetValue(seat.Cue, out int w) ? w : 0);
        var room = new Room(_o, _time, _econ.Rewards, a, b, kind, OnEnd, r => _results.Channel.Writer.TryWrite(r), game) { Cup = cup, CupRound = cup?.Round ?? 0, FromRankedQueue = fromRankedQueue, ClockRule = _clocks.For(kind) };
        _rooms.Add(room);
        foreach (Seat seat in room.Seats)
        {
            if (seat.Player != null) _roomOf[seat.Player] = room;
            if (seat.Session != null) StopWatching(seat.Session);   // playing ends watching
        }
        if (_bp.Shared) Seated(room);
        // a friend-code duel makes the two friends (friends leaderboard)
        if (kind == MatchKind.Friend && a.Player != null && b.Player != null) _results.Friends.Writer.TryWrite((a.Player.Id, b.Player.Id));
        _log.LogInformation("room {Room}: {A} vs {B}, {Kind}, {Game}", room.Id, a.Name, b.Name, kind, Games.Name(game));
        room.Start();
        return room;
    }

    private void OnEnd(Room room)
    {
        if (_bp.Shared) Unseated(room);
        _rooms.Remove(room);
        foreach (Session v in room.Spectators) _watching.Remove(v);
        room.Spectators.Clear();
        _results.Matches.Writer.TryWrite(new MatchRecord(room.Id, room.Kind, room.Seats[0].Player?.Id, room.Seats[1].Player?.Id,
            room.Winner, room.EndReason ?? "unknown", room.Replay.Write(), Games.Name(room.Game)));
        // the players are free before the cup pairs its next match (they may be in it)
        foreach (Seat seat in room.Seats) if (seat.Player != null && _roomOf.TryGetValue(seat.Player, out Room r) && r == room) _roomOf.Remove(seat.Player);
        if (room.Cup is { Abandoned: false } && room.Cup.MatchOf(room) is var (a, b) && room.Winner >= 0)
        {
            Seat w = room.Seats[room.Winner];
            bool aWon = w.Player != null ? w.Player == a.Seat.Player : a.Seat.Player == null;
            CupDecided(room.Cup, a, b, aWon);
            if (room.Cup.RoundOver) AdvanceCup(room.Cup);
            else TellCup(room.Cup);
        }
        // a cup pair may have been waiting for one of these players
        foreach (QuickCup c in _runningCups.ToList()) StartPairs(c);
    }

    /// <summary>A new code for this session's duel of <paramref name="game"/> (unique on every server).</summary>
    private string MakeCode(Session s, GameMode game)
    {
        while (true)
        {
            var chars = new char[5];
            for (int i = 0; i < chars.Length; i++) chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
            string code = new(chars);
            if (_bp.AddCode(new FriendCode { Code = code, Key = s.Key, Instance = _bp.Instance, Game = (int)game, PlayerId = s.Player.Id })) return code;
        }
    }
}

/// <summary>Drives the lobby clock: matchmaking, shot clocks, bots, reconnect windows.</summary>
public sealed class LobbyTicker : BackgroundService
{
    private readonly Lobby _lobby;
    private readonly GameOptions _o;
    private readonly ILogger<LobbyTicker> _log;

    public LobbyTicker(Lobby lobby, GameOptions o, ILogger<LobbyTicker> log) { _lobby = lobby; _o = o; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(_o.TickMs));
        while (await timer.WaitForNextTickAsync(ct))
        {
            // with several servers a tick can fail while Redis is unreachable; the clock must keep running
            try { _lobby.Tick(); }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "lobby tick failed"); }
        }
    }
}
