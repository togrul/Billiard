using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Npgsql;
using Xunit;

/// <summary>Ruh duel (GhostDuels): create, play (the server plays every stroke), finish, expiry, the comparison, rewards.</summary>
public class GhostDuelTests
{
    private static readonly Shot Break = new(FxTrig.FullTurn / 4, 1000, 0, 0);
    private static readonly Shot Away = new(FxTrig.FullTurn * 3 / 4, 40, 0, 0);   // soft, away from the rack: hits nothing (a foul)

    private static T Data<T>(Msg m) => JsonSerializer.Deserialize<T>(m.data, Progress.Json);

    private static async Task<GhostDuelDto> Duel(TestClient c, Msg ask)
    {
        await c.Send(ask);
        Msg m = await c.Expect("ghost", "error");
        Assert.True(m.t == "ghost", "error " + m.error);
        return Data<GhostDuelDto>(m);
    }

    private static async Task<GhostRunDto> Start(TestClient c, string id)
    {
        await c.Send(new Msg { t = "ghost_play", code = id });
        Msg m = await c.Expect("ghost_run", "error");
        Assert.True(m.t == "ghost_run", "error " + m.error);
        return Data<GhostRunDto>(m);
    }

    private static async Task<GhostRunDto> Stroke(TestClient c, string id, Shot s)
    {
        await c.Send(new Msg { t = "ghost_shot", code = id, angle = s.Angle, power = s.Power, spinX = s.SpinX, spinY = s.SpinY });
        Msg m = await c.Expect("ghost_run", "error");
        Assert.True(m.t == "ghost_run", "error " + m.error);
        return Data<GhostRunDto>(m);
    }

    private static async Task<GhostDuelDto> End(TestClient c, string id)
    {
        await c.Send(new Msg { t = "ghost_end", code = id });
        Assert.Equal("ghost_run", (await c.Expect("ghost_run", "error")).t);
        return Data<GhostDuelDto>(await c.Expect("ghost"));
    }

    /// <summary>Plays a few bot strokes from the run's table (mirrored here with the same core) and returns the local mirror.</summary>
    private static async Task<(SoloRules rules, Ball[] balls, GhostRunDto last)> PlayBot(TestClient c, string id, GameMode game, ulong seed, int strokes, int max)
    {
        var rules = new SoloRules(game, max);
        Ball[] balls = SoloRun.Rack(game, seed);
        var rng = new Rng(11);
        TableSpec t = Games.Table(game);
        PhysicsParams p = Games.Physics(game);
        GhostRunDto last = null;
        for (int i = 0; i < strokes && !rules.Done; i++)
        {
            BotDecision d = i == 0 ? new BotDecision { Shot = Break } : Bot.Choose(t, p, balls, rules, 2, ref rng);
            Assert.True(SoloRun.Play(rules, balls, d.Shot, d.PlaceCue, d.CuePos, out _));
            await c.Send(new Msg { t = "ghost_shot", code = id, angle = d.Shot.Angle, power = d.Shot.Power, spinX = d.Shot.SpinX, spinY = d.Shot.SpinY,
                hasCue = d.PlaceCue, cueX = d.CuePos.X.Raw, cueY = d.CuePos.Y.Raw });
            Msg m = await c.Expect("ghost_run", "error");
            Assert.True(m.t == "ghost_run", "error " + m.error);
            last = Data<GhostRunDto>(m);
            // the server's table is exactly the one played here
            Assert.Equal(balls.Select(b => b.Pos.X.Raw), last.px);
            Assert.Equal(balls.Select(b => b.OnTable), last.on);
            Assert.Equal(rules.Strokes, last.strokes);
            Assert.Equal(rules.Fouls, last.fouls);
            Assert.Equal(SoloRules.Cleared(balls), last.cleared);
        }
        return (rules, balls, last);
    }

    private static async Task<(ulong seed, string game)> SeedOf(TestHost host, string id)
    {
        await using var c = new NpgsqlConnection(host.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT seed, game FROM ghost_duels WHERE id = $1", c);
        cmd.Parameters.AddWithValue(id);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        return (unchecked((ulong)r.GetInt64(0)), r.GetString(1));
    }

    private static async Task<long> Chalk(TestHost host, string player)
    {
        await using var c = new NpgsqlConnection(host.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT coalesce(sum(amount), 0)::bigint FROM ledger WHERE player_id = $1 AND reason = 'ghost_duel'", c);
        cmd.Parameters.AddWithValue(player);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task A_friend_challenge_is_played_by_both_on_the_same_rack_and_decided_by_the_server()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("gh-a", "Ali"); var (b, _) = await host.Ready("gh-b", "Banu");
        await using var _a = a; await using var _b = b;
        await host.Get<Social>().AddFriends("gh-a", "gh-b");
        GhostConfig cfg = host.Get<GhostDuels>().Config;

        // only friends; only 8-ball and 9-ball
        await a.Send(new Msg { t = "ghost_create", game = "8ball", code = Social.Handle("nobody") });
        Assert.Equal("not_friend", (await a.Expect("error")).error);
        await a.Send(new Msg { t = "ghost_create", game = "snooker", code = Social.Handle("gh-b") });
        Assert.Equal("bad_game", (await a.Expect("error")).error);

        GhostDuelDto duel = await Duel(a, new Msg { t = "ghost_create", game = "9ball", code = Social.Handle("gh-b") });
        Assert.Equal("friend", duel.kind);
        Assert.Equal(0, duel.seat);
        Assert.True(duel.myTurn);
        Assert.Equal("Banu", duel.them.name);
        Assert.Equal("kiy://ghost/" + duel.id, duel.link);
        var (seed, game) = await SeedOf(host, duel.id);
        Assert.Equal("9ball", game);

        // the friend waits for the challenger's run, and cannot scout it
        await b.Send(new Msg { t = "ghost_play", code = duel.id });
        Assert.Equal("ghost_waiting", (await b.Expect("error")).error);

        GhostRunDto first = await Start(a, duel.id);
        Assert.Equal(SoloRun.Rack(GameMode.NineBall, seed).Select(x => x.Pos.X.Raw), first.px);   // the seeded rack
        Assert.True(first.breakShot && first.ballInHand);
        var (ra, ba, _) = await PlayBot(a, duel.id, GameMode.NineBall, seed, 4, cfg.MaxStrokes(GameMode.NineBall));
        GhostDuelDto sent = await End(a, duel.id);
        Assert.True(sent.me.done);
        Assert.Equal("open", sent.status);

        // the friend hears of it (online: the inbox entry) and now plays the same rack
        GhostDuelDto told = Data<GhostDuelDto>(await b.Expect("ghost"));
        Assert.Equal(duel.id, told.id);
        Assert.True(told.myTurn);
        Assert.Equal(0, told.them.strokes);   // hidden until the friend's own run is over
        await b.Send(new Msg { t = "ghost_watch", code = duel.id, by = 0 });
        Assert.Equal("ghost_play_first", (await b.Expect("error")).error);
        GhostRunDto bFirst = await Start(b, duel.id);
        Assert.Equal(first.px, bFirst.px);
        Assert.Equal(first.py, bFirst.py);
        await Stroke(b, duel.id, Away);   // one foul, nothing potted
        GhostDuelDto result = await End(b, duel.id);

        var sa = new SoloScore { Cleared = SoloRules.Cleared(ba), Strokes = ra.Strokes, Fouls = ra.Fouls };
        var sb = new SoloScore { Cleared = 0, Strokes = 1, Fouls = 1 };
        int cmp = SoloScore.Compare(sa, sb, cfg.foulPenalty);   // seconds: the hand clock did not move, both 0
        Assert.Equal("done", result.status);
        Assert.Equal(cmp > 0 ? "loss" : cmp < 0 ? "win" : "draw", result.result);
        Assert.Equal(sa.Cleared, result.them.cleared);       // shown now
        Assert.Equal(1, result.me.fouls);
        GhostDuelDto forA = Data<GhostDuelDto>(await a.Expect("ghost"));
        Assert.Equal(cmp > 0 ? "win" : cmp < 0 ? "loss" : "draw", forA.result);

        // chalk once per seat, from config (friendly scale); nothing more if anything is sent again
        long wantA = cmp > 0 ? cfg.winChalk : cmp < 0 ? cfg.playChalk : cfg.drawChalk;
        long wantB = cmp < 0 ? cfg.winChalk : cmp > 0 ? cfg.playChalk : cfg.drawChalk;
        Assert.Equal(wantA, await Chalk(host, "gh-a"));
        Assert.Equal(wantB, await Chalk(host, "gh-b"));
        await b.Send(new Msg { t = "ghost_end", code = duel.id });
        Assert.Equal("ghost_closed", (await b.Expect("error")).error);
        Assert.Equal(wantB, await Chalk(host, "gh-b"));

        // both runs can be watched now, and play back to the numbers the server kept
        await b.Send(new Msg { t = "ghost_watch", code = duel.id, by = 0 });
        Msg watch = await b.Expect("ghost_replay");
        Assert.Equal("Ali", watch.name);
        SoloRules back = SoloRun.Replay(Replay.Read(watch.data), cfg.MaxStrokes(GameMode.NineBall), out Ball[] bb, out int mismatch);
        Assert.Equal(-1, mismatch);
        Assert.Equal(ra.Strokes, back.Strokes);
        Assert.Equal(SoloRules.Cleared(ba), SoloRules.Cleared(bb));

        await a.Send(new Msg { t = "ghost_list" });
        GhostListDto list = Data<GhostListDto>(await a.Expect("ghost_list"));
        Assert.Single(list.items);
        Assert.Equal(0, list.open);
    }

    [Fact]
    public async Task A_client_cannot_submit_a_score_only_strokes_the_server_plays()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("gs-a", "Ali");
        await using var _a = a;
        GhostDuelDto duel = await Duel(a, new Msg { t = "ghost_create", game = "8ball" });
        await Start(a, duel.id);

        // made-up numbers in a stroke message are ignored; a bad stroke is refused and counts nothing
        await a.Send(new Msg { t = "ghost_shot", code = duel.id, power = 0, angle = 5 });
        Assert.Equal("bad_shot", (await a.Expect("error")).error);
        await a.Send(new Msg { t = "ghost_shot", code = duel.id, angle = Away.Angle, power = Away.Power, wins = 99, reward = 999, s0 = 15, turn = 15, data = "{\"cleared\":15,\"strokes\":1}" });
        GhostRunDto run = Data<GhostRunDto>(await a.Expect("ghost_run"));
        Assert.Equal(1, run.strokes);
        Assert.Equal(1, run.fouls);
        Assert.Equal(0, run.cleared);
        // messages that name a score do not exist
        await a.Send(new Msg { t = "ghost_result", code = duel.id, data = "{\"cleared\":15}", s0 = 15 });
        await a.Send(new Msg { t = "ghost_score", code = duel.id, data = "{\"cleared\":15}" });
        await a.Send(new Msg { t = "ghost_play", code = duel.id });
        GhostRunDto again = Data<GhostRunDto>(await a.Expect("ghost_run"));
        Assert.Equal(1, again.strokes);
        Assert.Equal(0, again.cleared);
        // someone else cannot play this player's run
        var (x, _) = await host.Ready("gs-x", "Xan");
        await using var _x = x;
        await x.Send(new Msg { t = "ghost_shot", code = duel.id, angle = Break.Angle, power = Break.Power });
        Assert.Equal("no_ghost", (await x.Expect("error")).error);   // not in this duel
    }

    [Fact]
    public async Task Expired_duels_close_with_no_winner_or_count_a_started_run_as_it_stands()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("ge-a", "Ali"); var (b, _) = await host.Ready("ge-b", "Banu");
        await using var _a = a; await using var _b = b;
        await host.Get<Social>().AddFriends("ge-a", "ge-b");
        GhostDuels ghosts = host.Get<GhostDuels>();

        // 1: the friend never plays
        GhostDuelDto d1 = await Duel(a, new Msg { t = "ghost_create", game = "8ball", code = Social.Handle("ge-b") });
        await Start(a, d1.id);
        await Stroke(a, d1.id, Break);
        await End(a, d1.id);
        // 2: the friend starts (one foul) and leaves it
        GhostDuelDto d2 = await Duel(a, new Msg { t = "ghost_create", game = "8ball", code = Social.Handle("ge-b") });
        await Start(a, d2.id);
        await End(a, d2.id);   // no strokes: 0 balls, 0 strokes
        await Start(b, d2.id);
        await Stroke(b, d2.id, Away);
        // 3: the challenger never finishes
        GhostDuelDto d3 = await Duel(a, new Msg { t = "ghost_create", game = "8ball", code = Social.Handle("ge-b") });
        await Start(a, d3.id);

        Assert.Equal(0, await ghosts.Expire());
        host.Time.Advance(TimeSpan.FromHours(25));
        Assert.Equal(3, await ghosts.Expire());

        Assert.Equal("expired", (await ghosts.Duel(d1.id, "ge-a")).status);
        Assert.Equal("expired", (await ghosts.Duel(d3.id, "ge-a")).status);
        GhostDuelDto two = await ghosts.Duel(d2.id, "ge-a");
        Assert.Equal("done", two.status);
        Assert.Equal("win", two.result);   // 0 strokes beat 1 stroke + a foul
        Assert.True(two.them.done);
        // expired: no chalk; decided: the winner's and the loser's
        GhostConfig cfg = ghosts.Config;
        Assert.Equal(cfg.winChalk, await Chalk(host, "ge-a"));
        Assert.Equal(cfg.playChalk, await Chalk(host, "ge-b"));
        // a closed duel cannot be played on
        await b.Send(new Msg { t = "ghost_shot", code = d1.id, angle = Break.Angle, power = Break.Power });
        Assert.Equal("ghost_closed", (await b.Expect("error")).error);
    }

    [Fact]
    public async Task Open_challenges_are_capped_and_a_link_is_taken_by_the_first_other_player()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("gl-a", "Ali"); var (e, _) = await host.Ready("gl-e", "Elçin"); var (f, _) = await host.Ready("gl-f", "Fərid");
        await using var _a = a; await using var _e = e; await using var _f = f;
        int max = host.Get<GhostDuels>().Config.maxOpen;
        var ids = new List<string>();
        for (int i = 0; i < max; i++) ids.Add((await Duel(a, new Msg { t = "ghost_create", game = "8ball" })).id);
        await a.Send(new Msg { t = "ghost_create", game = "8ball" });
        Assert.Equal("too_many_ghosts", (await a.Expect("error")).error);
        await a.Send(new Msg { t = "ghost_random", game = "9ball" });
        Assert.Equal("too_many_ghosts", (await a.Expect("error")).error);

        string link = ids[0];
        await Start(a, link);
        GhostDuelDto done = await End(a, link);
        Assert.Equal("link", done.kind);
        GhostDuelDto took = await Duel(e, new Msg { t = "ghost_open", code = link });
        Assert.Equal(1, took.seat);
        Assert.True(took.myTurn);
        Assert.Equal("Ali", took.them.name);
        Assert.Equal("ghost", (await a.Expect("ghost")).t);   // the challenger hears it was taken
        await f.Send(new Msg { t = "ghost_open", code = link });
        Assert.Equal("no_ghost", (await f.Expect("error")).error);   // taken
        await f.Send(new Msg { t = "ghost_open", code = "zzzzzzzz" });
        Assert.Equal("no_ghost", (await f.Expect("error")).error);
        // the web page of the link
        HttpResponseMessage page = await host.Admin(false).GetAsync("/g/" + link);
        Assert.Contains("kiy://ghost/" + link, await page.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_random_rival_is_a_stored_run_of_similar_skill_on_its_seed_and_only_the_racer_is_paid()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("gr-c", "Cavid"); var (d, _) = await host.Ready("gr-d", "Dilarə");
        await using var _c = c; await using var _d = d;
        GhostConfig cfg = host.Get<GhostDuels>().Config;

        // nobody in the pool: a new run that waits there
        GhostDuelDto pool = await Duel(c, new Msg { t = "ghost_random", game = "8ball" });
        Assert.Equal("random", pool.kind);
        Assert.Equal(0, pool.seat);
        var (seed, _) = await SeedOf(host, pool.id);
        await Start(c, pool.id);
        await Stroke(c, pool.id, Away);
        await Stroke(c, pool.id, Away);
        GhostDuelDto waiting = await End(c, pool.id);
        Assert.Equal("pool", waiting.status);
        Assert.Equal(cfg.playChalk, await Chalk(host, "gr-c"));

        // the next player of similar rating races that run on its seed
        GhostDuelDto race = await Duel(d, new Msg { t = "ghost_random", game = "8ball" });
        Assert.Equal(1, race.seat);
        Assert.True(race.them.ghost);
        Assert.Equal("Cavid", race.them.name);
        Assert.Equal(seed, (await SeedOf(host, race.id)).seed);
        await Start(d, race.id);
        await Stroke(d, race.id, Away);
        GhostDuelDto res = await End(d, race.id);
        Assert.Equal("win", res.result);              // 1 stroke + 1 foul beats 2 + 2
        Assert.Equal(2, res.them.strokes);
        Assert.Equal(cfg.winChalk, await Chalk(host, "gr-d"));
        Assert.Equal(cfg.playChalk, await Chalk(host, "gr-c"));   // the stored run's owner gets nothing for it

        // the same run is not raced twice; with none left, a new pool run
        GhostDuelDto next = await Duel(d, new Msg { t = "ghost_random", game = "8ball" });
        Assert.Equal(0, next.seat);
        Assert.NotEqual(seed, (await SeedOf(host, next.id)).seed);
        // the owner's list does not show other players' races of their run
        await c.Send(new Msg { t = "ghost_list" });
        Assert.Single(Data<GhostListDto>(await c.Expect("ghost_list")).items);
    }
}
