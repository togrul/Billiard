using Microsoft.Extensions.DependencyInjection;
using Kiy.Core;
using Kiy.Server;
using Xunit;

/// <summary>
/// Two real servers sharing one database and one Redis (ADR 0004): players on different servers meet, play and finish;
/// friend codes, reconnects, the live list, broadcasts and presence work across them.
/// </summary>
public class ClusterTests
{
    private static readonly TableSpec Table = TableSpec.Game();
    private static readonly PhysicsParams P = PhysicsParams.Pool();

    private sealed class Cluster : IDisposable
    {
        public TestHost One, Two;
        public void Dispose() { One?.Dispose(); Two?.Dispose(); }
    }

    /// <param name="heartbeatMs">how soon a server that stops beating counts as dead (the failover tests shorten it)</param>
    private static async Task<Cluster> Start(int heartbeatMs = 10_000)
    {
        string conn = await TestRedis.Connection(), prefix = TestRedis.NewPrefix();
        Dictionary<string, string> Redis(string name) => new() { ["Connection"] = conn, ["Prefix"] = prefix, ["Instance"] = name, ["HeartbeatMs"] = heartbeatMs.ToString() };
        var one = new TestHost(redis: Redis("one"));
        var two = new TestHost(one.ConnectionString, redis: Redis("two"));
        return new Cluster { One = one, Two = two };
    }

    [Fact]
    public async Task Players_on_two_servers_are_matched_and_play_a_whole_game()
    {
        using var cl = await Start();
        var (a, _) = await cl.One.Ready("dev-a", "Ali");
        var (b, _) = await cl.Two.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        await a.Send(new Msg { t = "queue" });
        await a.Expect("queued");
        await b.Send(new Msg { t = "queue" });
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");

        Assert.Equal(1 - sa.you, sb.you);
        Assert.Equal("Banu", sa.opponentName);
        Assert.Equal("Ali", sb.opponentName);
        Assert.True(sa.ranked && sb.ranked);
        Assert.False(sb.bot);
        Assert.Equal(sa.code, sb.code);
        // the room is played on the server of the one who queued first
        Assert.Equal(1, cl.One.Get<Lobby>().RoomCount);
        Assert.Equal(0, cl.Two.Get<Lobby>().RoomCount);
        Assert.True(cl.One.Get<Lobby>().IsOnline("dev-b"));
        Assert.True(cl.Two.Get<Lobby>().IsOnline("dev-a"));

        var clients = new TestClient[2];
        clients[sa.you] = a; clients[sb.you] = b;
        var balls = Rack.EightBall(Table, P);
        var rules = new EightBallRules();
        sa.Restore(balls, rules);
        var rng = new Rng(5);
        Msg endA = null, endB = null;
        for (int shots = 0; shots < 300 && endA == null; shots++)
        {
            int turn = rules.Turn;
            BotDecision d = Bot.Choose(Table, P, balls, rules, 2, ref rng);
            var m = new Msg { t = "shot", hasCue = d.PlaceCue, cueX = d.CuePos.X.Raw, cueY = d.CuePos.Y.Raw };
            m.SetShot(d.Shot);
            await clients[turn].Send(m);
            Msg mine = await clients[turn].Expect("shot"), other = await clients[1 - turn].Expect("shot");
            Assert.Equal(mine.hash, other.hash);
            mine.Restore(balls, rules);
            if (rules.Winner >= 0) { endA = await a.Expect("match_end"); endB = await b.Expect("match_end"); }
        }
        Assert.NotNull(endA);
        Assert.Equal(endA.winner, endB.winner);
        Assert.Equal(-endA.delta, endB.delta);
        Assert.Equal(1000 + endB.delta, endB.rating);

        // the relayed player's own server follows the result; the host saved it and the report reaches the phone
        Player bOnTwo = cl.Two.Get<Accounts>().Cached("dev-b");
        Assert.Equal(1000 + endB.delta, bOnTwo.Rating);
        Assert.Equal(1, bOnTwo.Wins + bOnTwo.Losses);
        Msg profile = await b.Expect("profile");
        Assert.Equal(1000 + endB.delta, profile.rating);
        await BackplaneTests.Until(() => cl.One.Get<Lobby>().RoomCount == 0);

        // free again: both can queue (and are matched again)
        await b.Send(new Msg { t = "queue" });
        await b.Expect("queued");
        await a.Send(new Msg { t = "queue" });
        Msg again = await a.Expect("match_start");
        await b.Expect("match_start");
        Assert.Equal(1, cl.Two.Get<Lobby>().RoomCount);   // b queued first this time
        Assert.True(again.ranked);
    }

    [Fact]
    public async Task A_friend_code_works_across_servers_and_a_dropped_player_comes_back_on_either()
    {
        using var cl = await Start();
        var (a, _) = await cl.One.Ready("dev-host", "Ali");
        var (b, _) = await cl.Two.Ready("dev-guest", "Banu");
        await using var _a = a;
        await a.Send(new Msg { t = "friend_create", game = "9ball" });
        string code = (await a.Expect("friend_code")).code;
        await b.Send(new Msg { t = "friend_join", code = code.ToLowerInvariant() });
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");
        Assert.Equal("9ball", sb.game);
        Assert.False(sa.ranked);
        Assert.Equal(1, cl.One.Get<Lobby>().RoomCount);

        // the code is used up everywhere
        var (c, _) = await cl.Two.Ready("dev-third", "Cavid");
        await using var _c = c;
        await c.Send(new Msg { t = "friend_join", code = code });
        Assert.Equal("code_not_found", (await c.Expect("error")).error);

        // a viewer on the other server watches the room by its code
        await c.Send(new Msg { t = "spectate", code = sa.code });
        Msg watch = await c.Expect("spectate_start");
        Assert.Equal(sa.code, watch.code);
        // the live list shows the rooms of every server (each publishes its own about once a second)
        bool listed = false;
        for (int tries = 0; tries < 30 && !listed; tries++)
        {
            await c.Send(new Msg { t = "live" });
            listed = (await c.Expect("live")).data.Contains(sa.code);
            if (!listed) await Task.Delay(100);
        }
        Assert.True(listed);

        // the guest drops, comes back on its own server, drops again and comes back on the host's
        b.Abort();
        Assert.False((await a.Expect("opponent_status")).connected);
        TestClient b2 = await cl.Two.Connect("dev-guest", "Banu");
        Msg resumed = await b2.Expect("match_start");
        Assert.True(resumed.resume);
        Assert.Equal(sb.you, resumed.you);
        Assert.True((await a.Expect("opponent_status")).connected);
        b2.Abort();
        Assert.False((await a.Expect("opponent_status")).connected);
        await using TestClient b3 = await cl.One.Connect("dev-guest", "Banu");
        Assert.True((await b3.Expect("match_start")).resume);
        Assert.True((await a.Expect("opponent_status")).connected);

        // resigning ends it on both sides and for the viewer
        await b3.Send(new Msg { t = "leave" });
        Msg endA = await a.Expect("match_end"), endB = await b3.Expect("match_end");
        Assert.Equal(sa.you, endA.winner);
        Assert.Equal(endA.winner, endB.winner);
        Assert.Equal(-1, (await c.Expect("match_end")).you);
    }

    [Fact]
    public async Task A_relayed_player_resigns_and_its_server_frees_it()
    {
        using var cl = await Start();
        var (a, _) = await cl.One.Ready("dev-r1", "Ali");
        var (b, _) = await cl.Two.Ready("dev-r2", "Banu");
        await using var _a = a; await using var _b = b;
        await a.Send(new Msg { t = "friend_create" });
        string code = (await a.Expect("friend_code")).code;
        await b.Send(new Msg { t = "friend_join", code = code });
        Msg sb = await b.Expect("match_start");
        await a.Expect("match_start");
        await b.Send(new Msg { t = "queue" });
        Assert.Equal("in_match", (await b.Expect("error")).error);    // its own server knows it is playing elsewhere
        await b.Send(new Msg { t = "emote", code = "nope" });
        Assert.Equal("not_owned", (await b.Expect("error")).error);   // answered by the host, relayed back
        await b.Send(new Msg { t = "leave" });
        Msg end = await b.Expect("match_end");
        Assert.Equal(1 - sb.you, end.winner);
        await a.Expect("match_end");
        await BackplaneTests.Until(() => cl.One.Get<Lobby>().RoomCount == 0);
        // free: the next queue works
        await b.Send(new Msg { t = "queue" });
        await b.Expect("queued");
    }

    [Fact]
    public async Task Logging_in_on_another_server_replaces_the_old_session()
    {
        using var cl = await Start();
        var (old, _) = await cl.One.Ready("dev-twice", "Ali");
        await using var _o = old;
        var (now, _) = await cl.Two.Ready("dev-twice", "Ali");
        await using var _n = now;
        Assert.Equal("replaced", (await old.Expect("error")).error);
        await BackplaneTests.Until(() => cl.One.Get<Lobby>().OnlineCount == 0);
        Assert.True(cl.One.Get<Lobby>().IsOnline("dev-twice"));
    }

    [Fact]
    public async Task Broadcasts_and_config_changes_reach_phones_on_every_server()
    {
        using var cl = await Start();
        var (a, _) = await cl.One.Ready("dev-b1", "Ali");
        var (b, _) = await cl.Two.Ready("dev-b2", "Banu");
        await using var _a = a; await using var _b = b;
        cl.One.Get<Lobby>().Broadcast(new Msg { t = "notice", data = "salam" });
        Assert.Equal("salam", (await a.Expect("notice")).data);
        Assert.Equal("salam", (await b.Expect("notice")).data);
        cl.Two.Get<Lobby>().ConfigChanged(catalog: true);
        Assert.NotNull((await a.Expect("catalog")).data);
        Assert.NotNull((await a.Expect("prices")).data);
        Assert.NotNull((await b.Expect("catalog")).data);
        Assert.NotNull((await b.Expect("prices")).data);
    }

    [Fact]
    public async Task An_admin_kick_reaches_a_player_on_another_server()
    {
        using var cl = await Start();
        var (b, _) = await cl.Two.Ready("dev-kick", "Banu");
        await using var _b = b;
        HttpResponseMessage r = await cl.One.Admin().PostAsync("/admin/players/dev-kick/kick", null);
        Assert.True(r.IsSuccessStatusCode);
        Assert.Contains("\"wasOnline\":true", await r.Content.ReadAsStringAsync());
        Assert.Equal("kicked", (await b.Expect("error")).error);
    }

    // ---------------------------------------------------------------- tournaments: one owner server each (ADR 0004 §9)

    /// <summary>Plays the cup to its end: in every match the player whose name sorts first resigns. Returns the place reached.</summary>
    private static async Task<int> PlayCup(TestClient c, string name)
    {
        while (true)
        {
            Msg m = await c.Expect("match_start", "cup_end");
            if (m.t == "cup_end") return m.rating;
            if (string.CompareOrdinal(name, m.opponentName) < 0) await c.Send(new Msg { t = "leave" });
        }
    }

    /// <summary>Ledger rows per player under one idempotency key pattern (waits until <paramref name="players"/> have one).</summary>
    private static async Task<Dictionary<string, long>> Paid(TestHost host, string keyPattern, int players)
    {
        var rows = new Dictionary<string, long>();
        for (int tries = 0; tries < 100; tries++)
        {
            rows.Clear();
            await using var conn = await host.Get<Kiy.Server.Data.Db>().Open();
            await using var cmd = new Npgsql.NpgsqlCommand("SELECT player_id, count(*) FROM ledger WHERE idem_key LIKE $1 GROUP BY player_id", conn);
            cmd.Parameters.AddWithValue(keyPattern);
            await using (var rd = await cmd.ExecuteReaderAsync())
                while (await rd.ReadAsync()) rows[rd.GetString(0)] = rd.GetInt64(1);
            if (rows.Count >= players) break;
            await Task.Delay(100);
        }
        return rows;
    }

    private static void QuickCupOf4(Cluster cl)
    {
        foreach (TestHost h in new[] { cl.One, cl.Two }) h.Get<Progression>().Tournaments.quickCup.size = 4;
    }

    [Fact]
    public async Task A_quick_cup_fills_from_both_servers_and_is_played_on_its_owner()
    {
        using var cl = await Start();
        QuickCupOf4(cl);
        var (a, _) = await cl.One.Ready("qx-a", "Ali");
        var (b, _) = await cl.Two.Ready("qx-b", "Banu");
        var (c, _) = await cl.One.Ready("qx-c", "Cavid");
        var (d, _) = await cl.Two.Ready("qx-d", "Dilan");
        await using var _a = a; await using var _b = b; await using var _c = c; await using var _d = d;

        // one gathering for 8-ball in the whole cluster: the first joiner's server owns it, the others join through it
        var codes = new HashSet<string>();
        TestClient[] all = { a, b, c, d };
        for (int i = 0; i < all.Length; i++)
        {
            await all[i].Send(new Msg { t = "cup_join" });
            Msg cup = await all[i].Expect("cup");
            Assert.Equal(i + 1, cup.items.Length);
            codes.Add(cup.code);
        }
        string cupId = Assert.Single(codes);
        // full: the bracket is played on the owner, the players of the other server sit there through relays
        Assert.Equal(2, cl.One.Get<Lobby>().RoomCount);
        Assert.Equal(0, cl.Two.Get<Lobby>().RoomCount);

        int[] places = await Task.WhenAll(PlayCup(a, "Ali"), PlayCup(b, "Banu"), PlayCup(c, "Cavid"), PlayCup(d, "Dilan"));
        Assert.Equal(1, places[3]);                                   // Dilan beats everyone
        Assert.Equal(new[] { 1, 2, 3, 3 }, places.OrderBy(p => p).ToArray());
        Assert.Equal(0, cl.Two.Get<Lobby>().RoomCount);

        // every place is paid once, by the owner, whichever server the player is on
        Dictionary<string, long> paid = await Paid(cl.One, "cup:" + cupId + ":%:chalk", 4);
        Assert.Equal(new[] { "qx-a", "qx-b", "qx-c", "qx-d" }, paid.Keys.OrderBy(k => k).ToArray());
        Assert.All(paid.Values, n => Assert.Equal(1, n));
    }

    [Fact]
    public async Task A_grand_prix_final_seats_finalists_from_both_servers()
    {
        using var cl = await Start();
        var saturday = new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero);
        foreach (TestHost h in new[] { cl.One, cl.Two })
        {
            var r = h.Get<Progression>();
            r.Tournaments.grandPrix.finalSize = 2;
            r.Tournaments.grandPrix.games = new() { "8ball" };
            h.Time.Advance(saturday - h.Time.GetUtcNow());
        }
        var (a, _) = await cl.One.Ready("gx-a", "Ace");
        var (b, _) = await cl.Two.Ready("gx-b", "Bee");
        await using var _a = a; await using var _b = b;
        Player pa = await cl.One.Get<Accounts>().Login("gx-a", "s3cret", null);
        Player pb = await cl.Two.Get<Accounts>().Login("gx-b", "s3cret", null);
        for (int i = 0; i < 3; i++) await cl.One.Get<Progress>().ApplyMatch(new MatchResult(pa, true, 15, "gxa" + i, MatchKind.Practice, new MatchStats { Pots = 5 }, "eight", 0), 0);
        for (int i = 0; i < 2; i++) await cl.Two.Get<Progress>().ApplyMatch(new MatchResult(pb, true, 15, "gxb" + i, MatchKind.Practice, new MatchStats(), "eight", 0), 0);
        string weekend = cl.One.Get<Progression>().GrandPrixWindow(saturday).weekend;

        // Sunday 20:10 Baku: closed. Both servers' payers run at once: one pays the weekend and owns its final
        foreach (TestHost h in new[] { cl.One, cl.Two }) h.Time.Advance(TimeSpan.FromHours(32) + TimeSpan.FromMinutes(10));
        GrandPrixPayer Payer(TestHost h) => h.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<GrandPrixPayer>().Single();
        await Task.WhenAll(Payer(cl.One).Run(), Payer(cl.Two).Run());
        // either server tells its finalist when the final starts
        Assert.InRange(cl.One.Get<Lobby>().GrandPrixFinalIn("gx-a"), 1100, 1300);
        Assert.InRange(cl.Two.Get<Lobby>().GrandPrixFinalIn("gx-b"), 1100, 1300);

        foreach (TestHost h in new[] { cl.One, cl.Two }) h.Time.Advance(TimeSpan.FromMinutes(21));
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");
        Assert.Equal("Bee", sa.opponentName);                            // both finalists play: none is "not there"
        Assert.Equal("Ace", sb.opponentName);
        Assert.Equal(1, cl.One.Get<Lobby>().RoomCount + cl.Two.Get<Lobby>().RoomCount);

        await a.Send(new Msg { t = "leave" });
        Assert.Equal(2, (await a.Expect("cup_end")).rating);
        Assert.Equal(1, (await b.Expect("cup_end")).rating);
        for (int i = 0; i < 50 && !(await cl.One.Get<Wallet>().Profile(pb)).Owned.Any(o => o.item == "cue_qizil_dovr"); i++) await Task.Delay(100);
        Assert.Contains((await cl.One.Get<Wallet>().Profile(pb)).Owned, o => o.item == "cue_qizil_dovr");
        Assert.DoesNotContain((await cl.One.Get<Wallet>().Profile(pb)).Owned, o => o.item == "table_qizil_dovr");   // not also paid as absent
        for (int i = 0; i < 50 && !(await cl.One.Get<Wallet>().Profile(pa)).Owned.Any(o => o.item == "table_qizil_dovr"); i++) await Task.Delay(100);
        Assert.Contains((await cl.One.Get<Wallet>().Profile(pa)).Owned, o => o.item == "table_qizil_dovr");
        Dictionary<string, long> paid = await Paid(cl.One, "gp:" + weekend + ":%:final", 2);
        Assert.Equal(2, paid.Count);
        Assert.All(paid.Values, n => Assert.Equal(1, n));
    }

    [Fact]
    public async Task When_a_cups_owner_dies_another_server_takes_it_over_and_pays_each_place_once()
    {
        using var cl = await Start(heartbeatMs: 1500);
        QuickCupOf4(cl);
        var (a, _) = await cl.One.Ready("fo-a", "Ali");
        var (b, _) = await cl.Two.Ready("fo-b", "Banu");
        var (c, _) = await cl.Two.Ready("fo-c", "Cavid");
        var (d, _) = await cl.Two.Ready("fo-d", "Dilan");
        await using var _a = a; await using var _b = b; await using var _c = c; await using var _d = d;
        string cupId = null;
        foreach (TestClient x in new[] { a, b, c, d })
        {
            await x.Send(new Msg { t = "cup_join" });
            cupId = (await x.Expect("cup")).code;
        }
        // round one is being played on the owner (the server Ali joined on)
        foreach (TestClient x in new[] { a, b, c, d }) await x.Expect("match_start");
        Assert.Equal(2, cl.One.Get<Lobby>().RoomCount);

        // the owner crashes: no goodbye, the others notice when its heartbeat expires
        ((Kiy.Server.Cluster.RedisBackplane)cl.One.Get<Kiy.Server.Cluster.IBackplane>()).Crash();
        cl.One.Dispose();
        cl.One = null;

        // the other server takes the cup over: Ali (gone with the owner) forfeits, the interrupted matches start again there
        int[] places = await Task.WhenAll(PlayCup(b, "Banu"), PlayCup(c, "Cavid"), PlayCup(d, "Dilan"));
        Assert.Equal(1, places[2]);
        Assert.Equal(new[] { 1, 2, 3 }, places.OrderBy(p => p).ToArray());
        await BackplaneTests.Until(() => cl.Two.Get<Lobby>().RoomCount == 0);

        // the same cup (same id): every place, Ali's too, paid exactly once
        Dictionary<string, long> paid = await Paid(cl.Two, "cup:" + cupId + ":%:chalk", 4);
        Assert.Equal(new[] { "fo-a", "fo-b", "fo-c", "fo-d" }, paid.Keys.OrderBy(k => k).ToArray());
        Assert.All(paid.Values, n => Assert.Equal(1, n));
    }
}
