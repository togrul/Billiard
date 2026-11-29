using System.Text;
using System.Text.Json;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server.Store;

/// <summary>
/// The stores' side of the VIP subscription: App Store Server Notifications v2 (through the existing /store/apple/notifications),
/// Google real-time developer notifications (Pub/Sub push to /store/google/notifications?token=&lt;Store:Google:PushToken&gt;),
/// and an hourly check of Google subscriptions near their end (a renewal moves the expiry, a failed payment starts grace).
/// </summary>
public static class VipStore
{
    public static IServiceCollection AddVip(this IServiceCollection services)
    {
        services.AddSingleton<Vip>();
        services.AddSingleton<GoogleSubscriptionVerifier>();
        services.AddSingleton<AppleSubscriptionVerifier>();
        services.AddSingleton<ISubscriptionVerifier>(sp => sp.GetRequiredService<GoogleSubscriptionVerifier>());
        services.AddSingleton<ISubscriptionVerifier>(sp => sp.GetRequiredService<AppleSubscriptionVerifier>());
        services.AddSingleton<ISubscriptionVerifier, FakeSubscriptionVerifier>();
        services.AddHostedService<VipRenewalCheck>();
        return services;
    }

    /// <summary>
    /// A verified App Store notification about the VIP product: refund/revoke ends it; anything else (SUBSCRIBED, DID_RENEW,
    /// DID_CHANGE_RENEWAL_STATUS, DID_FAIL_TO_RENEW with or without grace, GRACE_PERIOD_EXPIRED, EXPIRED) sets the
    /// subscription to what its transaction and renewal info say.
    /// </summary>
    public static async Task AppleNotification(AppleVerifier apple, Vip vip, JsonElement n, ILogger log)
    {
        if (!n.TryGetProperty("data", out JsonElement data) || !data.TryGetProperty("signedTransactionInfo", out JsonElement info)) return;
        JsonElement? tx = apple.VerifyJws(info.GetString(), out _);
        if (tx == null || !tx.Value.TryGetProperty("productId", out JsonElement pid) || !vip.IsProduct(pid.GetString())) return;
        JsonElement? renewal = data.TryGetProperty("signedRenewalInfo", out JsonElement ri) ? apple.VerifyJws(ri.GetString(), out _) : null;
        string type = n.GetProperty("notificationType").GetString();
        string original = tx.Value.TryGetProperty("originalTransactionId", out JsonElement o) ? o.GetString() : null;
        if (type is "REFUND" or "REVOKE")
        {
            string player = await vip.Revoke("apple", original);
            log.LogInformation("apple VIP {Type}: ended for {Player}", type, player ?? "(unknown)");
            return;
        }
        SubscriptionInfo s = AppleSubscriptionVerifier.FromTransaction(tx.Value, renewal, DateTimeOffset.UtcNow);
        if (!s.Valid) return;
        if (type is "EXPIRED" or "GRACE_PERIOD_EXPIRED" && s.State is "active" or "canceled" or "grace")
            s = s with { State = "expired", ExpiresAt = s.ExpiresAt < DateTimeOffset.UtcNow ? s.ExpiresAt : DateTimeOffset.UtcNow };
        await vip.Apply("apple", s);
    }

    public static void Map(WebApplication app)
    {
        // Google Play real-time developer notifications (Pub/Sub push). The subscription's state is read back from the
        // Play API, never taken from the message; the shared token keeps strangers from making the server ask.
        app.MapPost("/store/google/notifications", async (HttpContext ctx, IConfiguration config, GoogleSubscriptionVerifier google, Vip vip,
            Wallet wallet, Economy econ, ILogger<GoogleSubscriptionVerifier> log) =>
        {
            string secret = config["Store:Google:PushToken"];
            if (string.IsNullOrEmpty(secret) || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(ctx.Request.Query["token"].ToString()), Encoding.UTF8.GetBytes(secret)))
                return Results.NotFound();
            JsonElement msg;
            try
            {
                using JsonDocument body = await JsonDocument.ParseAsync(ctx.Request.Body);
                string b64 = body.RootElement.GetProperty("message").GetProperty("data").GetString();
                msg = JsonDocument.Parse(Convert.FromBase64String(b64)).RootElement.Clone();
            }
            catch (Exception e) when (e is JsonException or FormatException or KeyNotFoundException or InvalidOperationException) { return Results.BadRequest(); }
            if (msg.TryGetProperty("subscriptionNotification", out JsonElement sn) && econ.Vip != null)
            {
                string product = sn.TryGetProperty("subscriptionId", out JsonElement sid) ? sid.GetString() : null;
                string token = sn.GetProperty("purchaseToken").GetString();
                int kind = sn.TryGetProperty("notificationType", out JsonElement nt) ? nt.GetInt32() : 0;
                if (!vip.IsProduct(product)) return Results.Ok();
                if (kind == 12) { await vip.Revoke("google", token); return Results.Ok(); }   // SUBSCRIPTION_REVOKED
                SubscriptionInfo s = await google.ByToken(product, token, ctx.RequestAborted);
                if (s.Valid) await vip.Apply("google", s, ctx.RequestAborted);
                else log.LogWarning("google VIP notification {Kind}: {Error}", kind, s.Error);
            }
            else if (msg.TryGetProperty("voidedPurchaseNotification", out JsonElement vn))
            {
                // productType 1 = subscription, 2 = one-time (gold packs, the starter bundle)
                int productType = vn.TryGetProperty("productType", out JsonElement pt) ? pt.GetInt32() : 0;
                if (productType == 1) await vip.Revoke("google", vn.GetProperty("purchaseToken").GetString());
                else if (vn.TryGetProperty("orderId", out JsonElement order)) await wallet.Refund("google", order.GetString());
            }
            return Results.Ok();
        }).RequireRateLimiting(Limits.Store);
    }
}

/// <summary>
/// Hourly: Google subscriptions ending within a day (or ended in the last 60 days) are read back from the Play API, so a renewal,
/// a cancellation, grace or hold shows even when a notification was missed. (Apple tells us with notifications and with the
/// transaction the phone sends on its next start.)
/// </summary>
public sealed class VipRenewalCheck : BackgroundService
{
    private readonly GoogleSubscriptionVerifier _google;
    private readonly Vip _vip;
    private readonly Db _db;
    private readonly TimeProvider _time;
    private readonly ILogger<VipRenewalCheck> _log;

    public VipRenewalCheck(GoogleSubscriptionVerifier google, Vip vip, Db db, TimeProvider time, ILogger<VipRenewalCheck> log)
    {
        _google = google; _vip = vip; _db = db; _time = time; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_google.Configured) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                var due = new List<(string token, string product)>();
                await using (var c = await _db.Open(ct))
                await using (var cmd = new NpgsqlCommand("""
                    SELECT original_id, product_id FROM vip_subscriptions
                    WHERE store = 'google' AND state <> 'refunded' AND expires_at < $1 AND expires_at > $2 LIMIT 500
                    """, c))
                {
                    DateTimeOffset now = _time.GetUtcNow();
                    cmd.Parameters.AddWithValue(now.AddDays(1)); cmd.Parameters.AddWithValue(now.AddDays(-60));
                    await using var r = await cmd.ExecuteReaderAsync(ct);
                    while (await r.ReadAsync(ct)) due.Add((r.GetString(0), r.GetString(1)));
                }
                foreach (var (token, product) in due)
                {
                    SubscriptionInfo s = await _google.ByToken(product, token, ct);
                    if (s.Valid) await _vip.Apply("google", s, ct);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogWarning(e, "google VIP renewal check failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
