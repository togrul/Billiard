using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Cluster;

namespace Kiy.Server;

/// <summary>
/// Tournaments on several servers (ADR 0004 §9). Every tournament has exactly one owner server, held with the same lease as a
/// room's host (a key → server in the backplane, valid while that server's heartbeat lives):
/// <list type="bullet">
/// <item>"q:&lt;game&gt;": the quick cup gathering of a game (the first server a player joined it on);</item>
/// <item>"c:&lt;cup id&gt;": a cup being played (quick, daily or a Grand Prix final; the server that started it);</item>
/// <item>"daily": the daily cup's registration; "gp:&lt;weekend&gt;": a Grand Prix final waiting for its start.</item>
/// </list>
/// Players whose socket is on another server sit in the owner's cups and rooms through relayed sessions, as in a ranked room.
/// The owner saves the state after every change (before paying a place); when its heartbeat expires another server claims the
/// key, loads the state and goes on (matches that were being played start again; places already decided are paid again, which
/// the payment keys make a no-op). A save fails once another server holds the key: the old owner then drops the tournament.
/// With one server (<see cref="IBackplane.Shared"/> false) none of this runs: <see cref="Persist"/> is a no-op and
/// <see cref="Reach"/> is the local session.
/// </summary>
public sealed partial class Lobby
{
    private const string DailyKey = "daily";
    private readonly HashSet<string> _owned = new();                    // tournament keys this server holds
    private readonly Dictionary<string, string> _remoteCup = new();     // a socket here → the key of the quick cup it gathers in elsewhere
    private List<PlayerCard> _gpCards;                                   // the scheduled final's finalists (several servers)
    private string _dailyRunning;                                        // the daily cup this server started last (several servers)

    /// <summary>Several servers share the lobby (ADR 0004).</summary>
    public bool Clustered => _bp.Shared;

    private static string QKey(GameMode game) => "q:" + (int)game;
    private static string CKey(QuickCup cup) => "c:" + cup.Id;
    private static string GpKey(string weekend) => "gp:" + weekend;
    private static string KeyOf(QuickCup cup) => cup.Started ? CKey(cup) : QKey(cup.Game);
    private static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);

    private T Read<T>(string json) where T : class
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<T>(json, Backplane.Json); }
        catch (JsonException e) { _log.LogWarning(e, "bad tournament state"); return null; }
    }

    // ---------------------------------------------------------------- reaching a player

    /// <summary>
    /// The player's session as seen from here: the socket on this server, or (several servers) a relay to the server holding it.
    /// Null when the player is online nowhere.
    /// </summary>
    private Session Reach(Player p)
    {
        if (p == null) return null;
        if (_online.TryGetValue(p.Id, out Session s)) return s;
        if (!_bp.Shared) return null;
        Presence at = _bp.Where(p.Id);
        return at == null || at.Instance == _bp.Instance ? null : RelayAs(at.Key, at.Instance, p);
    }

    /// <summary>A Grand Prix finalist by id: the account cached here, or the card saved with the final.</summary>
    private Session ReachId(string id, List<PlayerCard> cards)
    {
        Player p = _accounts.Cached(id);
        if (p == null && cards?.FirstOrDefault(c => c.Id == id) is PlayerCard card) p = _accounts.Adopt(card);
        return p == null ? null : Reach(p);
    }

    /// <summary>
    /// A relay for a tournament seat. Kept while the player sits in a room here; otherwise freed after a while and made again when needed
    /// (the player may reconnect to another server meanwhile: <see cref="Reach"/> asks where they are each time).
    /// </summary>
    private Session RelayAs(string key, string instance, Player p)
    {
        if (_relays.TryGetValue(key, out Session old) && old.Player != p && !(_roomOf.TryGetValue(old.Player, out Room seated) && seated.SeatOf(old) >= 0))
        {
            // a viewer's stand-in: the real account takes over its relay (and keeps watching)
            _relays.Remove(key);
            Session fresh = Relay(key, instance, p);
            if (_watching.Remove(old, out Room watched))
            {
                watched.Spectators.Remove(old);
                watched.Spectators.Add(fresh);
                _watching[fresh] = watched;
            }
        }
        Session r = Relay(key, instance, p);
        if (!_roomOf.ContainsKey(p)) _relayFree[key] = Environment.TickCount64;
        return r;
    }

    /// <summary>Playing a match on this server, or (several servers) in a room hosted by another live server.</summary>
    private bool Busy(Player p)
    {
        if (p == null) return false;
        if (_roomOf.ContainsKey(p)) return true;
        return _bp.Shared && _bp.RoomHostOf(p.Id) is string host && host != _bp.Instance;
    }

    private Player PlayerOf(PlayerCard card) => _accounts.Cached(card.Id) ?? _accounts.Adopt(card);

    // ---------------------------------------------------------------- the socket's side

    /// <summary>The gathering of this game is owned by another server: the join goes there. False: it is this server's.</summary>
    private bool JoinRemoteCup(Session s, GameMode game)
    {
        // already gathering elsewhere: that owner answers with its cup (as on one server)
        string key = _remoteCup.TryGetValue(s.Key, out string mine) ? mine : QKey(game);
        string owner = Own(key);   // its owner died: this server takes the gathering over (the player is then in it here)
        if (owner == _bp.Instance) { _remoteCup.Remove(s.Key); return false; }
        _remoteCup[s.Key] = key;
        _bp.Send(owner, new ClusterMsg { T = "cup_join", Game = (int)game, B = new QueueEntry(s, game, Now, _bp.Instance) });
        return true;
    }

    /// <summary>Leaves a quick cup gathering on another server (the cup_leave button, a closed socket).</summary>
    private void LeaveRemoteCup(Session s)
    {
        if (!_remoteCup.Remove(s.Key, out string key)) return;
        if (_bp.Owner(key) is string owner && owner != _bp.Instance) _bp.Send(owner, new ClusterMsg { T = "cup_leave", Id = s.Player.Id });
    }

    /// <summary>Registers for (or leaves) the daily cup at the server that owns its registration.</summary>
    private void DailyShared(Session s, bool join)
    {
        string owner = Own(DailyKey);
        if (owner == _bp.Instance) DailyHere(s, join);
        else _bp.Send(owner, new ClusterMsg { T = "daily", Flag = join, B = new QueueEntry(s, GameMode.EightBall, Now, _bp.Instance) });
    }

    private void DailyHere(Session s, bool join)
    {
        if (join)
        {
            if (!_dailyRegistered.Contains(s.Player))
            {
                if (_dailyRegistered.Count == 0) _dailyAt = NextDailyStart();
                _dailyRegistered.Add(s.Player);
            }
        }
        else if (_dailyRegistered.Remove(s.Player) && _dailyRegistered.Count == 0) _dailyAt = null;
        PersistDaily();
        TellDaily(s);
    }

    /// <summary>The daily cup as a server that does not own its registration sees it (from the saved states).</summary>
    private DailyDto DailyElsewhere(Player p)
    {
        DailySignup d = Read<DailySignup>(_bp.Load(DailyKey));
        DateTimeOffset at = d is { AtMs: > 0 } ? FromMs(d.AtMs) : NextDailyStart();
        CupState run = d?.Running != null ? Read<CupState>(_bp.Load("c:" + d.Running)) : null;
        if (run?.Finished == true) run = null;
        return new DailyDto
        {
            registered = d?.Players.Any(c => c.Id == p.Id) == true, players = d?.Players.Count ?? 0,
            secondsToStart = (int)Math.Max(0, Math.Ceiling((at - Now).TotalSeconds)),
            running = run != null, playing = run?.Entries.Any(e => e.Player?.Id == p.Id && !e.Out) == true, size = _rules.Tournaments.dailyCup.size,
            code = run?.Id, game = Games.Name(run != null ? (GameMode)run.Game : LiveOps.CupGame(_rules, _econ, at)),
        };
    }

    /// <summary>When this player's Grand Prix final (owned by another server) starts, in seconds; -1 when not in one.</summary>
    private int FinalElsewhereIn(string playerId)
    {
        string key = GpKey(_rules.GrandPrixWindow(Now).weekend);
        if (_owned.Contains(key)) return -1;
        FinalPlan plan = Read<FinalPlan>(_bp.Load(key));
        return plan != null && plan.Ids.Contains(playerId) ? (int)Math.Max(0, Math.Ceiling((FromMs(plan.AtMs) - Now).TotalSeconds)) : -1;
    }

    // ---------------------------------------------------------------- the owner's side

    /// <summary>Claims the key (taking over the saved state of an owner that died) and returns its live owner.</summary>
    private string Own(string key)
    {
        string owner = _bp.Claim(key);
        if (owner == _bp.Instance && _owned.Add(key)) Restore(key);
        return owner;
    }

    private void DropKey(string key)
    {
        _owned.Remove(key);
        _bp.Drop(key);
    }

    /// <summary>
    /// Saves the cup for a server that may take it over. False when another server owns it now: this one has dropped it
    /// and must neither pay nor start anything for it. Always true with one server.
    /// </summary>
    private bool Persist(QuickCup cup)
    {
        if (!_bp.Shared) return true;
        if (cup.Abandoned) return false;
        string key = KeyOf(cup);
        if ((_owned.Contains(key) || Own(key) == _bp.Instance) && _bp.Save(key, JsonSerializer.Serialize(StateOf(cup), Backplane.Json))) return true;
        Lost(key);
        cup.Abandon();
        return false;
    }

    /// <summary>A gathering emptied, or started (it continues under its own key): its saved state goes; the lease stays.</summary>
    private void Cleared(QuickCup cup)
    {
        if (!_bp.Shared) return;
        string key = QKey(cup.Game);
        if (_owned.Contains(key) && !_bp.Save(key, null)) Lost(key);
    }

    /// <summary>A cup is over: its key goes (the daily registration forgets it).</summary>
    private void CupOver(QuickCup cup)
    {
        if (!_bp.Shared) return;
        DropKey(CKey(cup));
        if (_dailyRunning == cup.Id) { _dailyRunning = null; PersistDaily(); }
    }

    private void PersistDaily()
    {
        if (!_bp.Shared || !_owned.Contains(DailyKey)) return;
        var d = new DailySignup
        {
            AtMs = _dailyAt?.ToUnixTimeMilliseconds() ?? 0, Players = _dailyRegistered.Select(PlayerCard.Of).ToList(), Running = _dailyRunning,
        };
        if (!_bp.Save(DailyKey, JsonSerializer.Serialize(d, Backplane.Json))) Lost(DailyKey);
    }

    private void PersistFinal()
    {
        if (!_bp.Shared || _gpFinal is not { } f) return;
        string key = GpKey(f.weekend);
        var plan = new FinalPlan { Weekend = f.weekend, AtMs = f.at.ToUnixTimeMilliseconds(), Ids = f.ids, Cards = _gpCards ?? new List<PlayerCard>() };
        if (!_bp.Save(key, JsonSerializer.Serialize(plan, Backplane.Json))) Lost(key);
    }

    private static CupState StateOf(QuickCup cup) => new()
    {
        Id = cup.Id, GrandPrix = cup.GrandPrix, Size = cup.Size, Round = cup.Round, Game = (int)cup.Game, Daily = cup.Daily, Finished = cup.Finished,
        OpenedMs = cup.Opened.ToUnixTimeMilliseconds(), Absent = cup.Absent,
        Entries = cup.Entries.Select(e => new CupSeatState
        {
            Player = e.Seat.Player != null ? PlayerCard.Of(e.Seat.Player) : null,
            Name = e.Seat.Name, Cue = e.Seat.Cue, Table = e.Seat.Table, Balls = e.Seat.Balls, Loadout = e.Seat.Loadout,
            Rating = e.Seat.Rating, BotLevel = e.Seat.BotLevel, Place = e.Place, Out = e.Out,
        }).ToList(),
        Alive = cup.Started ? cup.Alive.Select(e => cup.Entries.IndexOf(e)).ToArray() : null,
    };

    private QuickCup CupOf(CupState st)
    {
        var cup = new QuickCup(st.Size, FromMs(st.OpenedMs), st.Daily, st.Id) { GrandPrix = st.GrandPrix, Game = (GameMode)st.Game, Absent = st.Absent };
        foreach (CupSeatState e in st.Entries)
            cup.Entries.Add(new QuickCup.Entry
            {
                Out = e.Out, Place = e.Place,
                Seat = new Seat
                {
                    Player = e.Player != null ? PlayerOf(e.Player) : null, Name = e.Name, Rating = e.Rating, BotLevel = e.BotLevel,
                    Cue = e.Cue, Table = e.Table, Balls = e.Balls, Loadout = e.Loadout ?? Array.Empty<string>(),
                },
            });
        if (st.Round > 0) cup.Restore(st.Round, (st.Alive ?? Array.Empty<int>()).Select(i => cup.Entries[i]).ToList(), st.Finished);
        return cup;
    }

    /// <summary>Goes on with a tournament whose saved state this server just took over.</summary>
    private void Restore(string key)
    {
        string json = _bp.Load(key);
        if (json == null) return;
        _log.LogInformation("taking over tournament {Key}", key);
        if (key == DailyKey)
        {
            if (Read<DailySignup>(json) is not { } d) return;
            foreach (PlayerCard c in d.Players)
            {
                Player p = PlayerOf(c);
                if (!_dailyRegistered.Contains(p)) _dailyRegistered.Add(p);
            }
            if (d.AtMs > 0) _dailyAt = FromMs(d.AtMs);
            _dailyRunning = d.Running;
            return;
        }
        if (key.StartsWith("gp:", StringComparison.Ordinal))
        {
            if (Read<FinalPlan>(json) is not { } plan || _runningCups.Any(c => c.GrandPrix == plan.Weekend)) return;
            _gpFinal = (plan.Weekend, plan.Ids, FromMs(plan.AtMs));
            _gpCards = plan.Cards;
            return;
        }
        if (Read<CupState>(json) is not { } st) return;
        QuickCup cup = CupOf(st);
        if (!cup.Started)
        {
            // a gathering: its players wait here now (merged into one this server may have started meanwhile)
            if (!_waiting.TryGetValue(cup.Game, out QuickCup into)) _waiting[cup.Game] = into = cup;
            else foreach (QuickCup.Entry e in cup.Entries) if (into.Entries.All(x => x.Seat.Player != e.Seat.Player)) into.Entries.Add(e);
            foreach (QuickCup.Entry e in into.Entries) if (e.Seat.Player != null) _cupOf[e.Seat.Player] = into;
            if (Persist(into)) TellCup(into);
            return;
        }
        if (_runningCups.Any(c => c.Id == cup.Id)) return;
        // places decided before: paid again (a no-op unless the old owner died between deciding and paying)
        foreach (QuickCup.Entry e in cup.Entries)
            if (e.Seat.Player != null && (e.Out || (cup.Finished && e.Place == 1)))
                _results.Cups.Writer.TryWrite(new CupResult(e.Seat.Player, cup.Id, e.Place, cup.Daily, cup.GrandPrix));
        foreach (string id in cup.Absent ?? Array.Empty<string>()) GrandPrixAbsent.Enqueue((cup.GrandPrix, id));
        if (cup.Finished) { DropKey(key); return; }
        if (!cup.Daily)
            foreach (QuickCup.Entry e in cup.Entries)
                if (e.Seat.Player != null && !e.Out) _cupOf[e.Seat.Player] = cup;
        _runningCups.Add(cup);
        TellCup(cup);   // its pairs start on the next tick (matches that were being played start again)
    }

    /// <summary>Another server holds the key now: this one stops running that tournament.</summary>
    private void Lost(string key)
    {
        _owned.Remove(key);
        _log.LogWarning("tournament {Key} is owned by another server now", key);
        if (key == DailyKey) { _dailyRegistered.Clear(); _dailyAt = null; _dailyRunning = null; return; }
        if (key.StartsWith("gp:", StringComparison.Ordinal))
        {
            if (_gpFinal?.weekend == key[3..]) { _gpFinal = null; _gpCards = null; }
            return;
        }
        QuickCup cup = key.StartsWith("q:", StringComparison.Ordinal)
            ? (_waiting.TryGetValue((GameMode)int.Parse(key[2..]), out QuickCup w) ? w : null)
            : _runningCups.FirstOrDefault(c => CKey(c) == key);
        if (cup == null) return;
        cup.Abandon();
        if (cup.Started) _runningCups.Remove(cup);
        else _waiting.Remove(cup.Game);
        foreach (Player p in _cupOf.Where(kv => kv.Value == cup).Select(kv => kv.Key).ToList()) _cupOf.Remove(p);
    }

    /// <summary>
    /// About once a second: give up tournaments another server took over, take over those whose owner died, start cup pairs that
    /// waited for a player busy in a room elsewhere, and forget rooms of servers that died.
    /// </summary>
    private void TickTournaments()
    {
        foreach (string key in _owned.ToList())
            if (_bp.Owner(key) != _bp.Instance) Lost(key);
        foreach (string key in _bp.Orphans()) Own(key);
        foreach (QuickCup cup in _runningCups.ToList()) StartPairs(cup);
        if (_remoteRoom.Count == 0 && _remoteWatch.Count == 0) return;
        var alive = new Dictionary<string, bool>();
        bool Dead(string i) => !(alive.TryGetValue(i, out bool a) ? a : alive[i] = _bp.IsAlive(i));
        foreach (var (k, host) in _remoteRoom.ToList()) if (Dead(host)) _remoteRoom.Remove(k);
        foreach (var (k, host) in _remoteWatch.ToList()) if (Dead(host)) _remoteWatch.Remove(k);
    }

    /// <summary>Tournament messages from other servers (under the lobby's lock).</summary>
    private void OnTournamentMsg(ClusterMsg m)
    {
        switch (m.T)
        {
            case "cup_join":
            {
                QueueEntry e = m.B;
                GameMode game = (GameMode)m.Game;
                Player p = _accounts.Adopt(e.Player);
                if (_cupOf.TryGetValue(p, out QuickCup mine)) { RelayAs(e.Key, e.Instance, p).Send(mine.Describe("cup")); break; }
                string owner = Own(QKey(game));
                if (owner != _bp.Instance) { _bp.Send(owner, new ClusterMsg { T = "cup_join", Game = m.Game, B = e }); break; }   // the lease moved
                JoinCup(RelayAs(e.Key, e.Instance, p), game);
                break;
            }
            case "cup_leave":
            {
                Player p = _waiting.Values.SelectMany(c => c.Entries).Select(x => x.Seat.Player).FirstOrDefault(x => x?.Id == m.Id);
                if (p != null) LeaveWaiting(p);
                break;
            }
            case "daily":
            {
                QueueEntry e = m.B;
                string owner = Own(DailyKey);
                if (owner != _bp.Instance) { _bp.Send(owner, new ClusterMsg { T = "daily", Flag = m.Flag, B = e }); break; }
                DailyHere(RelayAs(e.Key, e.Instance, _accounts.Adopt(e.Player)), m.Flag);
                break;
            }
        }
    }
}
