using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

public class SpectateTests
{
    private static readonly TableSpec Table = TableSpec.Game();
    private static readonly PhysicsParams P = PhysicsParams.Pool();

    private static LiveDto Live(Msg m) => JsonSerializer.Deserialize<LiveDto>(m.data, Progress.Json);

    private static async Task<LiveDto> AskLive(TestClient c)
    {
        await c.Send(new Msg { t = "live" });
        return Live(await c.Expect("live"));
    }

    /// <summary>Two people in a ranked match; returns them indexed by seat.</summary>
    private static async Task<(TestClient[] seat, Msg start)> Ranked(TestHost host, string a = "dev-a", string b = "dev-b")
    {
        TestClient ca = await host.Connect(a, "Ali"), cb = await host.Connect(b, "Banu");
        await ca.Expect("hello"); await cb.Expect("hello");
        await ca.Send(new Msg { t = "queue" }); await cb.Send(new Msg { t = "queue" });
        Msg sa = await ca.Expect("match_start"); await cb.Expect("match_start");
        var seats = new TestClient[2];
        seats[sa.you] = ca; seats[1 - sa.you] = cb;
        return (seats, sa);
    }

    [Fact]
    public async Task A_viewer_sees_the_table_the_strokes_and_the_end_but_cannot_play()
    {
        using var host = new TestHost();
        var (seat, sa) = await Ranked(host);
        await using var _0 = seat[0]; await using var _1 = seat[1];
        var (v, _) = await host.Ready("dev-v", "Viewer");
        await using var _v = v;

        LiveDto live = await AskLive(v);
        LiveRoomDto row = Assert.Single(live.rooms);
        Assert.Equal("ranked", row.kind);
        Assert.Equal(0, row.spectators);
        Assert.Contains("Ali", new[] { row.name0, row.name1 });
        Assert.Contains("Banu", new[] { row.name0, row.name1 });

        await v.Send(new Msg { t = "spectate" });                       // empty code: the best match
        Msg start = await v.Expect("spectate_start");
        Assert.Equal(row.id, start.code);
        Assert.Equal(row.name0, start.name);
        Assert.Equal(row.name1, start.opponentName);
        Assert.Equal(1000, start.rating);
        Assert.Equal(1000, start.opponentRating);
        Assert.NotNull(start.px);
        Assert.NotNull(start.table);
        Assert.True(start.deadlineMs > 0);
        Assert.Equal(1, (await AskLive(v)).rooms[0].spectators);

        // the viewer's own strokes and aim reach nobody
        Ball[] balls = Rack.EightBall(Table, P); var rules = new EightBallRules();
        start.Restore(balls, rules);
        var rng = new Rng(3);
        BotDecision d = Bot.Choose(Table, P, balls, rules, 2, ref rng);
        var stroke = new Msg { t = "shot", hasCue = d.PlaceCue, cueX = d.CuePos.X.Raw, cueY = d.CuePos.Y.Raw };
        stroke.SetShot(d.Shot);
        await v.Send(stroke);
        await v.Send(new Msg { t = "aim", angle = 5, power = 300 });
        Assert.True(await seat[0].Quiet(TimeSpan.FromMilliseconds(300), "shot", "aim"));
        Assert.True(await seat[1].Quiet(TimeSpan.FromMilliseconds(50), "shot", "aim"));

        // the player's aim and stroke reach the viewer
        int turn = rules.Turn;
        await seat[turn].Send(new Msg { t = "aim", angle = 7, power = 200 });
        Msg aim = await v.Expect("aim");
        Assert.Equal(7, aim.angle);
        Assert.Equal(turn, aim.by);
        await Task.Delay(80);
        await seat[turn].Send(stroke);
        Msg played = await seat[turn].Expect("shot");
        Msg seen = await v.Expect("shot");
        Assert.Equal(played.hash, seen.hash);

        // a player drops: the viewer is told which seat
        seat[1 - turn].Abort();
        Msg status = await v.Expect("opponent_status");
        Assert.Equal(1 - turn, status.by);
        Assert.False(status.connected);

        // the end: who won and why, nothing about rewards
        await seat[turn].Send(new Msg { t = "leave" });
        Msg end = await v.Expect("match_end");
        Assert.Equal(1 - turn, end.winner);
        Assert.Equal("resign", end.reason);
        Assert.Equal(0, end.reward);
        Assert.Equal(0, end.delta);
        Assert.Empty((await AskLive(v)).rooms);
    }

    [Fact]
    public async Task Nothing_live_a_player_in_a_match_and_leaving_or_dropping_are_handled()
    {
        using var host = new TestHost();
        var (v, _) = await host.Ready("dev-v", "Viewer");
        await using var _v = v;
        await v.Send(new Msg { t = "spectate" });
        Assert.Equal("no_live", (await v.Expect("error")).error);
        await v.Send(new Msg { t = "spectate", code = "NOPE" });
        Assert.Equal("no_live", (await v.Expect("error")).error);

        var (seat, _) = await Ranked(host);
        await using var _0 = seat[0]; await using var _1 = seat[1];
        await seat[0].Send(new Msg { t = "spectate" });
        Assert.Equal("in_match", (await seat[0].Expect("error")).error);

        string id = (await AskLive(v)).rooms[0].id;
        await v.Send(new Msg { t = "spectate", code = id.ToLowerInvariant() });
        await v.Expect("spectate_start");
        var (w, _) = await host.Ready("dev-w", "Watcher");
        await w.Send(new Msg { t = "spectate", code = id });
        await w.Expect("spectate_start");
        Assert.Equal(2, (await AskLive(v)).rooms[0].spectators);

        // dropping the connection removes the viewer
        w.Abort();
        int count = 2;
        for (int tries = 0; tries < 50 && count != 1; tries++) { await Task.Delay(20); count = (await AskLive(v)).rooms[0].spectators; }
        Assert.Equal(1, count);

        // spectate_leave stops the messages
        await v.Send(new Msg { t = "spectate_leave" });
        Assert.Equal(0, (await AskLive(v)).rooms[0].spectators);
        host.Time.Advance(TimeSpan.FromSeconds(31));
        await seat[0].Expect("timeout");
        Assert.True(await v.Quiet(TimeSpan.FromMilliseconds(200), "timeout"));
        await w.DisposeAsync();
    }

    [Fact]
    public async Task Human_matches_come_before_practice_games_and_the_list_shows_the_kinds()
    {
        using var host = new TestHost();
        // a strong player against a practice opponent ...
        var (solo, _) = await host.Ready("dev-pro", "Pro");
        await using var _s = solo;
        (await host.Get<Accounts>().Login("dev-pro", "s3cret", null)).Rating = 1600;
        await solo.Send(new Msg { t = "queue" });
        await solo.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        await solo.Expect("match_start");
        // ... and two ordinary players against each other
        var (seat, _) = await Ranked(host);
        await using var _0 = seat[0]; await using var _1 = seat[1];

        var (v, _) = await host.Ready("dev-v", "Viewer");
        await using var _v = v;
        LiveDto live = await AskLive(v);
        Assert.Equal(2, live.rooms.Length);
        Assert.Equal("ranked", live.rooms[0].kind);
        Assert.Equal("practice", live.rooms[1].kind);
        Assert.Equal(1600, live.rooms[1].rating0 == 1600 ? live.rooms[1].rating0 : live.rooms[1].rating1);

        // starting a match of one's own ends watching
        await v.Send(new Msg { t = "spectate" });
        Assert.Equal(live.rooms[0].id, (await v.Expect("spectate_start")).code);
        await v.Send(new Msg { t = "queue" });
        await v.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        await v.Expect("match_start");
        LiveDto after = await AskLive(seat[0]);
        Assert.Equal(0, after.rooms.First(r => r.id == live.rooms[0].id).spectators);
    }
}
