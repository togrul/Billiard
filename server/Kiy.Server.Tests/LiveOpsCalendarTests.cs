using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

/// <summary>The LiveOps calendar in shared/config (docs/LIVEOPS_CALENDAR.md) and country-targeted events.</summary>
public class LiveOpsCalendarTests
{
    private static readonly Economy Econ = Economy.FromDir(Economy.FindConfigDir());
    private static readonly Progression Rules = Progression.FromDir(Economy.FindConfigDir());
    private static readonly TimeSpan Baku = TimeSpan.FromHours(4);

    private static DateTimeOffset At(int y, int m, int d, int h = 12) => new(y, m, d, h, 0, 0, Baku);

    private static IEnumerable<Bundle> ShopOf(string ev) => Econ.Bundles.Values.Where(b => b.availability == "event" && b.Event == ev);

    // ---------------------------------------------------------------- the config itself (no database)

    [Fact]
    public void The_calendar_keeps_its_rules_and_passes_the_admin_check()
    {
        Assert.Empty(LiveOps.CheckCalendar(Econ));
        Econ.CheckForAdmin();
        Rules.CheckAgainst(Econ);
        foreach (var (id, w) in Econ.Events)
        {
            Assert.True(w.from < w.to, id);
            Assert.False(string.IsNullOrWhiteSpace(w.name), id + " has a name");
            Assert.False(string.IsNullOrWhiteSpace(w.nameEn) || string.IsNullOrWhiteSpace(w.nameRu) || string.IsNullOrWhiteSpace(w.nameTr), id + " is translated");
            Assert.Contains(w.tone, LiveOps.Tones);
            // every event does something: a shop, quests or the daily cup (a quiet day only keeps festive things away)
            if (w.tone != "quiet") Assert.True(ShopOf(id).Any() || w.quests?.Count > 0 || w.cupGame != null || w.cupHour != null, id + " has a mechanic");
        }
        // listed in time order, as the panel and the document show them
        var starts = Econ.Events.Values.Select(w => w.from).ToList();
        Assert.Equal(starts.OrderBy(s => s), starts);
    }

    [Fact]
    public void Event_items_exist_belong_to_their_event_and_have_a_price_through_the_bundle()
    {
        foreach (Bundle b in Econ.Bundles.Values.Where(b => b.availability == "event"))
        {
            Assert.True(Econ.Events.ContainsKey(b.Event), b.id);
            Assert.All(b.items, i => Assert.True(Econ.Items.ContainsKey(i), b.id + " holds " + i));
            Assert.True(b.priceGold > 0, b.id + " has a price");
            Assert.True(Econ.BundlePrice(b, _ => false) > 0, b.id + " can be bought");
        }
        var tagged = Econ.Items.Values.Where(i => i.tags.Any(t => t.StartsWith("liveops:"))).ToList();
        Assert.True(tagged.Count >= 30);
        foreach (CatalogItem it in tagged)
        {
            string ev = it.tags.First(t => t.StartsWith("liveops:"))["liveops:".Length..];
            Assert.True(Econ.Events.ContainsKey(ev), it.id);
            Assert.True(it.bundleOnly && !it.earnOnly && it.chalk == 0 && it.gold == 0, it.id + " is sold only in its event's bundle");
            Assert.Contains(ShopOf(ev), b => b.items.Contains(it.id));
            // the id: the type's prefix (the game picks effects by it), then the event's own code (cue_nv27_…)
            Assert.Matches("^[a-z]+_[a-z]{2}[0-9]{2}_[a-z0-9_]+$", it.id);
        }
        // one code per event: two events never share an id prefix
        var codes = tagged.GroupBy(i => i.id.Split('_')[1]).ToList();
        Assert.All(codes, g => Assert.Single(g.Select(i => i.tags.First(t => t.StartsWith("liveops:"))).Distinct()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("AZ")]
    [InlineData("TR")]
    public void From_December_to_June_every_day_has_an_event_shop(string country)
    {
        for (DateTimeOffset day = At(2026, 12, 1); day < At(2027, 7, 1); day = day.AddDays(1))
            for (int hour = 0; hour < 24; hour += 6)
            {
                DateTimeOffset t = new(day.Year, day.Month, day.Day, hour, 0, 0, Baku);
                Assert.True(Econ.Events.Any(e => LiveOps.Targets(e.Value, country) && LiveOps.Covers(e.Value, t) && ShopOf(e.Key).Any()),
                    "no event shop for '" + country + "' at " + t);
            }
    }

    [Fact]
    public void Holidays_fall_inside_their_events()
    {
        void Inside(string ev, DateTimeOffset t) => Assert.True(LiveOps.Covers(Econ.Events[ev], t), ev + " at " + t);
        var turkey = TimeSpan.FromHours(3);
        // Azerbaijan: Novruz days off (expected 20-24 March, Labour Code art. 105), 31 December, New Year
        for (int d = 20; d <= 24; d++) Inside("novruz_week", At(2027, 3, d));
        Inside("novruz_week", At(2027, 3, 16, 20));   // the last Tuesday (Axır çərşənbə)
        Inside("hemreylik", At(2026, 12, 31));
        Inside("yeni_il", At(2027, 1, 1));
        Inside("musteqillik_gunu", At(2027, 5, 28));
        // Ramadan (Diyanet: 8 February - 8 March 2027) and the two Eids, both countries
        Inside("ramazan", At(2027, 2, 8, 1));
        Inside("ramazan", At(2027, 3, 8, 22));
        foreach (int d in new[] { 9, 10, 11 }) Inside("ramazan_bayrami", new DateTimeOffset(2027, 3, d, 12, 0, 0, turkey));
        foreach (int d in new[] { 15, 16, 17, 18, 19 }) Inside("qurban_bayrami", new DateTimeOffset(2027, 5, d, 12, 0, 0, turkey));
        // Turkey
        Inside("cocuk_bayrami", new DateTimeOffset(2027, 4, 23, 12, 0, 0, turkey));
        Inside("genclik_19mayis", new DateTimeOffset(2027, 5, 19, 12, 0, 0, turkey));
        Assert.Equal(new[] { "AZ", "TR" }, Econ.Events["qurban_bayrami"].countries);
        Assert.Equal(new[] { "TR" }, Econ.Events["cocuk_bayrami"].countries);
        Assert.Equal(new[] { "AZ" }, Econ.Events["novruz_week"].countries);
    }

    [Fact]
    public void Ramadan_is_quiet_and_its_cup_waits_for_iftar()
    {
        EventWindow ramadan = Econ.Events["ramazan"];
        Assert.Equal("quiet", ramadan.tone);
        // nothing festive for anyone while it runs (the calendar check enforces it; here the concrete list)
        Assert.DoesNotContain(Econ.Events, e => e.Value.tone == "festive" && e.Value.from < ramadan.to && ramadan.from < e.Value.to);
        // the daily cup moves to 21:30 Baku (after iftar in Baku and Istanbul), the weekday's game stays
        Assert.Equal(new DateTimeOffset(2027, 2, 10, 21, 30, 0, Baku), LiveOps.CupStart(Rules, Econ, At(2027, 2, 10)));
        Assert.Equal(new DateTimeOffset(2027, 2, 11, 21, 30, 0, Baku), LiveOps.CupStart(Rules, Econ, At(2027, 2, 10, 22)));
        Assert.Equal(Rules.DailyCupGame(At(2027, 2, 10, 21)), LiveOps.CupGame(Rules, Econ, At(2027, 2, 10, 21)));
        // outside it the configured hour: before December's cups and on the first day of Eid again
        Assert.Equal(Rules.DailyCupStart(At(2026, 12, 5)), LiveOps.CupStart(Rules, Econ, At(2026, 12, 5)));
        Assert.Equal(new DateTimeOffset(2027, 3, 9, Rules.Tournaments.dailyCup.hour, Rules.Tournaments.dailyCup.minute, 0, Baku), LiveOps.CupStart(Rules, Econ, At(2027, 3, 9)));
    }

    [Fact]
    public void Cup_weeks_set_the_daily_cups_game()
    {
        Assert.Equal(GameMode.NineBall, LiveOps.CupGame(Rules, Econ, At(2027, 1, 12, 20)));
        Assert.Equal(GameMode.Pyramid, LiveOps.CupGame(Rules, Econ, At(2027, 3, 12, 20)));
        Assert.Equal(GameMode.Snooker, LiveOps.CupGame(Rules, Econ, At(2027, 5, 4, 20)));
        DateTimeOffset plain = At(2027, 4, 1, 20);
        Assert.Equal(Rules.DailyCupGame(plain), LiveOps.CupGame(Rules, Econ, plain));
    }

    [Fact]
    public void The_daily_puzzle_wears_the_open_events_theme_and_only_a_global_event_may_dress_it()
    {
        // Qış axşamı defines a puzzle dress: its title and snow table; the layout itself is not touched
        LiveOps.PuzzleThemeDto t = LiveOps.PuzzleTheme(Econ, At(2026, 12, 10));
        Assert.NotNull(t);
        Assert.Equal("qis_axsami", t.ev);
        Assert.Equal("Qış axşamının zərbəsi", t.title);
        Assert.Equal("Winter Evening Shot", t.titleEn);
        Assert.Equal("table_qa26_qar", t.table);
        Assert.Null(t.balls);
        // an event without a dress still names the day (its own name), table and balls stay the player's
        LiveOps.PuzzleThemeDto ny = LiveOps.PuzzleTheme(Econ, At(2026, 12, 28));
        Assert.NotNull(ny);
        Assert.Equal(Econ.Events[ny.ev].name, ny.title);
        Assert.Null(ny.table);
        // an ordinary day: no theme
        Assert.Null(LiveOps.PuzzleTheme(Econ, At(2026, 11, 20)));

        string dir = Path.Combine(Path.GetTempPath(), "kiy-cal-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (string n in new[] { "economy", "catalog", "progression" }) File.Copy(Path.Combine(Economy.FindConfigDir(), n + ".json"), Path.Combine(dir, n + ".json"));
            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "economy.json")))!.AsObject();
            root["events"]!["qis_axsami"]!["puzzle"]!["table"] = "balls_kosmos";
            File.WriteAllText(Path.Combine(dir, "economy.json"), root.ToJsonString());
            Assert.Throws<InvalidOperationException>(() => Economy.FromDir(dir));
            root["events"]!["qis_axsami"]!["puzzle"]!["table"] = "table_qa26_qar";
            root["events"]!["qis_axsami"]!["countries"] = new System.Text.Json.Nodes.JsonArray("AZ");
            File.WriteAllText(Path.Combine(dir, "economy.json"), root.ToJsonString());
            Assert.Throws<InvalidOperationException>(() => Economy.FromDir(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void The_check_refuses_a_festive_event_in_ramadan_and_two_cup_changes_at_once()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kiy-cal-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (string n in new[] { "economy", "catalog", "progression" }) File.Copy(Path.Combine(Economy.FindConfigDir(), n + ".json"), Path.Combine(dir, n + ".json"));
            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "economy.json")))!.AsObject();
            root["events"]!["konsert"] = new System.Text.Json.Nodes.JsonObject
            {
                ["from"] = "2027-02-20T00:00:00+04:00", ["to"] = "2027-02-22T00:00:00+04:00", ["countries"] = new System.Text.Json.Nodes.JsonArray("TR"),
                ["tone"] = "festive", ["cupGame"] = null,
            };
            root["events"]!["piramida"] = new System.Text.Json.Nodes.JsonObject
            {
                ["from"] = "2027-05-05T00:00:00+04:00", ["to"] = "2027-05-06T00:00:00+04:00", ["cupGame"] = "pyramid",
            };
            File.WriteAllText(Path.Combine(dir, "economy.json"), root.ToJsonString());
            List<string> problems = LiveOps.CheckCalendar(Economy.FromDir(dir));
            Assert.Contains("festive konsert overlaps quiet ramazan", problems);
            Assert.Contains(problems, p => p.Contains("piramida") && p.Contains("daily cup"));
            Assert.Throws<InvalidOperationException>(() => Economy.FromDir(dir).CheckForAdmin());

            // a country event may not move the cup: that breaks loading itself
            root["events"]!["piramida"]!["countries"] = new System.Text.Json.Nodes.JsonArray("AZ");
            File.WriteAllText(Path.Combine(dir, "economy.json"), root.ToJsonString());
            Assert.Throws<InvalidOperationException>(() => Economy.FromDir(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---------------------------------------------------------------- on the server

    private static async Task<(Msg r, Msg p)> Buy(TestClient c, string code, string key)
    {
        await c.Send(new Msg { t = "buy", code = code, key = key });
        Msg r = await c.Expect("purchased", "error");
        return (r, await c.Expect("profile"));
    }

    private static LiveOps.OpenEventsDto Open(Msg m) => JsonSerializer.Deserialize<LiveOps.OpenEventsDto>(m.data, Progress.Json);

    [Fact]
    public async Task A_country_event_opens_its_shop_and_quests_only_for_that_country()
    {
        using var host = new TestHost();
        host.Time.Advance(At(2027, 3, 18) - host.Time.GetUtcNow());   // Novruz (AZ) and the spring cup (everyone)

        var (az, _) = await host.Ready("lo-az");
        await using var _az = az;
        var (tr, _) = await host.Ready("lo-tr");
        await using var _tr = tr;
        foreach (string id in new[] { "lo-az", "lo-tr" }) await host.Get<Wallet>().Credit(id, "gold", 5000, "test", "g:" + id);

        // no country yet: only the global event, Novruz's bundle is refused
        Assert.Equal("not_available", (await Buy(az, "bundle_nv27", "a1")).r.error);
        await az.Send(new Msg { t = "set_place", country = "AZ", city = "Bakı" });
        LiveOps.OpenEventsDto open = Open(await az.Expect("events"));
        Assert.Equal(new[] { "bahar_kuboku", "novruz_week" }, open.events.Select(e => e.id).OrderBy(i => i));
        Assert.Equal("Nevruz", open.events.Single(e => e.id == "novruz_week").nameTr);
        Assert.InRange(open.events.Single(e => e.id == "novruz_week").left, 1, 12 * 86400);
        var (r, p) = await Buy(az, "bundle_nv27", "a2");
        Assert.Equal("purchased", r.t);
        Assert.Contains("frame_nv27_tonqal", p.items);
        Assert.Contains("name_nv27_xonca", p.items);

        await tr.Send(new Msg { t = "set_place", country = "TR", city = "İstanbul" });
        Assert.DoesNotContain(Open(await tr.Expect("events")).events, e => e.id == "novruz_week");
        Assert.Equal("not_available", (await Buy(tr, "bundle_nv27", "t1")).r.error);
        Assert.Equal("purchased", (await Buy(tr, "bundle_bk27", "t2")).r.t);   // the global one

        // quests: the three daily ones, then the AZ player has Novruz's two and the spring cup's one
        await az.Send(new Msg { t = "progress" });
        ProgressDto qa = JsonSerializer.Deserialize<ProgressDto>((await az.Expect("progress")).data, Progress.Json);
        Assert.Equal(6, qa.quests.Length);
        Assert.Equal(new string[] { null, null, null, "novruz_week", "novruz_week", "bahar_kuboku" }.OrderBy(x => x), qa.quests.Select(q => q.ev).OrderBy(x => x));
        await tr.Send(new Msg { t = "progress" });
        ProgressDto qt = JsonSerializer.Deserialize<ProgressDto>((await tr.Expect("progress")).data, Progress.Json);
        Assert.Equal(4, qt.quests.Length);
        Assert.Equal("bahar_kuboku", qt.quests[3].ev);
        Assert.Equal("{0} matç qazan", qt.quests[3].text);   // the pool's text: already translated in the app
    }

    [Fact]
    public async Task The_phones_region_counts_until_a_country_is_set()
    {
        using var host = new TestHost();
        host.Time.Advance(At(2027, 4, 22) - host.Time.GetUtcNow());   // 23 Nisan (TR) and the tulip garden (everyone)

        await using TestClient tr = await host.Connect("lo-phone-tr", country: "tr");
        Assert.Equal(new[] { "cocuk_bayrami", "lale" }, Open(await tr.Expect("events")).events.Select(e => e.id).OrderBy(i => i));
        await tr.Expect("profile");
        await host.Get<Wallet>().Credit("lo-phone-tr", "gold", 1000, "test", "g");
        Assert.Equal("purchased", (await Buy(tr, "bundle_cb27", "c1")).r.t);

        // a junk region is no country; the profile's country wins over the phone's
        await using TestClient other = await host.Connect("lo-phone-x", country: "Türkiye");
        Assert.Equal(new[] { "lale" }, Open(await other.Expect("events")).events.Select(e => e.id));
        await other.Expect("profile");
        await other.Send(new Msg { t = "set_place", country = "AZ", city = "" });
        Assert.Equal(new[] { "lale" }, Open(await other.Expect("events")).events.Select(e => e.id));
        await other.Send(new Msg { t = "set_place", country = "TR", city = "" });
        Assert.Contains(Open(await other.Expect("events")).events, e => e.id == "cocuk_bayrami");
    }

    [Fact]
    public async Task The_panel_moves_an_event_and_keeps_its_quests_names_and_cup()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kiy-cal-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        foreach (string n in new[] { "economy", "catalog", "progression" }) File.Copy(Path.Combine(Economy.FindConfigDir(), n + ".json"), Path.Combine(dir, n + ".json"));
        try
        {
            using var host = new TestHost(configDir: dir);
            HttpClient admin = host.Admin();
            Economy econ = host.Get<Economy>();
            using JsonDocument got = JsonDocument.Parse(await admin.GetStringAsync("/admin/liveops/events"));
            var events = got.RootElement.GetProperty("events").Deserialize<Dictionary<string, EventWindow>>();
            Assert.Equal(2, events["novruz_week"].quests.Count);
            // what the panel sends: only the window and the countries
            var sent = events.ToDictionary(e => e.Key, e => new { e.Value.from, e.Value.to, e.Value.countries });
            sent["novruz_week"] = new { from = events["novruz_week"].from.AddDays(1), to = events["novruz_week"].to.AddDays(1), countries = new List<string> { "az", "TR", "x" } };
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/liveops/events", new { events = sent })).StatusCode);
            EventWindow nv = econ.Events["novruz_week"];
            Assert.Equal(events["novruz_week"].from.AddDays(1), nv.from);
            Assert.Equal(new[] { "AZ", "TR" }, nv.countries);
            Assert.Equal(2, nv.quests.Count);
            Assert.Equal("Nevruz", nv.nameTr);
            Assert.Equal(21, econ.Events["ramazan"].cupHour);
        }
        finally { Directory.Delete(dir, true); }
    }
}
