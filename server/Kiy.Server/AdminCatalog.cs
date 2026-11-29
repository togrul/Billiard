using System.Text.Json;
using System.Text.Json.Nodes;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// Admin API: making and changing cosmetics and bundles from the panel (docs/ADMIN_API.md, "Kataloq redaktoru").
/// An item is a free-form JSON object in catalog.json (its look fields differ by type: cue colours, felt, ball palette…),
/// its card texts and CSS-only look live in catalog.json "styles", its price in economy.json "prices". One save writes
/// both files or neither, and every phone online gets the new catalog at once. Pictures go through /admin/content.
/// </summary>
public static partial class AdminApi
{
    private sealed record EditItemBody(JsonObject item, JsonObject style, int chalk, int gold);
    private sealed record BundleBody(JsonObject bundle, JsonObject style, int gold, int list, decimal usd);
    private sealed record HiddenBody(bool hidden);

    private static readonly HashSet<string> Rarities = new() { "common", "rare", "epic", "legendary", "mythic" };
    private static readonly HashSet<string> Availabilities = new() { "permanent", "limited", "event", "once_per_account" };

    /// <summary>Fields every item has; the rest of an item are its looks (they differ by type).</summary>
    private static readonly HashSet<string> BaseFields = new()
    {
        "id", "type", "slot", "name", "nameEn", "nameRu", "nameTr", "rarity", "acquisition", "isDefault", "free", "earnOnly",
        "bundleOnly", "pack", "limited", "numbered", "tags", "requires", "hidden",
    };

    private static void MapCatalogEdit(RouteGroupBuilder g)
    {
        // what the panel's item form needs to know: per type its slot, its look fields (colour, list or word, with the
        // values already in use as suggestions) and the card style fields its items use
        g.MapGet("/catalog/schema", async (Economy econ) =>
        {
            (JsonObject cat, _) = await ReadBoth(econ);
            var styles = new Dictionary<string, JsonObject>();
            foreach (JsonNode n in cat["styles"] as JsonArray ?? new JsonArray()) if (n is JsonObject so && Str(so, "id") is string sid) styles[sid] = so;
            var types = new SortedDictionary<string, object>();
            foreach (var group in cat["items"]!.AsArray().OfType<JsonObject>().GroupBy(o => Str(o, "type") ?? ""))
            {
                var fields = new SortedDictionary<string, Dictionary<string, object>>();
                var styleFields = new SortedDictionary<string, string>();
                foreach (JsonObject o in group)
                {
                    foreach (var (k, v) in o)
                    {
                        if (BaseFields.Contains(k)) continue;
                        if (!fields.TryGetValue(k, out var f)) fields[k] = f = new() { ["kind"] = "color", ["values"] = new SortedSet<string>() };
                        var values = (SortedSet<string>)f["values"];
                        if (v is JsonArray arr) { f["kind"] = "list"; foreach (JsonNode x in arr) if (x is JsonValue xv && xv.TryGetValue(out string xs)) values.Add(xs); }
                        else if (v is JsonValue jv && jv.TryGetValue(out string str))
                        {
                            if (str != "") values.Add(str);
                            if ((string)f["kind"] == "color" && str != "" && !(str.StartsWith('#') && str.Length is 7 or 9)) f["kind"] = "word";
                        }
                        else f["kind"] = "word";
                    }
                    if (styles.TryGetValue(Str(o, "id") ?? "", out JsonObject st))
                        foreach (var (k, v) in st)
                            if (k != "id") styleFields[k] = v is JsonArray ? "list" : v is JsonValue bv && bv.TryGetValue(out bool _) ? "bool" : v is JsonValue nv && nv.TryGetValue(out double _) ? "number" : "text";
                }
                types[group.Key] = new
                {
                    slot = Str(group.First(), "slot") ?? "",
                    slots = group.Select(o => Str(o, "slot") ?? "").Distinct().OrderBy(x => x),
                    count = group.Count(),
                    fields = fields.ToDictionary(f => f.Key, f => new { kind = (string)f.Value["kind"], values = ((SortedSet<string>)f.Value["values"]).Take(40) }),
                    style = styleFields,
                };
            }
            return Results.Ok(new { types, packs = econ.Items.Values.Where(i => i.IsPack).Select(i => i.id), events = econ.Events.Keys });
        });

        g.MapGet("/catalog/items/{id}", async (Economy econ, string id) =>
        {
            (JsonObject cat, _) = await ReadBoth(econ);
            int at = IndexOf(cat["items"]!.AsArray(), id);
            if (at < 0) return Results.NotFound();
            econ.Items.TryGetValue(id, out CatalogItem it);
            return Results.Ok(new { item = cat["items"]![at], style = StyleOf(cat, id), chalk = it?.chalk ?? 0, gold = it?.gold ?? 0 });
        });

        g.MapGet("/catalog/bundles/{id}", async (Economy econ, string id) =>
        {
            (JsonObject cat, _) = await ReadBoth(econ);
            int at = IndexOf(cat["bundles"]!.AsArray(), id);
            if (at < 0) return Results.NotFound();
            econ.Bundles.TryGetValue(id, out Bundle b);
            return Results.Ok(new { bundle = cat["bundles"]![at], style = StyleOf(cat, id), gold = b?.priceGold ?? 0, list = b?.listGold ?? 0, usd = b?.priceUsd ?? 0 });
        });

        g.MapPut("/catalog/items/{id}", async (Economy econ, Progression prog, Lobby lobby, string id, EditItemBody body) =>
        {
            if (!Economy.GoodId(id)) return Bad("id: a-z, 0-9, _ (3–60)");
            if (body?.item == null) return Bad("item");
            JsonObject item = body.item.DeepClone().AsObject();
            item["id"] = id;
            string type = Str(item, "type"), name = Str(item, "name");
            if (string.IsNullOrWhiteSpace(type) || item["slot"] == null) return Bad("type, slot");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 60) return Bad("name");
            if (!Rarities.Contains(Str(item, "rarity"))) return Bad("rarity");
            if (body.chalk < 0 || body.gold < 0 || (body.chalk > 0 && body.gold > 0) || body.chalk > 10_000_000 || body.gold > 1_000_000)
                return Bad("one price: chalk or gold (0 = not sold)");
            foreach (string list in new[] { "tags", "requires" }) item[list] ??= new JsonArray();

            (JsonObject cat, JsonObject eco) = await ReadBoth(econ);
            JsonArray items = cat["items"]!.AsArray();
            int at = IndexOf(items, id);
            if (at >= 0) items[at] = item; else items.Add(item);
            PutStyle(cat, id, body.style);

            JsonObject prices = eco["prices"]!.AsObject();
            bool priceless = Bool(item, "free") || Bool(item, "isDefault");
            if (priceless || (body.chalk == 0 && body.gold == 0)) prices.Remove(id);
            else prices[id] = body.chalk > 0 ? new JsonObject { ["chalk"] = body.chalk } : new JsonObject { ["gold"] = body.gold };

            string error = await SaveBoth(econ, prog, lobby, cat, eco);
            return error == null ? Results.Ok(new { ok = true, created = at < 0 }) : Bad(error);
        });

        g.MapPost("/catalog/items/{id}/hidden", async (Economy econ, Progression prog, Lobby lobby, string id, HiddenBody body) =>
        {
            if (!econ.Items.TryGetValue(id, out CatalogItem it)) return Results.NotFound();
            if (it.isDefault || it.free) return Bad("default_item");
            string error = await EditConfig(econ, prog, lobby, "catalog", root =>
            {
                JsonArray items = root["items"]!.AsArray();
                items[IndexOf(items, id)]!["hidden"] = body?.hidden ?? true;
            });
            return error == null ? Results.Ok(new { ok = true }) : Bad(error);
        });

        g.MapDelete("/catalog/items/{id}", async (Db db, Economy econ, Progression prog, Lobby lobby, string id) =>
        {
            if (!econ.Items.TryGetValue(id, out CatalogItem it)) return Results.NotFound();
            // an item someone has, or that something else points at, can only be hidden
            if (it.isDefault || econ.DefaultEmotes.Contains(id)) return Bad("default_item");
            if (await CountOf(db, "SELECT count(*) FROM inventory WHERE item_id = @id", id) > 0 || await CountOf(db, "SELECT coalesce(sum(sold), 0) FROM editions WHERE item_id = @id", id) > 0)
                return Bad("owned: hide it instead");
            string user = econ.Bundles.Values.FirstOrDefault(b => b.items.Contains(id))?.id
                ?? econ.Items.Values.FirstOrDefault(o => o.pack == id || o.requires.Contains(id))?.id;
            if (user != null) return Bad("used by " + user);

            (JsonObject cat, JsonObject eco) = await ReadBoth(econ);
            cat["items"]!.AsArray().RemoveAt(IndexOf(cat["items"]!.AsArray(), id));
            PutStyle(cat, id, new JsonObject());
            eco["prices"]!.AsObject().Remove(id);
            string error = await SaveBoth(econ, prog, lobby, cat, eco);
            return error == null ? Results.Ok(new { ok = true }) : Bad(error);
        });

        g.MapPut("/catalog/bundles/{id}", async (Economy econ, Progression prog, Lobby lobby, string id, BundleBody body) =>
        {
            if (!Economy.GoodId(id)) return Bad("id: a-z, 0-9, _ (3–60)");
            if (body?.bundle == null) return Bad("bundle");
            JsonObject b = body.bundle.DeepClone().AsObject();
            b["id"] = id;
            if (string.IsNullOrWhiteSpace(Str(b, "name"))) return Bad("name");
            if (!Rarities.Contains(Str(b, "rarity"))) return Bad("rarity");
            if (!Availabilities.Contains(Str(b, "availability"))) return Bad("availability");
            if (b["items"] is not JsonArray contents || contents.Count < 2) return Bad("a bundle holds at least two items");
            if (body.gold < 0 || body.list < 0 || body.gold > 1_000_000 || body.usd < 0 || body.usd > 1000) return Bad("price");
            foreach (string f in new[] { "event", "follows", "product" }) b[f] ??= "";

            (JsonObject cat, JsonObject eco) = await ReadBoth(econ);
            JsonArray bundles = cat["bundles"]!.AsArray();
            int at = IndexOf(bundles, id);
            if (at >= 0) bundles[at] = b; else bundles.Add(b);
            PutStyle(cat, id, body.style);
            var price = new JsonObject();
            if (body.usd > 0) price["usd"] = body.usd;
            else { price["gold"] = body.gold; price["list"] = Math.Max(body.list, body.gold); }
            eco["bundlePrices"]![id] = price;

            string error = await SaveBoth(econ, prog, lobby, cat, eco);
            return error == null ? Results.Ok(new { ok = true, created = at < 0 }) : Bad(error);
        });

        g.MapPost("/catalog/bundles/{id}/hidden", async (Economy econ, Progression prog, Lobby lobby, string id, HiddenBody body) =>
        {
            if (!econ.Bundles.ContainsKey(id)) return Results.NotFound();
            string error = await EditConfig(econ, prog, lobby, "catalog", root =>
            {
                JsonArray bundles = root["bundles"]!.AsArray();
                bundles[IndexOf(bundles, id)]!["hidden"] = body?.hidden ?? true;
            });
            return error == null ? Results.Ok(new { ok = true }) : Bad(error);
        });

        g.MapDelete("/catalog/bundles/{id}", async (Db db, Economy econ, Progression prog, Lobby lobby, string id) =>
        {
            if (!econ.Bundles.TryGetValue(id, out Bundle b)) return Results.NotFound();
            if (!string.IsNullOrEmpty(b.product) || await CountOf(db, "SELECT coalesce(sum(sold), 0) FROM editions WHERE item_id = @id", id) > 0)
                return Bad("sold: hide it instead");
            (JsonObject cat, JsonObject eco) = await ReadBoth(econ);
            cat["bundles"]!.AsArray().RemoveAt(IndexOf(cat["bundles"]!.AsArray(), id));
            PutStyle(cat, id, new JsonObject());
            eco["bundlePrices"]!.AsObject().Remove(id);
            string error = await SaveBoth(econ, prog, lobby, cat, eco);
            return error == null ? Results.Ok(new { ok = true }) : Bad(error);
        });
    }

    private static JsonNode StyleOf(JsonObject cat, string id)
    {
        JsonArray styles = cat["styles"] as JsonArray ?? new JsonArray();
        int at = IndexOf(styles, id);
        return at >= 0 ? styles[at] : new JsonObject();
    }

    private static IResult Bad(string error) => Results.BadRequest(new { error });

    private static string Str(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out string s) ? s : null;

    private static bool Bool(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out bool b) && b;

    private static int IndexOf(JsonArray list, string id)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] is JsonObject o && Str(o, "id") == id) return i;
        return -1;
    }

    /// <summary>style null: left as it is; an object with nothing but the id (or empty): removed; otherwise replaced.</summary>
    private static void PutStyle(JsonObject cat, string id, JsonObject style)
    {
        if (style == null) return;
        JsonArray styles = cat["styles"] as JsonArray;
        if (styles == null) cat["styles"] = styles = new JsonArray();
        int at = IndexOf(styles, id);
        JsonObject s = style.DeepClone().AsObject();
        s.Remove("id");
        if (s.Count == 0) { if (at >= 0) styles.RemoveAt(at); return; }
        var withId = new JsonObject { ["id"] = id };
        foreach (var (k, v) in s) withId[k] = v?.DeepClone();
        if (at >= 0) styles[at] = withId; else styles.Add(withId);
    }

    private static async Task<(JsonObject, JsonObject)> ReadBoth(Economy econ) =>
        (JsonNode.Parse(await File.ReadAllTextAsync(ConfigPath(econ, "catalog")))!.AsObject(),
         JsonNode.Parse(await File.ReadAllTextAsync(ConfigPath(econ, "economy")))!.AsObject());

    private static Task<string> SaveBoth(Economy econ, Progression prog, Lobby lobby, JsonObject cat, JsonObject eco) =>
        SaveConfigs(econ, prog, lobby, new Dictionary<string, string>
        {
            ["catalog"] = cat.ToJsonString(Pretty) + "\n",
            ["economy"] = eco.ToJsonString(Pretty) + "\n",
        });

    private static async Task<long> CountOf(Db db, string sql, string id)
    {
        await using var c = await db.Open();
        await using var cmd = new NpgsqlCommand(sql, c);
        cmd.Parameters.AddWithValue("id", id);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }
}
