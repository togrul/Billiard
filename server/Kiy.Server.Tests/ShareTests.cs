using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Npgsql;
using Xunit;

/// <summary>A player shares the best stroke of a match; others watch it; the most watched one is the shot of the week.</summary>
public class ShareTests
{
    /// <summary>A real bot game, written as the server writes it, with seat 0 = <paramref name="p0"/>.</summary>
    private static async Task<(string replay, int bestStroke, int bestPotted)> StoreMatch(TestHost host, string id, string p0, string p1, ulong seed)
    {
        TableSpec table = TableSpec.Game();
        PhysicsParams p = PhysicsParams.Pool();
        Ball[] balls = Rack.EightBall(table, p);
        var rules = new EightBallRules();
        var rng = new Rng(seed);
        var rep = new Replay();
        for (int i = 0; i < 60 && rules.Winner < 0; i++)
        {
            BotDecision d = Bot.Choose(table, p, balls, rules, 2, ref rng);
            if (d.PlaceCue) balls[Rack.CueBall].Pos = d.CuePos;
            var sim = new ShotSim(table, p, balls);
            sim.Strike(d.Shot);
            sim.RunToRest();
            rep.AddShot(rules.Turn, d.Shot, d.PlaceCue, d.CuePos, sim.Hash());
            rules.Resolve(table, p, balls, sim.Events, d.Shot);
        }
        string text = rep.Write();
        await using (var c = new NpgsqlConnection(host.ConnectionString))
        {
            await c.OpenAsync();
            await using var cmd = new NpgsqlCommand("INSERT INTO matches (id, kind, player0, player1, winner, reason, replay, game) VALUES ($1, 'ranked', $2, $3, 0, 'eight', $4, '8ball')", c);
            cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(p0); cmd.Parameters.AddWithValue(p1); cmd.Parameters.AddWithValue(text);
            await cmd.ExecuteNonQueryAsync();
        }
        var (stroke, potted) = Shares.BestStroke(Replay.Read(text), 0);
        return (text, stroke, potted);
    }

    [Fact]
    public async Task The_best_stroke_is_shared_watched_counted_and_becomes_the_shot_of_the_week()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("sh-a", "Ali"); var (b, _) = await host.Ready("sh-b", "Banu"); var (v, _) = await host.Ready("sh-v", "Vüsal");
        await using var _a = a; await using var _b = b; await using var _v = v;
        var (text, best, potted) = await StoreMatch(host, "room1", "sh-a", "sh-b", 5);
        Assert.True(best >= 0 && potted >= 1, "the bot game should pot something for seat 0");

        await a.Send(new Msg { t = "share", code = "room1" });
        Msg shared = await a.Expect("share");
        Assert.Equal(8, shared.code.Length);
        Assert.Equal("/r/" + shared.code, shared.data);
        await a.Send(new Msg { t = "share", code = "room1" });
        Assert.Equal(shared.code, (await a.Expect("share")).code);        // the same link again

        // someone who did not play cannot share it; a match nobody has fails cleanly
        await v.Send(new Msg { t = "share", code = "room1" });
        Assert.Equal("no_replay", (await v.Expect("error")).error);

        // watching: the match up to that stroke, the sharer's look; the sharer's own views do not count
        await a.Send(new Msg { t = "watch", code = shared.code });
        WatchDto mine = JsonSerializer.Deserialize<WatchDto>((await a.Expect("watch")).data, Progress.Json);
        Assert.Equal(0, mine.views);
        await v.Send(new Msg { t = "watch", code = shared.code });
        WatchDto seen = JsonSerializer.Deserialize<WatchDto>((await v.Expect("watch")).data, Progress.Json);
        Assert.Equal(1, seen.views);
        await v.Send(new Msg { t = "watch", code = shared.code });
        Assert.Equal(1, JsonSerializer.Deserialize<WatchDto>((await v.Expect("watch")).data, Progress.Json).views);   // once per viewer
        Assert.Equal(best, seen.stroke);
        Assert.Equal(potted, seen.potted);
        Assert.Equal("Ali", seen.name);
        Replay cut = Replay.Read(seen.replay);
        Assert.Equal(best + 1, cut.Entries.Count);                        // nothing after the stroke travels
        Assert.Equal(-1, cut.Play().mismatch);                            // and it plays exactly as recorded

        // the shot of the week: the most watched; an admin pick wins over it
        await StoreMatch(host, "room2", "sh-b", "sh-a", 9);
        await b.Send(new Msg { t = "share", code = "room2" });
        Msg other = await b.Expect("share", "error");
        await v.Send(new Msg { t = "shot_week" });
        Assert.Equal(shared.code, (await v.Expect("shot_week")).code);
        if (other.t == "share")
        {
            using HttpClient admin = host.Admin();
            var body = new StringContent("{\"featured\":true}", System.Text.Encoding.UTF8, "application/json");
            Assert.True((await admin.PostAsync("/admin/shares/" + other.code + "/feature", body)).IsSuccessStatusCode);
            await v.Send(new Msg { t = "shot_week" });
            Assert.Equal(other.code, (await v.Expect("shot_week")).code);
            using JsonDocument list = JsonDocument.Parse(await admin.GetStringAsync("/admin/shares"));
            Assert.Equal(other.code, list.RootElement.GetProperty("shares")[0].GetProperty("id").GetString());
        }

        // the link page opens the game
        using HttpClient web = host.Admin(token: false);
        string page = await web.GetStringAsync("/r/" + shared.code);
        Assert.Contains("kiy://watch/" + shared.code, page);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await web.GetAsync("/r/nosuchid")).StatusCode);
    }
}
