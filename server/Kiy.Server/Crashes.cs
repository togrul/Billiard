using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// Crash reports from the phones (no outside service: the reports stay on our server). The phone sends "crash" with
/// code = kind ("exception", "error", "unclean_exit": the last session ended without a clean exit, which on a phone
/// is almost always a native crash or the system killing the app for memory) and data = JSON
/// {"m": message, "s": stack, "v": app version, "p": platform, "d": device model, "sc": screen}.
/// Reports are grouped by a fingerprint of the kind, the message without numbers and the top of the stack.
/// </summary>
public sealed class Crashes
{
    public static readonly HashSet<string> Messages = new() { "crash" };
    public static readonly HashSet<string> Kinds = new() { "exception", "error", "unclean_exit" };
    public const int PerPlayerPerDay = 20;
    private static readonly Regex Numbers = new(@"0x[0-9a-fA-F]+|\d+", RegexOptions.Compiled);

    private readonly Db _db;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<string, (DateOnly day, int count)> _count = new();

    public Crashes(Db db, TimeProvider time) { _db = db; _time = time; }

    public static string Fingerprint(string kind, string message, string stack)
    {
        string top = string.Join('\n', (stack ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(3));
        string key = kind + "|" + Numbers.Replace(message ?? "", "#") + "|" + Numbers.Replace(top, "#");
        return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
    }

    private static string Cut(string s, int max) => s == null ? "" : s.Length > max ? s[..max] : s;

    public async Task Handle(Session s, Msg m, CancellationToken ct)
    {
        if (!Kinds.Contains(m.code ?? "")) return;
        DateOnly today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var cur = _count.AddOrUpdate(s.Player.Id, (today, 1), (_, v) => v.day == today ? (today, v.count + 1) : (today, 1));
        if (cur.count > PerPlayerPerDay) return;   // a crash loop must not fill the table
        string message = "", stack = "", version = "", platform = "", device = "", screen = "";
        try
        {
            using JsonDocument d = JsonDocument.Parse(string.IsNullOrEmpty(m.data) ? "{}" : m.data);
            string Get(string k) => d.RootElement.TryGetProperty(k, out JsonElement e) && e.ValueKind == JsonValueKind.String ? e.GetString() : "";
            message = Cut(Get("m"), 500); stack = Cut(Get("s"), 3000); version = Cut(Get("v"), 20);
            platform = Cut(Get("p"), 20); device = Cut(Get("d"), 60); screen = Cut(Get("sc"), 40);
        }
        catch (JsonException) { return; }
        await Save(s.Player.Id, m.code, message, stack, version, platform, device, screen, ct);
    }

    public async Task Save(string player, string kind, string message, string stack, string version, string platform, string device, string screen, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO crashes (player_id, fingerprint, kind, message, stack, version, platform, device, screen) VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9)", c);
        foreach (object v in new object[] { player, Fingerprint(kind, message, stack), kind, message, stack, version, platform, device, screen })
            cmd.Parameters.AddWithValue(v);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
