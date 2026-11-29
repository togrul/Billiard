using Kiy.Core;
using Kiy.Server;
using Xunit;

public class WalletTests
{
    [Fact]
    public async Task A_new_account_starts_with_the_configured_balance_and_the_default_cosmetics()
    {
        using var host = new TestHost();
        var (c, p) = await host.Ready("dev-a", "Ali");
        await using var _ = c;
        Economy econ = host.Get<Economy>();
        Assert.Equal(econ.StartingBalance.chalk, p.chalk);
        Assert.Equal(econ.StartingBalance.gold, p.gold);
        Assert.Equal("cue_klassik_qoz", p.cue);
        Assert.Equal("table_klassik_zumrud", p.table);
        Assert.Equal("balls_klassik_pro", p.balls);
        Assert.Contains("balls_klassik_pro", p.items);
        Assert.Equal(econ.Items.Values.Count(i => i.free), p.items.Length);   // the free items, nothing stored
    }

    [Fact]
    public async Task Buying_spends_once_and_never_below_zero()
    {
        using var host = new TestHost();
        var (c, p) = await host.Ready("dev-a");
        await using var _ = c;

        await c.Send(new Msg { t = "buy", code = "table_turnir_mavisi", key = "k1" });   // 3000 chalk, has 300
        Assert.Equal("not_enough", (await c.Expect("error")).error);
        Assert.Equal(300, (await c.Expect("profile")).chalk);

        await host.Get<Wallet>().Credit("dev-a", "chalk", 2900, "test", "test:1");
        await c.Send(new Msg { t = "buy", code = "table_turnir_mavisi", key = "k2" });
        Assert.Equal("table_turnir_mavisi", (await c.Expect("purchased")).code);
        Msg after = await c.Expect("profile");
        Assert.Equal(200, after.chalk);
        Assert.Contains("table_turnir_mavisi", after.items);

        // the same request again (a retry) charges nothing and says nothing; a new request for an owned item is refused
        await c.Send(new Msg { t = "buy", code = "table_turnir_mavisi", key = "k2" });
        Assert.Equal(200, (await c.Expect("profile", "error")).chalk);
        await c.Send(new Msg { t = "buy", code = "table_turnir_mavisi", key = "k3" });
        Assert.Equal("owned", (await c.Expect("error")).error);

        await c.Send(new Msg { t = "buy", code = "cue_qizil_dovr", key = "k4" });
        Assert.Equal("not_for_sale", (await c.Expect("error")).error);
    }

    [Fact]
    public async Task Spending_at_the_same_time_cannot_overdraw()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var __ = c;
        Wallet wallet = host.Get<Wallet>();
        await wallet.Credit("dev-a", "gold", 300, "test", "test:gold");      // 320 gold in all
        Player p = await host.Get<Accounts>().Login("dev-a", "s3cret", null);

        string[] items = { "cue_karbon_pro", "balls_noir", "balls_xezer", "table_bordo_klub", "frame_yaqut" };   // 180 160 160 180 260
        var outcomes = await Task.WhenAll(items.Select((item, i) => Task.Run(() => wallet.Buy(p, item, "par" + i))));
        Profile pr = await wallet.Profile(p);
        Assert.True(pr.Gold >= 0, "balance went negative: " + pr.Gold);
        int spent = items.Where((item, i) => outcomes[i] == Wallet.Outcome.Ok)
            .Sum(item => host.Get<Economy>().Items[item].gold);
        Assert.Equal(320 - spent, pr.Gold);
        Assert.True(outcomes.Count(o => o == Wallet.Outcome.Ok) >= 1);
    }

    [Fact]
    public async Task Numbered_items_get_consecutive_serials()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a");
        var (b, _) = await host.Ready("dev-b");
        await using var _a = a; await using var _b = b;
        Wallet wallet = host.Get<Wallet>();
        await wallet.Credit("dev-a", "gold", 2400, "test", "g:a");
        await wallet.Credit("dev-b", "gold", 2400, "test", "g:b");

        await a.Send(new Msg { t = "buy", code = "cue_xezer_gecesi", key = "x" });
        await a.Expect("purchased");
        Msg pa = await a.Expect("profile");
        await b.Send(new Msg { t = "buy", code = "cue_xezer_gecesi", key = "x" });
        await b.Expect("purchased");
        Msg pb = await b.Expect("profile");
        Assert.Equal(1, pa.serials[Array.IndexOf(pa.items, "cue_xezer_gecesi")]);
        Assert.Equal(2, pb.serials[Array.IndexOf(pb.items, "cue_xezer_gecesi")]);
    }

    [Fact]
    public async Task Only_owned_items_can_be_equipped_and_the_opponent_sees_them()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;

        await a.Send(new Msg { t = "equip", code = "cue_sahdag_kehrebasi" });
        Assert.Equal("not_owned", (await a.Expect("error")).error);
        await a.Expect("profile");

        await host.Get<Wallet>().Credit("dev-a", "gold", 1200, "test", "g");
        await a.Send(new Msg { t = "buy", code = "cue_sahdag_kehrebasi", key = "1" });
        await a.Expect("profile");
        await a.Send(new Msg { t = "equip", code = "cue_sahdag_kehrebasi" });
        Assert.Equal("cue_sahdag_kehrebasi", (await a.Expect("profile")).cue);

        await a.Send(new Msg { t = "queue" }); await b.Send(new Msg { t = "queue" });
        Msg sb = await b.Expect("match_start");
        Assert.Equal("cue_sahdag_kehrebasi", sb.oppCue);
        Assert.Equal("cue_klassik_qoz", sb.cue);
        Assert.NotNull(sb.table);
    }

    [Fact]
    public async Task A_store_purchase_is_granted_once_to_one_account()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a");
        var (b, _) = await host.Ready("dev-b");
        await using var _a = a; await using var _b = b;

        // the first gold pack of an account counts double (economy.json firstPurchaseMultiplier)
        await a.Send(new Msg { t = "profile" });
        Assert.Equal(2, (await a.Expect("profile")).reward);
        await a.Send(new Msg { t = "iap", store = "fake", product = "kiy.gold.450", receipt = "fake:order-1" });
        Assert.Equal(900, (await a.Expect("purchased")).gold);
        Msg after = await a.Expect("profile");
        Assert.Equal(920, after.gold);
        Assert.Equal(0, after.reward);

        // the client retries after a crash: still 920
        await a.Send(new Msg { t = "iap", store = "fake", product = "kiy.gold.450", receipt = "fake:order-1" });
        await a.Expect("purchased");
        Assert.Equal(920, (await a.Expect("profile")).gold);

        // someone else replays the same receipt
        await b.Send(new Msg { t = "iap", store = "fake", product = "kiy.gold.450", receipt = "fake:order-1" });
        Assert.Equal("receipt_used", (await b.Expect("error")).error);

        await b.Send(new Msg { t = "iap", store = "fake", product = "kiy.gold.999", receipt = "fake:order-2" });
        Assert.Equal("unknown_product", (await b.Expect("error")).error);
        await b.Send(new Msg { t = "iap", store = "fake", product = "kiy.gold.80", receipt = "not-a-receipt" });
        Assert.Equal("iap_invalid_receipt", (await b.Expect("error")).error);

        // a refund takes the gold back, below zero if it was already spent
        await a.Send(new Msg { t = "buy", code = "cue_xezer_gecesi", key = "z" });   // 2400 gold: not enough
        await a.Expect("error");
        await a.Send(new Msg { t = "buy", code = "cue_karbon_pro", key = "z2" });    // 180
        await a.Expect("purchased");
        Assert.Equal(740, (await a.Expect("profile")).gold);
        Assert.Equal("dev-a", await host.Get<Wallet>().Refund("fake", "fake:order-1"));   // the bonus goes back with it
        Assert.Null(await host.Get<Wallet>().Refund("fake", "fake:order-1"));   // only once
        Assert.Equal(-160, (await host.Get<Wallet>().Profile(await host.Get<Accounts>().Login("dev-a", "s3cret", null))).Gold);

        // the second pack is not doubled
        await a.Send(new Msg { t = "iap", store = "fake", product = "kiy.gold.80", receipt = "fake:order-3" });
        Assert.Equal(80, (await a.Expect("purchased")).gold);
    }

    [Fact]
    public async Task The_fake_store_is_refused_unless_switched_on()
    {
        using var host = new TestHost(allowFake: false);
        var (a, _) = await host.Ready("dev-a");
        await using var _a = a;
        await a.Send(new Msg { t = "iap", store = "fake", product = "kiy.gold.80", receipt = "fake:1" });
        Assert.Equal("unknown_store", (await a.Expect("error")).error);
    }

    [Fact]
    public async Task Matches_pay_chalk_and_ratings_survive_a_restart()
    {
        string db;
        using (var host = new TestHost())
        {
            db = host.ConnectionString;
            var (a, _) = await host.Ready("dev-a", "Ali");
            var (b, _) = await host.Ready("dev-b", "Banu");
            await using var _a = a; await using var _b = b;
            await a.Send(new Msg { t = "queue" }); await b.Send(new Msg { t = "queue" });
            await a.Expect("match_start"); await b.Expect("match_start");
            await b.Send(new Msg { t = "leave" });

            Msg endA = await a.Expect("match_end");
            Msg endB = await b.Expect("match_end");
            Economy econ = host.Get<Economy>();
            Assert.Equal(econ.Rewards.rankedWin, endA.reward);
            Assert.Equal(0, endB.reward);                         // resigning earns nothing
            Msg pa = await a.Expect("profile");
            // + the first achievement tier ("Qalib": first win)
            Assert.Equal(300 + econ.Rewards.rankedWin + econ.Rewards.firstWinOfDay + 100, pa.chalk);
            Assert.Equal(1016, pa.rating);
            Assert.Equal(1, pa.wins);
        }
        using (var restarted = new TestHost(db))
        {
            var (a, p) = await restarted.Ready("dev-a", "Ali");
            await using var _a = a;
            Assert.Equal(1016, p.rating);
            Assert.Equal(1, p.wins);
            Assert.Equal("Ali", p.name);
        }
    }

    [Fact]
    public async Task The_first_win_bonus_is_paid_once_a_day()
    {
        using var host = new TestHost();
        Wallet wallet = host.Get<Wallet>();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("dev-a", "s3cret", null);
        var queue = host.Get<ResultQueue>();
        int bonus = host.Get<Economy>().Rewards.firstWinOfDay;
        await queue.Channel.Writer.WriteAsync(new MatchResult(p, true, 15, "r1", MatchKind.Practice, null, "eight", 0));
        await c.Expect("profile");
        await queue.Channel.Writer.WriteAsync(new MatchResult(p, true, 15, "r2", MatchKind.Practice, null, "eight", 0));
        // results written straight into the queue do not touch the win count, so no achievement is paid here
        Assert.Equal(300 + 30 + bonus, (await c.Expect("profile")).chalk);
        host.Time.Advance(TimeSpan.FromDays(1));
        await queue.Channel.Writer.WriteAsync(new MatchResult(p, true, 15, "r3", MatchKind.Practice, null, "eight", 0));
        // the third win in a row is worth 1.25x (15 → 19)
        // and three in a row unlocks "Seriya ustası" (200 chalk)
        Assert.Equal(300 + 15 + 15 + 19 + 2 * bonus + 200, (await c.Expect("profile")).chalk);
    }

    [Fact]
    public async Task Deleting_the_account_removes_it()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await host.Get<Wallet>().Credit("dev-a", "gold", 100, "test", "g");
        await c.Send(new Msg { t = "delete_account" });
        await c.Expect("deleted");
        await c.DisposeAsync();

        // the same device id now starts over
        var (again, p) = await host.Ready("dev-a");
        await using var _ = again;
        Assert.Equal(20, p.gold);
        Assert.Equal(1000, p.rating);
    }
}
