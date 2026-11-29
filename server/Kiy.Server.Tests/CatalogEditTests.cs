using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

/// <summary>The admin panel makes, changes, hides and removes cosmetics and bundles (AdminCatalog.cs).</summary>
public class CatalogEditTests
{
    private static string ConfigCopy()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kiy-cat-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        foreach (string n in new[] { "economy", "catalog", "progression" }) File.Copy(Path.Combine(Economy.FindConfigDir(), n + ".json"), Path.Combine(dir, n + ".json"));
        return dir;
    }

    private static async Task<string> Error(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        using JsonDocument d = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return d.RootElement.GetProperty("error").GetString();
    }

    private static object NewCue(string name) => new
    {
        type = "cue", slot = "cue", name, nameEn = "Test Cue", nameRu = "Тестовый кий", nameTr = "Test Istaka", rarity = "epic",
        acquisition = "shop", isDefault = false, free = false, earnOnly = false, bundleOnly = false, pack = "", limited = 0, numbered = false,
        tags = Array.Empty<string>(), requires = Array.Empty<string>(),
        forearm = "#112233", wrap = "#000000", butt = "#223344", accent = "#FFFFFF", shaft = "maple", joint = "gold", pattern = "", glow = "",
    };

    [Fact]
    public async Task A_new_item_is_made_priced_sold_hidden_and_only_unowned_items_are_removed()
    {
        string dir = ConfigCopy();
        try
        {
            using var host = new TestHost(configDir: dir);
            var (c, _) = await host.Ready("ce-a", "Cahid");
            await using var _c = c;
            HttpClient admin = host.Admin();
            Economy econ = host.Get<Economy>();

            // the form's schema knows the cue's colours and the words already in use
            using (JsonDocument schema = JsonDocument.Parse(await admin.GetStringAsync("/admin/catalog/schema")))
            {
                JsonElement cue = schema.RootElement.GetProperty("types").GetProperty("cue");
                Assert.Equal("cue", cue.GetProperty("slot").GetString());
                Assert.Equal("color", cue.GetProperty("fields").GetProperty("forearm").GetProperty("kind").GetString());
                Assert.Equal("word", cue.GetProperty("fields").GetProperty("shaft").GetProperty("kind").GetString());
                Assert.Contains(cue.GetProperty("fields").GetProperty("joint").GetProperty("values").EnumerateArray(), v => v.GetString() == "gold");
                Assert.True(schema.RootElement.GetProperty("types").GetProperty("avatar_frame").GetProperty("style").TryGetProperty("ring", out _));
            }

            // made with a price and a card text: in the files, in the running server, and sent to the phone online
            var made = await admin.PutAsJsonAsync("/admin/catalog/items/cue_test_new", new { item = NewCue("Test kiyi"), style = new { desc = "Sınaq kiyi" }, chalk = 0, gold = 120 });
            Assert.Equal(HttpStatusCode.OK, made.StatusCode);
            Assert.Equal(120, econ.Items["cue_test_new"].gold);
            Assert.Equal("Тестовый кий", econ.Items["cue_test_new"].nameRu);
            Msg cat = await c.Expect("catalog");
            Assert.Contains("cue_test_new", cat.data);
            Assert.Contains("Sınaq kiyi", cat.data);
            Assert.Equal(econ.CatalogHash, cat.code);
            using (JsonDocument one = JsonDocument.Parse(await admin.GetStringAsync("/admin/catalog/items/cue_test_new")))
            {
                Assert.Equal("#112233", one.RootElement.GetProperty("item").GetProperty("forearm").GetString());
                Assert.Equal("Sınaq kiyi", one.RootElement.GetProperty("style").GetProperty("desc").GetString());
                Assert.Equal(120, one.RootElement.GetProperty("gold").GetInt32());
            }

            // changed: the name and the price follow, the card text stays when no style is sent
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/catalog/items/cue_test_new", new { item = NewCue("Test kiyi 2"), chalk = 900, gold = 0 })).StatusCode);
            Assert.Equal("Test kiyi 2", econ.Items["cue_test_new"].name);
            Assert.Equal(900, econ.Items["cue_test_new"].chalk);
            Assert.Contains("Sınaq kiyi", econ.CatalogJson);

            // bad input changes nothing
            Assert.StartsWith("id", await Error(await admin.PutAsJsonAsync("/admin/catalog/items/Bad-Id", new { item = NewCue("x"), chalk = 0, gold = 0 })));
            Assert.Equal("rarity", await Error(await admin.PutAsJsonAsync("/admin/catalog/items/cue_test_x", new { item = new { type = "cue", slot = "cue", name = "x", rarity = "ultra" }, chalk = 0, gold = 0 })));
            Assert.False(string.IsNullOrEmpty(await Error(await admin.PutAsJsonAsync("/admin/catalog/items/cue_test_x", new { item = new { type = "cue", slot = "nowhere", name = "x", rarity = "rare" }, chalk = 0, gold = 0 }))));
            Assert.False(econ.Items.ContainsKey("cue_test_x"));

            // bought, then hidden: the owner keeps it, nobody else can buy it
            await host.Get<Wallet>().Credit("ce-a", "chalk", 900, "test", "test:ce");
            await c.Send(new Msg { t = "buy", code = "cue_test_new", key = "k1" });
            Assert.Equal("cue_test_new", (await c.Expect("purchased", "error")).code);
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/admin/catalog/items/cue_test_new/hidden", new { hidden = true })).StatusCode);
            Assert.True(econ.Items["cue_test_new"].hidden);
            var (b, _) = await host.Ready("ce-b", "Bəhruz");
            await using var _b = b;
            await host.Get<Wallet>().Credit("ce-b", "chalk", 900, "test", "test:ce-b");
            await b.Send(new Msg { t = "buy", code = "cue_test_new", key = "k2" });
            Assert.Equal("not_for_sale", (await b.Expect("purchased", "error")).error);

            // an owned item cannot be removed; a fresh one can, with its price and style
            Assert.StartsWith("owned", await Error(await admin.DeleteAsync("/admin/catalog/items/cue_test_new")));
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/catalog/items/cue_test_gone", new { item = NewCue("Silinən"), style = new { desc = "gedəcək" }, chalk = 50, gold = 0 })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync("/admin/catalog/items/cue_test_gone")).StatusCode);
            Assert.False(econ.Items.ContainsKey("cue_test_gone"));
            Assert.DoesNotContain("cue_test_gone", await File.ReadAllTextAsync(Path.Combine(dir, "economy.json")));
            Assert.DoesNotContain("gedəcək", econ.CatalogJson);
            // a default and an item a bundle holds stay
            Assert.Equal("default_item", await Error(await admin.DeleteAsync("/admin/catalog/items/" + econ.DefaultFor("cue"))));
            string inBundle = econ.Bundles.Values.First().items[0];
            Assert.StartsWith("used by", await Error(await admin.DeleteAsync("/admin/catalog/items/" + inBundle)));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task A_bundle_is_made_priced_hidden_and_removed()
    {
        string dir = ConfigCopy();
        try
        {
            using var host = new TestHost(configDir: dir);
            HttpClient admin = host.Admin();
            Economy econ = host.Get<Economy>();
            string[] two = econ.Items.Values.Where(i => i.gold > 0 && !i.earnOnly).Take(2).Select(i => i.id).ToArray();
            object Bundle(string name) => new { name, nameEn = "Test", rarity = "epic", availability = "permanent", items = two, gold = 50, limited = 0 };

            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/catalog/bundles/bundle_test", new { bundle = Bundle("Sınaq dəsti"), gold = 400, list = 600 })).StatusCode);
            Assert.Equal(400, econ.Bundles["bundle_test"].priceGold);
            Assert.Equal(600, econ.Bundles["bundle_test"].listGold);
            using (JsonDocument one = JsonDocument.Parse(await admin.GetStringAsync("/admin/catalog/bundles/bundle_test")))
                Assert.Equal("Sınaq dəsti", one.RootElement.GetProperty("bundle").GetProperty("name").GetString());
            Assert.Equal("a bundle holds at least two items", await Error(await admin.PutAsJsonAsync("/admin/catalog/bundles/bundle_one",
                new { bundle = new { name = "x", rarity = "epic", availability = "permanent", items = two.Take(1) }, gold = 1, list = 1 })));

            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/admin/catalog/bundles/bundle_test/hidden", new { hidden = true })).StatusCode);
            Assert.True(econ.Bundles["bundle_test"].hidden);
            Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync("/admin/catalog/bundles/bundle_test")).StatusCode);
            Assert.False(econ.Bundles.ContainsKey("bundle_test"));
            Assert.DoesNotContain("bundle_test", await File.ReadAllTextAsync(Path.Combine(dir, "economy.json")));
        }
        finally { Directory.Delete(dir, true); }
    }
}
