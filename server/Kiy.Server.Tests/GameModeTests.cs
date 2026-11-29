using System.Text.Json;
using Kiy.Core;
using Xunit;

/// <summary>9-ball, free pyramid and snooker on the server: per-game queues, friend codes that carry the game, the struck ball, replays.</summary>
public class GameModeTests
{
    /// <summary>The device's copy of the table for one game, kept in step from server messages.</summary>
    private sealed class Mirror
    {
        public readonly GameMode Mode;
        public readonly TableSpec Table;
        public readonly PhysicsParams P;
        public readonly Ball[] Balls;
        public readonly Rules Rules;

        public Mirror(GameMode mode)
        {
            Mode = mode; Table = Games.Table(mode); P = Games.Physics(mode);
            Balls = Games.Rack(mode, Table, P); Rules = Games.NewRules(mode);
        }

        public void Apply(Msg m) => m.Restore(Balls, Rules);

        /// <summary>Plays a stroke the way the phone animates it and returns the table fingerprint.</summary>
        public string Replay(Msg shot)
        {
            if (shot.hasCue) Balls[Rack.CueBall].Pos = new FxVec2(new Fx(shot.cueX), new Fx(shot.cueY));
            var sim = new ShotSim(Table, P, Balls);
            sim.Strike(shot.ToShot());
            sim.RunToRest();
            return sim.Hash().ToString("x16");
        }
    }

    /// <summary>A friend-code match of <paramref name="game"/>; returns the clients by seat and each one's match_start.</summary>
    private static async Task<(TestClient[] seat, Msg[] start)> Friends(TestHost host, string game, string a, string b)
    {
        TestClient ca = await host.Connect(a, "Ali"), cb = await host.Connect(b, "Banu");
        await ca.Expect("hello"); await cb.Expect("hello");
        await ca.Send(new Msg { t = "friend_create", game = game });
        Msg code = await ca.Expect("friend_code");
        Assert.Equal(game, code.game);
        await cb.Send(new Msg { t = "friend_join", code = code.code });   // the joiner names no game: it plays the creator's
        Msg sa = await ca.Expect("match_start"), sb = await cb.Expect("match_start");
        var seat = new TestClient[2]; var start = new Msg[2];
        seat[sa.you] = ca; seat[sb.you] = cb;
        start[sa.you] = sa; start[sb.you] = sb;
        return (seat, start);
    }

    /// <summary>Sends a stroke, checks both players saw the same table and that the mirror lands on it.</summary>
    private static async Task<Msg> Play(TestClient[] seat, Mirror mirror, Msg m)
    {
        int turn = mirror.Rules.Turn;
        await seat[turn].Send(m);
        Msg mine = await seat[turn].Expect("shot");
        Msg theirs = await seat[1 - turn].Expect("shot");
        Assert.Equal(mine.hash, theirs.hash);
        Assert.Equal(mine.hash, mirror.Replay(mine));
        mirror.Apply(mine);
        return mine;
    }

    private static Msg ShotMsg(BotDecision d)
    {
        var m = new Msg { t = "shot", hasCue = d.PlaceCue, cueX = d.CuePos.X.Raw, cueY = d.CuePos.Y.Raw };
        m.SetShot(d.Shot);
        return m;
    }

    /// <summary>Waits until the background writer has stored a match of this game, and returns its id.</summary>
    private static async Task<string> StoredMatch(HttpClient admin, string game)
    {
        for (int tries = 0; tries < 50; tries++)
        {
            using JsonDocument list = JsonDocument.Parse(await admin.GetStringAsync("/admin/matches?game=" + game));
            JsonElement rows = list.RootElement.GetProperty("matches");
            if (rows.GetArrayLength() > 0)
            {
                Assert.All(rows.EnumerateArray(), r => Assert.Equal(game, r.GetProperty("game").GetString()));
                return rows[0].GetProperty("id").GetString();
            }
            await Task.Delay(100);
        }
        throw new TimeoutException("no stored " + game + " match");
    }

    [Fact]
    public async Task A_nine_ball_friend_match_is_played_and_replayed()
    {
        using var host = new TestHost();
        var (seat, start) = await Friends(host, "9ball", "dev-a", "dev-b");
        await using var _0 = seat[0]; await using var _1 = seat[1];
        foreach (Msg s in start)
        {
            Assert.Equal("9ball", s.game);
            Assert.Equal(10, s.px.Length);   // the cue ball and 1..9
        }
        // the room racks loose (Games.LooseRack) and both players get exactly its positions
        Assert.Equal(start[0].px, start[1].px);
        Assert.Equal(start[0].py, start[1].py);
        Ball[] perfect = Games.Rack(GameMode.NineBall, Games.Table(GameMode.NineBall), Games.Physics(GameMode.NineBall));
        Assert.Contains(Enumerable.Range(1, 9), i => start[0].px[i] != perfect[i].Pos.X.Raw || start[0].py[i] != perfect[i].Pos.Y.Raw);

        var mirror = new Mirror(GameMode.NineBall);
        mirror.Apply(start[0]);
        var rng = new Rng(11);
        for (int i = 0; i < 25 && mirror.Rules.Winner < 0; i++)
            await Play(seat, mirror, ShotMsg(Bot.Choose(mirror.Table, mirror.P, mirror.Balls, mirror.Rules, 2, ref rng)));
        if (mirror.Rules.Winner < 0) await seat[0].Send(new Msg { t = "leave" });
        Msg end = await seat[1].Expect("match_end");
        if (mirror.Rules.Winner >= 0) Assert.Equal("nine", end.reason);

        HttpClient admin = host.Admin();
        string id = await StoredMatch(admin, "9ball");
        using JsonDocument none = JsonDocument.Parse(await admin.GetStringAsync("/admin/matches?game=pyramid"));
        Assert.Equal(0, none.RootElement.GetProperty("matches").GetArrayLength());
        using JsonDocument rp = JsonDocument.Parse(await admin.GetStringAsync($"/admin/matches/{id}/replay"));
        JsonElement root = rp.RootElement;
        Assert.Equal("9ball", root.GetProperty("game").GetString());
        Assert.True(root.GetProperty("valid").GetBoolean());
        Assert.Equal(10, root.GetProperty("ballCount").GetInt32());
        Assert.Equal(10, root.GetProperty("start").GetArrayLength());
        Assert.Equal(end.winner, root.GetProperty("steps")[root.GetProperty("steps").GetArrayLength() - 1].GetProperty("winner").GetInt32());
    }

    [Fact]
    public async Task In_pyramid_the_break_is_with_the_striker_and_afterwards_any_ball_may_be_struck()
    {
        using var host = new TestHost();
        var (seat, start) = await Friends(host, "pyramid", "dev-a", "dev-b");
        await using var _0 = seat[0]; await using var _1 = seat[1];
        Assert.Equal("pyramid", start[1].game);
        Assert.Equal(16, start[1].px.Length);

        var mirror = new Mirror(GameMode.Pyramid);
        mirror.Apply(start[0]);
        Assert.Equal(0, mirror.Rules.Turn);

        // a viewer is told which game it watches; the admin panel too
        var (v, _) = await host.Ready("dev-v", "Viewer");
        await using var _v = v;
        await v.Send(new Msg { t = "spectate" });
        Assert.Equal("pyramid", (await v.Expect("spectate_start")).game);
        HttpClient admin = host.Admin();
        using (JsonDocument live = JsonDocument.Parse(await admin.GetStringAsync("/admin/live")))
        {
            JsonElement room = live.RootElement.GetProperty("rooms")[0];
            Assert.Equal("pyramid", room.GetProperty("game").GetString());
            using JsonDocument one = JsonDocument.Parse(await admin.GetStringAsync("/admin/live/" + room.GetProperty("id").GetString()));
            Assert.Equal("pyramid", one.RootElement.GetProperty("game").GetString());
            Assert.Equal(2, one.RootElement.GetProperty("score").GetArrayLength());
            Assert.Equal(16, one.RootElement.GetProperty("balls").GetArrayLength());
        }

        // the break must be played with the striker (ball 0)
        await seat[0].Send(new Msg { t = "shot", ball = 5, angle = FxTrig.FullTurn / 4, power = 900 });
        Msg err = await seat[0].Expect("error", "shot");
        Assert.Equal("bad_shot", err.error);
        var rng = new Rng(3);
        Msg brk = await Play(seat, mirror, ShotMsg(Bot.Choose(mirror.Table, mirror.P, mirror.Balls, mirror.Rules, 2, ref rng)));
        Assert.Equal(0, brk.ball);
        Assert.False(mirror.Rules.BreakShot);

        // there is no ball in hand in pyramid
        int turn = mirror.Rules.Turn;
        await seat[turn].Send(new Msg { t = "shot", angle = 0, power = 300, hasCue = true, cueX = 0, cueY = 0 });
        Assert.Equal("bad_cue_position", (await seat[turn].Expect("error", "shot")).error);

        // now another ball than the striker may be struck: the one nearest the striker, straight at it
        int target = -1;
        for (int b = 1; b < mirror.Balls.Length; b++)
            if (mirror.Balls[b].OnTable && (target < 0 || (mirror.Balls[b].Pos - mirror.Balls[0].Pos).LengthSq < (mirror.Balls[target].Pos - mirror.Balls[0].Pos).LengthSq)) target = b;
        FxVec2 to = mirror.Balls[0].Pos - mirror.Balls[target].Pos;
        Msg other = await Play(seat, mirror, new Msg { t = "shot", ball = target, angle = FxTrig.Atan2(to.Y, to.X), power = 400 });
        Assert.Equal(target, other.ball);
        Assert.Equal(mirror.Rules.Score[0], other.s0);
        Assert.Equal(mirror.Rules.Score[1], other.s1);

        // a few more strokes (the bot picks any ball), then a resignation stores the match
        for (int i = 0; i < 6 && mirror.Rules.Winner < 0; i++)
            await Play(seat, mirror, ShotMsg(Bot.Choose(mirror.Table, mirror.P, mirror.Balls, mirror.Rules, 2, ref rng)));
        if (mirror.Rules.Winner < 0) await seat[0].Send(new Msg { t = "leave" });
        await seat[1].Expect("match_end");

        string id = await StoredMatch(admin, "pyramid");
        using JsonDocument rp = JsonDocument.Parse(await admin.GetStringAsync($"/admin/matches/{id}/replay"));
        JsonElement root = rp.RootElement;
        Assert.Equal("pyramid", root.GetProperty("game").GetString());
        Assert.True(root.GetProperty("valid").GetBoolean());
        Assert.Equal(16, root.GetProperty("ballCount").GetInt32());
        Assert.Equal(Mm(Games.Physics(GameMode.Pyramid).BallRadius), root.GetProperty("table").GetProperty("ballRadius").GetInt32());
        JsonElement steps = root.GetProperty("steps");
        Assert.Equal(target, steps[1].GetProperty("ball").GetInt32());
        Assert.Equal(2, steps[1].GetProperty("score").GetArrayLength());
    }

    private static int Mm(Fx v) => (int)Math.Round(v.ToDouble() * 1000);

    [Fact]
    public async Task A_snooker_frame_breaks_from_the_d_scores_points_and_is_replayed()
    {
        using var host = new TestHost();
        var (seat, start) = await Friends(host, "snooker", "dev-a", "dev-b");
        await using var _0 = seat[0]; await using var _1 = seat[1];
        foreach (Msg s in start)
        {
            Assert.Equal("snooker", s.game);
            Assert.Equal(22, s.px.Length);   // the cue ball, 15 reds, six colours
            Assert.True(s.ballInHand);       // the break is played from the D
        }
        var mirror = new Mirror(GameMode.Snooker);
        mirror.Apply(start[0]);

        // ball in hand is only in the D: the centre spot is refused
        await seat[0].Send(new Msg { t = "shot", angle = FxTrig.FullTurn / 4, power = 500, hasCue = true, cueX = 0, cueY = 0 });
        Assert.Equal("bad_cue_position", (await seat[0].Expect("error", "shot")).error);

        var rng = new Rng(7);
        for (int i = 0; i < 30 && mirror.Rules.Winner < 0; i++)
        {
            Msg m = await Play(seat, mirror, ShotMsg(Bot.Choose(mirror.Table, mirror.P, mirror.Balls, mirror.Rules, 2, ref rng)));
            Assert.Equal(mirror.Rules.Score[0], m.s0);
            Assert.Equal(mirror.Rules.Phase, m.phase);
        }
        Assert.True(mirror.Rules.Score[0] + mirror.Rules.Score[1] > 0);
        if (mirror.Rules.Winner < 0) await seat[0].Send(new Msg { t = "leave" });
        Msg end = await seat[1].Expect("match_end");
        if (mirror.Rules.Winner >= 0) Assert.Equal("frame", end.reason);

        HttpClient admin = host.Admin();
        string id = await StoredMatch(admin, "snooker");
        using JsonDocument rp = JsonDocument.Parse(await admin.GetStringAsync($"/admin/matches/{id}/replay"));
        JsonElement root = rp.RootElement;
        Assert.Equal("snooker", root.GetProperty("game").GetString());
        Assert.True(root.GetProperty("valid").GetBoolean());
        Assert.Equal(22, root.GetProperty("ballCount").GetInt32());
        Assert.Equal(Mm(Games.Physics(GameMode.Snooker).BallRadius), root.GetProperty("table").GetProperty("ballRadius").GetInt32());
        Assert.Equal(2, root.GetProperty("steps")[0].GetProperty("score").GetArrayLength());

        // the admin panel's dashboard counts matches per game, and a player's match list says which game each was
        using JsonDocument kpis = JsonDocument.Parse(await admin.GetStringAsync("/admin/kpis?days=1"));
        JsonElement snookerRow = kpis.RootElement.GetProperty("games").EnumerateArray().Single(g => g.GetProperty("game").GetString() == "snooker");
        Assert.True(snookerRow.GetProperty("matches").GetInt64() >= 1);
        using JsonDocument one = JsonDocument.Parse(await admin.GetStringAsync($"/admin/matches/{id}"));
        string playerId = one.RootElement.GetProperty("match").GetProperty("players")[0].GetProperty("id").GetString()!;
        JsonElement played = default;
        for (int tries = 0; tries < 50 && played.ValueKind != JsonValueKind.Object; tries++)
        {
            using JsonDocument p = JsonDocument.Parse(await admin.GetStringAsync($"/admin/players/{playerId}"));
            foreach (JsonElement row in p.RootElement.GetProperty("matches").EnumerateArray())
                if (row.GetProperty("match_id").GetString() == id) played = row.Clone();
            if (played.ValueKind != JsonValueKind.Object) await Task.Delay(100);
        }
        Assert.Equal("snooker", played.GetProperty("game").GetString());
    }

    [Fact]
    public async Task A_nine_ball_queue_does_not_pair_with_an_eight_ball_one()
    {
        using var host = new TestHost();
        await using TestClient a = await host.Connect("dev-a", "Ali");
        await using TestClient b = await host.Connect("dev-b", "Banu");
        await using TestClient c = await host.Connect("dev-c", "Cavid");
        await a.Expect("hello"); await b.Expect("hello"); await c.Expect("hello");

        await a.Send(new Msg { t = "queue", game = "9ball" });
        Assert.Equal("9ball", (await a.Expect("queued")).game);
        await b.Send(new Msg { t = "queue" });                         // no game: 8-ball
        Assert.Equal("8ball", (await b.Expect("queued")).game);
        Assert.True(await a.Quiet(TimeSpan.FromMilliseconds(300), "match_start"));

        await c.Send(new Msg { t = "queue", game = "9ball" });
        Msg sa = await a.Expect("match_start"), sc = await c.Expect("match_start");
        Assert.Equal("9ball", sa.game);
        Assert.Equal("Cavid", sa.opponentName);
        Assert.True(sc.ranked);

        // left alone, the 8-ball player gets an 8-ball practice opponent
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Msg sb = await b.Expect("match_start");
        Assert.True(sb.bot);
        Assert.Equal("8ball", sb.game);
        Assert.Equal(16, sb.px.Length);
    }

    [Fact]
    public async Task Each_game_has_its_own_rating_and_leaderboard()
    {
        using var host = new TestHost();
        await using TestClient a = await host.Connect("dev-a", "Ali");
        await using TestClient b = await host.Connect("dev-b", "Banu");
        Msg ha = await a.Expect("hello"); await b.Expect("hello");
        Assert.Equal(new[] { 1000, 1000, 1000, 1000 }, ha.ratings);

        await a.Send(new Msg { t = "queue", game = "9ball" });
        await b.Send(new Msg { t = "queue", game = "9ball" });
        Msg sa = await a.Expect("match_start"); await b.Expect("match_start");
        Assert.True(sa.ranked);
        await a.Send(new Msg { t = "leave" });    // resigns
        Msg endB = await b.Expect("match_end");
        Assert.Equal("9ball", endB.game);
        Assert.Equal(1016, endB.rating);          // the 9-ball rating moved ...
        Assert.Equal(new[] { 1000, 1016, 1000, 1000 }, endB.ratings);   // ... and only that one
        await a.Expect("match_end");

        // the 9-ball table lists who played it ranked; the 8-ball one still has everyone at 1000
        // the result writer saves the rating in the background: ask until it is there (a fixed wait was flaky under load)
        Msg board = null;
        for (int tries = 0; tries < 50; tries++)
        {
            await b.Send(new Msg { t = "leaderboard", code = "global", game = "9ball" });
            board = await b.Expect("leaderboard");
            using (var probe = JsonDocument.Parse(board.data))
                if (probe.RootElement.GetProperty("top").GetArrayLength() == 2) break;
            await Task.Delay(200);
        }
        Assert.Equal("9ball", board.game);
        using (var doc = JsonDocument.Parse(board.data))
        {
            JsonElement top = doc.RootElement.GetProperty("top");
            Assert.Equal(2, top.GetArrayLength());
            Assert.Equal("Banu", top[0].GetProperty("name").GetString());
            Assert.Equal(1016, top[0].GetProperty("rating").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("myRank").GetInt32());
        }
        await b.Send(new Msg { t = "leaderboard", code = "global" });
        using (var doc = JsonDocument.Parse((await b.Expect("leaderboard")).data))
            Assert.All(doc.RootElement.GetProperty("top").EnumerateArray(), r => Assert.Equal(1000, r.GetProperty("rating").GetInt32()));

        // a fresh connection loads the saved 9-ball rating
        b.Abort();
        await using TestClient b2 = await host.Connect("dev-b", "Banu");
        Assert.Equal(new[] { 1000, 1016, 1000, 1000 }, (await b2.Expect("hello")).ratings);
    }
}
