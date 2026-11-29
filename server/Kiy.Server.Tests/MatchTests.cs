using Kiy.Core;
using Xunit;

public class MatchTests
{
    private static readonly TableSpec Table = TableSpec.Game();
    private static readonly PhysicsParams P = PhysicsParams.Pool();

    /// <summary>The device's own copy of the table, kept in step from server messages.</summary>
    private sealed class Mirror
    {
        public readonly Ball[] Balls = Rack.EightBall(Table, P);
        public readonly EightBallRules Rules = new();
        public void Apply(Msg m) => m.Restore(Balls, Rules);

        /// <summary>Replays a stroke the way the phone animates it and returns the table fingerprint.</summary>
        public string Replay(Msg shot)
        {
            if (shot.hasCue) Balls[Rack.CueBall].Pos = new FxVec2(new Fx(shot.cueX), new Fx(shot.cueY));
            var sim = new ShotSim(Table, P, Balls);
            sim.Strike(shot.ToShot());
            sim.RunToRest();
            return sim.Hash().ToString("x16");
        }
    }

    private static async Task<(TestClient a, TestClient b, Msg sa, Msg sb)> Pair(TestHost host)
    {
        TestClient a = await host.Connect("dev-a", "Ali"), b = await host.Connect("dev-b", "Banu");
        await a.Expect("hello"); await b.Expect("hello");
        await a.Send(new Msg { t = "queue" }); await b.Send(new Msg { t = "queue" });
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");
        return (a, b, sa, sb);
    }

    [Fact]
    public async Task Two_players_in_the_queue_are_matched_and_play_a_whole_game()
    {
        using var host = new TestHost();
        var (a, b, sa, sb) = await Pair(host);
        await using var _a = a; await using var _b = b;

        Assert.Equal(1 - sa.you, sb.you);
        Assert.Equal("Banu", sa.opponentName);
        Assert.True(sa.ranked);
        Assert.False(sa.bot);

        var clients = new TestClient[2];
        clients[sa.you] = a; clients[sb.you] = b;
        var mirror = new Mirror();
        mirror.Apply(sa);
        var rng = new Rng(5);

        Msg end = null;
        for (int shots = 0; shots < 300 && end == null; shots++)
        {
            int turn = mirror.Rules.Turn;
            BotDecision d = Bot.Choose(Table, P, mirror.Balls, mirror.Rules, 2, ref rng);
            var m = new Msg { t = "shot", hasCue = d.PlaceCue, cueX = d.CuePos.X.Raw, cueY = d.CuePos.Y.Raw };
            m.SetShot(d.Shot);
            await clients[turn].Send(m);

            Msg seenByShooter = await clients[turn].Expect("shot");
            Msg seenByOther = await clients[1 - turn].Expect("shot");
            Assert.Equal(seenByShooter.hash, seenByOther.hash);
            Assert.Equal(turn, seenByShooter.by);

            // the phone's own replay of the stroke must land on exactly the server's table
            Assert.Equal(seenByShooter.hash, mirror.Replay(seenByShooter));
            mirror.Apply(seenByShooter);
            if (mirror.Rules.Winner >= 0)
            {
                end = await a.Expect("match_end");
                Msg endB = await b.Expect("match_end");
                Assert.Equal(end.winner, endB.winner);
                Assert.Equal(-end.delta, endB.delta);
                Assert.NotEqual(0, end.delta);
                Assert.Equal(1000 + end.delta, end.rating);
            }
        }
        Assert.NotNull(end);
        Assert.Equal(mirror.Rules.Winner, end.winner);

        // the server stored the match; its replay rebuilds the same game from the rack
        Msg replay = null;
        for (int tries = 0; tries < 50 && replay == null; tries++)
        {
            await a.Send(new Msg { t = "replay" });
            Msg r = await a.Expect("replay", "error");
            if (r.t == "replay") replay = r; else await Task.Delay(100);
        }
        Assert.NotNull(replay);
        var (winner, mismatch) = Replay.Read(replay.data).Play();
        Assert.Equal(-1, mismatch);
        Assert.Equal(end.winner, winner);
    }

    [Fact]
    public async Task A_player_can_change_their_name_but_not_to_nothing()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-name", "Ali");
        await using var _c = c;
        await c.Send(new Msg { t = "rename", name = "  Kiy Ustası!! " });
        Msg pr = await c.Expect("profile");
        Assert.Equal("Kiy Ustası", pr.name);
        await c.Send(new Msg { t = "rename", name = "!!!" });
        Msg err = await c.Expect("error");
        Assert.Equal("bad_name", err.error);
        Assert.Equal("Kiy Ustası", (await c.Expect("profile")).name);
    }

    [Fact]
    public async Task A_shot_out_of_turn_is_refused()
    {
        using var host = new TestHost();
        var (a, b, sa, sb) = await Pair(host);
        await using var _a = a; await using var _b = b;
        TestClient waiting = sa.you == 1 ? a : b;
        await waiting.Send(new Msg { t = "shot", angle = 0, power = 500 });
        Msg err = await waiting.Expect("error", "shot");
        Assert.Equal("error", err.t);
        Assert.Equal("not_your_turn", err.error);
    }

    [Fact]
    public async Task Running_out_of_time_passes_the_turn_with_ball_in_hand()
    {
        using var host = new TestHost();
        var (a, b, sa, _) = await Pair(host);
        await using var _a = a; await using var _b = b;
        host.Time.Advance(TimeSpan.FromSeconds(31));
        Msg t = await a.Expect("timeout");
        Assert.Equal(0, t.by);
        Assert.Equal(1, t.turn);
        Assert.True(t.ballInHand);
        Assert.Equal((int)Foul.TimeOut, t.foul);
    }

    [Fact]
    public async Task A_dropped_player_can_come_back_and_otherwise_loses()
    {
        using var host = new TestHost();
        var (a, b, sa, _) = await Pair(host);
        await using var _b = b;

        a.Abort();
        Msg status = await b.Expect("opponent_status");
        Assert.False(status.connected);

        // back within the window: the match carries on where it was
        TestClient a2 = await host.Connect("dev-a", "Ali");
        await a2.Expect("hello");
        Msg resume = await a2.Expect("match_start");
        Assert.True(resume.resume);
        Assert.Equal(sa.you, resume.you);
        Assert.True((await b.Expect("opponent_status")).connected);

        // gone for good: the opponent wins
        a2.Abort();
        await b.Expect("opponent_status");
        host.Time.Advance(TimeSpan.FromSeconds(31));
        Msg end = await b.Expect("match_end");
        Assert.Equal(1 - sa.you, end.winner);
        Assert.Equal("left", end.reason);
    }

    [Fact]
    public async Task The_wrong_secret_does_not_get_into_an_account()
    {
        using var host = new TestHost();
        await using TestClient a = await host.Connect("dev-a", "Ali", "one");
        await a.Expect("hello");
        await using TestClient thief = await host.Connect("dev-a", "Ali", "two");
        await Assert.ThrowsAsync<InvalidOperationException>(() => thief.Expect("hello"));
    }

    [Fact]
    public async Task An_empty_queue_gives_a_practice_opponent_that_plays_its_turns()
    {
        using var host = new TestHost();
        await using TestClient a = await host.Connect("dev-a", "Ali");
        await a.Expect("hello");
        await a.Send(new Msg { t = "queue" });
        await a.Expect("queued");
        Assert.True(await a.Quiet(TimeSpan.FromMilliseconds(200), "match_start"));
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Msg start = await a.Expect("match_start");
        Assert.True(start.bot);
        Assert.False(start.ranked);

        var mirror = new Mirror();
        mirror.Apply(start);
        var rng = new Rng(9);
        // play until the bot has taken a turn of its own
        for (int i = 0; i < 40; i++)
        {
            if (mirror.Rules.Turn == start.you)
            {
                BotDecision d = Bot.Choose(Table, P, mirror.Balls, mirror.Rules, 0, ref rng);
                var m = new Msg { t = "shot", hasCue = d.PlaceCue, cueX = d.CuePos.X.Raw, cueY = d.CuePos.Y.Raw };
                m.SetShot(d.Shot);
                await a.Send(m);
            }
            Msg s = await a.Expect("shot", "match_end");
            if (s.t == "match_end") return;
            mirror.Apply(s);
            if (s.by != start.you) return;   // the bot shot
        }
        Assert.Fail("the bot never took a shot");
    }

    [Fact]
    public async Task Leaving_a_bot_game_from_the_ranked_queue_is_a_loss_that_costs_rating()
    {
        using var host = new TestHost();
        host.Options.BotThinkSeconds = 60;   // the bot must not end the game on its break before the player leaves (a new player's bot is the weakest)
        await using TestClient a = await host.Connect("dev-a", "Ali");
        Msg hello = await a.Expect("hello");
        int before = hello.rating;
        await a.Send(new Msg { t = "queue" });
        await a.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Msg start = await a.Expect("match_start");
        Assert.True(start.bot);

        await a.Send(new Msg { t = "leave" });
        Msg end = await a.Expect("match_end");
        Assert.Equal(1 - start.you, end.winner);
        Assert.Equal("resign", end.reason);
        Assert.True(end.delta < 0, "leaving must cost rating, got " + end.delta);
        Assert.Equal(before + end.delta, end.rating);
        Assert.Equal(1, end.losses);
        // saved: the next login shows the lower rating
        await a.Expect("profile");   // sent once the result is saved
        await using TestClient again = await host.Connect("dev-a", "Ali");
        Assert.Equal(before + end.delta, (await again.Expect("hello")).rating);
    }

    [Fact]
    public async Task Disconnecting_from_a_bot_game_from_the_ranked_queue_costs_rating_too()
    {
        using var host = new TestHost();
        TestClient a = await host.Connect("dev-a", "Ali");
        int before = (await a.Expect("hello")).rating;
        await a.Send(new Msg { t = "queue" });
        await a.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        await a.Expect("match_start");
        await a.DisposeAsync();   // the app was closed and never came back
        await Task.Delay(300);
        host.Time.Advance(TimeSpan.FromSeconds(31));
        await Task.Delay(500);
        await using TestClient back = await host.Connect("dev-a", "Ali");
        Assert.True((await back.Expect("hello")).rating < before);
    }

    [Fact]
    public async Task A_friend_code_starts_an_unranked_game()
    {
        using var host = new TestHost();
        await using TestClient a = await host.Connect("dev-a", "Ali");
        await using TestClient b = await host.Connect("dev-b", "Banu");
        await a.Expect("hello"); await b.Expect("hello");
        await a.Send(new Msg { t = "friend_create" });
        string code = (await a.Expect("friend_code")).code;
        Assert.Equal(5, code.Length);

        await b.Send(new Msg { t = "friend_join", code = "WRONG" });
        Assert.Equal("code_not_found", (await b.Expect("error")).error);

        await b.Send(new Msg { t = "friend_join", code = code.ToLowerInvariant() });
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");
        Assert.False(sa.ranked);
        Assert.Equal("Ali", sb.opponentName);

        // resigning ends it at once and moves no rating
        await a.Send(new Msg { t = "leave" });
        Msg end = await b.Expect("match_end");
        Assert.Equal(sb.you, end.winner);
        Assert.Equal(0, end.delta);
    }

    [Fact]
    public async Task Players_far_apart_in_rating_wait_longer_but_still_meet()
    {
        using var host = new TestHost();
        host.Options.BotAfterSeconds = 60;
        await using TestClient a = await host.Connect("dev-a", "Ali");
        await using TestClient b = await host.Connect("dev-b", "Banu");
        await a.Expect("hello"); await b.Expect("hello");
        (await host.Get<Kiy.Server.Accounts>().Login("dev-b", "s3cret", null)).Rating = 1400;   // 400 apart: needs (400 - 100) / 40 = 7.5 s of waiting

        await a.Send(new Msg { t = "queue" }); await b.Send(new Msg { t = "queue" });
        await a.Expect("queued"); await b.Expect("queued");   // both must be waiting before the clock moves
        host.Time.Advance(TimeSpan.FromSeconds(5));
        Assert.True(await a.Quiet(TimeSpan.FromMilliseconds(250), "match_start"), "matched too early");
        host.Time.Advance(TimeSpan.FromSeconds(3));
        Msg start = await a.Expect("match_start");
        Assert.Equal(1400, start.opponentRating);
        Assert.True(start.ranked);
    }
}
