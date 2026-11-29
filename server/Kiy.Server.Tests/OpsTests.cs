using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

public class OpsTests
{
    [Fact]
    public async Task The_admin_api_needs_its_token_and_shows_players_and_numbers()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("op-a", "Opa");
        await using var _c = c;
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Admin(false).GetAsync("/admin/kpis")).StatusCode);

        HttpClient admin = host.Admin();
        using JsonDocument kpis = JsonDocument.Parse(await admin.GetStringAsync("/admin/kpis?days=3"));
        Assert.Equal(3, kpis.RootElement.GetProperty("days").GetArrayLength());
        Assert.True(kpis.RootElement.GetProperty("players").GetInt64() >= 1);
        Assert.Equal(1, kpis.RootElement.GetProperty("days")[2].GetProperty("dau").GetInt64());   // the session_start just now

        using JsonDocument found = JsonDocument.Parse(await admin.GetStringAsync("/admin/players?q=Opa"));
        Assert.Equal("op-a", found.RootElement.GetProperty("players")[0].GetProperty("id").GetString());
        using JsonDocument one = JsonDocument.Parse(await admin.GetStringAsync("/admin/players/op-a"));
        Assert.Equal("Opa", one.RootElement.GetProperty("player").GetProperty("name").GetString());

        // a grant goes through the ledger and reaches the phone
        var grant = await admin.PostAsJsonAsync("/admin/players/op-a/grant", new { currency = "gold", amount = 500, reason = "kompensasiya" });
        Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        Assert.Equal(520, (await c.Expect("profile")).gold);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/admin/players/op-a/grant", new { currency = "gold", amount = -9999, reason = "x" })).StatusCode);

        // analytics from the phone
        await c.Send(new Msg { t = "track", code = "store_open", data = "shelf=gold" });
        await c.Send(new Msg { t = "track", code = "Bad Name!", data = "" });
        await Task.Delay(300);
        using JsonDocument ev = JsonDocument.Parse(await admin.GetStringAsync("/admin/events?days=1"));
        var names = ev.RootElement.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("name").GetString()).ToList();
        Assert.Contains("store_open", names);
        Assert.Contains("session_start", names);
        Assert.DoesNotContain("Bad Name!", names);

        // push: a token is kept; without credentials nothing is sent
        await c.Send(new Msg { t = "push_token", store = "ios", code = "abc123" });
        await Task.Delay(200);
        using JsonDocument pushed = JsonDocument.Parse(await (await admin.PostAsJsonAsync("/admin/push", new { title = "Salam", body = "Günün kuboku başlayır" })).Content.ReadAsStringAsync());
        Assert.Equal(0, pushed.RootElement.GetProperty("sent").GetInt32());
        Assert.False(pushed.RootElement.GetProperty("apple").GetBoolean());
    }

    [Fact]
    public async Task A_ban_closes_the_door_and_an_unban_opens_it()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("op-b", "Bad");
        HttpClient admin = host.Admin();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/admin/players/op-b/ban", new { reason = "aim tool" })).StatusCode);
        Assert.Equal("banned", (await c.Expect("error")).error);
        await c.DisposeAsync();

        TestClient again = await host.Connect("op-b", "Bad");
        Assert.Equal("banned", (await again.Expect("error")).error);
        await again.DisposeAsync();

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/admin/players/op-b/unban", null)).StatusCode);
        var (back, _) = await host.Ready("op-b", "Bad");
        await back.DisposeAsync();
    }

    [Fact]
    public async Task Inhuman_accuracy_and_fed_wins_open_flags_for_review()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("op-aim", "Aim"); var (b, _) = await host.Ready("op-feed", "Feed");
        await using var _a = a; await using var _b = b;
        var accounts = host.Get<Accounts>();
        Player pa = await accounts.Login("op-aim", "s3cret", null), pb = await accounts.Login("op-feed", "s3cret", null);
        var integrity = host.Get<Integrity>();
        for (int i = 0; i < 10; i++)
        {
            await integrity.Record(new MatchResult(pa, true, 0, "m" + i, MatchKind.Ranked, new MatchStats { Shots = 10, PotShots = 9, Pots = 9, DecideMs = 10 * 1200 }, "eight", 0, "op-feed"));
            await integrity.Record(new MatchResult(pb, false, 0, "m" + i, MatchKind.Ranked, new MatchStats { Shots = 4, PotShots = 1, Pots = 1, DecideMs = 4 * 9000 }, "eight", 0, "op-aim"));
        }
        using JsonDocument flags = JsonDocument.Parse(await host.Admin().GetStringAsync("/admin/flags"));
        var list = flags.RootElement.GetProperty("flags").EnumerateArray().Select(f => (f.GetProperty("playerId").GetString(), f.GetProperty("kind").GetString())).ToList();
        Assert.Contains(("op-aim", "aim_assist"), list);
        Assert.Contains(("op-aim", "boosting"), list);
        Assert.DoesNotContain(list, f => f.Item1 == "op-feed" && f.Item2 == "aim_assist");
        Assert.Equal(1, list.Count(f => f == ("op-aim", "aim_assist")));   // one open flag per kind

        long id = flags.RootElement.GetProperty("flags").EnumerateArray().First(f => f.GetProperty("kind").GetString() == "aim_assist").GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await host.Admin().PostAsJsonAsync($"/admin/flags/{id}", new { status = "cleared", note = "replay looked human" })).StatusCode);
        using JsonDocument cleared = JsonDocument.Parse(await host.Admin().GetStringAsync("/admin/flags?status=cleared"));
        Assert.Single(cleared.RootElement.GetProperty("flags").EnumerateArray());
    }
}

public class TutorialRewardTests
{
    [Fact]
    public async Task The_tutorial_pays_once_per_account()
    {
        using var host = new TestHost();
        var (c, p) = await host.Ready("tu-a");
        await using var _c = c;
        await c.Send(new Msg { t = "tutorial_done" });
        Assert.Equal(200, (await c.Expect("tutorial_reward")).reward);
        Assert.Equal(p.chalk + 200, (await c.Expect("profile")).chalk);
        await c.Send(new Msg { t = "tutorial_done" });
        Assert.True(await c.Quiet(TimeSpan.FromMilliseconds(400), "tutorial_reward"));
    }
}
