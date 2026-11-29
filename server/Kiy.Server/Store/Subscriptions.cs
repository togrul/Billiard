using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Kiy.Server.Store;

/// <summary>
/// What the store says about an auto-renewable subscription (the VIP). <paramref name="OriginalId"/> names the subscription
/// across renewals (Apple originalTransactionId, Google purchaseToken, the fake store's receipt) and is the dedupe key: one
/// subscription belongs to one account. <paramref name="State"/>: active | canceled (auto-renew off, runs to the end of the
/// period) | grace (payment failed, the store still grants) | retry (billing retry, no access) | expired | refunded.
/// </summary>
public sealed record SubscriptionInfo(bool Valid, string OriginalId, string TransactionId, DateTimeOffset ExpiresAt, bool AutoRenew, string State, string Error)
{
    public static SubscriptionInfo Fail(string error) => new(false, null, null, default, false, null, error);
}

/// <summary>Checks a subscription receipt with its store. Keys and secrets come from the environment, never from the repo.</summary>
public interface ISubscriptionVerifier
{
    string Store { get; }
    Task<SubscriptionInfo> VerifySubscriptionAsync(string productId, string receipt, CancellationToken ct);
}

/// <summary>
/// Development and tests only (Store:AllowFake=true): receipt "fake:&lt;id&gt;" starts a subscription of economy.json
/// vip.periodDays from now. Renewal, cancellation, grace, expiry and refund are simulated with the "vip_dev" message (Vip.cs).
/// </summary>
public sealed class FakeSubscriptionVerifier : ISubscriptionVerifier
{
    private readonly Economy _econ;
    private readonly TimeProvider _time;

    public FakeSubscriptionVerifier(Economy econ, TimeProvider time) { _econ = econ; _time = time; }

    public string Store => "fake";

    public Task<SubscriptionInfo> VerifySubscriptionAsync(string productId, string receipt, CancellationToken ct)
    {
        if (receipt == null || !receipt.StartsWith("fake:", StringComparison.Ordinal) || receipt.Length <= 5 || receipt.Length >= 100)
            return Task.FromResult(SubscriptionInfo.Fail("invalid_receipt"));
        DateTimeOffset expires = _time.GetUtcNow().AddDays(Math.Max(1, _econ.Vip?.periodDays ?? 30));
        return Task.FromResult(new SubscriptionInfo(true, receipt, receipt, expires, true, "active", null));
    }
}

/// <summary>
/// App Store, StoreKit 2: the receipt is the signed transaction (JWS) or a transaction id the App Store Server API turns into one
/// (<see cref="AppleVerifier"/> checks the chain up to Apple's root, the bundle and the product). The transaction carries
/// originalTransactionId and expiresDate; renewals, cancellations, grace and refunds arrive as App Store Server Notifications v2
/// (Vip.AppleNotification) and with the next transaction the phone sends.
/// </summary>
public sealed class AppleSubscriptionVerifier : ISubscriptionVerifier
{
    private readonly AppleVerifier _apple;
    private readonly IConfiguration _config;
    private readonly TimeProvider _time;

    public AppleSubscriptionVerifier(AppleVerifier apple, IConfiguration config, TimeProvider time) { _apple = apple; _config = config; _time = time; }

    public string Store => "apple";

    public async Task<SubscriptionInfo> VerifySubscriptionAsync(string productId, string receipt, CancellationToken ct)
    {
        string bundle = _config["Store:Apple:BundleId"];
        if (string.IsNullOrEmpty(bundle)) return SubscriptionInfo.Fail("apple_not_configured");
        if (string.IsNullOrEmpty(receipt)) return SubscriptionInfo.Fail("invalid_receipt");
        if (receipt.Count(c => c == '.') != 2)
        {
            receipt = await _apple.LookupAsync(receipt, ct);
            if (receipt == null) return SubscriptionInfo.Fail("apple_lookup_failed");
        }
        JsonElement? tx = _apple.VerifyJws(receipt, out string error);
        if (tx == null) return SubscriptionInfo.Fail(error);
        if (Str(tx.Value, "bundleId") != bundle) return SubscriptionInfo.Fail("wrong_bundle");
        if (Str(tx.Value, "productId") != productId) return SubscriptionInfo.Fail("wrong_product");
        return FromTransaction(tx.Value, null, _time.GetUtcNow());
    }

    /// <summary>
    /// A verified transaction (and, from a notification, the verified renewal info) as the entitlement it gives.
    /// A revoked transaction is a refund; a renewal info with gracePeriodExpiresDate keeps it running through the grace period.
    /// </summary>
    public static SubscriptionInfo FromTransaction(JsonElement tx, JsonElement? renewal, DateTimeOffset now)
    {
        string original = Str(tx, "originalTransactionId") ?? Str(tx, "transactionId");
        string id = Str(tx, "transactionId");
        if (original == null || !tx.TryGetProperty("expiresDate", out JsonElement exp) || exp.ValueKind != JsonValueKind.Number)
            return SubscriptionInfo.Fail("not_subscription");
        DateTimeOffset expires = DateTimeOffset.FromUnixTimeMilliseconds(exp.GetInt64());
        if (tx.TryGetProperty("revocationDate", out _)) return new SubscriptionInfo(true, original, id, now < expires ? now : expires, false, "refunded", null);
        bool autoRenew = true;
        string state = expires > now ? "active" : "expired";
        if (renewal is JsonElement r)
        {
            if (r.TryGetProperty("autoRenewStatus", out JsonElement ar) && ar.ValueKind == JsonValueKind.Number) autoRenew = ar.GetInt32() == 1;
            if (r.TryGetProperty("gracePeriodExpiresDate", out JsonElement g) && g.ValueKind == JsonValueKind.Number)
            {
                DateTimeOffset grace = DateTimeOffset.FromUnixTimeMilliseconds(g.GetInt64());
                if (grace > expires) { expires = grace; state = grace > now ? "grace" : "expired"; }
            }
            else if (r.TryGetProperty("isInBillingRetryPeriod", out JsonElement retry) && retry.ValueKind == JsonValueKind.True && expires <= now) state = "retry";
        }
        if (state == "active" && !autoRenew) state = "canceled";
        return new SubscriptionInfo(true, original, id, expires, autoRenew, state, null);
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString() : null;
}

/// <summary>
/// Google Play Billing subscriptions: the receipt is {"packageName","productId","purchaseToken"}; checked with
/// purchases.subscriptionsv2.get using the service account in GOOGLE_PLAY_SERVICE_ACCOUNT_JSON, then acknowledged (an
/// unacknowledged subscription is refunded by Google after three days). The purchase token names the subscription across
/// renewals. Real-time developer notifications (Pub/Sub push to /store/google/notifications) and an hourly check of
/// subscriptions near their end keep the expiry current; voided purchases revoke.
/// </summary>
public sealed class GoogleSubscriptionVerifier : ISubscriptionVerifier
{
    private readonly GooglePlayVerifier _google;
    private readonly IHttpClientFactory _http;
    private readonly TimeProvider _time;

    public GoogleSubscriptionVerifier(GooglePlayVerifier google, IHttpClientFactory http, TimeProvider time) { _google = google; _http = http; _time = time; }

    public string Store => "google";
    public bool Configured => _google.Configured;

    public async Task<SubscriptionInfo> VerifySubscriptionAsync(string productId, string receipt, CancellationToken ct)
    {
        if (!_google.Configured) return SubscriptionInfo.Fail("google_not_configured");
        string token;
        try
        {
            JsonElement r = JsonDocument.Parse(receipt).RootElement;
            if (r.GetProperty("packageName").GetString() != _google.Package) return SubscriptionInfo.Fail("wrong_package");
            if (r.GetProperty("productId").GetString() != productId) return SubscriptionInfo.Fail("wrong_product");
            token = r.GetProperty("purchaseToken").GetString();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return SubscriptionInfo.Fail("invalid_receipt"); }
        return await ByToken(productId, token, ct);
    }

    /// <summary>The subscription's state now, by its purchase token (notifications and the renewal check).</summary>
    public async Task<SubscriptionInfo> ByToken(string productId, string token, CancellationToken ct)
    {
        if (!_google.Configured || string.IsNullOrEmpty(token)) return SubscriptionInfo.Fail("google_not_configured");
        HttpClient client = _http.CreateClient("google");
        string app = $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{_google.Package}/purchases";
        var req = new HttpRequestMessage(HttpMethod.Get, $"{app}/subscriptionsv2/tokens/{Uri.EscapeDataString(token)}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await _google.AccessToken(ct));
        HttpResponseMessage res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) return SubscriptionInfo.Fail("google_" + (int)res.StatusCode);
        JsonElement body = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement;
        SubscriptionInfo info = Parse(body, productId, token, _time.GetUtcNow());
        if (info.Valid && body.TryGetProperty("acknowledgementState", out JsonElement ack) && ack.GetString() == "ACKNOWLEDGEMENT_STATE_PENDING")
        {
            var ackReq = new HttpRequestMessage(HttpMethod.Post, $"{app}/subscriptions/{Uri.EscapeDataString(productId)}/tokens/{Uri.EscapeDataString(token)}:acknowledge")
            { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            ackReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await _google.AccessToken(ct));
            await client.SendAsync(ackReq, ct);
        }
        return info;
    }

    /// <summary>A subscriptionsv2 answer as an entitlement (the line item of this product; its expiryTime, the subscription's state).</summary>
    public static SubscriptionInfo Parse(JsonElement body, string productId, string token, DateTimeOffset now)
    {
        JsonElement? line = null;
        if (body.TryGetProperty("lineItems", out JsonElement items))
            foreach (JsonElement li in items.EnumerateArray())
                if (li.TryGetProperty("productId", out JsonElement pid) && pid.GetString() == productId) line = li;
        if (line == null) return SubscriptionInfo.Fail("wrong_product");
        if (!line.Value.TryGetProperty("expiryTime", out JsonElement et)) return SubscriptionInfo.Fail("not_subscription");
        DateTimeOffset expires = DateTimeOffset.Parse(et.GetString(), CultureInfo.InvariantCulture);
        bool autoRenew = line.Value.TryGetProperty("autoRenewingPlan", out JsonElement plan)
            && (!plan.TryGetProperty("autoRenewEnabled", out JsonElement are) || are.ValueKind == JsonValueKind.True);
        string order = body.TryGetProperty("latestOrderId", out JsonElement o) ? o.GetString() : null;
        string state = (body.TryGetProperty("subscriptionState", out JsonElement s) ? s.GetString() : "") switch
        {
            "SUBSCRIPTION_STATE_ACTIVE" => autoRenew ? "active" : "canceled",
            "SUBSCRIPTION_STATE_CANCELED" => expires > now ? "canceled" : "expired",
            "SUBSCRIPTION_STATE_IN_GRACE_PERIOD" => "grace",
            "SUBSCRIPTION_STATE_ON_HOLD" => "retry",
            "SUBSCRIPTION_STATE_PAUSED" => "expired",
            "SUBSCRIPTION_STATE_EXPIRED" => "expired",
            "SUBSCRIPTION_STATE_PENDING" => "pending",
            _ => expires > now ? "active" : "expired",
        };
        if (state == "pending") return SubscriptionInfo.Fail("not_purchased");   // a payment still being made grants nothing yet
        // on hold (billing retry after grace) gives no access, whatever the line's time says
        if ((state is "retry" or "expired") && expires > now) expires = now;
        return new SubscriptionInfo(true, token, order ?? token, expires, autoRenew, state, null);
    }
}
