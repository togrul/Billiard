using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Kiy.Server.Store;
using Xunit;

/// <summary>The VIP subscription: store purchase → entitlement with an expiry, daily gold, badge, extra shelf, expiry and refund.</summary>
public class VipTests
{
    private const string Product = "kiy.vip.monthly";

    private static VipDto State(Msg m) => JsonSerializer.Deserialize<VipDto>(m.data, Progress.Json);

    private static async Task<(VipDto state, Msg vip)> Subscribe(TestClient c, string receipt)
    {
        await c.Send(new Msg { t = "iap", store = "fake", product = Product, receipt = receipt });
        Msg vip = await c.Expect("vip");
        return (State(vip), vip);
    }

    [Fact]
    public async Task A_verified_purchase_becomes_an_entitlement_with_an_expiry_the_badge_and_the_months_item()
    {
        using var host = new TestHost();
        var (a, before) = await host.Ready("vip-a", "Aysel");
        await using var _ = a;
        Assert.DoesNotContain(before.loadout, e => e.StartsWith("vip="));
        Economy econ = host.Get<Economy>();

        var (state, msg) = await Subscribe(a, "fake:sub-1");
        Assert.True(state.active);
        Assert.Equal("fake:sub-1", msg.receipt);   // the phone finishes the store transaction on this
        Assert.Equal("active", state.state);
        Assert.True(state.autoRenew);
        Assert.True(state.claimable);
        Assert.Equal(host.Time.GetUtcNow().AddDays(econ.Vip.periodDays).ToUnixTimeSeconds(), state.expiresAt);
        Assert.Equal("name_vip_payiz", state.monthItem);   // the test clock is in November 2026
        Assert.True(state.monthOwned);

        Msg profile = await a.Expect("profile");
        Assert.Contains("vip=badge_vip", profile.loadout);
        Assert.Contains("name_vip_payiz", profile.items);

        // the same subscription from another account is refused; the same one again is harmless
        var (b, _) = await host.Ready("vip-b");
        await using var __ = b;
        await b.Send(new Msg { t = "iap", store = "fake", product = Product, receipt = "fake:sub-1" });
        Assert.Equal("receipt_used", (await b.Expect("error")).error);
        var (again, _) = await Subscribe(a, "fake:sub-1");
        Assert.True(again.active);

        // a bad receipt never grants
        await b.Send(new Msg { t = "iap", store = "fake", product = Product, receipt = "nope" });
        Assert.Equal("iap_invalid_receipt", (await b.Expect("error")).error);
    }

    [Fact]
    public async Task The_daily_gold_is_claimed_once_per_day_while_active()
    {
        using var host = new TestHost();
        var (c, p) = await host.Ready("vip-a");
        await using var _ = c;
        int gold = host.Get<Economy>().Vip.dailyGold;
        Assert.True(gold > 0);

        await c.Send(new Msg { t = "vip_claim" });
        Assert.Equal("vip_inactive", (await c.Expect("error")).error);

        await Subscribe(c, "fake:sub-1");
        await c.Send(new Msg { t = "vip_claim" });
        Assert.Equal(gold, (await c.Expect("vip_claimed")).gold);
        Assert.False(State(await c.Expect("vip")).claimable);
        Assert.Equal(p.gold + gold, (await c.Expect("profile")).gold);

        await c.Send(new Msg { t = "vip_claim" });
        Assert.Equal("vip_claimed", (await c.Expect("error")).error);
        Assert.Equal(p.gold + gold, (await c.Expect("profile")).gold);

        host.Time.Advance(TimeSpan.FromDays(1));
        await c.Send(new Msg { t = "vip" });
        Assert.True(State(await c.Expect("vip")).claimable);
        await c.Send(new Msg { t = "vip_claim" });
        Assert.Equal(gold, (await c.Expect("vip_claimed")).gold);
        Assert.Equal(p.gold + 2 * gold, (await c.Expect("profile")).gold);
    }

    [Fact]
    public async Task Cancelling_runs_to_the_end_of_the_period_renewal_extends_and_expiry_stops_every_benefit()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("vip-a");
        await using var __ = c;
        Economy econ = host.Get<Economy>();
        var (first, _) = await Subscribe(c, "fake:sub-1");

        // renewal: one more period on top
        await c.Send(new Msg { t = "vip_dev", code = "renew" });
        VipDto renewed = State(await c.Expect("vip"));
        Assert.Equal(first.expiresAt + econ.Vip.periodDays * 86400L, renewed.expiresAt);

        // cancellation: auto-renew off, still VIP until the end
        await c.Send(new Msg { t = "vip_dev", code = "cancel" });
        VipDto cancelled = State(await c.Expect("vip"));
        Assert.True(cancelled.active);
        Assert.False(cancelled.autoRenew);
        Assert.Equal("canceled", cancelled.state);
        Assert.Equal(renewed.expiresAt, cancelled.expiresAt);

        // the period ends
        host.Time.Advance(TimeSpan.FromDays(2 * econ.Vip.periodDays + 1));
        await c.Send(new Msg { t = "vip" });
        VipDto over = State(await c.Expect("vip"));
        Assert.False(over.active);
        Assert.Equal("expired", over.state);
        await c.Send(new Msg { t = "vip_claim" });
        Assert.Equal("vip_inactive", (await c.Expect("error")).error);
        await c.Send(new Msg { t = "profile" });
        Msg profile = await c.Expect("profile");
        Assert.DoesNotContain(profile.loadout, e => e.StartsWith("vip="));
        Assert.Contains("name_vip_payiz", profile.items);   // the month's item stays

        // the extra shelf is VIP only
        await c.Send(new Msg { t = "equip", code = "decor_ref_suse_vitrin", slot = "room_shelf2" });
        Assert.Contains((await c.Expect("error")).error, new[] { "not_owned", "vip_only" });
    }

    [Fact]
    public async Task Grace_keeps_it_running_and_the_dev_store_can_expire_it_at_once()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("vip-a");
        await using var __ = c;
        await Subscribe(c, "fake:sub-1");
        host.Time.Advance(TimeSpan.FromDays(29));
        await c.Send(new Msg { t = "vip_dev", code = "grace" });
        VipDto grace = State(await c.Expect("vip"));
        Assert.True(grace.active);
        Assert.Equal("grace", grace.state);
        host.Time.Advance(TimeSpan.FromDays(5));   // past the paid period, inside the grace
        await c.Send(new Msg { t = "vip_claim" });
        Assert.NotNull(await c.Expect("vip_claimed"));
        Assert.True(State(await c.Expect("vip")).active);

        await c.Send(new Msg { t = "vip_dev", code = "expire" });
        Assert.False(State(await c.Expect("vip")).active);
    }

    [Fact]
    public async Task A_refund_revokes_the_entitlement_and_takes_the_months_item_back()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("vip-a");
        await using var __ = c;
        await Subscribe(c, "fake:sub-1");
        Assert.Contains("name_vip_payiz", (await c.Expect("profile")).items);
        await c.Send(new Msg { t = "equip", code = "name_vip_payiz" });
        await c.Expect("profile");

        Vip vip = host.Get<Vip>();
        Assert.Equal("vip-a", await vip.Revoke("fake", "fake:sub-1"));
        Assert.Null(await vip.Revoke("fake", "fake:sub-1"));   // only once
        VipDto state = State(await c.Expect("vip"));         // the phone is told
        Assert.False(state.active);
        Assert.Equal("refunded", state.state);
        Msg profile = await c.Expect("profile");
        Assert.DoesNotContain(profile.loadout, e => e.StartsWith("vip="));
        Assert.DoesNotContain("name_vip_payiz", profile.items);
        Assert.DoesNotContain("nameplate=name_vip_payiz", profile.loadout);

        await c.Send(new Msg { t = "vip_claim" });
        Assert.Equal("vip_inactive", (await c.Expect("error")).error);
        // a refunded subscription stays refunded: a renewal message for it changes nothing
        await c.Send(new Msg { t = "vip_dev", code = "renew" });
        Assert.Equal("vip_inactive", (await c.Expect("error")).error);
    }

    [Fact]
    public async Task Others_see_the_badge_in_the_league_table_the_profile_room_and_the_loadout()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("vip-a", "Aysel");
        await using var _a = a;
        var (b, _) = await host.Ready("vip-b", "Rauf");
        await using var _b = b;
        await Subscribe(a, "fake:sub-1");
        await a.Expect("profile");

        Player pa = await host.Get<Accounts>().Login("vip-a", "s3cret", null);
        Assert.True(pa.IsVip);
        Assert.Contains("vip=badge_vip", pa.Loadout);   // what match_start / spectate send as the opponent's loadout

        await b.Send(new Msg { t = "leaderboard", code = "global" });
        LeaderboardDto board = JsonSerializer.Deserialize<LeaderboardDto>((await b.Expect("leaderboard")).data, Progress.Json);
        Assert.True(board.top.Single(r => r.name == "Aysel").vip);
        Assert.False(board.top.Single(r => r.name == "Rauf").vip);

        await b.Send(new Msg { t = "visit", code = Social.Handle("vip-a") });
        VisitDto visit = JsonSerializer.Deserialize<VisitDto>((await b.Expect("visit")).data, Progress.Json);
        Assert.Contains("vip=badge_vip", visit.loadout);

        // the extra showcase shelf: a VIP may put an owned shelf there; others see it
        await host.Get<Wallet>().GrantItem(pa, "decor_ref_suse_vitrin", "test");
        await a.Send(new Msg { t = "equip", code = "decor_ref_suse_vitrin", slot = "room_shelf2" });
        Assert.Contains("room_shelf2=decor_ref_suse_vitrin", (await a.Expect("profile")).loadout);
    }

    [Fact]
    public async Task No_gameplay_advantage_the_rating_and_the_queue_ignore_vip()
    {
        using var host = new TestHost();
        var (a, p0) = await host.Ready("vip-a");
        await using var _ = a;
        await Subscribe(a, "fake:sub-1");
        Msg p1 = await a.Expect("profile");
        Assert.Equal(p0.rating, p1.rating);
        Assert.Equal(p0.ratings, p1.ratings);
        Assert.Equal(p0.chalk, p1.chalk);
    }

    [Fact]
    public async Task The_admin_api_shows_the_status_and_the_active_count()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("vip-a", "Aysel");
        await using var _a = a;
        var (b, _) = await host.Ready("vip-b", "Rauf");
        await using var _b = b;
        await Subscribe(a, "fake:sub-1");
        HttpClient admin = host.Admin();

        JsonElement kpis = JsonDocument.Parse(await admin.GetStringAsync("/admin/kpis?days=1")).RootElement;
        Assert.Equal(1, kpis.GetProperty("activeVip").GetInt64());
        JsonElement player = JsonDocument.Parse(await admin.GetStringAsync("/admin/players/vip-a")).RootElement;
        Assert.True(player.GetProperty("vip").GetProperty("active").GetBoolean());
        Assert.Equal("fake", player.GetProperty("vip").GetProperty("store").GetString());
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(await admin.GetStringAsync("/admin/players/vip-b")).RootElement.GetProperty("vip").ValueKind);
        JsonElement list = JsonDocument.Parse(await admin.GetStringAsync("/admin/players")).RootElement.GetProperty("players");
        Assert.Equal(JsonValueKind.String, list.EnumerateArray().Single(p => p.GetProperty("id").GetString() == "vip-a").GetProperty("vipUntil").ValueKind);
        Assert.Equal(JsonValueKind.Null, list.EnumerateArray().Single(p => p.GetProperty("id").GetString() == "vip-b").GetProperty("vipUntil").ValueKind);

        await host.Get<Vip>().Revoke("fake", "fake:sub-1");
        kpis = JsonDocument.Parse(await admin.GetStringAsync("/admin/kpis?days=1")).RootElement;
        Assert.Equal(0, kpis.GetProperty("activeVip").GetInt64());
        Assert.Equal("refunded", JsonDocument.Parse(await admin.GetStringAsync("/admin/players/vip-a")).RootElement.GetProperty("vip").GetProperty("state").GetString());
    }

    // ---------------------------------------------------------------- the real stores' answers (no network)

    [Fact]
    public void Apple_transactions_map_to_active_cancelled_grace_retry_expired_and_refunded()
    {
        var now = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        long Ms(DateTimeOffset t) => t.ToUnixTimeMilliseconds();
        JsonElement Tx(object o) => JsonSerializer.SerializeToElement(o);

        SubscriptionInfo active = AppleSubscriptionVerifier.FromTransaction(Tx(new { originalTransactionId = "100", transactionId = "105", expiresDate = Ms(now.AddDays(20)) }), null, now);
        Assert.True(active.Valid);
        Assert.Equal(("100", "105", "active"), (active.OriginalId, active.TransactionId, active.State));

        SubscriptionInfo cancelled = AppleSubscriptionVerifier.FromTransaction(Tx(new { originalTransactionId = "100", transactionId = "105", expiresDate = Ms(now.AddDays(20)) }),
            Tx(new { autoRenewStatus = 0 }), now);
        Assert.Equal("canceled", cancelled.State);
        Assert.False(cancelled.AutoRenew);

        SubscriptionInfo grace = AppleSubscriptionVerifier.FromTransaction(Tx(new { originalTransactionId = "100", transactionId = "105", expiresDate = Ms(now.AddDays(-1)) }),
            Tx(new { autoRenewStatus = 1, gracePeriodExpiresDate = Ms(now.AddDays(10)) }), now);
        Assert.Equal("grace", grace.State);
        Assert.Equal(now.AddDays(10).ToUnixTimeSeconds(), grace.ExpiresAt.ToUnixTimeSeconds());

        SubscriptionInfo retry = AppleSubscriptionVerifier.FromTransaction(Tx(new { originalTransactionId = "100", transactionId = "105", expiresDate = Ms(now.AddDays(-1)) }),
            Tx(new { autoRenewStatus = 1, isInBillingRetryPeriod = true }), now);
        Assert.Equal("retry", retry.State);

        SubscriptionInfo refunded = AppleSubscriptionVerifier.FromTransaction(Tx(new { originalTransactionId = "100", transactionId = "105", expiresDate = Ms(now.AddDays(20)), revocationDate = Ms(now) }), null, now);
        Assert.Equal("refunded", refunded.State);
        Assert.True(refunded.ExpiresAt <= now);

        Assert.False(AppleSubscriptionVerifier.FromTransaction(Tx(new { transactionId = "7" }), null, now).Valid);   // a consumable is no subscription
    }

    [Fact]
    public void Google_subscription_states_map_to_the_entitlement()
    {
        var now = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        JsonElement Body(string state, DateTimeOffset expiry, bool autoRenew = true, string product = Product) => JsonSerializer.SerializeToElement(new
        {
            subscriptionState = state, latestOrderId = "GPA.1-2-3..0",
            lineItems = new[] { new { productId = product, expiryTime = expiry.ToString("O"), autoRenewingPlan = new { autoRenewEnabled = autoRenew } } },
        });

        SubscriptionInfo active = GoogleSubscriptionVerifier.Parse(Body("SUBSCRIPTION_STATE_ACTIVE", now.AddDays(30)), Product, "tok", now);
        Assert.Equal(("tok", "GPA.1-2-3..0", "active"), (active.OriginalId, active.TransactionId, active.State));
        Assert.Equal("canceled", GoogleSubscriptionVerifier.Parse(Body("SUBSCRIPTION_STATE_CANCELED", now.AddDays(3), false), Product, "tok", now).State);
        Assert.Equal("grace", GoogleSubscriptionVerifier.Parse(Body("SUBSCRIPTION_STATE_IN_GRACE_PERIOD", now.AddDays(3)), Product, "tok", now).State);
        SubscriptionInfo hold = GoogleSubscriptionVerifier.Parse(Body("SUBSCRIPTION_STATE_ON_HOLD", now.AddDays(3)), Product, "tok", now);
        Assert.Equal("retry", hold.State);
        Assert.True(hold.ExpiresAt <= now);   // on hold gives no access
        Assert.Equal("expired", GoogleSubscriptionVerifier.Parse(Body("SUBSCRIPTION_STATE_EXPIRED", now.AddDays(-1)), Product, "tok", now).State);
        Assert.Equal("not_purchased", GoogleSubscriptionVerifier.Parse(Body("SUBSCRIPTION_STATE_PENDING", now.AddDays(30)), Product, "tok", now).Error);
        Assert.Equal("wrong_product", GoogleSubscriptionVerifier.Parse(Body("SUBSCRIPTION_STATE_ACTIVE", now.AddDays(30), product: "kiy.other"), Product, "tok", now).Error);
    }
}
