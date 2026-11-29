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
        public void Dispose() { One.Dispose(); Two.Dispose(); }
    }

    private static async Task<Cluster> Start()
    {
        string conn = await TestRedis.Connection(), prefix = TestRedis.NewPrefix();
        var one = new TestHost(redis: new Dictionary<string, string> { ["Connection"] = conn, ["Prefix"] = prefix, ["Instance"] = "one" });
        var two = new TestHost(one.ConnectionString, redis: new Dictionary<string, string> { ["Connection"] = conn, ["Prefix"] = prefix, ["Instance"] = "two" });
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
}
