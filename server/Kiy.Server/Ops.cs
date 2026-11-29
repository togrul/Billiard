using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

// ---------------------------------------------------------------- anti-cheat

/// <summary>Thresholds of the anti-cheat checks (appsettings "AntiCheat").</summary>
public sealed class AntiCheatOptions
{
    public int AimMinMatches { get; set; } = 10;        // matches in the window before a player is judged at all
    public int AimMinShots { get; set; } = 80;
    public double AimPotRate { get; set; } = 0.72;      // share of strokes that pot something: strong players sit near 0.5
    public int AimMaxDecideMs { get; set; } = 2500;     // ... while deciding this fast on average
    public int BoostMinMatches { get; set; } = 6;       // ranked matches between the same two players within a day
    public double BoostOneSided { get; set; } = 0.9;    // one of them wins at least this share
    public int WindowDays { get; set; } = 7;
}

/// <summary>
/// The result counts only on the server, so cheating at the table is limited to help with aiming and to thrown matches.
/// Every match's numbers are kept (match_stats); two patterns open a flag for a person to review in the admin panel:
/// strokes too accurate and too quick for a human ("aim_assist"), and two accounts feeding one of them rating ("boosting").
/// A flag never bans by itself.
/// </summary>
public sealed class Integrity
{
    private readonly Db _db;
    private readonly AntiCheatOptions _o;
    private readonly Analytics _analytics;
    private readonly ILogger<Integrity> _log;

    public Integrity(Db db, IConfiguration config, Analytics analytics, ILogger<Integrity> log)
    {
        _db = db; _analytics = analytics; _log = log;
        _o = config.GetSection("AntiCheat").Get<AntiCheatOptions>() ?? new AntiCheatOptions();
    }

    public async Task Record(MatchResult r, CancellationToken ct = default)
    {
        MatchStats st = r.Stats ?? new MatchStats();
        await using var c = await _db.Open(ct);
        await using (var ins = new NpgsqlCommand(
            "INSERT INTO match_stats (match_id, player_id, opponent_id, kind, won, shots, pot_shots, pots, decide_ms) VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9) ON CONFLICT DO NOTHING", c))
        {
            ins.Parameters.AddWithValue(r.RoomId); ins.Parameters.AddWithValue(r.Player.Id); ins.Parameters.AddWithValue((object)r.Opponent ?? DBNull.Value);
            ins.Parameters.AddWithValue(r.Kind.ToString().ToLowerInvariant()); ins.Parameters.AddWithValue(r.Won);
            ins.Parameters.AddWithValue(st.Shots); ins.Parameters.AddWithValue(st.PotShots); ins.Parameters.AddWithValue(st.Pots);
            ins.Parameters.AddWithValue(st.DecideMs);
            if (await ins.ExecuteNonQueryAsync(ct) == 0) return;   // seen before
        }
        await _analytics.Track(r.Player.Id, "match_end", $"kind={r.Kind.ToString().ToLowerInvariant()};won={(r.Won ? 1 : 0)};reason={r.Reason}", ct);
        await CheckAim(c, r.Player.Id, ct);
        if (r.Kind == MatchKind.Ranked && r.Opponent != null) await CheckBoosting(c, r.Player.Id, r.Opponent, ct);
    }

    private async Task CheckAim(NpgsqlConnection c, string player, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT count(*), coalesce(sum(shots), 0), coalesce(sum(pot_shots), 0), coalesce(sum(decide_ms), 0) FROM match_stats WHERE player_id = $1 AND at > now() - make_interval(days => $2)", c);
        cmd.Parameters.AddWithValue(player); cmd.Parameters.AddWithValue(_o.WindowDays);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        long matches = r.GetInt64(0), shots = r.GetInt64(1), potShots = r.GetInt64(2), decide = r.GetInt64(3);
        await r.CloseAsync();
        if (matches < _o.AimMinMatches || shots < _o.AimMinShots) return;
        double rate = potShots / (double)shots, avg = decide / (double)shots;
        if (rate >= _o.AimPotRate && avg <= _o.AimMaxDecideMs)
            await Flag(c, player, "aim_assist", $"{matches} matç, {shots} zərbə; zərbələrin {rate:P0}-i daş salıb, orta qərar {avg / 1000:0.0} san", ct);
    }

    private async Task CheckBoosting(NpgsqlConnection c, string player, string opponent, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT count(*), coalesce(sum(CASE WHEN won THEN 1 ELSE 0 END), 0) FROM match_stats WHERE player_id = $1 AND opponent_id = $2 AND kind = 'ranked' AND at > now() - interval '1 day'", c);
        cmd.Parameters.AddWithValue(player); cmd.Parameters.AddWithValue(opponent);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        long matches = r.GetInt64(0), wins = r.GetInt64(1);
        await r.CloseAsync();
        if (matches < _o.BoostMinMatches) return;
        double share = wins / (double)matches;
        if (share >= _o.BoostOneSided) await Flag(c, player, "boosting", $"bir gündə eyni rəqiblə {matches} reytinqli matç, {wins}-i qələbə (rəqib {opponent})", ct);
        else if (share <= 1 - _o.BoostOneSided) await Flag(c, opponent, "boosting", $"bir gündə eyni rəqiblə {matches} reytinqli matç, {matches - wins}-i qələbə (rəqib {player})", ct);
    }

    private async Task Flag(NpgsqlConnection c, string player, string kind, string detail, CancellationToken ct)
    {
        await using var ins = new NpgsqlCommand("INSERT INTO flags (player_id, kind, detail) VALUES ($1, $2, $3) ON CONFLICT DO NOTHING", c);
        ins.Parameters.AddWithValue(player); ins.Parameters.AddWithValue(kind); ins.Parameters.AddWithValue(detail);
        if (await ins.ExecuteNonQueryAsync(ct) > 0) _log.LogWarning("flag {Kind} for {Player}: {Detail}", kind, player, detail);
    }
}

// ---------------------------------------------------------------- analytics

/// <summary>
/// Product events (events table): the server writes the ones it sees (session start, match end, purchases, the daily
/// puzzle), the phone sends the rest with "track" (screens, the tutorial, the store). The admin panel turns them into
/// DAU, retention and revenue. Only a name and a short "k=v;k=v" string: no personal data.
/// </summary>
public sealed class Analytics
{
    public static readonly HashSet<string> Messages = new() { "track" };
    private static readonly System.Text.RegularExpressions.Regex Name = new("^[a-z0-9_]{1,40}$");
    private readonly Db _db;
    // the phone may send at most this many events a minute (a broken or hostile client cannot fill the table)
    private readonly ConcurrentDictionary<string, (DateTime minute, int count)> _rate = new();

    public Analytics(Db db) { _db = db; }

    public async Task Track(string playerId, string name, string props, CancellationToken ct = default)
    {
        if (!Name.IsMatch(name ?? "")) return;
        props = (props ?? "").Length > 300 ? props[..300] : props ?? "";
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("INSERT INTO events (player_id, name, props) VALUES ($1, $2, $3)", c);
        cmd.Parameters.AddWithValue((object)playerId ?? DBNull.Value); cmd.Parameters.AddWithValue(name); cmd.Parameters.AddWithValue(props);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>"track" from the phone: code = event name, data = props.</summary>
    public async Task Handle(Session s, Msg m, CancellationToken ct)
    {
        DateTime minute = DateTime.UtcNow.AddSeconds(-DateTime.UtcNow.Second);
        var cur = _rate.AddOrUpdate(s.Player.Id, (minute, 1), (_, v) => v.minute == minute ? (minute, v.count + 1) : (minute, 1));
        if (cur.count > 30) return;
        await Track(s.Player.Id, m.code, m.data, ct);
    }
}

// ---------------------------------------------------------------- push

/// <summary>Push credentials (appsettings "Push"). A platform without them only logs what it would have sent.</summary>
public sealed class PushOptions
{
    public string AppleKeyPath { get; set; } = "";     // the .p8 key of the Apple developer account
    public string AppleKeyId { get; set; } = "";
    public string AppleTeamId { get; set; } = "";
    public string AppleTopic { get; set; } = "com.kiy.game";
    public bool AppleSandbox { get; set; } = true;
    public string GoogleServiceAccountPath { get; set; } = "";   // Firebase service account JSON
    public string GoogleProjectId { get; set; } = "";
}

/// <summary>
/// Notifications to phones: APNs (token auth, ES256 JWT) for iOS and FCM HTTP v1 (service account, RS256 → OAuth token)
/// for Android. Phones register with "push_token" (store = ios|android, code = token). Used for the Grand Prix final,
/// the daily cup and announcements from the admin panel. Tokens a service reports as dead are deleted.
/// </summary>
public sealed class Push
{
    public static readonly HashSet<string> Messages = new() { "push_token" };
    private readonly Db _db;
    private readonly PushOptions _o;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<Push> _log;
    private (string jwt, DateTime made) _apple;
    private (string token, DateTime until) _google;

    public Push(Db db, IConfiguration config, IHttpClientFactory http, ILogger<Push> log)
    {
        _db = db; _http = http; _log = log;
        _o = config.GetSection("Push").Get<PushOptions>() ?? new PushOptions();
    }

    /// <summary>Tests: called with every Send (players, title, body) before anything goes out.</summary>
    public Action<IReadOnlyCollection<string>, string, string> Sending { get; set; }

    public bool AppleReady => File.Exists(_o.AppleKeyPath) && _o.AppleKeyId != "" && _o.AppleTeamId != "";
    public bool GoogleReady => File.Exists(_o.GoogleServiceAccountPath) && _o.GoogleProjectId != "";

    public async Task Handle(Session s, Msg m, CancellationToken ct)
    {
        string platform = m.store == "android" ? "android" : m.store == "ios" ? "ios" : null;
        if (platform == null || string.IsNullOrEmpty(m.code) || m.code.Length > 400) { s.Error("bad_token"); return; }
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO push_tokens (player_id, platform, token) VALUES ($1, $2, $3) ON CONFLICT (player_id, platform) DO UPDATE SET token = EXCLUDED.token, at = clock_timestamp()", c);
        cmd.Parameters.AddWithValue(s.Player.Id); cmd.Parameters.AddWithValue(platform); cmd.Parameters.AddWithValue(m.code);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Sends to these players (null = everyone with a token). Returns how many phones accepted it.</summary>
    public async Task<int> Send(IReadOnlyCollection<string> players, string title, string body, CancellationToken ct = default)
    {
        Sending?.Invoke(players, title, body);
        var targets = new List<(string player, string platform, string token)>();
        await using (var c = await _db.Open(ct))
        await using (var cmd = new NpgsqlCommand(players == null
            ? "SELECT player_id, platform, token FROM push_tokens"
            : "SELECT player_id, platform, token FROM push_tokens WHERE player_id = ANY($1)", c))
        {
            if (players != null) cmd.Parameters.AddWithValue(players.ToArray());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) targets.Add((r.GetString(0), r.GetString(1), r.GetString(2)));
        }
        int ok = 0;
        foreach (var t in targets)
        {
            try
            {
                bool? sent = t.platform == "ios" ? await SendApple(t.token, title, body, ct) : await SendGoogle(t.token, title, body, ct);
                if (sent == true) ok++;
                else if (sent == false) await Forget(t.player, t.platform, ct);
                else _log.LogInformation("push (not configured, {Platform}) to {Player}: {Title}", t.platform, t.player, title);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { _log.LogWarning(e, "push to {Player} failed", t.player); }
        }
        return ok;
    }

    private async Task Forget(string player, string platform, CancellationToken ct)
    {
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("DELETE FROM push_tokens WHERE player_id = $1 AND platform = $2", c);
        cmd.Parameters.AddWithValue(player); cmd.Parameters.AddWithValue(platform);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <returns>true sent, false the token is dead, null not configured</returns>
    private async Task<bool?> SendApple(string token, string title, string body, CancellationToken ct)
    {
        if (!AppleReady) return null;
        if (_apple.jwt == null || DateTime.UtcNow - _apple.made > TimeSpan.FromMinutes(40)) _apple = (AppleJwt(), DateTime.UtcNow);
        string host = _o.AppleSandbox ? "api.sandbox.push.apple.com" : "api.push.apple.com";
        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://{host}/3/device/{token}") { Version = new Version(2, 0), VersionPolicy = HttpVersionPolicy.RequestVersionExact };
        req.Headers.Authorization = new AuthenticationHeaderValue("bearer", _apple.jwt);
        req.Headers.Add("apns-topic", _o.AppleTopic);
        req.Headers.Add("apns-push-type", "alert");
        req.Content = new StringContent(JsonSerializer.Serialize(new { aps = new { alert = new { title, body }, sound = "default" } }), Encoding.UTF8, "application/json");
        using HttpResponseMessage res = await _http.CreateClient().SendAsync(req, ct);
        if (res.IsSuccessStatusCode) return true;
        return (int)res.StatusCode == 410 || (int)res.StatusCode == 400 && (await res.Content.ReadAsStringAsync(ct)).Contains("BadDeviceToken") ? false : true;
    }

    private string AppleJwt()
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(_o.AppleKeyPath));
        string head = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid = _o.AppleKeyId }));
        string claims = B64(JsonSerializer.SerializeToUtf8Bytes(new { iss = _o.AppleTeamId, iat = DateTimeOffset.UtcNow.ToUnixTimeSeconds() }));
        byte[] sig = key.SignData(Encoding.ASCII.GetBytes(head + "." + claims), HashAlgorithmName.SHA256);
        return head + "." + claims + "." + B64(sig);
    }

    private async Task<bool?> SendGoogle(string token, string title, string body, CancellationToken ct)
    {
        if (!GoogleReady) return null;
        if (_google.token == null || DateTime.UtcNow > _google.until) _google = await GoogleToken(ct);
        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{_o.GoogleProjectId}/messages:send");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _google.token);
        req.Content = new StringContent(JsonSerializer.Serialize(new { message = new { token, notification = new { title, body } } }), Encoding.UTF8, "application/json");
        using HttpResponseMessage res = await _http.CreateClient().SendAsync(req, ct);
        if (res.IsSuccessStatusCode) return true;
        return (int)res.StatusCode == 404 ? false : true;   // UNREGISTERED
    }

    private async Task<(string, DateTime)> GoogleToken(CancellationToken ct)
    {
        using JsonDocument sa = JsonDocument.Parse(await File.ReadAllTextAsync(_o.GoogleServiceAccountPath, ct));
        string email = sa.RootElement.GetProperty("client_email").GetString(), pem = sa.RootElement.GetProperty("private_key").GetString();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(pem);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string head = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        string claims = B64(JsonSerializer.SerializeToUtf8Bytes(new { iss = email, scope = "https://www.googleapis.com/auth/firebase.messaging", aud = "https://oauth2.googleapis.com/token", iat = now, exp = now + 3600 }));
        string jwt = head + "." + claims + "." + B64(rsa.SignData(Encoding.ASCII.GetBytes(head + "." + claims), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var res = await _http.CreateClient().PostAsync("https://oauth2.googleapis.com/token",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = jwt }), ct);
        res.EnsureSuccessStatusCode();
        using JsonDocument tok = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        return (tok.RootElement.GetProperty("access_token").GetString(), DateTime.UtcNow.AddMinutes(50));
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
