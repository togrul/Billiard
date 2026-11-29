using System.Threading.Channels;

namespace Kiy.Server.Cluster;

/// <summary>
/// State that several <see cref="MemoryBackplane"/>s of one process share (tests of the cluster logic without Redis).
/// A lone backplane has a hub of its own.
/// </summary>
public sealed class MemoryHub
{
    internal readonly object Gate = new();
    internal readonly List<QueueEntry> Queue = new();                       // in queue order, all games (only the same game pairs)
    internal readonly Dictionary<string, FriendCode> Codes = new();
    internal readonly Dictionary<string, Presence> Online = new();
    internal readonly Dictionary<string, (string instance, string room)> RoomOf = new();
    internal readonly Dictionary<string, string> Rooms = new();
    internal readonly Dictionary<string, List<LiveEntry>> LiveRows = new();
    internal readonly Dictionary<string, MemoryBackplane> Members = new();
    internal readonly Dictionary<string, string> Owners = new();             // tournament key → owner
    internal readonly Dictionary<string, string> States = new();             // tournament key → saved state

    internal bool Alive(string instance) => Members.ContainsKey(instance);
}

/// <summary>The cluster state in this process: one server (the default) or, sharing a <see cref="MemoryHub"/>, a test cluster.</summary>
public sealed class MemoryBackplane : IBackplane
{
    private readonly MemoryHub _hub;
    private readonly Channel<ClusterMsg> _inbox = Channel.CreateUnbounded<ClusterMsg>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task _reader;

    public string Instance { get; }
    public bool Shared { get; }
    public event Action<ClusterMsg> Received;

    /// <summary>One server on its own: nothing is shared.</summary>
    public MemoryBackplane() : this(new MemoryHub(), "local", shared: false) { }

    public MemoryBackplane(MemoryHub hub, string instance, bool shared = true)
    {
        _hub = hub; Instance = instance; Shared = shared;
        lock (hub.Gate) hub.Members[instance] = this;
        // messages are handed over on a reader of their own, in order, never on the sender's thread (and lock)
        _reader = Task.Run(async () =>
        {
            await foreach (ClusterMsg m in _inbox.Reader.ReadAllAsync())
            {
                try { Received?.Invoke(m); }
                catch (Exception) { /* a bad message must not stop the others */ }
            }
        });
    }

    public void Enqueue(QueueEntry e)
    {
        lock (_hub.Gate)
        {
            int at = _hub.Queue.FindIndex(q => q.Key == e.Key);
            if (at >= 0 && _hub.Queue[at].Game != e.Game) { _hub.Queue.RemoveAt(at); at = -1; }
            if (at < 0) _hub.Queue.Add(e);
        }
    }

    public void Dequeue(string sessionKey)
    {
        lock (_hub.Gate) _hub.Queue.RemoveAll(q => q.Key == sessionKey);
    }

    public List<(QueueEntry A, QueueEntry B)> Pair(DateTimeOffset now, int window, int perSecond, Func<QueueEntry, int> rating = null)
    {
        rating ??= e => e.Rating;
        var pairs = new List<(QueueEntry, QueueEntry)>();
        lock (_hub.Gate)
        {
            List<QueueEntry> q = _hub.Queue;
            q.RemoveAll(e => !_hub.Alive(e.Instance));
            int Window(TimeSpan waited) => window + (int)(perSecond * waited.TotalSeconds);
            for (int i = 0; i < q.Count; i++)
            {
                for (int j = i + 1; j < q.Count; j++)
                {
                    QueueEntry a = q[i], b = q[j];
                    if (a.Game != b.Game || a.Newbie != b.Newbie) continue;
                    int gap = Math.Abs(rating(a) - rating(b));
                    if (gap > Math.Min(Window(now - a.At), Window(now - b.At))) continue;
                    q.RemoveAt(j); q.RemoveAt(i);
                    pairs.Add((a, b));
                    i--;
                    break;
                }
            }
        }
        return pairs;
    }

    public List<QueueEntry> TakeWaiting(string instance, DateTimeOffset now, TimeSpan after)
    {
        var taken = new List<QueueEntry>();
        lock (_hub.Gate)
        {
            for (int i = _hub.Queue.Count - 1; i >= 0; i--)
            {
                QueueEntry e = _hub.Queue[i];
                if (e.Instance != instance || now - e.At < after) continue;
                _hub.Queue.RemoveAt(i);
                taken.Add(e);
            }
        }
        return taken;
    }

    public int QueueCount { get { lock (_hub.Gate) return _hub.Queue.Count; } }

    public bool AddCode(FriendCode c)
    {
        lock (_hub.Gate) return _hub.Codes.TryAdd(c.Code, c);
    }

    public FriendCode TakeCode(string code, string joinerKey)
    {
        lock (_hub.Gate)
        {
            if (!_hub.Codes.TryGetValue(code, out FriendCode c)) return null;
            if (!_hub.Alive(c.Instance)) { _hub.Codes.Remove(code); return null; }
            if (c.Key == joinerKey) return null;
            _hub.Codes.Remove(code);
            return c;
        }
    }

    public void RemoveCodes(string sessionKey)
    {
        lock (_hub.Gate)
            foreach (string code in _hub.Codes.Where(c => c.Value.Key == sessionKey).Select(c => c.Key).ToList()) _hub.Codes.Remove(code);
    }

    public Presence SetOnline(string playerId, Presence at)
    {
        lock (_hub.Gate)
        {
            _hub.Online.TryGetValue(playerId, out Presence old);
            _hub.Online[playerId] = at;
            return old != null && _hub.Alive(old.Instance) ? old : null;
        }
    }

    public void SetOffline(string playerId, string sessionKey)
    {
        lock (_hub.Gate)
            if (_hub.Online.TryGetValue(playerId, out Presence p) && p.Key == sessionKey) _hub.Online.Remove(playerId);
    }

    public Presence Where(string playerId)
    {
        lock (_hub.Gate) return _hub.Online.TryGetValue(playerId, out Presence p) && _hub.Alive(p.Instance) ? p : null;
    }

    public void SetRoom(string roomId, IReadOnlyList<string> playerIds)
    {
        lock (_hub.Gate)
        {
            _hub.Rooms[roomId] = Instance;
            foreach (string id in playerIds) _hub.RoomOf[id] = (Instance, roomId);
        }
    }

    public void ClearRoom(string roomId, IReadOnlyList<string> playerIds)
    {
        lock (_hub.Gate)
        {
            _hub.Rooms.Remove(roomId);
            foreach (string id in playerIds)
                if (_hub.RoomOf.TryGetValue(id, out var r) && r.room == roomId) _hub.RoomOf.Remove(id);
        }
    }

    public string RoomHostOf(string playerId)
    {
        lock (_hub.Gate) return _hub.RoomOf.TryGetValue(playerId, out var r) && _hub.Alive(r.instance) ? r.instance : null;
    }

    public string RoomHost(string roomId)
    {
        lock (_hub.Gate) return _hub.Rooms.TryGetValue(roomId, out string i) && _hub.Alive(i) ? i : null;
    }

    public void SetLive(List<LiveEntry> rows)
    {
        lock (_hub.Gate) _hub.LiveRows[Instance] = rows;
    }

    public List<LiveEntry> Live()
    {
        lock (_hub.Gate)
            return _hub.LiveRows.Where(kv => kv.Key != Instance && _hub.Alive(kv.Key)).SelectMany(kv => kv.Value).ToList();
    }

    public bool IsAlive(string instance)
    {
        lock (_hub.Gate) return instance == Instance || _hub.Alive(instance);
    }

    public string Claim(string key)
    {
        lock (_hub.Gate)
        {
            if (_hub.Owners.TryGetValue(key, out string o) && _hub.Alive(o)) return o;
            _hub.Owners[key] = Instance;
            return Instance;
        }
    }

    public string Owner(string key)
    {
        lock (_hub.Gate) return _hub.Owners.TryGetValue(key, out string o) && _hub.Alive(o) ? o : null;
    }

    public bool Save(string key, string state)
    {
        lock (_hub.Gate)
        {
            if (!_hub.Owners.TryGetValue(key, out string o) || o != Instance) return false;
            if (state == null) _hub.States.Remove(key);
            else _hub.States[key] = state;
            return true;
        }
    }

    public string Load(string key)
    {
        lock (_hub.Gate) return _hub.States.TryGetValue(key, out string s) ? s : null;
    }

    public void Drop(string key)
    {
        lock (_hub.Gate)
        {
            if (!_hub.Owners.TryGetValue(key, out string o) || o != Instance) return;
            _hub.Owners.Remove(key);
            _hub.States.Remove(key);
        }
    }

    public List<string> Orphans()
    {
        lock (_hub.Gate)
            return _hub.States.Keys.Where(k => !_hub.Owners.TryGetValue(k, out string o) || !_hub.Alive(o)).ToList();
    }

    public void Send(string instance, ClusterMsg m)
    {
        m.From = Instance;
        List<MemoryBackplane> to;
        lock (_hub.Gate)
            to = instance == null ? _hub.Members.Values.Where(b => b != this).ToList()
                : _hub.Members.TryGetValue(instance, out MemoryBackplane one) ? new List<MemoryBackplane> { one } : new List<MemoryBackplane>();
        foreach (MemoryBackplane b in to) b._inbox.Writer.TryWrite(m);
    }

    /// <summary>Leaves the cluster: the others ignore this server's queue entries, codes, presence and rooms from now on.</summary>
    public void Dispose()
    {
        lock (_hub.Gate) _hub.Members.Remove(Instance);
        _inbox.Writer.TryComplete();
    }
}
