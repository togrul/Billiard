using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kiy.Server;

/// <summary>One cosmetic as catalog.json describes it; chalk/gold are filled from economy.json "prices" (0 = not priced in it).</summary>
public sealed class CatalogItem
{
    public string id { get; set; }
    public string type { get; set; }
    public string slot { get; set; }              // "emote" fits emote1..4, "aura" the collection aura, "" for emote_pack
    public string name { get; set; }
    public string nameEn { get; set; }
    public string nameRu { get; set; }
    public string nameTr { get; set; }
    public string rarity { get; set; }
    public string acquisition { get; set; }
    public bool hidden { get; set; }              // taken off the shop by the admin panel; owners keep and wear it
    public bool isDefault { get; set; }
    public bool free { get; set; }                // owned by everyone, never stored
    public bool earnOnly { get; set; }
    public bool bundleOnly { get; set; }
    public string pack { get; set; } = "";        // only sold through this pack item
    public int limited { get; set; }              // total copies (0 = unlimited)
    public bool numbered { get; set; }            // each copy carries its serial
    public List<string> tags { get; set; } = new();
    public List<string> requires { get; set; } = new();   // collection aura: granted once all of these are owned
    [JsonIgnore] public int chalk { get; set; }
    [JsonIgnore] public int gold { get; set; }

    [JsonIgnore] public bool IsPack => type == "emote_pack";
    [JsonIgnore] public bool IsAura => requires.Count > 0;
}

public sealed class Bundle
{
    public string id { get; set; }
    public string name { get; set; }
    public string nameEn { get; set; }
    public string nameRu { get; set; }
    public string nameTr { get; set; }
    public string rarity { get; set; }
    public bool hidden { get; set; }              // taken off the shop by the admin panel
    public List<string> items { get; set; } = new();
    public int gold { get; set; }                 // extra gold that comes with it
    public string availability { get; set; } = "permanent";   // permanent | limited | event | once_per_account
    [JsonPropertyName("event")] public string Event { get; set; } = "";
    public int limited { get; set; }              // the bundle's own total (availability "limited")
    public string follows { get; set; } = "";     // a numbered item whose stock the bundle shares
    public string product { get; set; } = "";     // store SKU when it is sold for real money
    [JsonIgnore] public int priceGold { get; set; }
    [JsonIgnore] public int listGold { get; set; }
    [JsonIgnore] public decimal priceUsd { get; set; }
}

/// <summary>
/// One entry of the LiveOps calendar (economy.json "events"): when it runs and, optionally, for whom (countries) and
/// what it switches on (event quests, the daily cup's game and hour). Its shop is the bundles whose "event" is its id.
/// See <see cref="LiveOps"/> and docs/LIVEOPS_CALENDAR.md.
/// </summary>
public sealed class EventWindow
{
    public DateTimeOffset from { get; set; }
    public DateTimeOffset to { get; set; }
    public string name { get; set; }
    public string nameEn { get; set; }
    public string nameRu { get; set; }
    public string nameTr { get; set; }
    /// <summary>ISO 3166 alpha-2 codes ("AZ", "TR"); null or empty = everyone.</summary>
    public List<string> countries { get; set; }
    public string theme { get; set; }
    /// <summary>"festive", "calm" or "quiet" (Ramadan, days of mourning: nothing festive may run beside it for its countries).</summary>
    public string tone { get; set; }
    /// <summary>Daily quests added on each day of the event (rewards: chalk and XP, like the quest pool).</summary>
    public List<QuestDef> quests { get; set; }
    /// <summary>The daily cup's game on the event's days ("8ball", "9ball", "pyramid", "snooker"); global events only.</summary>
    public string cupGame { get; set; }
    /// <summary>The daily cup's start (Baku time) on the event's days, e.g. after iftar; global events only.</summary>
    public int? cupHour { get; set; }
    public int? cupMinute { get; set; }
    /// <summary>"Günün zərbəsi" on the event's days (global events only): a themed title, table and ball set; optional.</summary>
    public EventPuzzle puzzle { get; set; }

    [JsonIgnore] public bool Global => countries == null || countries.Count == 0;
}

/// <summary>
/// An event's dress for the daily puzzles: a title in four languages (empty = the event's name), and the catalog ids of a
/// table and a ball set the puzzle screen shows instead of the player's own. The layout itself never changes (it comes from
/// the day and the game alone, Kiy.Core.DailyPuzzle), so an event cannot make anyone's puzzle easier or harder.
/// </summary>
public sealed class EventPuzzle
{
    public string title { get; set; }
    public string titleEn { get; set; }
    public string titleRu { get; set; }
    public string titleTr { get; set; }
    public string table { get; set; }
    public string balls { get; set; }
}

public sealed class GoldPack
{
    public string product { get; set; }
    public int gold { get; set; }
    public decimal priceUsd { get; set; }
}

public sealed class Rewards
{
    public int rankedWin { get; set; }
    public int rankedLoss { get; set; }
    public int practiceWin { get; set; }
    public int practiceLoss { get; set; }
    public int friendGame { get; set; }
    public int firstWinOfDay { get; set; }
    public int tutorial { get; set; }        // once per account, for finishing the tutorial
}

public sealed class StartingBalance
{
    public int chalk { get; set; }
    public int gold { get; set; }
}

/// <summary>shared/config/economy.json and catalog.json: the only place prices and rewards come from.</summary>
public sealed class Economy
{
    /// <summary>Everything a player can wear, in the order the loadout is sent.</summary>
    public static readonly string[] Slots =
    {
        "cue", "table", "balls", "pocket", "trail", "aim", "victory", "frame", "nameplate",
        "room_wall", "room_light", "room_floor", "room_shelf", "emote1", "emote2", "emote3", "emote4", "aura", "avatar",
        "room_shelf2", "vip",   // VIP only (Vip.cs): the extra showcase shelf, and the badge the server adds while the subscription runs
    };
    /// <summary>Slots that always show something: each has exactly one default item.</summary>
    public static readonly string[] DefaultedSlots = { "cue", "table", "balls", "aim", "frame", "nameplate", "room_wall", "avatar" };
    public static readonly string[] EmoteSlots = { "emote1", "emote2", "emote3", "emote4" };

    public StartingBalance StartingBalance { get; private set; }
    public Rewards Rewards { get; private set; }
    public IReadOnlyList<GoldPack> GoldPacks { get; private set; }
    /// <summary>The first gold pack an account buys gives this many times its gold (1 = no bonus).</summary>
    public int FirstPurchaseMultiplier { get; private set; } = 1;
    public IReadOnlyDictionary<string, CatalogItem> Items { get; private set; }
    public IReadOnlyDictionary<string, Bundle> Bundles { get; private set; }
    public IReadOnlyDictionary<string, EventWindow> Events { get; private set; }
    public IReadOnlyList<string> DefaultEmotes { get; private set; }
    public string CatalogJson { get; private set; }
    /// <summary>economy.json "vip": the subscription's product, daily gold, badge and monthly items (null = no VIP).</summary>
    public VipConfig Vip { get; private set; }

    /// <summary>The leagues by rating (economy.json "leagues"), lowest first: id, name, from.</summary>
    public IReadOnlyList<League> Leagues { get; private set; } = Array.Empty<League>();

    /// <summary>The league a rating is in (the highest whose "from" it reaches).</summary>
    public League LeagueOf(int rating) => Leagues.LastOrDefault(l => rating >= l.from) ?? Leagues.FirstOrDefault();

    /// <summary>The catalog text's fingerprint (SHA-256 of its UTF-8 bytes, 16 hex digits), as the phone computes it.</summary>
    public string CatalogHash => _catalogHash ??= Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(CatalogJson ?? "")))[..16].ToLowerInvariant();
    private string _catalogHash;
    /// <summary>The folder the config was read from (the admin panel edits the files there).</summary>
    public string Dir { get; private set; }

    public Economy(IConfiguration config) : this(config["Economy:Dir"] ?? FindConfigDir(), true) { }

    private Economy(string dir, bool _) { Load(dir); }

    /// <summary>Reads (and validates) a config folder without touching the running one: throws when it is broken.</summary>
    public static Economy FromDir(string dir) => new(dir, true);

    /// <summary>The admin panel saved a config file: the running server switches to it (it was validated with <see cref="FromDir"/>).</summary>
    public void Reload()
    {
        Economy fresh = FromDir(Dir);
        StartingBalance = fresh.StartingBalance; Rewards = fresh.Rewards; GoldPacks = fresh.GoldPacks;
        FirstPurchaseMultiplier = fresh.FirstPurchaseMultiplier; Items = fresh.Items; Bundles = fresh.Bundles;
        Events = fresh.Events; DefaultEmotes = fresh.DefaultEmotes; CatalogJson = fresh.CatalogJson; _catalogHash = null;
        Leagues = fresh.Leagues;
        Vip = fresh.Vip;
    }

    private void Load(string dir)
    {
        Dir = dir;
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = false };
        CatalogJson = File.ReadAllText(Path.Combine(dir, "catalog.json"));
        using (var cat = JsonDocument.Parse(CatalogJson))
        {
            Items = cat.RootElement.GetProperty("items").Deserialize<List<CatalogItem>>(opts).ToDictionary(i => i.id);
            Bundles = cat.RootElement.GetProperty("bundles").Deserialize<List<Bundle>>(opts).ToDictionary(b => b.id);
            DefaultEmotes = cat.RootElement.GetProperty("defaultEmotes").Deserialize<List<string>>(opts);
            // "styles": what only the designer's CSS knew (nameplate font, emote colours, frame ring, card texts), per item or bundle
            if (cat.RootElement.TryGetProperty("styles", out JsonElement styles))
                foreach (JsonElement st in styles.EnumerateArray())
                {
                    string sid = st.GetProperty("id").GetString();
                    if (!Items.ContainsKey(sid) && !Bundles.ContainsKey(sid)) throw new InvalidOperationException("catalog: style for unknown " + sid);
                }
        }
        using (var econ = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "economy.json"))))
        {
            JsonElement root = econ.RootElement;
            StartingBalance = root.GetProperty("startingBalance").Deserialize<StartingBalance>(opts);
            Rewards = root.GetProperty("rewards").Deserialize<Rewards>(opts);
            GoldPacks = root.GetProperty("goldPacks").Deserialize<List<GoldPack>>(opts);
            if (root.TryGetProperty("leagues", out JsonElement leagues))
                Leagues = leagues.Deserialize<List<League>>(opts).OrderBy(l => l.from).ToList();
            if (root.TryGetProperty("firstPurchaseMultiplier", out JsonElement fm)) FirstPurchaseMultiplier = Math.Max(1, fm.GetInt32());
            foreach (JsonProperty price in root.GetProperty("prices").EnumerateObject())
            {
                if (!Items.TryGetValue(price.Name, out CatalogItem item)) throw new InvalidOperationException("economy: price for unknown item " + price.Name);
                item.chalk = Int(price.Value, "chalk"); item.gold = Int(price.Value, "gold");
            }
            foreach (JsonProperty price in root.GetProperty("bundlePrices").EnumerateObject())
            {
                if (!Bundles.TryGetValue(price.Name, out Bundle b)) throw new InvalidOperationException("economy: price for unknown bundle " + price.Name);
                b.priceGold = Int(price.Value, "gold"); b.listGold = Int(price.Value, "list");
                if (price.Value.TryGetProperty("usd", out JsonElement usd)) b.priceUsd = usd.GetDecimal();
            }
            var events = new Dictionary<string, EventWindow>();
            if (root.TryGetProperty("events", out JsonElement ev))
                foreach (JsonProperty e in ev.EnumerateObject())
                {
                    EventWindow w = e.Value.Deserialize<EventWindow>(opts);
                    w.from = DateTimeOffset.Parse(e.Value.GetProperty("from").GetString(), CultureInfo.InvariantCulture);
                    w.to = DateTimeOffset.Parse(e.Value.GetProperty("to").GetString(), CultureInfo.InvariantCulture);
                    events[e.Name] = w;
                }
            Events = events;
            if (root.TryGetProperty("vip", out JsonElement vip)) Vip = vip.Deserialize<VipConfig>(opts);
        }
        Validate();
        Vip?.Validate(this);
    }

    /// <summary>Item and bundle ids: lower-case latin letters, digits and "_", 3–60 long (they are file names of the art too).</summary>
    public static bool GoodId(string id) => id != null && id.Length is >= 3 and <= 60 && id.All(ch => ch is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');

    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : 0;

    /// <summary>A broken config must stop the server at start, not surface as a strange purchase later.</summary>
    private void Validate()
    {
        foreach (string slot in DefaultedSlots)
            if (Items.Values.Count(i => i.slot == slot && i.isDefault) != 1) throw new InvalidOperationException("catalog: exactly one default per slot (" + slot + ")");
        foreach (CatalogItem i in Items.Values)
        {
            if (!GoodId(i.id)) throw new InvalidOperationException("catalog: bad item id " + i.id);
            if (!i.IsPack && !Fits(i, i.slot == "emote" ? "emote1" : i.slot)) throw new InvalidOperationException("catalog: unknown slot " + i.slot + " of " + i.id);
            if (i.chalk > 0 && i.gold > 0) throw new InvalidOperationException("catalog: two prices for " + i.id);
            if (!string.IsNullOrEmpty(i.pack) && !(Items.TryGetValue(i.pack, out CatalogItem p) && p.IsPack)) throw new InvalidOperationException("catalog: unknown pack of " + i.id);
            foreach (string r in i.requires) if (!Items.ContainsKey(r)) throw new InvalidOperationException("catalog: " + i.id + " requires unknown " + r);
        }
        foreach (string e in DefaultEmotes)
            if (!(Items.TryGetValue(e, out CatalogItem it) && it.slot == "emote" && it.free)) throw new InvalidOperationException("catalog: default emote " + e + " is not a free emote");
        foreach (Bundle b in Bundles.Values)
        {
            if (!GoodId(b.id)) throw new InvalidOperationException("catalog: bad bundle id " + b.id);
            foreach (string id in b.items)
                if (!Items.TryGetValue(id, out CatalogItem it) || it.earnOnly) throw new InvalidOperationException("catalog: bundle " + b.id + " holds " + id);
            if (b.availability == "event" && !Events.ContainsKey(b.Event)) throw new InvalidOperationException("catalog: bundle " + b.id + " has no event window");
            if (!string.IsNullOrEmpty(b.follows) && !(Items.TryGetValue(b.follows, out CatalogItem f) && f.limited > 0)) throw new InvalidOperationException("catalog: bundle " + b.id + " follows an unlimited item");
        }
        LiveOps.Validate(this);
    }

    /// <summary>
    /// Checked when the admin panel saves (not at start, so an old file never stops the server): what loads fine but
    /// would sell or rank wrongly. Two gold packs with one store product would pay the first one's gold for both; a league
    /// ladder that does not start at 0 or repeats a rating leaves players in no league. Throws with the first problem.
    /// </summary>
    public void CheckForAdmin()
    {
        void Fail(string what) => throw new InvalidOperationException("economy: " + what);
        if (StartingBalance.chalk < 0 || StartingBalance.gold < 0) Fail("starting balance below 0");
        if (new[] { Rewards.rankedWin, Rewards.rankedLoss, Rewards.practiceWin, Rewards.practiceLoss, Rewards.friendGame, Rewards.firstWinOfDay, Rewards.tutorial }.Any(v => v < 0))
            Fail("match reward below 0");
        if (GoldPacks.Count == 0) Fail("at least one gold pack");
        foreach (GoldPack p in GoldPacks)
            if (string.IsNullOrWhiteSpace(p.product) || p.gold < 1 || p.priceUsd <= 0) Fail("gold pack needs a product, gold >= 1 and a price");
        if (GoldPacks.Select(p => p.product).Distinct().Count() != GoldPacks.Count) Fail("two gold packs with one product");
        if (Leagues.Count == 0 || Leagues[0].from != 0) Fail("the lowest league must start at rating 0");
        if (Leagues.Select(l => l.from).Distinct().Count() != Leagues.Count) Fail("two leagues start at one rating");
        if (Leagues.Any(l => string.IsNullOrWhiteSpace(l.id)) || Leagues.Select(l => l.id).Distinct().Count() != Leagues.Count) Fail("league ids must be set and different");
        string calendar = LiveOps.CheckCalendar(this).FirstOrDefault();
        if (calendar != null) Fail(calendar);
    }

    /// <summary>
    /// The prices now in force, shaped like economy.json "prices" / "bundlePrices": the phone shows these instead of the
    /// copy built into the app, so a price changed in the admin panel shows at once.
    /// </summary>
    public string PricesJson()
    {
        var prices = Items.Values.Where(i => i.chalk > 0 || i.gold > 0)
            .ToDictionary(i => i.id, i => i.chalk > 0 ? new Dictionary<string, object> { ["chalk"] = i.chalk } : new Dictionary<string, object> { ["gold"] = i.gold });
        var bundles = Bundles.Values.Where(b => b.priceGold > 0 || b.priceUsd > 0)
            .ToDictionary(b => b.id, b => new Dictionary<string, object> { ["gold"] = b.priceGold, ["list"] = b.listGold, ["usd"] = b.priceUsd });
        return JsonSerializer.Serialize(new Dictionary<string, object> { ["prices"] = prices, ["bundlePrices"] = bundles });
    }

    public string DefaultFor(string slot) => Items.Values.First(i => i.slot == slot && i.isDefault).id;

    public GoldPack Pack(string product) => GoldPacks.FirstOrDefault(p => p.product == product);

    /// <summary>The bundle sold as this store product (the starter bundle), or null.</summary>
    public Bundle BundleForProduct(string product) =>
        string.IsNullOrEmpty(product) ? null : Bundles.Values.FirstOrDefault(b => b.product == product);

    /// <summary>The items an emote pack gives.</summary>
    public IEnumerable<CatalogItem> PackItems(string packId) => Items.Values.Where(i => i.pack == packId);

    /// <summary>Whether the item can be worn in this slot.</summary>
    public static bool Fits(CatalogItem item, string slot) =>
        item.slot == "emote" ? EmoteSlots.Contains(slot) : (item.slot == slot && Slots.Contains(slot)) || (slot == "room_shelf2" && item.slot == "room_shelf");

    /// <summary>Slots that may be left empty (everything that has no default item).</summary>
    public static bool Clearable(string slot) => Slots.Contains(slot) && !DefaultedSlots.Contains(slot);

    /// <summary>
    /// What a player wears, as "slot=item" in <see cref="Slots"/> order: their equipped rows (an empty item = cleared on purpose),
    /// else the default item, else the default emotes. Rows naming an unknown or misfitting item are ignored.
    /// </summary>
    public string[] Loadout(IReadOnlyDictionary<string, string> rows)
    {
        var list = new List<string>(Slots.Length);
        foreach (string slot in Slots)
        {
            string item = null;
            if (rows != null && rows.TryGetValue(slot, out string row) && (row == "" || (Items.TryGetValue(row, out CatalogItem it) && Fits(it, slot)))) item = row;
            else if (DefaultedSlots.Contains(slot)) item = DefaultFor(slot);
            else if (Array.IndexOf(EmoteSlots, slot) is int e and >= 0 && e < DefaultEmotes.Count) item = DefaultEmotes[e];
            if (!string.IsNullOrEmpty(item)) list.Add(slot + "=" + item);
        }
        return list.ToArray();
    }

    /// <summary>What other players see of someone in a list: their avatar picture and frame, "avatar|frame".</summary>
    public static string Face(string[] loadout) => (InSlot(loadout, "avatar") ?? "") + "|" + (InSlot(loadout, "frame") ?? "");

    /// <summary>The item in one slot of a loadout, or null.</summary>
    public static string InSlot(string[] loadout, string slot)
    {
        string prefix = slot + "=";
        foreach (string e in loadout ?? Array.Empty<string>()) if (e.StartsWith(prefix, StringComparison.Ordinal)) return e[prefix.Length..];
        return null;
    }

    /// <summary>
    /// Gold a bundle costs a player who already owns some of it: its price times the share of its value still missing.
    /// An item's value is its own gold price; chalk-priced or unpriced sellable items share what is left of the list price;
    /// bundle-only items and the collection aura are worth nothing. 0 = nothing of value is missing.
    /// </summary>
    public int BundlePrice(Bundle b, Func<string, bool> owned)
    {
        var values = BundleValues(b);
        // a bundle of bundle-only items (a LiveOps event shop): each item is an equal share of the price
        if (values.Values.Sum() <= 0) values = b.items.Distinct().ToDictionary(i => i, _ => 1);
        long total = values.Values.Sum(), missing = values.Where(v => !owned(v.Key)).Sum(v => (long)v.Value);
        if (missing <= 0 || total <= 0) return 0;
        return (int)Math.Max(1, Math.Round((double)b.priceGold * missing / total, MidpointRounding.AwayFromZero));
    }

    public Dictionary<string, int> BundleValues(Bundle b)
    {
        var values = new Dictionary<string, int>();
        var shared = new List<string>();
        foreach (string id in b.items)
        {
            CatalogItem it = Items[id];
            if (it.bundleOnly || it.IsAura) values[id] = 0;
            else if (it.gold > 0) values[id] = it.gold;
            else shared.Add(id);
        }
        int left = Math.Max(0, b.listGold - values.Values.Sum());
        foreach (string id in shared) values[id] = left / shared.Count;
        return values;
    }

    public static string FindConfigDir()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            string dir = start;
            for (int i = 0; i < 10 && dir != null; i++)
            {
                string candidate = Path.Combine(dir, "shared", "config");
                if (File.Exists(Path.Combine(candidate, "economy.json"))) return candidate;
                dir = Path.GetDirectoryName(dir);
            }
        }
        throw new FileNotFoundException("shared/config/economy.json not found; set Economy:Dir");
    }
}

public sealed class League
{
    public string id { get; set; }
    public string name { get; set; }
    public string roman { get; set; }
    public int from { get; set; }
}
