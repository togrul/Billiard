using Kiy.Core;
using Kiy.Server;
using Xunit;

/// <summary>A new player's first online matches (progression.json "newPlayers"): new players meet new players, or the weakest bot.</summary>
public class NewPlayerTests
{
    private static readonly TableSpec Table = TableSpec.Game();
    private static readonly PhysicsParams P = PhysicsParams.Pool();

    [Fact]
    public async Task A_new_player_left_waiting_gets_the_weakest_bot_whatever_their_rating()
    {
        using var host = new TestHost();
        await using TestClient a = await host.Connect("dev-a", "Ali");
        string id = (await a.Expect("hello")).id;
        (await host.Get<Accounts>().Login("dev-a", "s3cret", null)).Rating = 1300;   // a bot of this strength would be level 2

        await a.Send(new Msg { t = "queue" });
        await a.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Msg start = await a.Expect("match_start");
        Assert.True(start.bot);         // honestly a practice opponent
        Assert.False(start.ranked);
        Assert.Equal(new List<int> { 0 }, host.Get<Lobby>().BotLevelsAgainst(id));
        // it wears the defaults (art inside the app: a fresh install downloads nothing for this match)
        Economy econ = host.Get<Economy>();
        Assert.Equal(econ.DefaultFor("cue"), start.oppCue);
        Assert.Equal(econ.DefaultFor("table"), start.table);
        Assert.Equal(econ.DefaultFor("balls"), start.oppBalls);

        // the whole game against it: whoever wins, the rating does not move (a bot win is never inflated)
        var balls = Rack.EightBall(Table, P);
        var rules = new EightBallRules();
        start.Restore(balls, rules);
        var rng = new Rng(3);
        Msg end = null;
        for (int i = 0; i < 400 && end == null; i++)
        {
            if (rules.Turn == start.you)
            {
                BotDecision d = Bot.Choose(Table, P, balls, rules, 2, ref rng);
                var m = new Msg { t = "shot", hasCue = d.PlaceCue, cueX = d.CuePos.X.Raw, cueY = d.CuePos.Y.Raw };
                m.SetShot(d.Shot);
                await a.Send(m);
            }
            Msg s = await a.Expect("shot", "match_end");
            if (s.t == "match_end") { end = s; break; }
            s.Restore(balls, rules);
        }
        Assert.NotNull(end);
        Assert.Equal(0, end.delta);
        Assert.Equal(1300, end.rating);
    }

    [Fact]
    public async Task An_experienced_player_left_waiting_gets_a_bot_of_their_strength()
    {
        using var host = new TestHost();
        await using TestClient a = await host.Connect("dev-a", "Ali");
        await a.Expect("hello");
        Player p = await host.Get<Accounts>().Login("dev-a", "s3cret", null);
        p.Rating = 1300; p.Wins = 2; p.Losses = 1;   // three online matches played: no longer new

        await a.Send(new Msg { t = "queue" });
        await a.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Assert.True((await a.Expect("match_start")).bot);
        Assert.Equal(new List<int> { 2 }, host.Get<Lobby>().BotLevelsAgainst(p.Id));
    }

    [Fact]
    public async Task New_players_meet_new_players_and_never_an_experienced_one()
    {
        using var host = new TestHost();
        host.Options.BotAfterSeconds = 60;
        await using TestClient vet = await host.Connect("dev-v", "Vet");
        await using TestClient n1 = await host.Connect("dev-n1", "Nar");
        await using TestClient n2 = await host.Connect("dev-n2", "Nur");
        await vet.Expect("hello"); await n1.Expect("hello"); await n2.Expect("hello");
        (await host.Get<Accounts>().Login("dev-v", "s3cret", null)).Wins = 40;   // same rating (1000), but not new

        await vet.Send(new Msg { t = "queue" }); await vet.Expect("queued");
        await n1.Send(new Msg { t = "queue" }); await n1.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(5));
        // same rating, both waiting: still no pair, a new player is kept away from experienced ones
        Assert.True(await vet.Quiet(TimeSpan.FromMilliseconds(300), "match_start"), "a new player was paired with an experienced one");

        await n2.Send(new Msg { t = "queue" }); await n2.Expect("queued");
        Msg s1 = await n1.Expect("match_start"), s2 = await n2.Expect("match_start");
        Assert.Equal("Nur", s1.opponentName);
        Assert.Equal("Nar", s2.opponentName);
        Assert.True(s1.ranked);
        Assert.False(s1.bot);
        Assert.True(await vet.Quiet(TimeSpan.FromMilliseconds(200), "match_start"));
    }

    [Fact]
    public async Task After_three_matches_a_player_meets_everyone()
    {
        using var host = new TestHost();
        host.Options.BotAfterSeconds = 60;
        await using TestClient vet = await host.Connect("dev-v", "Vet");
        await using TestClient a = await host.Connect("dev-a", "Ali");
        await vet.Expect("hello"); await a.Expect("hello");
        (await host.Get<Accounts>().Login("dev-v", "s3cret", null)).Wins = 40;
        Player p = await host.Get<Accounts>().Login("dev-a", "s3cret", null);
        p.Wins = 1; p.Losses = 2;

        await vet.Send(new Msg { t = "queue" }); await a.Send(new Msg { t = "queue" });
        Msg start = await a.Expect("match_start");
        Assert.Equal("Vet", start.opponentName);
        Assert.True(start.ranked);
    }
}
