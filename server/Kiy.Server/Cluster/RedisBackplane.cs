using System.Text.Json;
using Kiy.Core;
using StackExchange.Redis;

namespace Kiy.Server.Cluster;

/// <summary>
/// The cluster state in Redis (standalone Redis 6+; the scripts read keys they are not given, so not Redis Cluster).
/// Every server keeps a heartbeat key alive; whatever a server left behind (queue entries, codes, presence, rooms, live rows)
/// is ignored as soon as its heartbeat expires, and cleaned up when met. Pairing, joining a code and queueing are Lua scripts,
/// so two servers never hand out the same entry. Messages go over pub/sub, one channel per server (a message "to everyone"
/// is published on each live server's channel), so everything one server sends another arrives in the order sent.
/// </summary>
public sealed class RedisBackplane : IBackplane
{
    private readonly ConnectionMultiplexer _mux;
    private readonly IDatabase _db;
    private readonly string _p;
    private readonly ILogger _log;
    private readonly Timer _heartbeat;
    private readonly int _ttlMs;
    private readonly RedisKey[] _queueKeys;   // per game: hash of entries, zset of queue order; then the "where" hash
    private bool _disposed;

    public string Instance { get; }
    public bool Shared => true;
    public event Action<ClusterMsg> Received;

    /// <param name="ttlMs">how long a server counts as alive after its last heartbeat (beats every third of it)</param>
    public RedisBackplane(string connection, string prefix, string instance, ILogger log, int ttlMs = 10_000)
    {
        Instance = instance; _p = prefix; _log = log; _ttlMs = ttlMs;
        var options = ConfigurationOptions.Parse(connection);
        options.AbortOnConnectFail = false;
        options.ClientName = "kiy-" + instance;
        _mux = ConnectionMultiplexer.Connect(options);
        _db = _mux.GetDatabase();
        _queueKeys = Games.All.SelectMany(g => new RedisKey[] { _p + "q:" + (int)g, _p + "qo:" + (int)g }).Append(_p + "qw").ToArray();
        Beat();
        ISubscriber sub = _mux.GetSubscriber();
        // the subscription delivers in order on a worker of its own (never on the connection's reader)
        sub.Subscribe(RedisChannel.Literal(_p + "to:" + instance)).OnMessage(Deliver);
        _heartbeat = new Timer(_ => { try { Beat(); } catch (Exception e) { _log.LogWarning(e, "redis heartbeat failed"); } }, null, ttlMs / 3, ttlMs / 3);
    }

    private string Alive(string instance) => _p + "inst:" + instance;

    private void Beat()
    {
        _db.StringSet(Alive(Instance), "1", TimeSpan.FromMilliseconds(_ttlMs));
        _db.SetAdd(_p + "instances", Instance);
    }

    /// <summary>Tests: stops beating as if the server had died (its heartbeat key then expires on its own).</summary>
    public void StopHeartbeat() => _heartbeat.Change(Timeout.Infinite, Timeout.Infinite);

    /// <summary>Tests: a crash. The heartbeat stops and closing does not say goodbye, so the others notice only when it expires.</summary>
    public void Crash()
    {
        StopHeartbeat();
        _crashed = true;
    }

    private bool _crashed;

    public bool IsAlive(string instance) => instance == Instance || _db.KeyExists(Alive(instance));

    private void Deliver(ChannelMessage cm)
    {
        ClusterMsg m;
        try { m = JsonSerializer.Deserialize<ClusterMsg>((string)cm.Message, Backplane.Json); }
        catch (JsonException e) { _log.LogWarning(e, "bad cluster message"); return; }
        if (m == null || m.From == Instance) return;
        try { Received?.Invoke(m); }
        catch (Exception e) { _log.LogError(e, "cluster message {Type} failed", m.T); }
    }

    // ---------------------------------------------------------------- queue

    private const string EnqueueLua = @"
local cur = redis.call('HGET', KEYS[1], ARGV[1])
if cur == ARGV[2] then return 0 end
if cur then
  redis.call('HDEL', ARGV[4] .. cur, ARGV[1])
  redis.call('ZREM', ARGV[5] .. cur, ARGV[1])
end
local seq = redis.call('INCR', KEYS[4])
redis.call('HSET', KEYS[2], ARGV[1], ARGV[3])
redis.call('ZADD', KEYS[3], seq, ARGV[1])
redis.call('HSET', KEYS[1], ARGV[1], ARGV[2])
return 1";

    private const string DequeueLua = @"
local cur = redis.call('HGET', KEYS[1], ARGV[1])
if not cur then return 0 end
redis.call('HDEL', ARGV[2] .. cur, ARGV[1])
redis.call('ZREM', ARGV[3] .. cur, ARGV[1])
redis.call('HDEL', KEYS[1], ARGV[1])
return 1";

    // KEYS: (hash, order) per game, then the where-hash. ARGV: now ms, window, per second, heartbeat key prefix.
    // The same scan as the one-server lobby: first entry against every later one; a pair leaves, the scan stays at the same place.
    private const string PairLua = @"
local now, w0, per, prefix = tonumber(ARGV[1]), tonumber(ARGV[2]), tonumber(ARGV[3]), ARGV[4]
local where = KEYS[#KEYS]
local alive = {}
local function isAlive(inst)
  local v = alive[inst]
  if v == nil then v = redis.call('EXISTS', prefix .. inst) == 1; alive[inst] = v end
  return v
end
local function win(at)
  local x = per * (now - at) / 1000
  if x >= 0 then x = math.floor(x) else x = math.ceil(x) end
  return w0 + x
end
local out = {}
for g = 1, #KEYS - 1, 2 do
  local h, z = KEYS[g], KEYS[g + 1]
  local list = {}
  for _, k in ipairs(redis.call('ZRANGE', z, 0, -1)) do
    local j = redis.call('HGET', h, k)
    if not j then
      redis.call('ZREM', z, k)
    else
      local e = cjson.decode(j)
      if isAlive(e.Instance) then
        table.insert(list, { k = k, j = j, r = tonumber(e.Rating), at = tonumber(e.AtMs), nb = e.Newbie == true })
      else
        redis.call('HDEL', h, k); redis.call('ZREM', z, k); redis.call('HDEL', where, k)
      end
    end
  end
  local i = 1
  while i <= #list do
    local paired = false
    for j = i + 1, #list do
      local a, b = list[i], list[j]
      if a.nb == b.nb and math.abs(a.r - b.r) <= math.min(win(a.at), win(b.at)) then
        table.remove(list, j); table.remove(list, i)
        redis.call('HDEL', h, a.k, b.k); redis.call('ZREM', z, a.k, b.k); redis.call('HDEL', where, a.k, b.k)
        table.insert(out, a.j); table.insert(out, b.j)
        paired = true
        break
      end
    end
    if not paired then i = i + 1 end
  end
end
return out";

    // KEYS as for pairing. ARGV: instance, cutoff ms. Newest first, like the one-server lobby.
    private const string TakeWaitingLua = @"
local where = KEYS[#KEYS]
local cutoff = tonumber(ARGV[2])
local out = {}
for g = #KEYS - 2, 1, -2 do
  local h, z = KEYS[g], KEYS[g + 1]
  local keys = redis.call('ZRANGE', z, 0, -1)
  for i = #keys, 1, -1 do
    local j = redis.call('HGET', h, keys[i])
    if j then
      local e = cjson.decode(j)
      if e.Instance == ARGV[1] and tonumber(e.AtMs) <= cutoff then
        redis.call('HDEL', h, keys[i]); redis.call('ZREM', z, keys[i]); redis.call('HDEL', where, keys[i])
        table.insert(out, j)
      end
    end
  end
end
return out";

    public void Enqueue(QueueEntry e)
    {
        string g = e.Game.ToString();
        _db.ScriptEvaluate(EnqueueLua,
            new RedisKey[] { _p + "qw", _p + "q:" + g, _p + "qo:" + g, _p + "qseq" },
            new RedisValue[] { e.Key, g, JsonSerializer.Serialize(e, Backplane.Json), _p + "q:", _p + "qo:" });
    }

    public void Dequeue(string sessionKey) =>
        _db.ScriptEvaluate(DequeueLua, new RedisKey[] { _p + "qw" }, new RedisValue[] { sessionKey, _p + "q:", _p + "qo:" });

    public List<(QueueEntry A, QueueEntry B)> Pair(DateTimeOffset now, int window, int perSecond, Func<QueueEntry, int> rating = null)
    {
        var r = (RedisResult[])_db.ScriptEvaluate(PairLua, _queueKeys,
            new RedisValue[] { now.ToUnixTimeMilliseconds(), window, perSecond, _p + "inst:" });
        var pairs = new List<(QueueEntry, QueueEntry)>();
        for (int i = 0; i + 1 < r.Length; i += 2) pairs.Add((Entry(r[i]), Entry(r[i + 1])));
        return pairs;
    }

    public List<QueueEntry> TakeWaiting(string instance, DateTimeOffset now, TimeSpan after)
    {
        var r = (RedisResult[])_db.ScriptEvaluate(TakeWaitingLua, _queueKeys,
            new RedisValue[] { instance, (now - after).ToUnixTimeMilliseconds() });
        return r.Select(Entry).ToList();
    }

    private static QueueEntry Entry(RedisResult r) => JsonSerializer.Deserialize<QueueEntry>((string)r, Backplane.Json);

    public int QueueCount => (int)_db.HashLength(_p + "qw");

    // ---------------------------------------------------------------- friend codes

    private static readonly TimeSpan CodeLife = TimeSpan.FromHours(6);   // a forgotten code goes away even if nobody cleans it up

    public bool AddCode(FriendCode c)
    {
        if (!_db.StringSet(_p + "code:" + c.Code, JsonSerializer.Serialize(c, Backplane.Json), CodeLife, When.NotExists)) return false;
        _db.SetAdd(_p + "codes:" + c.Key, c.Code);
        _db.KeyExpire(_p + "codes:" + c.Key, CodeLife);
        return true;
    }

    // KEYS[1] the code. ARGV: joiner's session key, heartbeat key prefix, codes-of prefix.
    private const string TakeCodeLua = @"
local j = redis.call('GET', KEYS[1])
if not j then return false end
local c = cjson.decode(j)
if redis.call('EXISTS', ARGV[2] .. c.Instance) == 0 then
  redis.call('DEL', KEYS[1]); return false
end
if c.Key == ARGV[1] then return false end
redis.call('DEL', KEYS[1])
redis.call('SREM', ARGV[3] .. c.Key, c.Code)
return j";

    public FriendCode TakeCode(string code, string joinerKey)
    {
        RedisResult r = _db.ScriptEvaluate(TakeCodeLua, new RedisKey[] { _p + "code:" + code }, new RedisValue[] { joinerKey, _p + "inst:", _p + "codes:" });
        return r.IsNull ? null : JsonSerializer.Deserialize<FriendCode>((string)r, Backplane.Json);
    }

    private const string RemoveCodesLua = @"
for _, c in ipairs(redis.call('SMEMBERS', KEYS[1])) do redis.call('DEL', ARGV[1] .. c) end
redis.call('DEL', KEYS[1])
return 1";

    public void RemoveCodes(string sessionKey) =>
        _db.ScriptEvaluate(RemoveCodesLua, new RedisKey[] { _p + "codes:" + sessionKey }, new RedisValue[] { _p + "code:" });

    // ---------------------------------------------------------------- presence and rooms

    private const string SwapLua = @"
local old = redis.call('HGET', KEYS[1], ARGV[1])
redis.call('HSET', KEYS[1], ARGV[1], ARGV[2])
return old";

    private const string DeleteIfLua = @"
if redis.call('HGET', KEYS[1], ARGV[1]) == ARGV[2] then redis.call('HDEL', KEYS[1], ARGV[1]) end
return 1";

    public Presence SetOnline(string playerId, Presence at)
    {
        RedisResult r = _db.ScriptEvaluate(SwapLua, new RedisKey[] { _p + "online" }, new RedisValue[] { playerId, at.ToString() });
        Presence old = r.IsNull ? null : Presence.Parse((string)r);
        return old != null && IsAlive(old.Instance) ? old : null;
    }

    public void SetOffline(string playerId, string sessionKey) =>
        _db.ScriptEvaluate(DeleteIfLua, new RedisKey[] { _p + "online" }, new RedisValue[] { playerId, new Presence(Instance, sessionKey).ToString() });

    public Presence Where(string playerId)
    {
        Presence p = Presence.Parse(_db.HashGet(_p + "online", playerId));
        return p != null && IsAlive(p.Instance) ? p : null;
    }

    public void SetRoom(string roomId, IReadOnlyList<string> playerIds)
    {
        // waited for: a player reconnecting to another server right away must find the room
        _db.HashSet(_p + "room", roomId, Instance);
        if (playerIds.Count > 0) _db.HashSet(_p + "roomof", playerIds.Select(id => new HashEntry(id, Instance + "|" + roomId)).ToArray());
    }

    public void ClearRoom(string roomId, IReadOnlyList<string> playerIds)
    {
        _db.HashDelete(_p + "room", roomId);
        foreach (string id in playerIds)
            _db.ScriptEvaluate(DeleteIfLua, new RedisKey[] { _p + "roomof" }, new RedisValue[] { id, Instance + "|" + roomId });
    }

    public string RoomHostOf(string playerId)
    {
        Presence at = Presence.Parse(_db.HashGet(_p + "roomof", playerId));   // instance|room
        return at != null && IsAlive(at.Instance) ? at.Instance : null;
    }

    public string RoomHost(string roomId)
    {
        string i = _db.HashGet(_p + "room", roomId);
        return i != null && IsAlive(i) ? i : null;
    }

    public void SetLive(List<LiveEntry> rows) =>
        _db.StringSet(_p + "live:" + Instance, JsonSerializer.Serialize(rows, Backplane.Json), TimeSpan.FromMilliseconds(_ttlMs), flags: CommandFlags.FireAndForget);

    public List<LiveEntry> Live()
    {
        var others = _db.SetMembers(_p + "instances").Select(v => (string)v).Where(i => i != Instance && IsAlive(i)).ToList();
        if (others.Count == 0) return new List<LiveEntry>();
        RedisValue[] rows = _db.StringGet(others.Select(i => (RedisKey)(_p + "live:" + i)).ToArray());
        var all = new List<LiveEntry>();
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i].IsNull) continue;   // expired with its server
            all.AddRange(JsonSerializer.Deserialize<List<LiveEntry>>((string)rows[i], Backplane.Json) ?? new List<LiveEntry>());
        }
        return all;
    }

    // ---------------------------------------------------------------- tournaments: one owner each, the same heartbeat lease as rooms

    // KEYS: owners hash. ARGV: key, this server, heartbeat key prefix.
    private const string ClaimLua = @"
local o = redis.call('HGET', KEYS[1], ARGV[1])
if o and (o == ARGV[2] or redis.call('EXISTS', ARGV[3] .. o) == 1) then return o end
redis.call('HSET', KEYS[1], ARGV[1], ARGV[2])
return ARGV[2]";

    // KEYS: owners, states. ARGV: key, this server, state ('' deletes it). Only the owner writes (a server that lost the lease gets 0).
    private const string SaveLua = @"
if redis.call('HGET', KEYS[1], ARGV[1]) ~= ARGV[2] then return 0 end
if ARGV[3] == '' then redis.call('HDEL', KEYS[2], ARGV[1]) else redis.call('HSET', KEYS[2], ARGV[1], ARGV[3]) end
return 1";

    private const string DropLua = @"
if redis.call('HGET', KEYS[1], ARGV[1]) == ARGV[2] then
  redis.call('HDEL', KEYS[1], ARGV[1]); redis.call('HDEL', KEYS[2], ARGV[1])
end
return 1";

    private RedisKey[] TourKeys => new RedisKey[] { _p + "own", _p + "tour" };

    public string Claim(string key) =>
        (string)_db.ScriptEvaluate(ClaimLua, new RedisKey[] { _p + "own" }, new RedisValue[] { key, Instance, _p + "inst:" });

    public string Owner(string key)
    {
        string o = _db.HashGet(_p + "own", key);
        return o != null && IsAlive(o) ? o : null;
    }

    public bool Save(string key, string state) =>
        (int)_db.ScriptEvaluate(SaveLua, TourKeys, new RedisValue[] { key, Instance, state ?? "" }) == 1;

    public string Load(string key) => _db.HashGet(_p + "tour", key);

    public void Drop(string key) => _db.ScriptEvaluate(DropLua, TourKeys, new RedisValue[] { key, Instance });

    public List<string> Orphans()
    {
        RedisValue[] keys = _db.HashKeys(_p + "tour");
        if (keys.Length == 0) return new List<string>();
        RedisValue[] owners = _db.HashGet(_p + "own", keys);
        var alive = new Dictionary<string, bool>();
        var orphans = new List<string>();
        for (int i = 0; i < keys.Length; i++)
        {
            string o = owners[i];
            if (o != null && !alive.TryGetValue(o, out bool live)) alive[o] = live = IsAlive(o);
            if (o == null || !alive[o]) orphans.Add(keys[i]);
        }
        return orphans;
    }

    // ---------------------------------------------------------------- messages

    public void Send(string instance, ClusterMsg m)
    {
        m.From = Instance;
        string json = JsonSerializer.Serialize(m, Backplane.Json);
        var to = new List<string>();
        if (instance != null) to.Add(instance);
        else
            foreach (string i in _db.SetMembers(_p + "instances").Select(v => (string)v).Where(i => i != Instance))
            {
                if (IsAlive(i)) to.Add(i);
                else _db.SetRemove(_p + "instances", i, CommandFlags.FireAndForget);   // a server that died: forget its name
            }
        foreach (string i in to) _db.Publish(RedisChannel.Literal(_p + "to:" + i), json, CommandFlags.FireAndForget);
    }

    /// <summary>A clean shutdown: the others stop counting on this server at once.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _heartbeat.Dispose();
        if (_crashed) { _mux.Dispose(); return; }
        try
        {
            _db.KeyDelete(new RedisKey[] { Alive(Instance), _p + "live:" + Instance });
            _db.SetRemove(_p + "instances", Instance);
        }
        catch (RedisException) { }
        _mux.Dispose();
    }
}
