using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace Kiy.Server.Store;

/// <param name="TransactionId">The store's id for the purchase (Google orderId / Apple transactionId): the dedupe key.</param>
public sealed record StoreVerification(bool Valid, string TransactionId, string Error)
{
    public static StoreVerification Fail(string error) => new(false, null, error);
}

/// <summary>Checks a store receipt on the server. Keys come from environment or config, never from the repo.</summary>
public interface IStoreVerifier
{
    string Store { get; }
    Task<StoreVerification> VerifyAsync(string productId, string receipt, CancellationToken ct);
}

/// <summary>A config value that is either the secret itself or a path to a file holding it.</summary>
public static class Secrets
{
    public static string Read(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return File.Exists(value) ? File.ReadAllText(value) : value;
    }
}

/// <summary>Development and tests only (Store:AllowFake=true): receipt "fake:&lt;id&gt;".</summary>
public sealed class FakeStoreVerifier : IStoreVerifier
{
    public string Store => "fake";

    public Task<StoreVerification> VerifyAsync(string productId, string receipt, CancellationToken ct) =>
        Task.FromResult(receipt != null && receipt.StartsWith("fake:", StringComparison.Ordinal) && receipt.Length > 5 && receipt.Length < 100
            ? new StoreVerification(true, receipt, null)
            : StoreVerification.Fail("invalid_receipt"));
}

/// <summary>
/// App Store. The receipt is the StoreKit 2 signed transaction (JWS, ES256) or, from StoreKit 1 clients
/// such as Unity IAP 4, the transaction id, which is looked up with the App Store Server API
/// (key from APPLE_ISSUER_ID / APPLE_KEY_ID / APPLE_PRIVATE_KEY). Verified offline: x5c chain up to
/// Apple Root CA G3 (embedded), Apple's marker extensions, the signature, then bundle id and product.
/// Also verifies App Store Server Notifications v2 (refunds).
/// </summary>
public sealed class AppleVerifier : IStoreVerifier
{
    private const string LeafOid = "1.2.840.113635.100.6.11.1", IntermediateOid = "1.2.840.113635.100.6.2.1";
    private readonly X509Certificate2 _root;
    private readonly string _bundleId;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _http;

    public AppleVerifier(IConfiguration config, IHttpClientFactory http) : this(config, http, null) { }

    /// <param name="root">tests pass their own root; production uses Apple's</param>
    public AppleVerifier(IConfiguration config, IHttpClientFactory http, X509Certificate2 root)
    {
        _root = root ?? LoadAppleRoot();
        _bundleId = config["Store:Apple:BundleId"];
        _config = config;
        _http = http;
    }

    public string Store => "apple";

    private static X509Certificate2 LoadAppleRoot()
    {
        using Stream s = typeof(AppleVerifier).Assembly.GetManifestResourceStream("AppleRootCA-G3.cer")!;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return new X509Certificate2(ms.ToArray());
    }

    public async Task<StoreVerification> VerifyAsync(string productId, string receipt, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(_bundleId)) return StoreVerification.Fail("apple_not_configured");
        if (string.IsNullOrEmpty(receipt)) return StoreVerification.Fail("invalid_receipt");
        if (receipt.Count(c => c == '.') != 2)
        {
            receipt = await LookupAsync(receipt, ct);
            if (receipt == null) return StoreVerification.Fail("apple_lookup_failed");
        }
        JsonElement? payload = VerifyJws(receipt, out string error);
        if (payload == null) return StoreVerification.Fail(error);
        JsonElement p = payload.Value;
        if (p.GetProperty("bundleId").GetString() != _bundleId) return StoreVerification.Fail("wrong_bundle");
        if (p.GetProperty("productId").GetString() != productId) return StoreVerification.Fail("wrong_product");
        if (p.TryGetProperty("revocationDate", out _)) return StoreVerification.Fail("revoked");
        return new StoreVerification(true, p.GetProperty("transactionId").GetString(), null);
    }

    /// <summary>StoreKit 1 transaction id → the signed transaction, via the App Store Server API (production, then sandbox).</summary>
    internal async Task<string> LookupAsync(string transactionId, CancellationToken ct)
    {
        string issuer = _config["APPLE_ISSUER_ID"], keyId = _config["APPLE_KEY_ID"], pem = Secrets.Read(_config["APPLE_PRIVATE_KEY"]);
        if (_http == null || string.IsNullOrEmpty(issuer) || string.IsNullOrEmpty(keyId) || pem == null) return null;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string header = B64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid = keyId, typ = "JWT" }));
        string claims = B64Url(JsonSerializer.SerializeToUtf8Bytes(new { iss = issuer, iat = now, exp = now + 1800, aud = "appstoreconnect-v1", bid = _bundleId }));
        using var key = ECDsa.Create();
        key.ImportFromPem(pem);
        string sig = B64Url(key.SignData(Encoding.ASCII.GetBytes(header + "." + claims), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        HttpClient client = _http.CreateClient("apple");
        foreach (string host in new[] { "https://api.storekit.itunes.apple.com", "https://api.storekit-sandbox.itunes.apple.com" })
        {
            var req = new HttpRequestMessage(HttpMethod.Get, $"{host}/inApps/v1/transactions/{Uri.EscapeDataString(transactionId)}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", header + "." + claims + "." + sig);
            HttpResponseMessage res = await client.SendAsync(req, ct);
            // not in this environment (or production refusing before the first release): try the sandbox
            if (res.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Unauthorized) continue;
            if (!res.IsSuccessStatusCode) return null;
            return JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("signedTransactionInfo").GetString();
        }
        return null;
    }

    /// <summary>Verifies an Apple JWS (transaction or notification) and returns its payload, or null with an error code.</summary>
    public JsonElement? VerifyJws(string jws, out string error)
    {
        error = null;
        string[] parts = jws.Split('.');
        if (parts.Length != 3) { error = "invalid_receipt"; return null; }
        try
        {
            JsonElement header = JsonDocument.Parse(B64(parts[0])).RootElement;
            if (header.GetProperty("alg").GetString() != "ES256") { error = "invalid_receipt"; return null; }
            var x5c = header.GetProperty("x5c").EnumerateArray().Select(c => new X509Certificate2(Convert.FromBase64String(c.GetString()!))).ToList();
            if (x5c.Count < 2) { error = "invalid_chain"; return null; }
            X509Certificate2 leaf = x5c[0];
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(_root);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            foreach (X509Certificate2 c in x5c.Skip(1)) chain.ChainPolicy.ExtraStore.Add(c);
            if (!chain.Build(leaf) || chain.ChainElements[^1].Certificate.Thumbprint != _root.Thumbprint) { error = "invalid_chain"; return null; }
            if (leaf.Extensions[LeafOid] == null || x5c[1].Extensions[IntermediateOid] == null) { error = "invalid_chain"; return null; }
            using ECDsa key = leaf.GetECDsaPublicKey()!;
            bool ok = key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), B64(parts[2]), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            if (!ok) { error = "bad_signature"; return null; }
            return JsonDocument.Parse(B64(parts[1])).RootElement.Clone();
        }
        catch (Exception e) when (e is FormatException or JsonException or CryptographicException or KeyNotFoundException or InvalidOperationException)
        {
            error = "invalid_receipt";
            return null;
        }
    }

    public static byte[] B64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    public static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// Google Play: the receipt is {"packageName","productId","purchaseToken"} (from Unity IAP's payload). Checked with the
/// Android Publisher API (purchases.products.get) using the service account in GOOGLE_PLAY_SERVICE_ACCOUNT_JSON
/// (the JSON or a path to it), then acknowledged so Google does not refund it after three days.
/// </summary>
public sealed class GooglePlayVerifier : IStoreVerifier
{
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _config;
    private readonly TimeProvider _time;
    private string _token;
    private DateTimeOffset _tokenExpires;

    public GooglePlayVerifier(IHttpClientFactory http, IConfiguration config, TimeProvider time) { _http = http; _config = config; _time = time; }

    public string Store => "google";
    public string Package => _config["Store:Google:PackageName"];
    public bool Configured => ServiceAccount != null && !string.IsNullOrEmpty(Package);
    private string ServiceAccount => Secrets.Read(_config["GOOGLE_PLAY_SERVICE_ACCOUNT_JSON"]);

    public async Task<StoreVerification> VerifyAsync(string productId, string receipt, CancellationToken ct)
    {
        if (!Configured) return StoreVerification.Fail("google_not_configured");
        JsonElement r;
        try { r = JsonDocument.Parse(receipt).RootElement; }
        catch (JsonException) { return StoreVerification.Fail("invalid_receipt"); }
        if (r.GetProperty("packageName").GetString() != Package) return StoreVerification.Fail("wrong_package");
        if (r.GetProperty("productId").GetString() != productId) return StoreVerification.Fail("wrong_product");
        string token = r.GetProperty("purchaseToken").GetString()!;

        HttpClient client = _http.CreateClient("google");
        string url = $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{Package}/purchases/products/{productId}/tokens/{Uri.EscapeDataString(token)}";
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessToken(ct));
        HttpResponseMessage res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) return StoreVerification.Fail("google_" + (int)res.StatusCode);
        JsonElement body = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement;
        if (body.GetProperty("purchaseState").GetInt32() != 0) return StoreVerification.Fail("not_purchased");
        if (body.TryGetProperty("acknowledgementState", out JsonElement ack) && ack.GetInt32() == 0)
        {
            var ackReq = new HttpRequestMessage(HttpMethod.Post, url + ":acknowledge") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            ackReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessToken(ct));
            await client.SendAsync(ackReq, ct);
        }
        return new StoreVerification(true, body.GetProperty("orderId").GetString(), null);
    }

    /// <summary>
    /// Order ids Google refunded or charged back since <paramref name="since"/> (Voided Purchases API, subscriptions included);
    /// the purchase tokens go to <paramref name="subscriptionTokens"/> (a voided VIP subscription is revoked by its token).
    /// </summary>
    public async Task<List<string>> VoidedSince(DateTimeOffset since, CancellationToken ct, List<string> subscriptionTokens = null)
    {
        var ids = new List<string>();
        if (!Configured) return ids;
        HttpClient client = _http.CreateClient("google");
        string page = null;
        do
        {
            string url = $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{Package}/purchases/voidedpurchases?type=1&startTime={since.ToUnixTimeMilliseconds()}"
                + (page != null ? "&token=" + Uri.EscapeDataString(page) : "");
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessToken(ct));
            HttpResponseMessage res = await client.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode) break;
            JsonElement body = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement;
            if (body.TryGetProperty("voidedPurchases", out JsonElement list))
                foreach (JsonElement v in list.EnumerateArray())
                {
                    if (v.TryGetProperty("orderId", out JsonElement id)) ids.Add(id.GetString());
                    // the entry does not say whether it was a subscription: every token goes, a token that is no VIP changes nothing
                    if (subscriptionTokens != null && v.TryGetProperty("purchaseToken", out JsonElement tok)) subscriptionTokens.Add(tok.GetString());
                }
            page = body.TryGetProperty("tokenPagination", out JsonElement tp) && tp.TryGetProperty("nextPageToken", out JsonElement nt) ? nt.GetString() : null;
        } while (page != null);
        return ids;
    }

    /// <summary>OAuth2 service-account flow: RS256 JWT assertion → access token, cached until it expires.</summary>
    internal async Task<string> AccessToken(CancellationToken ct)
    {
        if (_token != null && _time.GetUtcNow() < _tokenExpires) return _token;
        JsonElement sa = JsonDocument.Parse(ServiceAccount).RootElement;
        long now = _time.GetUtcNow().ToUnixTimeSeconds();
        string header = AppleVerifier.B64Url(Encoding.UTF8.GetBytes("{\"alg\":\"RS256\",\"typ\":\"JWT\"}"));
        string claims = AppleVerifier.B64Url(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["iss"] = sa.GetProperty("client_email").GetString()!, ["scope"] = "https://www.googleapis.com/auth/androidpublisher",
            ["aud"] = "https://oauth2.googleapis.com/token", ["iat"] = now, ["exp"] = now + 3600,
        }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(sa.GetProperty("private_key").GetString());
        string sig = AppleVerifier.B64Url(rsa.SignData(Encoding.ASCII.GetBytes(header + "." + claims), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        HttpResponseMessage res = await _http.CreateClient("google").PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = header + "." + claims + "." + sig,
        }), ct);
        res.EnsureSuccessStatusCode();
        JsonElement tok = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement;
        _token = tok.GetProperty("access_token").GetString();
        _tokenExpires = _time.GetUtcNow().AddSeconds(tok.GetProperty("expires_in").GetInt32() - 60);
        return _token;
    }
}

/// <summary>Takes back gold for Google purchases that were refunded (polls the Voided Purchases API hourly).</summary>
public sealed class GoogleRefundPoller : BackgroundService
{
    private readonly GooglePlayVerifier _google;
    private readonly Wallet _wallet;
    private readonly Vip _vip;
    private readonly TimeProvider _time;
    private readonly ILogger<GoogleRefundPoller> _log;

    public GoogleRefundPoller(GooglePlayVerifier google, Wallet wallet, Vip vip, TimeProvider time, ILogger<GoogleRefundPoller> log)
    {
        _google = google; _wallet = wallet; _vip = vip; _time = time; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_google.Configured) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                var subscriptions = new List<string>();
                foreach (string orderId in await _google.VoidedSince(_time.GetUtcNow().AddDays(-30), ct, subscriptions))
                {
                    string player = await _wallet.Refund("google", orderId, ct);
                    if (player != null) _log.LogInformation("google refund {Order} taken back from {Player}", orderId, player);
                }
                foreach (string token in subscriptions)
                {
                    string player = await _vip.Revoke("google", token, ct);
                    if (player != null) _log.LogInformation("google VIP refund: ended for {Player}", player);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogWarning(e, "google refund poll failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
