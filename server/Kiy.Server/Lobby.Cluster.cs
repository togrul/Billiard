using Kiy.Core;
using Kiy.Server.Cluster;

namespace Kiy.Server;

/// <summary>
/// Several servers (ADR 0004). A room lives on one server, the host: the server of the player who queued first
/// (ranked) or who made the code (friend duel). The other player's socket stays where it is; their seat on the host is a
/// relayed <see cref="Session"/> whose messages go over the backplane to the server holding the socket, and what they send
/// to the room ("shot", "aim", "emote", "leave") comes back the same way. Nothing changes on the phone or in the proxy.
/// With one server (<see cref="IBackplane.Shared"/> false) none of this runs.
/// </summary>
public sealed partial class Lobby
{
    private readonly IBackplane _bp;
    private readonly Accounts _accounts;
    private readonly Dictionary<string, Session> _byKey = new();          // sockets of this server, by session key
    private readonly Dictionary<string, Session> _relays = new();         // seats and viewers here whose socket is on another server
    private readonly Dictionary<string, long> _relayFree = new();         // relays of ended rooms (kept a while: results still reach them)
    private readonly Dictionary<string, string> _remoteRoom = new();      // a socket here → the server hosting its room
    private readonly Dictionary<string, string> _remoteWatch = new();     // a socket here → the server hosting the room it watches
    private long _liveSentAt;

    private const long RelayKeepMs = 60_000;

    /// <summary>An admin action for a player whose socket is on this server: (player id, what, code). Wired in Program.cs.</summary>
    public event Action<string, string, string> PlayerPushed;

    /// <summary>Online on any server.</summary>
    public bool IsOnline(string playerId) => SessionOf(playerId) != null || (_bp.Shared && _bp.Where(playerId) != null);

    /// <summary>
    /// Tells the server holding the player's socket to run an admin action there ("profile": reload and send the profile,
    /// "kick"/"ban" with an error code). False when the player is not online on another server.
    /// </summary>
    public bool PushElsewhere(string playerId, string what, string code = null)
    {
        if (!_bp.Shared) return false;
        Presence at = _bp.Where(playerId);
        if (at == null || at.Instance == _bp.Instance) return false;
        _bp.Send(at.Instance, new ClusterMsg { T = "push", Id = playerId, Text = what, Key = code });
        return true;
    }

    /// <summary>The config files changed (admin panel): phones here get the catalog and prices; other servers reload first.</summary>
    public void ConfigChanged(bool catalog)
    {
        ReloadClocks();
        TellConfig(catalog);
        if (_bp.Shared) _bp.Send(null, new ClusterMsg { T = "config", Flag = catalog });
    }

    private void TellConfig(bool catalog)
    {
        // phones online get a changed catalog (new items, names, looks) at once; then the prices on top of it
        if (catalog) BroadcastLocal(new Msg { t = "catalog", code = _econ.CatalogHash, data = _econ.CatalogJson });
        BroadcastLocal(new Msg { t = "prices", data = _econ.PricesJson() });
    }

    private string RemoteRoomOf(Session s) => _remoteRoom.Count > 0 && _remoteRoom.TryGetValue(s.Key, out string host) ? host : null;

    private Session RelayOf(string playerId) => _relays.Values.FirstOrDefault(r => r.Player.Id == playerId && !_watching.ContainsKey(r));

    private int CurrentRating(QueueEntry e) => _byKey.TryGetValue(e.Key, out Session s) ? s.Player.RatingFor((GameMode)e.Game) : e.Rating;

    private Session Relay(string key, string instance, Player p)
    {
        _relayFree.Remove(key);
        if (_relays.TryGetValue(key, out Session r)) return r;
        r = new Session(p, key, instance,
            text => _bp.Send(instance, new ClusterMsg { T = "to", Key = key, Text = text }),
            () => _bp.Send(instance, new ClusterMsg { T = "kick", Key = key }));
        _relays[key] = r;
        return r;
    }

    // ---------------------------------------------------------------- the socket's side

    /// <summary>The account is online here now; a session on another server is replaced (as on one server).</summary>
    private void ConnectShared(Session s)
    {
        Presence old = _bp.SetOnline(s.Player.Id, new Presence(_bp.Instance, s.Key));
        if (old != null && old.Instance != _bp.Instance) _bp.Send(old.Instance, new ClusterMsg { T = "kick", Key = old.Key, Text = "replaced" });
    }

    /// <summary>Back in a match hosted elsewhere: the host reattaches the seat (and sends match_start with resume).</summary>
    private bool AttachRemote(Session s)
    {
        string host = _bp.RoomHostOf(s.Player.Id);
        if (host == null || host == _bp.Instance) return false;
        _remoteRoom[s.Key] = host;
        _bp.Send(host, new ClusterMsg { T = "attach", Key = s.Key, Id = s.Player.Id });
        return true;
    }

    /// <summary>The code was made on another server: the duel is played there.</summary>
    private void JoinRemote(Session s, FriendCode invite)
    {
        _bp.Dequeue(s.Key);
        _bp.Send(invite.Instance, new ClusterMsg { T = "friend", Key = invite.Key, Game = invite.Game, B = new QueueEntry(s, (GameMode)invite.Game, Now, _bp.Instance) });
    }

    /// <summary>The watchable rooms of every server, best first (the same order as <see cref="LiveOrder"/>).</summary>
    private List<LiveEntry> SharedLive() =>
        LiveOrder().Select(LiveEntryOf).Concat(_bp.Live()).OrderByDescending(e => e.Rank).Take(10).ToList();

    private LiveEntry LiveEntryOf(Room r) => new() { Instance = _bp.Instance, Rank = Rank(r), Row = LiveRow(r) };

    private static long Rank(Room r) =>
        ((r.Cup?.GrandPrix != null ? 1L : 0) << 42) | ((IsDailyFinal(r) ? 1L : 0) << 41)
        | ((r.Seats[0].Player != null && r.Seats[1].Player != null ? 1L : 0) << 40) | (uint)Math.Max(0, Math.Max(r.Seats[0].Rating, r.Seats[1].Rating));

    private void SpectateShared(Session s, string id)
    {
        Room target;
        string host = null, roomId = id;
        if (id.Length == 0)
        {
            LiveEntry best = SharedLive().FirstOrDefault();
            roomId = best?.Row.id;
            target = best?.Instance == _bp.Instance ? _rooms.FirstOrDefault(r => r.Id == roomId && !r.Finished) : null;
            if (best != null && best.Instance != _bp.Instance) host = best.Instance;
        }
        else
        {
            target = _rooms.FirstOrDefault(r => r.Id == id && !r.Finished);
            if (target == null) host = _bp.RoomHost(id);
        }
        if (target == null && (host == null || host == _bp.Instance)) { s.Error("no_live"); return; }
        StopWatching(s);
        if (target != null)
        {
            target.Spectators.Add(s);
            _watching[s] = target;
            s.Send(target.SpectateMsg());
            return;
        }
        _remoteWatch[s.Key] = host;
        _bp.Send(host, new ClusterMsg { T = "watch", Key = s.Key, Id = roomId, Player = new PlayerCard { Id = s.Player.Id, Name = s.Player.Name } });
    }

    /// <summary>A match result relayed from the host: this server's copy of the player follows (the host saves it).</summary>
    private static void ApplyResult(Player p, Msg end)
    {
        if (end == null || end.you == -1 || string.IsNullOrEmpty(end.game)) return;
        bool won = end.wins > p.Wins;
        if (end.delta != 0) p.Rated(Games.Parse(end.game), end.delta, won);
        p.Wins = end.wins; p.Losses = end.losses;
    }

    // ---------------------------------------------------------------- the host's side

    /// <summary>A ranked pair: played on the server of the one who queued first.</summary>
    private void StartPair(QueueEntry a, QueueEntry b)
    {
        if (a.Instance != _bp.Instance) { _bp.Send(a.Instance, new ClusterMsg { T = "pair", A = a, B = b }); return; }
        _byKey.TryGetValue(a.Key, out Session sa);
        bool bHere = b.Instance == _bp.Instance;
        Session sb = bHere ? (_byKey.TryGetValue(b.Key, out Session lb) ? lb : null) : null;
        if (!bHere && sa != null && _bp.Where(b.Player.Id)?.Key == b.Key) sb = Relay(b.Key, b.Instance, _accounts.Adopt(b.Player));
        if (sa == null || sb == null)
        {
            // one of them left meanwhile: the other keeps waiting (with the time already waited)
            if (sa != null) _bp.Enqueue(a);
            else if (!bHere || sb != null) _bp.Enqueue(b);
            return;
        }
        StartRoom(HumanSeat(sa), HumanSeat(sb), MatchKind.Ranked, game: (GameMode)a.Game);
    }

    /// <summary>The room is in the directory; servers holding a relayed seat's socket learn where it is played.</summary>
    private void Seated(Room room)
    {
        _bp.SetRoom(room.Id, room.Seats.Where(x => x.Player != null).Select(x => x.Player.Id).ToList());
        foreach (Seat seat in room.Seats)
        {
            if (seat.Session is { Relayed: true } r) _bp.Send(r.Instance, new ClusterMsg { T = "seated", Key = r.Key, Id = room.Id });
            else if (seat.Session != null) _remoteRoom.Remove(seat.Session.Key);   // a room of a server that died is over for this socket
        }
    }

    private void Unseated(Room room)
    {
        _bp.ClearRoom(room.Id, room.Seats.Where(x => x.Player != null).Select(x => x.Player.Id).ToList());
        foreach (Seat seat in room.Seats)
        {
            if (seat.Session is not { Relayed: true } r) continue;
            _bp.Send(r.Instance, new ClusterMsg { T = "room_over", Key = r.Key });
            _relayFree[r.Key] = Environment.TickCount64;
        }
        foreach (Session v in room.Spectators)
        {
            if (!v.Relayed) continue;
            _bp.Send(v.Instance, new ClusterMsg { T = "room_over", Key = v.Key });
            _relays.Remove(v.Key);
        }
    }

    private void TickShared()
    {
        long ms = Environment.TickCount64;
        if (ms - _liveSentAt < 1000) return;
        _liveSentAt = ms;
        _bp.SetLive(LiveOrder().Select(LiveEntryOf).ToList());
        foreach (var (key, since) in _relayFree.ToList())
        {
            if (ms - since < RelayKeepMs) continue;
            _relayFree.Remove(key);
            if (_relays.TryGetValue(key, out Session r) && !_roomOf.TryGetValue(r.Player, out _)) _relays.Remove(key);
        }
        TickTournaments();
    }

    // ---------------------------------------------------------------- messages from other servers

    private void OnCluster(ClusterMsg m)
    {
        switch (m.T)
        {
            case "config":
                _econ.Reload();
                _rules.Reload();
                ReloadClocks();
                TellConfig(m.Flag);
                return;
            case "push":
                PlayerPushed?.Invoke(m.Id, m.Text, m.Key);
                return;
        }
        lock (_gate)
        {
            switch (m.T)
            {
                case "broadcast":
                    foreach (Session s in _online.Values.ToList()) s.SendText(m.Text);
                    break;
                case "to":
                    if (!_byKey.TryGetValue(m.Key, out Session to)) break;
                    if (m.Text.StartsWith("{\"t\":\"match_end\"", StringComparison.Ordinal) && Wire.Read(m.Text) is Msg end)
                    {
                        // over for this phone the moment it hears so: whatever it sends next is handled here again
                        if (end.you == -1) _remoteWatch.Remove(m.Key);
                        else if (_remoteRoom.Remove(m.Key)) ApplyResult(to.Player, end);
                    }
                    else if (m.Text.StartsWith("{\"t\":\"cup_end\"", StringComparison.Ordinal)) _remoteCup.Remove(m.Key);
                    to.SendText(m.Text);
                    break;
                case "kick":
                    if (!_byKey.TryGetValue(m.Key, out Session k)) break;
                    if (m.Text == "replaced")
                    {
                        // the account connected to another server: as on one server, this session is forgotten and told why
                        if (_online.TryGetValue(k.Player.Id, out Session cur) && cur == k) _online.Remove(k.Player.Id);
                        Forget(k);
                        k.Error("replaced");
                        _ = Task.Delay(300).ContinueWith(_ => k.Kick());   // the phone reads why before the socket closes
                        break;
                    }
                    k.Kick();
                    break;
                case "seated":
                    if (!_byKey.TryGetValue(m.Key, out Session seated)) break;
                    StopWatching(seated);   // playing ends watching
                    _remoteRoom[m.Key] = m.From;
                    break;
                case "room_over":
                    if (_remoteRoom.TryGetValue(m.Key, out string h) && h == m.From) _remoteRoom.Remove(m.Key);
                    if (_remoteWatch.TryGetValue(m.Key, out string w) && w == m.From) _remoteWatch.Remove(m.Key);
                    break;
                case "pair":
                    StartPair(m.A, m.B);
                    break;
                case "friend":
                {
                    QueueEntry guest = m.B;
                    if (!_byKey.TryGetValue(m.Key, out Session creator) || _roomOf.ContainsKey(creator.Player))
                    {
                        _bp.Send(m.From, new ClusterMsg { T = "to", Key = guest.Key, Text = Wire.Write(new Msg { t = "error", error = "code_not_found" }) });
                        break;
                    }
                    _bp.Dequeue(creator.Key);
                    Session g = Relay(guest.Key, guest.Instance, _accounts.Adopt(guest.Player));
                    StartRoom(HumanSeat(creator), HumanSeat(g), MatchKind.Friend, game: (GameMode)m.Game);   // the joiner plays the creator's game
                    break;
                }
                case "attach":
                {
                    Player p = _roomOf.Keys.FirstOrDefault(x => x.Id == m.Id);
                    if (p == null || _roomOf[p].Finished) { _bp.Send(m.From, new ClusterMsg { T = "room_over", Key = m.Key }); break; }
                    _roomOf[p].Reattach(Relay(m.Key, m.From, p));
                    break;
                }
                case "detach":
                    if (!_relays.Remove(m.Key, out Session gone)) break;
                    _relayFree.Remove(m.Key);
                    StopWatching(gone);
                    if (_roomOf.TryGetValue(gone.Player, out Room room) && room.SeatOf(gone) >= 0) room.Detach(gone);
                    break;
                case "input":
                    if (_relays.TryGetValue(m.Key, out Session from) && Wire.Read(m.Text) is Msg input && input.t is "shot" or "aim" or "emote" or "phrase" or "leave" or "pong")
                        Handle(from, input);
                    break;
                case "watch":
                {
                    Room target = _rooms.FirstOrDefault(r => r.Id == m.Id && !r.Finished);
                    if (target == null)
                    {
                        _bp.Send(m.From, new ClusterMsg { T = "to", Key = m.Key, Text = Wire.Write(new Msg { t = "error", error = "no_live" }) });
                        _bp.Send(m.From, new ClusterMsg { T = "room_over", Key = m.Key });
                        break;
                    }
                    // a viewer only receives: a stand-in player is enough
                    // (the account itself when this server knows it: the same relay may also carry a cup seat)
                    Session v = Relay(m.Key, m.From, _accounts.Cached(m.Player.Id) ?? new Player { Id = m.Player.Id, Name = m.Player.Name });
                    StopWatching(v);
                    target.Spectators.Add(v);
                    _watching[v] = target;
                    v.Send(target.SpectateMsg());
                    break;
                }
                case "unwatch":
                    if (_relays.Remove(m.Key, out Session viewer)) StopWatching(viewer);
                    break;
                default:
                    OnTournamentMsg(m);
                    break;
            }
        }
    }
}
