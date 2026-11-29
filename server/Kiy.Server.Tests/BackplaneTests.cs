using System.Collections.Concurrent;
using Kiy.Core;
using Kiy.Server;
using Kiy.Server.Cluster;
using Microsoft.Extensions.Logging.Abstractions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Xunit;

/// <summary>
/// One Redis 7 container for the whole test run (the local redis:7-alpine image); every test uses keys of its own prefix.
/// A plain container: Testcontainers.Redis is built against another Testcontainers version than the PostgreSQL module.
/// </summary>
public static class TestRedis
{
    private static readonly Lazy<Task<IContainer>> Container = new(async () =>
    {
        IContainer c = new ContainerBuilder()
            .WithImage("redis:7-alpine")
            .WithPortBinding(6379, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections"))
            .Build();
        await c.StartAsync();
        return c;
    });

    public static async Task<string> Connection()
    {
        IContainer c = await Container.Value;
        return c.Hostname + ":" + c.GetMappedPublicPort(6379);
    }

    public static string NewPrefix() => "t" + Guid.NewGuid().ToString("N")[..10] + ":";
}

/// <summary>
/// The same contract for both backplanes: two servers ("a" and "b") sharing one state, in memory or in Redis.
/// </summary>
public class BackplaneTests
{
    private static readonly DateTimeOffset T = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private sealed class Pair2 : IDisposable
    {
        public IBackplane A, B;
        public void Dispose() { A.Dispose(); B.Dispose(); }
    }

    private static async Task<Pair2> Two(string kind, int ttlMs = 10_000)
    {
        if (kind == "memory")
        {
            var hub = new MemoryHub();
            return new Pair2 { A = new MemoryBackplane(hub, "a"), B = new MemoryBackplane(hub, "b") };
        }
        string conn = await TestRedis.Connection(), prefix = TestRedis.NewPrefix();
        return new Pair2
        {
            A = new RedisBackplane(conn, prefix, "a", NullLogger.Instance, ttlMs),
            B = new RedisBackplane(conn, prefix, "b", NullLogger.Instance, ttlMs),
        };
    }

    private static QueueEntry Entry(string key, string instance, int rating, DateTimeOffset at, GameMode game = GameMode.EightBall) => new()
    {
        Key = key, Instance = instance, Rating = rating, Game = (int)game, At = at, AtMs = at.ToUnixTimeMilliseconds(),
        Player = new PlayerCard { Id = "p-" + key, Name = key, Rating = rating },
    };

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task Only_the_same_game_pairs_and_the_rating_window_widens_while_waiting(string kind)
    {
        using var c = await Two(kind);
        c.A.Enqueue(Entry("x", "a", 1000, T));
        c.B.Enqueue(Entry("y", "b", 1250, T));
        c.B.Enqueue(Entry("z", "b", 1000, T, GameMode.NineBall));   // another game: never pairs with x
        Assert.Equal(3, c.A.QueueCount);

        Assert.Empty(c.A.Pair(T, 100, 40));                      // a gap of 250 against a window of 100
        Assert.Empty(c.B.Pair(T + TimeSpan.FromSeconds(3), 100, 40));   // 220
        var pairs = c.B.Pair(T + TimeSpan.FromSeconds(4), 100, 40);     // 260: fits
        var (a, b) = Assert.Single(pairs);
        Assert.Equal("x", a.Key);                                // the one queued first comes first (its server hosts the room)
        Assert.Equal("y", b.Key);
        Assert.Equal("b", b.Instance);
        Assert.Equal(1250, b.Player.Rating);
        Assert.Equal(T, a.At);
        Assert.Equal(1, c.A.QueueCount);
        Assert.Empty(c.A.Pair(T + TimeSpan.FromSeconds(60), 100, 40));
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task Queueing_again_keeps_the_place_and_another_game_moves_the_entry(string kind)
    {
        using var c = await Two(kind);
        c.A.Enqueue(Entry("x", "a", 1000, T));
        c.A.Enqueue(Entry("x", "a", 1000, T + TimeSpan.FromSeconds(5)));   // same game: nothing changes
        c.B.Enqueue(Entry("y", "b", 1000, T));
        Assert.Equal(2, c.A.QueueCount);
        c.A.Enqueue(Entry("x", "a", 1000, T, GameMode.Pyramid));           // moves to pyramid
        Assert.Equal(2, c.B.QueueCount);
        Assert.Empty(c.A.Pair(T, 100, 40));
        c.B.Enqueue(Entry("w", "b", 1000, T, GameMode.Pyramid));
        var (a, b) = Assert.Single(c.A.Pair(T, 100, 40));
        Assert.Equal(("x", "w"), (a.Key, b.Key));
        c.B.Dequeue("y");
        Assert.Equal(0, c.A.QueueCount);
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task Two_servers_pairing_at_once_never_hand_out_the_same_entry(string kind)
    {
        using var c = await Two(kind);
        for (int i = 0; i < 120; i++) (i % 2 == 0 ? c.A : c.B).Enqueue(Entry("k" + i, i % 2 == 0 ? "a" : "b", 1000 + i % 7, T));
        var seen = new ConcurrentBag<string>();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(n => Task.Run(() =>
        {
            IBackplane me = n % 2 == 0 ? c.A : c.B;
            for (int round = 0; round < 10; round++)
                foreach (var (a, b) in me.Pair(T, 100, 40)) { seen.Add(a.Key); seen.Add(b.Key); }
        })));
        Assert.Equal(120, seen.Count);
        Assert.Equal(120, seen.Distinct().Count());
        Assert.Equal(0, c.A.QueueCount);
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task Each_server_hands_practice_bots_only_to_its_own_long_waiters(string kind)
    {
        using var c = await Two(kind);
        c.A.Enqueue(Entry("old-a", "a", 1000, T - TimeSpan.FromSeconds(10)));
        c.B.Enqueue(Entry("old-b", "b", 3000, T - TimeSpan.FromSeconds(10)));
        c.A.Enqueue(Entry("new-a", "a", 2000, T));
        List<QueueEntry> taken = c.A.TakeWaiting("a", T, TimeSpan.FromSeconds(8));
        Assert.Equal("old-a", Assert.Single(taken).Key);
        Assert.Equal(2, c.B.QueueCount);
        Assert.Equal("old-b", Assert.Single(c.B.TakeWaiting("b", T, TimeSpan.FromSeconds(8))).Key);
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task A_friend_code_is_taken_once_and_never_by_its_creator(string kind)
    {
        using var c = await Two(kind);
        Assert.True(c.A.AddCode(new FriendCode { Code = "ABCDE", Key = "k1", Instance = "a", Game = (int)GameMode.Snooker, PlayerId = "p1" }));
        Assert.False(c.B.AddCode(new FriendCode { Code = "ABCDE", Key = "k9", Instance = "b" }));   // taken
        Assert.Null(c.A.TakeCode("ABCDE", "k1"));                                                   // own code: stays
        FriendCode got = c.B.TakeCode("ABCDE", "k2");
        Assert.NotNull(got);
        Assert.Equal(("k1", "a", (int)GameMode.Snooker), (got.Key, got.Instance, got.Game));
        Assert.Null(c.A.TakeCode("ABCDE", "k3"));

        Assert.True(c.A.AddCode(new FriendCode { Code = "FGHJK", Key = "k1", Instance = "a" }));
        c.A.RemoveCodes("k1");                                                                       // the creator left
        Assert.Null(c.B.TakeCode("FGHJK", "k2"));
        Assert.True(c.B.AddCode(new FriendCode { Code = "FGHJK", Key = "k5", Instance = "b" }));
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task Presence_follows_the_newest_session(string kind)
    {
        using var c = await Two(kind);
        Assert.Null(c.A.SetOnline("p", new Presence("a", "k1")));
        Presence old = c.B.SetOnline("p", new Presence("b", "k2"));
        Assert.Equal(("a", "k1"), (old.Instance, old.Key));
        c.A.SetOffline("p", "k1");                       // the old socket closing does not take the new one offline
        Assert.Equal("k2", c.A.Where("p").Key);
        c.B.SetOffline("p", "k2");
        Assert.Null(c.A.Where("p"));
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task The_room_directory_and_the_live_list_are_shared(string kind)
    {
        using var c = await Two(kind);
        c.A.SetRoom("R1", new[] { "p1", "p2" });
        Assert.Equal("a", c.B.RoomHostOf("p1"));
        Assert.Equal("a", c.B.RoomHost("R1"));
        c.A.ClearRoom("R2", new[] { "p1" });            // another room's end does not clear this one
        Assert.Equal("a", c.B.RoomHostOf("p1"));
        c.A.ClearRoom("R1", new[] { "p1", "p2" });
        Assert.Null(c.B.RoomHostOf("p2"));
        Assert.Null(c.B.RoomHost("R1"));

        c.A.SetLive(new List<LiveEntry> { new() { Instance = "a", Rank = 5, Row = new LiveRoomDto { id = "R1", name0 = "Ali" } } });
        LiveEntry row = Assert.Single(c.B.Live());
        Assert.Equal(("R1", "Ali", 5L), (row.Row.id, row.Row.name0, row.Rank));
        Assert.Empty(c.A.Live());                       // its own rooms it knows already
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task Messages_arrive_in_order_and_a_broadcast_reaches_the_others(string kind)
    {
        using var c = await Two(kind);
        var atA = new ConcurrentQueue<ClusterMsg>();
        var atB = new ConcurrentQueue<ClusterMsg>();
        c.A.Received += atA.Enqueue;
        c.B.Received += atB.Enqueue;
        for (int i = 0; i < 50; i++) c.A.Send("b", new ClusterMsg { T = "to", Text = i.ToString() });
        c.A.Send(null, new ClusterMsg { T = "broadcast", Text = "all" });
        await Until(() => atB.Count == 51);
        Assert.Equal(Enumerable.Range(0, 50).Select(i => i.ToString()).Append("all"), atB.Select(m => m.Text));
        Assert.All(atB, m => Assert.Equal("a", m.From));
        await Task.Delay(200);
        Assert.Empty(atA);                              // never to itself
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task What_a_dead_server_left_behind_is_ignored(string kind)
    {
        using var c = await Two(kind);
        c.A.Enqueue(Entry("x", "a", 1000, T));
        c.A.AddCode(new FriendCode { Code = "QWERT", Key = "k1", Instance = "a" });
        c.A.SetOnline("p", new Presence("a", "k1"));
        c.A.SetRoom("R1", new[] { "p" });
        c.A.SetLive(new List<LiveEntry> { new() { Instance = "a", Rank = 1, Row = new LiveRoomDto { id = "R1" } } });
        c.A.Dispose();                                  // a clean shutdown (a crash: see the heartbeat test)

        c.B.Enqueue(Entry("y", "b", 1000, T));
        Assert.Empty(c.B.Pair(T, 100, 40));
        Assert.Equal(1, c.B.QueueCount);
        Assert.Null(c.B.TakeCode("QWERT", "k2"));
        Assert.Null(c.B.Where("p"));
        Assert.Null(c.B.RoomHostOf("p"));
        Assert.Empty(c.B.Live());
    }

    [Fact]
    public async Task A_server_that_stops_beating_drops_out_when_its_heartbeat_expires()
    {
        string conn = await TestRedis.Connection(), prefix = TestRedis.NewPrefix();
        using var a = new RedisBackplane(conn, prefix, "a", NullLogger.Instance, ttlMs: 1500);
        using var b = new RedisBackplane(conn, prefix, "b", NullLogger.Instance, ttlMs: 1500);
        a.Enqueue(Entry("x", "a", 1000, T));
        a.SetOnline("p", new Presence("a", "k1"));
        b.Enqueue(Entry("y", "b", 5000, T));
        Assert.Equal("a", b.Where("p").Instance);
        a.StopHeartbeat();                              // a crash: nothing is cleaned up
        await Until(() => b.Where("p") == null, 5000);
        b.Enqueue(Entry("z", "b", 1000, T));
        Assert.Empty(b.Pair(T, 100, 40));                // x is gone with its server; z waits
        Assert.Equal(2, b.QueueCount);
    }

    [Theory, InlineData("memory"), InlineData("redis")]
    public async Task A_tournament_has_one_owner_until_it_dies_and_then_another_takes_it_over(string kind)
    {
        using var c = await Two(kind);
        Assert.Equal("a", c.A.Claim("c:x"));
        Assert.Equal("a", c.B.Claim("c:x"));                   // held: the claim returns the owner
        Assert.Equal("a", c.B.Owner("c:x"));
        Assert.False(c.B.Save("c:x", "theirs"));               // only the owner writes
        Assert.True(c.A.Save("c:x", "round 2"));
        Assert.Equal("round 2", c.B.Load("c:x"));
        Assert.Empty(c.B.Orphans());
        c.B.Drop("c:x");                                       // not B's to drop
        Assert.Equal("round 2", c.A.Load("c:x"));

        Assert.Equal("a", c.A.Claim("q:0"));
        Assert.True(c.A.Save("q:0", null));                    // no state: nothing to take over, the lease stays
        Assert.Equal("a", c.B.Claim("q:0"));

        c.A.Dispose();                                         // a leaves (for Redis: its heartbeat key goes at once)
        Assert.Null(c.B.Owner("c:x"));
        Assert.Equal(new[] { "c:x" }, c.B.Orphans());
        Assert.Equal("b", c.B.Claim("c:x"));                   // taken over, with the state its owner saved
        Assert.Equal("round 2", c.B.Load("c:x"));
        Assert.True(c.B.Save("c:x", "round 3"));
        Assert.Empty(c.B.Orphans());
        c.B.Drop("c:x");
        Assert.Null(c.B.Load("c:x"));
        Assert.Null(c.B.Owner("c:x"));
    }

    [Fact]
    public async Task An_owner_that_stops_beating_loses_its_tournament_and_cannot_save_it_any_more()
    {
        string conn = await TestRedis.Connection(), prefix = TestRedis.NewPrefix();
        using var a = new RedisBackplane(conn, prefix, "a", NullLogger.Instance, ttlMs: 1500);
        using var b = new RedisBackplane(conn, prefix, "b", NullLogger.Instance, ttlMs: 1500);
        a.Claim("gp:w");
        Assert.True(a.Save("gp:w", "final at 20:30"));
        a.StopHeartbeat();                                     // a hangs: it still runs, but nobody hears it
        await Until(() => b.Orphans().Count == 1, 5000);
        Assert.Equal("b", b.Claim("gp:w"));
        Assert.False(a.Save("gp:w", "stale"));                 // a learns it lost the final and drops it
        Assert.Equal("final at 20:30", b.Load("gp:w"));
    }

    [Fact]
    public void One_server_is_not_shared()
    {
        using var one = new MemoryBackplane();
        Assert.False(one.Shared);
        Assert.Equal("local", one.Instance);
    }

    internal static async Task Until(Func<bool> done, int ms = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (!done())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException();
            await Task.Delay(20);
        }
    }
}
