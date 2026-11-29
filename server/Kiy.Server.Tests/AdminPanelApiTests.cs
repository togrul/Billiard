using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Npgsql;
using Xunit;

/// <summary>The admin panel's API (docs/ADMIN_API.md): replays, live rooms, player actions, config, community, audit.</summary>
public class AdminPanelApiTests
{
    /// <summary>A real game between two bots, written as the server writes a replay.</summary>
    private static string BotReplay(ulong seed, int shots)
    {
        TableSpec table = TableSpec.Game();
        PhysicsParams p = PhysicsParams.Pool();
        Ball[] balls = Rack.EightBall(table, p);
        var rules = new EightBallRules();
        var rng = new Rng(seed);
        var rep = new Replay();
        for (int i = 0; i < shots && rules.Winner < 0; i++)
        {
            BotDecision d = Bot.Choose(table, p, balls, rules, 2, ref rng);
            if (d.PlaceCue) balls[Rack.CueBall].Pos = d.CuePos;
            var sim = new ShotSim(table, p, balls);
            sim.Strike(d.Shot);
            sim.RunToRest();
            rep.AddShot(rules.Turn, d.Shot, d.PlaceCue, d.CuePos, sim.Hash());
            rules.Resolve(table, p, balls, sim.Events, d.Shot);
        }
        return rep.Write();
    }

    private static async Task Sql(TestHost host, string sql, params object[] args)
    {
        await using var c = new NpgsqlConnection(host.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<JsonDocument> Json(HttpClient http, string url) => JsonDocument.Parse(await http.GetStringAsync(url));

    [Fact]
    public async Task A_match_is_listed_and_its_replay_is_played_again_frame_by_frame()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("rp-a", "Anar");
        var (b, _) = await host.Ready("rp-b", "Bəxtiyar");
        await using var _a = a; await using var _b = b;
        string replay = BotReplay(7, 12);
        await Sql(host, "INSERT INTO matches (id, kind, player0, player1, winner, reason, replay) VALUES ('m1', 'ranked', 'rp-a', 'rp-b', 0, 'resign', $1)", replay);
        // the same match with one stroke's fingerprint changed: shown, but marked as not matching from that stroke
        string[] lines = replay.Split('\n');
        lines[3] = lines[3][..^16] + "0000000000000000";
        await Sql(host, "INSERT INTO matches (id, kind, player0, player1, winner, reason, replay) VALUES ('m2', 'friend', 'rp-b', 'rp-a', 1, 'eight', $1)", string.Join('\n', lines));

        HttpClient admin = host.Admin();
        using JsonDocument list = await Json(admin, "/admin/matches?q=Anar");
        Assert.Equal(2, list.RootElement.GetProperty("matches").GetArrayLength());
        using JsonDocument ranked = await Json(admin, "/admin/matches?kind=ranked");
        JsonElement row = ranked.RootElement.GetProperty("matches")[0];
        Assert.Equal("m1", row.GetProperty("id").GetString());
        Assert.Equal("Bəxtiyar", row.GetProperty("players")[1].GetProperty("name").GetString());
        Assert.Equal(replay.Split('\n').Count(l => l.StartsWith("s ")), row.GetProperty("shots").GetInt32());

        using JsonDocument detail = await Json(admin, "/admin/matches/m1");
        Assert.StartsWith(Replay.Header6, detail.RootElement.GetProperty("replayText").GetString());

        using JsonDocument rp = await Json(admin, "/admin/matches/m1/replay");
        JsonElement root = rp.RootElement;
        Assert.True(root.GetProperty("valid").GetBoolean());
        Assert.Equal(30, root.GetProperty("fps").GetInt32());
        Assert.Equal(6, root.GetProperty("table").GetProperty("pockets").GetArrayLength());
        Assert.Equal(29, root.GetProperty("table").GetProperty("ballRadius").GetInt32());
        JsonElement steps = root.GetProperty("steps");
        Assert.Equal(row.GetProperty("shots").GetInt32(), steps.GetArrayLength());
        JsonElement first = steps[0];
        Assert.Equal("shot", first.GetProperty("kind").GetString());
        Assert.True(first.GetProperty("frames").GetArrayLength() > 10);   // the break runs for seconds
        Assert.Equal(root.GetProperty("start").GetRawText(), first.GetProperty("frames")[0].GetRawText());
        Assert.Equal(16, first.GetProperty("frames")[0].GetArrayLength());
        Assert.Contains(first.GetProperty("events").EnumerateArray(), e => e.GetProperty("type").GetString() == "ball");
        // the last frame of a stroke is the table at rest, before the rules re-spot anything
        JsonElement last = first.GetProperty("frames")[first.GetProperty("frames").GetArrayLength() - 1];
        foreach (JsonElement pot in first.GetProperty("potted").EnumerateArray()) Assert.Equal(JsonValueKind.Null, last[pot.GetInt32()].ValueKind);

        using JsonDocument bad = await Json(admin, "/admin/matches/m2/replay");
        Assert.False(bad.RootElement.GetProperty("valid").GetBoolean());
        Assert.Equal(2, bad.RootElement.GetProperty("mismatchAt").GetInt32());   // the third stroke (line 3 after the header line 0)
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/admin/matches/none/replay")).StatusCode);
    }

    [Fact]
    public async Task A_match_being_played_shows_in_live_with_its_table()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("lv-a", "Aydan");
        var (b, _) = await host.Ready("lv-b", "Bahar");
        await using var _a = a; await using var _b = b;
        await a.Send(new Msg { t = "queue" });
        await b.Send(new Msg { t = "queue" });
        await a.Expect("match_start");

        HttpClient admin = host.Admin();
        using JsonDocument live = await Json(admin, "/admin/live");
        Assert.Equal(2, live.RootElement.GetProperty("online").GetInt32());
        JsonElement room = live.RootElement.GetProperty("rooms")[0];
        Assert.Equal("ranked", room.GetProperty("kind").GetString());
        Assert.All(room.GetProperty("seats").EnumerateArray(), s => Assert.True(s.GetProperty("connected").GetBoolean()));

        using JsonDocument one = await Json(admin, "/admin/live/" + room.GetProperty("id").GetString());
        JsonElement balls = one.RootElement.GetProperty("balls");
        Assert.Equal(16, balls.GetArrayLength());
        Assert.Equal(JsonValueKind.Array, balls[0].ValueKind);
        Assert.True(one.RootElement.GetProperty("breakShot").GetBoolean());
        Assert.True(one.RootElement.GetProperty("secondsLeft").GetInt32() > 0);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/admin/live/nope")).StatusCode);
    }

    [Fact]
    public async Task Player_actions_change_the_player_and_are_written_to_the_audit_log()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("pa-a", "Pərvin");
        await using var _c = c;
        HttpClient admin = host.Admin();
        admin.DefaultRequestHeaders.Add("X-Admin-User", "boss@kiy.az");
        Economy econ = host.Get<Economy>();
        string item = econ.Items.Values.First(i => i.type == "cue" && !i.free && !i.isDefault && i.limited == 0 && !i.earnOnly).id;

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/admin/players/pa-a/items", new { itemId = item, reason = "hədiyyə" })).StatusCode);
        await c.Expect("profile");
        Assert.Equal("already_owned", await Error(await admin.PostAsJsonAsync("/admin/players/pa-a/items", new { itemId = item, reason = "x" })));
        Assert.Equal("unknown_item", await Error(await admin.PostAsJsonAsync("/admin/players/pa-a/items", new { itemId = "nope", reason = "x" })));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/admin/players/ghost/items", new { itemId = item, reason = "x" })).StatusCode);
        using (JsonDocument p = await Json(admin, "/admin/players/pa-a"))
            Assert.Contains(p.RootElement.GetProperty("items").EnumerateArray(), i => i.GetProperty("item_id").GetString() == item);

        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync("/admin/players/pa-a/items/" + item)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync("/admin/players/pa-a/items/" + item)).StatusCode);
        Assert.Equal("default_item", await Error(await admin.DeleteAsync("/admin/players/pa-a/items/" + econ.DefaultFor("cue"))));

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/admin/players/pa-a/rename", new { name = "Pərvin Usta" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/admin/players/pa-a/rename", new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/admin/players/pa-a/rating", new { rating = 1500, reason = "test" })).StatusCode);
        using (JsonDocument p = await Json(admin, "/admin/players/pa-a"))
        {
            Assert.Equal("Pərvin Usta", p.RootElement.GetProperty("player").GetProperty("name").GetString());
            Assert.Equal(1500, p.RootElement.GetProperty("player").GetProperty("rating").GetInt32());
            Assert.True(p.RootElement.GetProperty("online").GetBoolean());
        }
        Assert.Equal("Pərvin Usta", host.Get<Accounts>().Cached("pa-a").Name);

        using (JsonDocument sorted = await Json(admin, "/admin/players?sort=rating&banned=0"))
        {
            Assert.Equal("pa-a", sorted.RootElement.GetProperty("players")[0].GetProperty("id").GetString());
            Assert.True(sorted.RootElement.GetProperty("players")[0].GetProperty("online").GetBoolean());
        }

        using (JsonDocument kicked = JsonDocument.Parse(await (await admin.PostAsync("/admin/players/pa-a/kick", null)).Content.ReadAsStringAsync()))
            Assert.True(kicked.RootElement.GetProperty("wasOnline").GetBoolean());
        Assert.Equal("kicked", (await c.Expect("error")).error);

        using JsonDocument audit = await Json(admin, "/admin/audit");
        var rows = audit.RootElement.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(11, rows.Count);   // every POST/DELETE above, failed ones too, and no GET
        JsonElement rename = rows.First(r => r.GetProperty("action").GetString() == "POST /admin/players/{id}/rename" && r.GetProperty("status").GetInt32() == 200);
        Assert.Equal("boss@kiy.az", rename.GetProperty("user").GetString());
        Assert.Equal("id=pa-a", rename.GetProperty("target").GetString());
        Assert.Contains("Pərvin Usta", rename.GetProperty("detail").GetString());
    }

    private static async Task<string> Error(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        using JsonDocument d = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return d.RootElement.GetProperty("error").GetString();
    }

    private static string ConfigCopy()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kiy-cfg-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        foreach (string n in new[] { "economy", "catalog", "progression" }) File.Copy(Path.Combine(Economy.FindConfigDir(), n + ".json"), Path.Combine(dir, n + ".json"));
        return dir;
    }

    [Fact]
    public async Task Prices_events_and_config_change_from_the_panel_at_once_and_can_be_undone()
    {
        string dir = ConfigCopy();
        try
        {
            using var host = new TestHost(configDir: dir);
            var (c, _) = await host.Ready("cf-a", "Cəmilə");
            await using var _c = c;
            HttpClient admin = host.Admin();
            Economy econ = host.Get<Economy>();
            CatalogItem item = econ.Items.Values.First(i => i.gold > 0 && !i.isDefault);
            int before = item.gold;

            using (JsonDocument cat = await Json(admin, "/admin/catalog"))
                Assert.Contains(cat.RootElement.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetString() == item.id && i.GetProperty("gold").GetInt32() == before);

            // a new price: the running server uses it, the file has it, and the phone online is told
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/admin/catalog/{item.id}/price", new { chalk = 0, gold = before + 7 })).StatusCode);
            Assert.Equal(before + 7, econ.Items[item.id].gold);
            Assert.Contains($"\"{item.id}\"", await File.ReadAllTextAsync(Path.Combine(dir, "economy.json")));
            Msg prices = await c.Expect("prices");
            using (JsonDocument pd = JsonDocument.Parse(prices.data))
                Assert.Equal(before + 7, pd.RootElement.GetProperty("prices").GetProperty(item.id).GetProperty("gold").GetInt32());
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/admin/catalog/{item.id}/price", new { chalk = 5, gold = 5 })).StatusCode);

            // a broken file is refused and changes nothing
            string catalogBefore = await File.ReadAllTextAsync(Path.Combine(dir, "catalog.json"));
            string broken = (await Error(await admin.PutAsJsonAsync("/admin/config/catalog", new { json = "{\"items\": []}" })));
            Assert.False(string.IsNullOrEmpty(broken));
            Assert.Equal(catalogBefore, await File.ReadAllTextAsync(Path.Combine(dir, "catalog.json")));
            Assert.StartsWith("json:", await Error(await admin.PutAsJsonAsync("/admin/config/economy", new { json = "{ nope" })));
            Assert.True(econ.Items.Count > 10);

            // progression: a change is picked up by the running rules
            Progression prog = host.Get<Progression>();
            using (JsonDocument f = await Json(admin, "/admin/config/progression"))
            {
                string text = f.RootElement.GetProperty("json").GetString();
                string changed = text.Replace($"\"finalSize\": {prog.Tournaments.grandPrix.finalSize}", "\"finalSize\": 8");
                Assert.NotEqual(text, changed);
                Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/config/progression", new { json = changed })).StatusCode);
            }
            Assert.Equal(8, prog.Tournaments.grandPrix.finalSize);

            // events
            var from = new DateTimeOffset(2027, 3, 18, 0, 0, 0, TimeSpan.FromHours(4));
            using (JsonDocument ev = await Json(admin, "/admin/liveops/events"))
            {
                var events = ev.RootElement.GetProperty("events").Deserialize<Dictionary<string, EventWindow>>();
                events["test_week"] = new EventWindow { from = from, to = from.AddDays(7) };
                Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/liveops/events", new { events })).StatusCode);
            }
            Assert.Equal(from, econ.Events["test_week"].from);
            Assert.StartsWith("bad window", await Error(await admin.PutAsJsonAsync("/admin/liveops/events", new { events = new Dictionary<string, object> { ["x"] = new { from = from, to = from } } })));

            // history: the price change can be undone
            using (JsonDocument h = await Json(admin, "/admin/config/economy"))
            {
                var history = h.RootElement.GetProperty("history").EnumerateArray().ToList();
                Assert.Equal(2, history.Count);   // before the price, before the events
                string first = history[^1].GetProperty("stamp").GetString();
                Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/admin/config/economy/restore", new { stamp = first })).StatusCode);
            }
            Assert.Equal(before, econ.Items[item.id].gold);
            Assert.False(econ.Events.ContainsKey("test_week"));
            using (JsonDocument files = await Json(admin, "/admin/config"))
                Assert.Equal(3, files.RootElement.GetProperty("files").GetArrayLength());
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task A_config_that_loads_but_would_play_wrong_is_refused_by_name()
    {
        string dir = ConfigCopy();
        try
        {
            using var host = new TestHost(configDir: dir);
            HttpClient admin = host.Admin();
            string prog = await File.ReadAllTextAsync(Path.Combine(dir, "progression.json"));
            string econ = await File.ReadAllTextAsync(Path.Combine(dir, "economy.json"));

            async Task<string> Refused(string name, string text, Action<System.Text.Json.Nodes.JsonObject> edit)
            {
                var root = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
                edit(root);
                return await Error(await admin.PutAsJsonAsync("/admin/config/" + name, new { json = root.ToJsonString() }));
            }

            // a typo in a reward item would otherwise pay 500 chalk without a word
            Assert.Contains("unknown item cue_yoxdur", await Refused("progression", prog, r => r["pass"]!["premium"]![0]!["item"] = "cue_yoxdur"));
            Assert.Contains("unknown game", await Refused("progression", prog, r => r["tournaments"]!["dailyCup"]!["games"]![0] = "darts"));
            Assert.Contains("power of two", await Refused("progression", prog, r => r["tournaments"]!["quickCup"]!["size"] = 6));
            Assert.Contains("past the last level", await Refused("progression", prog, r => r["pass"]!["levels"] = 10));
            Assert.Contains("quest kind", await Refused("progression", prog, r => r["quests"]!["pool"]![0]!["kind"] = "jump"));
            Assert.Contains("dailyShot unknown game", await Refused("progression", prog, r => r["dailyShot"]!["games"]!["darts"] = new System.Text.Json.Nodes.JsonObject { ["attempts"] = 3, ["chalk"] = 10 }));
            Assert.Contains("attempts 1-10", await Refused("progression", prog, r => r["dailyShot"]!["games"]!["pyramid"]!["attempts"] = 0));
            Assert.Contains("difficultyMult", await Refused("progression", prog, r => r["dailyShot"]!["difficultyMult"] = new System.Text.Json.Nodes.JsonArray(1.0, 1.5)));
            Assert.Contains("unknown league", await Refused("progression", prog, r => r["seasonEnd"]!["rewards"]!["wood"] = new System.Text.Json.Nodes.JsonObject { ["chalk"] = 1 }));
            Assert.Contains("one product", await Refused("economy", econ, r => r["goldPacks"]![1]!["product"] = r["goldPacks"]![0]!["product"]!.GetValue<string>()));
            Assert.Contains("rating 0", await Refused("economy", econ, r => r["leagues"]![0]!["from"] = 50));

            // nothing was written; the unchanged files still save
            Assert.Equal(prog, await File.ReadAllTextAsync(Path.Combine(dir, "progression.json")));
            Assert.Equal(econ, await File.ReadAllTextAsync(Path.Combine(dir, "economy.json")));
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/config/progression", new { json = prog })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/config/economy", new { json = econ })).StatusCode);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Ledger_leaderboards_tournaments_clubs_push_and_system_are_readable()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("cm-a", "Cavid");
        var (b, _) = await host.Ready("cm-b", "Dəniz");
        await using var _a = a; await using var _b = b;
        HttpClient admin = host.Admin();
        await admin.PostAsJsonAsync("/admin/players/cm-a/grant", new { currency = "chalk", amount = 77, reason = "test" });
        await admin.PostAsJsonAsync("/admin/players/cm-b/rating", new { rating = 1900, reason = "test" });

        using (JsonDocument l = await Json(admin, "/admin/ledger?playerId=cm-a&currency=chalk"))
            Assert.Equal("admin: test", l.RootElement.GetProperty("rows")[0].GetProperty("reason").GetString());
        using (JsonDocument lb = await Json(admin, "/admin/leaderboard"))
        {
            Assert.Equal("cm-b", lb.RootElement.GetProperty("rows")[0].GetProperty("id").GetString());
            Assert.Equal(1, lb.RootElement.GetProperty("rows")[0].GetProperty("rank").GetInt32());
        }

        string weekend = host.Get<Progression>().GrandPrixWindow(host.Time.GetUtcNow()).weekend;
        await Sql(host, "INSERT INTO gp_scores (weekend, player_id, match_id, points) VALUES ($1, 'cm-a', 'x1', 30), ($1, 'cm-b', 'x2', 50), ($1, 'cm-a', 'x3', 40)", weekend);
        using (JsonDocument gp = await Json(admin, "/admin/grandprix"))
        {
            JsonElement top = gp.RootElement.GetProperty("top");
            Assert.Equal(weekend, gp.RootElement.GetProperty("weekend").GetString());
            Assert.Equal("cm-a", top[0].GetProperty("playerId").GetString());
            Assert.Equal(70, top[0].GetProperty("points").GetInt32());
            Assert.False(gp.RootElement.GetProperty("paid").GetBoolean());
        }
        await Sql(host, "INSERT INTO trophies (player_id, kind, place, label) VALUES ('cm-a', 'cup', 1, 'Sürətli kubok')");
        using (JsonDocument t = await Json(admin, "/admin/trophies"))
            Assert.Equal("Cavid", t.RootElement.GetProperty("rows")[0].GetProperty("name").GetString());
        using (JsonDocument s = await Json(admin, "/admin/season"))
            Assert.True(s.RootElement.GetProperty("season").GetInt32() >= 1);
        await Sql(host, "INSERT INTO daily_shots (player_id, day, attempts, solved) VALUES ('cm-a', (extract(epoch FROM now()) / 86400)::int, 2, true)");
        using (JsonDocument ds = await Json(admin, "/admin/dailyshot?days=3"))
        {
            Assert.Equal(1, ds.RootElement.GetProperty("days")[0].GetProperty("solved").GetInt64());
            Assert.Equal(1, ds.RootElement.GetProperty("days")[0].GetProperty("games").GetProperty("8ball").GetProperty("solved").GetInt64());
            JsonElement puzzles = ds.RootElement.GetProperty("puzzles");
            Assert.Equal(4, puzzles.GetArrayLength());
            Assert.Equal("snooker", puzzles[3].GetProperty("game").GetString());
            Assert.True(puzzles[1].GetProperty("solutions").GetInt32() >= DailyPuzzle.MinSolutions);
        }

        // clubs
        await a.Send(new Msg { t = "club_create", name = "Gəncə Kiyləri" });
        // the club is made over the socket: wait until the admin list sees it instead of a fixed delay
        JsonDocument cl = await Json(admin, "/admin/clubs?q=Gəncə");
        for (int i = 0; i < 50 && cl.RootElement.GetProperty("clubs").GetArrayLength() == 0; i++)
        {
            cl.Dispose();
            await Task.Delay(100);
            cl = await Json(admin, "/admin/clubs?q=Gəncə");
        }
        using (cl)
        {
            JsonElement club = cl.RootElement.GetProperty("clubs")[0];
            long id = club.GetProperty("id").GetInt64();
            Assert.Equal("cm-a", club.GetProperty("owner").GetProperty("id").GetString());
            using (JsonDocument one = await Json(admin, "/admin/clubs/" + id))
                Assert.Equal(1, one.RootElement.GetProperty("members").GetArrayLength());
            Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/admin/clubs/{id}/members/cm-b")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/admin/clubs/{id}/members/cm-a")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/admin/clubs/" + id)).StatusCode);   // the last member closed it
        }

        // push segments
        await a.Send(new Msg { t = "push_token", store = "ios", code = "tok-a" });
        await b.Send(new Msg { t = "push_token", store = "android", code = "tok-b" });
        await Task.Delay(300);
        using (JsonDocument pv = JsonDocument.Parse(await (await admin.PostAsJsonAsync("/admin/push/preview", new { segment = new { minRating = 1800 } })).Content.ReadAsStringAsync()))
        {
            Assert.Equal(1, pv.RootElement.GetProperty("players").GetInt64());
            Assert.Equal(1, pv.RootElement.GetProperty("devices").GetInt64());
        }
        using (JsonDocument all = JsonDocument.Parse(await (await admin.PostAsJsonAsync("/admin/push/preview", new { })).Content.ReadAsStringAsync()))
            Assert.Equal(2, all.RootElement.GetProperty("devices").GetInt64());

        using (JsonDocument sys = await Json(admin, "/admin/system"))
        {
            Assert.Equal(Kiy.Server.Data.Db.LatestVersion, sys.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(2, sys.RootElement.GetProperty("online").GetInt32());
            Assert.True(sys.RootElement.GetProperty("store").GetProperty("fake").GetBoolean());
        }
    }
}
