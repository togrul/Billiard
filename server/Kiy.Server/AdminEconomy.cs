using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// Admin API: the catalog with what sold, prices, event windows and the raw config files (docs/ADMIN_API.md).
/// A config change is checked by loading it exactly as the server does at start; only then is the old file kept in
/// "<config>/.history" and the running server switched to the new one (and every phone online gets the new prices).
/// </summary>
public static partial class AdminApi
{
    private sealed record PriceBody(int chalk, int gold);
    private sealed record EventsBody(Dictionary<string, EventWindow> events);
    private sealed record ConfigBody(string json);
    private sealed record RestoreBody(string stamp);

    private static readonly string[] ConfigNames = { "economy", "catalog", "progression", "shotclock" };
    private static readonly SemaphoreSlim ConfigGate = new(1, 1);
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static void MapEconomy(RouteGroupBuilder g)
    {
        g.MapGet("/catalog", async (Db db, Economy econ) =>
        {
            var owners = new Dictionary<string, long>();
            var sold = new Dictionary<string, int>();
            await using (var c = await db.Open())
            {
                await using (var cmd = new NpgsqlCommand("SELECT item_id, count(*) FROM inventory GROUP BY item_id", c))
                await using (var r = await cmd.ExecuteReaderAsync())
                    while (await r.ReadAsync()) owners[r.GetString(0)] = r.GetInt64(1);
                await using (var cmd = new NpgsqlCommand("SELECT item_id, sold FROM editions", c))
                await using (var r = await cmd.ExecuteReaderAsync())
                    while (await r.ReadAsync()) sold[r.GetString(0)] = r.GetInt32(1);
            }
            return Results.Ok(new
            {
                items = econ.Items.Values.OrderBy(i => i.type).ThenBy(i => i.id).Select(i => new
                {
                    i.id, i.name, i.slot, i.type, i.rarity, i.chalk, i.gold, i.limited, sold = sold.GetValueOrDefault(i.id),
                    owners = owners.GetValueOrDefault(i.id), i.earnOnly, i.free, i.isDefault, i.bundleOnly, i.numbered, i.hidden,
                }),
                bundles = econ.Bundles.Values.Select(b => new { b.id, b.name, b.rarity, b.hidden, b.items, b.priceGold, b.listGold, b.priceUsd, b.availability, @event = b.Event, b.product, b.limited, sold = sold.GetValueOrDefault(b.id) }),
                goldPacks = econ.GoldPacks,
                events = econ.Events,
            });
        });

        g.MapPost("/catalog/{itemId}/price", async (Economy econ, Progression prog, Lobby lobby, string itemId, PriceBody body) =>
        {
            if (body == null || body.chalk < 0 || body.gold < 0 || (body.chalk > 0 && body.gold > 0) || body.chalk > 10_000_000 || body.gold > 1_000_000)
                return Results.BadRequest(new { error = "one price: chalk or gold (0 = not sold)" });
            if (!econ.Items.TryGetValue(itemId, out CatalogItem item)) return Results.NotFound();
            if (item.free || item.isDefault) return Results.BadRequest(new { error = "default_item" });
            string error = await EditConfig(econ, prog, lobby, "economy", root =>
            {
                JsonObject prices = root["prices"]!.AsObject();
                if (body.chalk == 0 && body.gold == 0) prices.Remove(itemId);
                else prices[itemId] = body.chalk > 0 ? new JsonObject { ["chalk"] = body.chalk } : new JsonObject { ["gold"] = body.gold };
            });
            return error == null ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error });
        });

        MapCatalogEdit(g);

        g.MapGet("/liveops/events", (Economy econ, TimeProvider time) => Results.Ok(new { events = econ.Events, now = time.GetUtcNow() }));

        g.MapPut("/liveops/events", async (Economy econ, Progression prog, Lobby lobby, EventsBody body) =>
        {
            if (body?.events == null) return Results.BadRequest(new { error = "events" });
            foreach (var (name, w) in body.events)
                if (string.IsNullOrWhiteSpace(name) || name.Length > 40 || w == null || w.to <= w.from) return Results.BadRequest(new { error = "bad window: " + name });
            string error = await EditConfig(econ, prog, lobby, "economy", root =>
            {
                // the panel edits the window and the countries; everything else an event has (names, quests, cup) stays
                JsonObject old = root["events"] as JsonObject ?? new JsonObject();
                var ev = new JsonObject();
                foreach (var (name, w) in body.events.OrderBy(e => e.Value.from))
                {
                    JsonObject e = old[name.Trim()]?.DeepClone() as JsonObject ?? new JsonObject();
                    e["from"] = w.from.ToString("yyyy-MM-ddTHH:mm:sszzz");
                    e["to"] = w.to.ToString("yyyy-MM-ddTHH:mm:sszzz");
                    if (w.countries != null)
                    {
                        var countries = w.countries.Select(c => LiveOps.CleanCountry(c)).Where(c => c != "").Distinct().ToList();
                        if (countries.Count == 0) e.Remove("countries");
                        else e["countries"] = new JsonArray(countries.Select(c => (JsonNode)c).ToArray());
                    }
                    ev[name.Trim()] = e;
                }
                root["events"] = ev;
            });
            return error == null ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error });
        });

        g.MapGet("/config", (Economy econ) => Results.Ok(new
        {
            files = ConfigNames.Select(n => new FileInfo(ConfigPath(econ, n))).Where(f => f.Exists).Select(f => new { name = Path.GetFileNameWithoutExtension(f.Name), modifiedAt = f.LastWriteTimeUtc, size = f.Length }),
        }));

        g.MapGet("/config/{name}", (Economy econ, string name) =>
        {
            if (!ConfigNames.Contains(name)) return Results.NotFound();
            var f = new FileInfo(ConfigPath(econ, name));
            if (!f.Exists) return Results.NotFound();
            return Results.Ok(new { name, json = File.ReadAllText(f.FullName), modifiedAt = f.LastWriteTimeUtc, history = History(econ, name) });
        });

        g.MapPut("/config/{name}", async (Economy econ, Progression prog, Lobby lobby, string name, ConfigBody body) =>
        {
            if (!ConfigNames.Contains(name)) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(body?.json) || body.json.Length > 2_000_000) return Results.BadRequest(new { error = "json" });
            string error = await SaveConfig(econ, prog, lobby, name, body.json);
            return error == null ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error });
        });

        g.MapPost("/config/{name}/restore", async (Economy econ, Progression prog, Lobby lobby, string name, RestoreBody body) =>
        {
            if (!ConfigNames.Contains(name)) return Results.NotFound();
            string stamp = body?.stamp ?? "";
            if (stamp.Length != 17 || !stamp.All(char.IsDigit)) return Results.BadRequest(new { error = "stamp" });
            string old = Path.Combine(econ.Dir, ".history", name + "-" + stamp + ".json");
            if (!File.Exists(old)) return Results.NotFound();
            string error = await SaveConfig(econ, prog, lobby, name, await File.ReadAllTextAsync(old));
            return error == null ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error });
        });
    }

    private static string ConfigPath(Economy econ, string name) => Path.Combine(econ.Dir, name + ".json");

    private static List<object> History(Economy econ, string name)
    {
        string dir = Path.Combine(econ.Dir, ".history");
        if (!Directory.Exists(dir)) return new();
        return Directory.GetFiles(dir, name + "-*.json").Select(f => new FileInfo(f)).OrderByDescending(f => f.Name)
            .Select(f => (object)new { stamp = f.Name[(name.Length + 1)..^5], size = f.Length }).ToList();
    }

    /// <summary>Changes one part of a config file (kept as readable, indented JSON) and saves it like <see cref="SaveConfig"/>.</summary>
    private static async Task<string> EditConfig(Economy econ, Progression prog, Lobby lobby, string name, Action<JsonObject> edit)
    {
        JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(ConfigPath(econ, name)))!.AsObject();
        edit(root);
        return await SaveConfig(econ, prog, lobby, name, root.ToJsonString(Pretty) + "\n");
    }

    /// <summary>Validates, keeps the old file, writes, switches the running server. Returns an error, or null when saved.</summary>
    internal static Task<string> SaveConfig(Economy econ, Progression prog, Lobby lobby, string name, string json) =>
        SaveConfigs(econ, prog, lobby, new Dictionary<string, string> { [name] = json });

    /// <summary>Several config files that only make sense together (a new item and its price): all are saved, or none.</summary>
    internal static async Task<string> SaveConfigs(Economy econ, Progression prog, Lobby lobby, Dictionary<string, string> files)
    {
        foreach (string json in files.Values)
        {
            try { using (JsonDocument.Parse(json)) { } }
            catch (JsonException e) { return "json: " + e.Message; }
        }
        await ConfigGate.WaitAsync();
        string tmp = Path.Combine(Path.GetTempPath(), "kiy-config-" + Guid.NewGuid().ToString("N"));
        try
        {
            // the candidate must load together with the other two files, exactly as at start
            Directory.CreateDirectory(tmp);
            foreach (string n in ConfigNames.Where(n => File.Exists(ConfigPath(econ, n)))) File.Copy(ConfigPath(econ, n), Path.Combine(tmp, n + ".json"));
            foreach (var (name, json) in files) await File.WriteAllTextAsync(Path.Combine(tmp, name + ".json"), json);
            // then the checks loading alone does not make (an unknown reward item, a cup that cannot be drawn, ...)
            try
            {
                Economy candidate = Economy.FromDir(tmp);
                candidate.CheckForAdmin();
                Progression.FromDir(tmp).CheckAgainst(candidate);
                _ = new ShotClocks(tmp);   // shotclock.json: a value out of range throws FormatException
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or NullReferenceException or ArgumentException)
            { return e.Message; }

            string hist = Path.Combine(econ.Dir, ".history"), stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
            Directory.CreateDirectory(hist);
            foreach (var (name, json) in files)
            {
                string path = ConfigPath(econ, name);
                if (File.Exists(path)) File.Copy(path, Path.Combine(hist, name + "-" + stamp + ".json"), true);
                foreach (string stale in Directory.GetFiles(hist, name + "-*.json").OrderByDescending(f => f).Skip(50)) File.Delete(stale);
                string next = path + ".new";
                await File.WriteAllTextAsync(next, json);
                File.Move(next, path, true);
            }
            econ.Reload();
            prog.Reload();
            // phones online get a changed catalog (new items, names, looks) at once, then the prices; other servers reload first
            lobby.ConfigChanged(files.ContainsKey("catalog"));
            return null;
        }
        finally
        {
            ConfigGate.Release();
            try { Directory.Delete(tmp, true); } catch (IOException) { }
        }
    }
}
