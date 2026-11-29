using Kiy.Core;
using Kiy.Server;
using Kiy.Server.Data;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

public class CosmeticsTests
{
    private static async Task<long> Count(TestHost host, string sql)
    {
        await using var c = new NpgsqlConnection(host.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    /// <summary>Buys; returns "purchased" or the error, and the profile that always follows.</summary>
    private static async Task<(Msg r, Msg p)> Buy(TestClient c, string code, string key)
    {
        await c.Send(new Msg { t = "buy", code = code, key = key });
        Msg r = await c.Expect("purchased", "error");
        return (r, await c.Expect("profile"));
    }

    /// <summary>Equips; returns the error code (null = fine) and the profile that always follows.</summary>
    private static async Task<(string error, Msg p)> Equip(TestClient c, string code, string slot = null)
    {
        await c.Send(new Msg { t = "equip", code = code, slot = slot });
        Msg r = await c.Expect("profile", "error");
        return r.t == "error" ? (r.error, await c.Expect("profile")) : (null, r);
    }

    // ---------------------------------------------------------------- catalog

    [Fact]
    public void The_catalog_loads_with_prices_bundles_events_and_one_default_per_slot()
    {
        using var host = new TestHost();
        Economy econ = host.Get<Economy>();
        // the handoff's 97, the 14 animated avatars and frames (docs/design/kiy-animated), the "Dost" nameplate (referral), 6 Bakı turu venue prizes, the 7 VIP items; LiveOps calendar items aside (LiveOpsCalendarTests)
        Assert.Equal(125, econ.Items.Values.Count(i => !i.tags.Any(t => t.StartsWith("liveops:"))));
        Assert.Equal(6, econ.Bundles.Values.Count(b => b.availability != "event" || b.id == "bundle_novruz"));
        Assert.Equal(4, econ.DefaultEmotes.Count);
        foreach (string slot in Economy.DefaultedSlots) Assert.Single(econ.Items.Values, i => i.slot == slot && i.isDefault);
        Assert.Equal(2400, econ.Items["cue_xezer_gecesi"].gold);
        Assert.Equal(3000, econ.Items["table_turnir_mavisi"].chalk);
        Assert.Equal(2990, econ.Bundles["bundle_xezer_gecesi"].priceGold);
        Assert.Equal(1.99m, econ.Bundles["bundle_baslangic_klubu"].priceUsd);
        Assert.Equal("bundle_baslangic_klubu", econ.BundleForProduct("kiy.starter.199").id);
        Assert.True(econ.Events.ContainsKey("novruz_week"));
        // the chalk-priced table takes what the gold items leave of the list price
        Assert.Equal(4120 - (2400 + 160 + 260 + 120), econ.BundleValues(econ.Bundles["bundle_xezer_gecesi"])["table_gece_mavisi"]);
        Assert.Equal(0, econ.BundleValues(econ.Bundles["bundle_xalca_ustasi"])["aura_xalca_collection"]);

        // every cosmetic the progression config hands out exists
        var rules = host.Get<Progression>();
        var rewards = Enumerable.Range(1, rules.Road.maxLevel).Select(l => rules.LevelReward(l).item)
            .Concat(rules.Pass.premium.Select(r => r.item)).Concat(rules.Pass.free.Select(r => r.item))
            .Concat(rules.Tournaments.grandPrix.prizes.Select(p => p.item)).Where(i => i != null).ToList();
        Assert.NotEmpty(rewards);
        Assert.All(rewards, id => Assert.True(econ.Items.ContainsKey(id), id));
    }

    [Fact]
    public async Task A_new_profile_wears_the_default_loadout()
    {
        using var host = new TestHost();
        var (c, p) = await host.Ready("dev-a");
        await using var _ = c;
        Assert.Equal(new[]
        {
            "cue=cue_klassik_qoz", "table=table_klassik_zumrud", "balls=balls_klassik_pro", "aim=aim_klassik", "frame=frame_gumus",
            "nameplate=name_standart", "room_wall=decor_divar_qoz",
            "emote1=emote_ela_zerbe", "emote2=emote_gg", "emote3=emote_salam", "emote4=emote_dusunurem", "avatar=avatar_monoqram",
        }, p.loadout);
        Assert.Equal("cue_klassik_qoz", p.cue);
        Assert.Contains("emote_gg", p.items);
    }

    // ---------------------------------------------------------------- buying

    [Fact]
    public async Task Items_outside_the_shop_cannot_be_bought_on_their_own()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        await host.Get<Wallet>().Credit("dev-a", "gold", 10000, "test", "g");
        Assert.Equal("not_for_sale", (await Buy(c, "cue_qizil_dovr", "1")).r.error);        // earned only
        Assert.Equal("not_for_sale", (await Buy(c, "name_mevsum_ustasi", "2")).r.error);
        Assert.Equal("bundle_only", (await Buy(c, "table_semeni", "3")).r.error);
        Assert.Equal("bundle_only", (await Buy(c, "aura_xalca_collection", "4")).r.error);
        Assert.Equal("pack_only", (await Buy(c, "emote_bravo", "5")).r.error);
        Assert.Equal("owned", (await Buy(c, "emote_gg", "6")).r.error);                     // free
        Assert.Equal("owned", (await Buy(c, "cue_klassik_qoz", "7")).r.error);
        Assert.Equal("iap_only", (await Buy(c, "bundle_baslangic_klubu", "8")).r.error);
        var (unknown, last) = await Buy(c, "cue.ebony", "9");
        Assert.Equal("unknown_item", unknown.error);
        Assert.Equal(10020, last.gold);
    }

    [Fact]
    public async Task An_animated_avatar_and_frame_are_bought_with_gold_and_worn()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        await host.Get<Wallet>().Credit("dev-a", "gold", 1500, "test", "g");      // 1520
        var (r, p) = await Buy(c, "avatar_alov_qulleleri", "a1");
        Assert.Equal("purchased", r.t);
        Assert.Equal(560, p.gold);
        Assert.Contains("avatar_alov_qulleleri", p.items);
        Assert.Equal("not_enough", (await Buy(c, "frame_alov_halqasi", "a2")).r.error);
        Assert.Equal("purchased", (await Buy(c, "frame_qizil_axin", "a3")).r.t);
        var (e1, p1) = await Equip(c, "avatar_alov_qulleleri");
        Assert.Null(e1);
        Assert.Contains("avatar=avatar_alov_qulleleri", p1.loadout);
        Assert.Contains("frame=frame_qizil_axin", (await Equip(c, "frame_qizil_axin")).p.loadout);
        // a picture is not a frame, and the default monogram is everyone's
        Assert.NotNull((await Equip(c, "avatar_nar")).error);
        Assert.NotNull((await Equip(c, "avatar_nar", "frame")).error);
        Assert.Contains("avatar=avatar_monoqram", (await Equip(c, "avatar_monoqram")).p.loadout);

        // the others see it too: the leaderboard carries each player's picture and frame
        await Equip(c, "avatar_alov_qulleleri");
        await c.Send(new Msg { t = "leaderboard", code = "global" });
        Msg board = await c.Expect("leaderboard");
        Assert.Contains("\"avatar\":\"avatar_alov_qulleleri\"", board.data);
        Assert.Contains("\"frame\":\"frame_qizil_axin\"", board.data);
    }

    [Fact]
    public async Task The_emote_pack_gives_its_five_emotes()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        await host.Get<Wallet>().Credit("dev-a", "gold", 340, "test", "g");
        var (r, p) = await Buy(c, "emote_pack_1", "p1");
        Assert.Equal("purchased", r.t);
        Assert.Equal(20, p.gold);
        var pack = host.Get<Economy>().PackItems("emote_pack_1").Select(i => i.id).ToList();
        Assert.Equal(5, pack.Count);
        Assert.All(pack, id => Assert.Contains(id, p.items));
        Assert.Contains("emote_pack_1", p.items);
        Assert.Equal(5, await Count(host, "SELECT count(*) FROM inventory"));   // the pack itself is not a row
        Assert.Equal("owned", (await Buy(c, "emote_pack_1", "p2")).r.error);
    }

    [Fact]
    public async Task A_bundle_is_all_or_nothing()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        await host.Get<Wallet>().Credit("dev-a", "gold", 5000, "test", "g");      // 5020: the bundle costs 5400
        var (r, p) = await Buy(c, "bundle_xalca_ustasi", "b1");
        Assert.Equal("not_enough", r.error);
        Assert.Equal(5020, p.gold);
        Assert.Equal(0, await Count(host, "SELECT count(*) FROM inventory"));
        Assert.Equal(0, await Count(host, "SELECT coalesce(sum(sold), 0) FROM editions"));   // no copy of the bundle or its items used up
    }

    [Fact]
    public async Task A_bundle_costs_less_by_the_value_already_owned()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        await host.Get<Wallet>().Credit("dev-a", "gold", 3000, "test", "g");
        var (r, p) = await Buy(c, "cue_neon_baki", "1");       // 480 of the 2820 the five items are worth
        Assert.Equal("purchased", r.t);
        Assert.Equal(20 + 3000 - 480, p.gold);
        int price = (int)Math.Round(1990.0 * (2820 - 480) / 2820, MidpointRounding.AwayFromZero);   // 1651
        (r, p) = await Buy(c, "bundle_neon_baki", "2");
        Assert.Equal("purchased", r.t);
        Assert.Equal(20 + 3000 - 480 - price, p.gold);
        foreach (string id in host.Get<Economy>().Bundles["bundle_neon_baki"].items) Assert.Contains(id, p.items);
        Assert.Equal("owned", (await Buy(c, "bundle_neon_baki", "3")).r.error);
    }

    [Fact]
    public async Task Numbered_copies_are_never_given_twice_under_parallel_buys()
    {
        using var host = new TestHost();
        Wallet wallet = host.Get<Wallet>();
        Accounts accounts = host.Get<Accounts>();
        var players = new List<Player>();
        for (int i = 0; i < 16; i++)
        {
            Player p = await accounts.Login("par-" + i, "s3cret", "P" + i);
            await wallet.Credit(p.Id, "gold", 3000, "test", "g:" + i);
            players.Add(p);
        }
        // half buy the cue, half the bundle that carries it: both take from the same stock
        var outcomes = await Task.WhenAll(players.Select((p, i) => Task.Run(() => wallet.Buy(p, i % 2 == 0 ? "cue_xezer_gecesi" : "bundle_xezer_gecesi", "k"))));
        Assert.All(outcomes, o => Assert.Equal(Wallet.Outcome.Ok, o));
        var serials = new List<int>();
        foreach (Player p in players) serials.Add((await wallet.Profile(p)).Owned.Single(o => o.item == "cue_xezer_gecesi").serial);
        Assert.Equal(Enumerable.Range(1, 16), serials.OrderBy(s => s));
    }

    [Fact]
    public async Task An_event_bundle_sells_only_in_its_week_or_when_forced_open()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        await host.Get<Wallet>().Credit("dev-a", "gold", 4000, "test", "g");
        Assert.Equal("not_available", (await Buy(c, "bundle_novruz", "n1")).r.error);    // November
        host.Options.OpenEvents = "novruz_week";
        var (r, p) = await Buy(c, "bundle_novruz", "n2");
        Assert.Equal("purchased", r.t);
        Assert.Contains("table_semeni", p.items);
        host.Options.OpenEvents = "";

        var (d, _) = await host.Ready("dev-d");
        await using var _d = d;
        await host.Get<Wallet>().Credit("dev-d", "gold", 4000, "test", "g:d");
        host.Time.Advance(new DateTimeOffset(2027, 3, 18, 0, 0, 0, TimeSpan.Zero) - host.Time.GetUtcNow());
        Assert.Equal("not_available", (await Buy(d, "bundle_novruz", "n0")).r.error);   // Novruz is for Azerbaijan (LiveOps calendar)
        await d.Send(new Msg { t = "set_place", country = "AZ", city = "" });
        await d.Expect("profile");
        Assert.Equal("purchased", (await Buy(d, "bundle_novruz", "n1")).r.t);
    }

    [Fact]
    public async Task Owning_the_whole_carpet_collection_grants_and_puts_on_its_aura()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        await host.Get<Wallet>().Credit("dev-a", "gold", 7700, "test", "g");
        string[] four = host.Get<Economy>().Items["aura_xalca_collection"].requires.ToArray();
        for (int i = 0; i < four.Length; i++)
        {
            var (r, p) = await Buy(c, four[i], "x" + i);
            Assert.Equal("purchased", r.t);
            Assert.Equal(i == 3, p.items.Contains("aura_xalca_collection"));
            Assert.Equal(i == 3, p.loadout.Contains("aura=aura_xalca_collection"));
        }

        // the same through the bundle (limited: it takes a copy of its own stock, and the numbered cue its serial)
        var (b, _) = await host.Ready("dev-b");
        await using var _b = b;
        await host.Get<Wallet>().Credit("dev-b", "gold", 5400, "test", "g:b");
        var (rb, pb) = await Buy(b, "bundle_xalca_ustasi", "b");
        Assert.Equal("purchased", rb.t);
        Assert.Contains("aura_xalca_collection", pb.items);
        Assert.Contains("aura=aura_xalca_collection", pb.loadout);
        Assert.Equal(2, pb.serials[Array.IndexOf(pb.items, "cue_xalca_ustasi")]);
        Assert.Equal(1, await Count(host, "SELECT sold FROM editions WHERE item_id = 'bundle_xalca_ustasi'"));
        Assert.Equal(20, pb.gold);
    }

    // ---------------------------------------------------------------- equipping

    [Fact]
    public async Task Equipping_follows_the_slot_rules()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        Assert.Equal("bad_slot", (await Equip(c, "cue_klassik_qoz", "table")).error);
        Assert.Equal("bad_slot", (await Equip(c, "", "cue")).error);                    // a slot with a default cannot be emptied
        Assert.Equal("bad_slot", (await Equip(c, "emote_pack_1")).error);
        Assert.Equal("not_owned", (await Equip(c, "emote_bravo", "emote1")).error);
        Assert.Equal("unknown_item", (await Equip(c, "cue.ebony")).error);

        // the four emote slots start full with the default emotes: a fifth one needs a slot named
        Assert.Equal("bad_slot", (await Equip(c, "emote_bu_ne_idi")).error);
        Msg p = (await Equip(c, "emote_bu_ne_idi", "emote2")).p;
        Assert.Contains("emote2=emote_bu_ne_idi", p.loadout);
        // equipping it in another emote slot moves it
        p = (await Equip(c, "emote_bu_ne_idi", "emote4")).p;
        Assert.Contains("emote4=emote_bu_ne_idi", p.loadout);
        Assert.DoesNotContain(p.loadout, e => e.StartsWith("emote2="));
        // an emptied emote slot stays empty (no default comes back), and the next emote without a slot fills it
        p = (await Equip(c, "", "emote4")).p;
        Assert.DoesNotContain(p.loadout, e => e.StartsWith("emote4="));
        p = (await Equip(c, "emote_gg")).p;
        Assert.Contains("emote2=emote_gg", p.loadout);

        await host.Get<Wallet>().Credit("dev-a", "gold", 120, "test", "g");
        Assert.Equal("purchased", (await Buy(c, "pocket_alov", "1")).r.t);
        Assert.Contains("pocket=pocket_alov", (await Equip(c, "pocket_alov")).p.loadout);
        Assert.DoesNotContain((await Equip(c, "", "pocket")).p.loadout, e => e.StartsWith("pocket="));

        // the loadout survives a restart of the account cache (read back from the rows)
        Player fresh = await host.Get<Accounts>().Login("dev-a", "s3cret", null);
        Assert.Contains("emote2=emote_gg", fresh.Loadout);
    }

    // ---------------------------------------------------------------- matches

    [Fact]
    public async Task Match_start_carries_the_opponents_loadout_and_bots_wear_the_defaults()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        await host.Get<Wallet>().Credit("dev-a", "gold", 90, "test", "g");
        Assert.Equal("purchased", (await Buy(a, "frame_zumrud", "1")).r.t);
        Msg pa = (await Equip(a, "frame_zumrud")).p;

        await a.Send(new Msg { t = "queue" }); await b.Send(new Msg { t = "queue" });
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");
        Assert.Equal(pa.loadout, sb.oppLoadout);
        Assert.Contains("frame=frame_zumrud", sb.oppLoadout);
        Assert.Equal(pa.loadout, sa.loadout);

        // a viewer gets seat 0's loadout and seat 1's
        var (v, _) = await host.Ready("dev-v");
        await using var _v = v;
        await v.Send(new Msg { t = "spectate" });
        Msg sv = await v.Expect("spectate_start");
        Msg seat0 = sa.you == 0 ? sa : sb, seat1 = sa.you == 0 ? sb : sa;
        Assert.Equal(seat0.loadout, sv.loadout);
        Assert.Equal(seat1.loadout, sv.oppLoadout);

        await using TestClient c = await host.Connect("dev-c", "Cem");
        await c.Expect("hello");
        await c.Send(new Msg { t = "queue" });
        await c.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Msg sc = await c.Expect("match_start");
        Assert.True(sc.bot);
        Assert.Contains("frame=frame_gumus", sc.oppLoadout);
        Assert.Contains("emote1=emote_ela_zerbe", sc.oppLoadout);
        Assert.Contains("cue=" + sc.oppCue, sc.oppLoadout);
    }

    [Fact]
    public async Task Emotes_reach_both_players_and_viewers_with_a_cooldown()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        await a.Send(new Msg { t = "emote", code = "emote_gg" });
        Assert.Equal("no_match", (await a.Expect("error")).error);

        await a.Send(new Msg { t = "queue" }); await b.Send(new Msg { t = "queue" });
        Msg sa = await a.Expect("match_start"); await b.Expect("match_start");
        var (v, _) = await host.Ready("dev-v");
        await using var _v = v;
        await v.Send(new Msg { t = "spectate" });
        await v.Expect("spectate_start");

        await a.Send(new Msg { t = "emote", code = "emote_gg" });
        foreach (TestClient c in new[] { a, b, v })
        {
            Msg e = await c.Expect("emote");
            Assert.Equal("emote_gg", e.code);
            Assert.Equal(sa.you, e.by);
        }
        await a.Send(new Msg { t = "emote", code = "emote_salam" });
        Assert.Equal("emote_wait", (await a.Expect("error")).error);
        await a.Send(new Msg { t = "emote", code = "emote_bravo" });                    // not owned, so in no slot
        Assert.Equal("not_owned", (await a.Expect("error")).error);
        await v.Send(new Msg { t = "emote", code = "emote_gg" });                       // a viewer cannot send
        Assert.Equal("no_match", (await v.Expect("error")).error);

        host.Time.Advance(TimeSpan.FromSeconds(10));
        await a.Send(new Msg { t = "emote", code = "emote_salam" });
        Assert.Equal("emote_salam", (await b.Expect("emote")).code);
    }

    // ---------------------------------------------------------------- real money

    [Fact]
    public async Task The_starter_bundle_is_bought_once_per_account_through_the_store()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        Bundle starter = host.Get<Economy>().Bundles["bundle_baslangic_klubu"];
        await c.Send(new Msg { t = "iap", store = "fake", product = "kiy.starter.199", receipt = "fake:s1" });
        Msg bought = await c.Expect("purchased");
        Assert.Equal(starter.id, bought.code);
        Assert.Equal(300, bought.gold);
        Msg p = await c.Expect("profile");
        Assert.Equal(20 + 300, p.gold);
        foreach (string id in starter.items) Assert.Contains(id, p.items);

        // the same receipt again is a no-op; a second purchase is refused
        await c.Send(new Msg { t = "iap", store = "fake", product = "kiy.starter.199", receipt = "fake:s1" });
        await c.Expect("purchased");
        Assert.Equal(320, (await c.Expect("profile")).gold);
        await c.Send(new Msg { t = "iap", store = "fake", product = "kiy.starter.199", receipt = "fake:s2" });
        Assert.Equal("once", (await c.Expect("error")).error);

        // a refund takes the gold back; the items stay
        Assert.Equal("dev-a", await host.Get<Wallet>().Refund("fake", "fake:s1"));
        Profile after = await host.Get<Wallet>().Profile(await host.Get<Accounts>().Login("dev-a", "s3cret", null));
        Assert.Equal(20, after.Gold);
        Assert.Contains(after.Owned, o => o.item == "cue_gece_abanozu");
    }

    // ---------------------------------------------------------------- migration

    [Fact]
    public async Task Migration_6_moves_old_item_ids_to_the_new_catalog()
    {
        string cs = await TestDatabase.Create();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string> { ["ConnectionStrings:Kiy"] = cs }).Build();
        var db = new Db(config);
        await db.Migrate(upTo: 5);
        await using (var c = new NpgsqlConnection(cs))
        {
            await c.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO players (id, secret_hash, name) VALUES ('old', '\x00', 'Old'), ('old2', '\x00', 'Old2');
                INSERT INTO inventory (player_id, item_id, serial, source) VALUES
                    ('old', 'cue.champion', 0, 'grand_prix'), ('old', 'cue.legend', 7, 'road'), ('old', 'cue.classic', 0, 'shop'),
                    ('old', 'balls.royal', 0, 'pass'), ('old2', 'cue.aurum', 3, 'shop'), ('old2', 'cue_gece_abanozu', 0, 'shop'),
                    ('old2', 'cue.ebony', 0, 'shop');
                INSERT INTO equipped (player_id, slot, item_id) VALUES ('old', 'cue', 'cue.legend'), ('old', 'table', 'table.classic'), ('old2', 'cue', 'cue.aurum');
                INSERT INTO editions (item_id, sold) VALUES ('cue.champion', 3), ('cue.legend', 2), ('cue.aurum', 5);
                """, c);
            await cmd.ExecuteNonQueryAsync();
        }
        await db.Migrate();

        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        async Task<List<string>> Rows(string sql)
        {
            var list = new List<string>();
            await using var q = new NpgsqlCommand(sql, conn);
            await using var r = await q.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(string.Join(":", Enumerable.Range(0, r.FieldCount).Select(i => r.GetValue(i).ToString())));
            return list;
        }
        Assert.Equal(new[] { "old:balls_xezer:0", "old:cue_qizil_dovr:7", "old2:cue_gece_abanozu:0", "old2:cue_xezer_gecesi:3" },
            await Rows("SELECT player_id, item_id, serial FROM inventory ORDER BY player_id, item_id"));
        Assert.Equal(new[] { "old:cue:cue_qizil_dovr", "old2:cue:cue_xezer_gecesi" }, await Rows("SELECT player_id, slot, item_id FROM equipped ORDER BY player_id, slot"));
        Assert.Equal(new[] { "cue_qizil_dovr:5", "cue_xezer_gecesi:5" }, await Rows("SELECT item_id, sold FROM editions ORDER BY item_id"));
        Assert.Equal(Kiy.Server.Data.Db.LatestVersion, Convert.ToInt32(await new NpgsqlCommand("SELECT max(version) FROM schema_version", conn).ExecuteScalarAsync()));
    }
}
