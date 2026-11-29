using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kiy
{
    /// <summary>
    /// One cosmetic (shared/config/catalog.json, generated from the designer's handoff by tools/design/cosmetics_import.py).
    /// Prices are not in the file: they come from economy.json "prices" when the catalog loads.
    /// </summary>
    [Serializable]
    public sealed class CatalogEntry
    {
        public string id, type, slot, name, nameEn, nameRu, nameTr, rarity, acquisition, pack;
        public bool isDefault, free, earnOnly, bundleOnly, numbered, hidden;   // hidden: taken off the shop in the admin panel
        public int limited;
        public string[] tags, requires;
        // cue: colours of the zones (the 3D cue wears Resources/CueSkins/<id>), joint metal, soft glow
        public string forearm, wrap, butt, accent, shaft, joint, pattern, glow;
        // table: felt colour, rail material, pocket rings, sights, the felt's pattern and centre emblem
        public string felt, rail, pocketRing, diamonds, feltPattern, emblem;
        // ball set: 1–7 and the cue ball, the 8, the finish (Resources/BallSets/<id>)
        public string[] palette;
        public string eight, finish, eightNumber, body;
        // effects: their colour
        public string primary;

        [NonSerialized] public int chalk, gold;   // from economy.json

        public bool ForSale { get { return !hidden && !earnOnly && !bundleOnly && !free && string.IsNullOrEmpty(pack) && (chalk > 0 || gold > 0); } }
        public int Price { get { return gold > 0 ? gold : chalk; } }
        public string Name { get { return Catalog.LocalName(name, nameEn, nameRu, nameTr); } }
        public Color Primary { get { return Catalog.Hex(primary); } }
        public bool Has(string tag) { if (tags != null) foreach (string t in tags) if (t == tag || t.StartsWith(tag + ":")) return true; return false; }
        public string Tag(string key) { if (tags != null) foreach (string t in tags) if (t.StartsWith(key + ":")) return t.Substring(key.Length + 1); return ""; }
    }

    /// <summary>A themed bundle: several items at once, cheaper than one by one (and cheaper again for what you own).</summary>
    [Serializable]
    public sealed class BundleEntry
    {
        public string id, name, nameEn, nameRu, nameTr, rarity, availability, @event, follows, product;
        public bool hidden;
        public string[] items;
        public int gold, limited;

        [NonSerialized] public int price, list;   // gold, from economy.json "bundlePrices"
        [NonSerialized] public float usd;           // a real-money bundle (the starter club)

        public string Name { get { return Catalog.LocalName(name, nameEn, nameRu, nameTr); } }
    }

    /// <summary>What only the designer's CSS knows (tools/design/cosmetics.mjs): nameplate look, emote colours, frame hole, texts.</summary>
    [Serializable]
    public sealed class CosmeticStyle
    {
        public string id, desc, color, font, weight, shadow, title, titleColor, ring, bubble, text, iconBg, icon;
        public string[] specs;
        public bool italic, gradient;
        public float hole;
    }

    [Serializable]
    public sealed class GoldPackEntry
    {
        public string product;
        public int gold;
        public float priceUsd;
    }

    /// <summary>economy.json "vip": the monthly subscription (looks and convenience only).</summary>
    [Serializable]
    public sealed class VipEntry
    {
        public string product, badge, termsUrl, privacyUrl;   // the two links the stores want next to a subscription
        public float priceUsd;
        public int dailyGold, periodDays, extraShowcase;
    }

    [Serializable]
    public sealed class LeagueEntry
    {
        public string id, name, roman;
        public int from;
    }

    [Serializable] sealed class CatalogFile { public CatalogEntry[] items; public BundleEntry[] bundles; public string[] defaultEmotes; public CosmeticStyle[] styles; }
    [Serializable] sealed class StyleFile { public CosmeticStyle[] entries; }
    [Serializable] sealed class EconomyFile { public GoldPackEntry[] goldPacks; public LeagueEntry[] leagues; public VipEntry vip; }

    /// <summary>
    /// shared/config/catalog.json and economy.json, copied into Resources when the scene is built.
    /// The server owns prices and ownership; the device uses this copy to draw items and the store.
    /// </summary>
    public static class Catalog
    {
        static List<CatalogEntry> _items;
        static List<BundleEntry> _bundles;
        static GoldPackEntry[] _packs;
        static LeagueEntry[] _leagues;
        static Dictionary<string, CatalogEntry> _byId;
        static Dictionary<string, CosmeticStyle> _styles;
        static string[] _defaultEmotes;

        public static IReadOnlyList<CatalogEntry> Items { get { Load(); return _items; } }
        public static IReadOnlyList<BundleEntry> Bundles { get { Load(); return _bundles; } }
        public static GoldPackEntry[] GoldPacks { get { Load(); return _packs; } }
        /// <summary>The VIP subscription (null when economy.json has none).</summary>
        public static VipEntry Vip { get { Load(); return _vip; } }
        static VipEntry _vip;
        public static string[] DefaultEmotes { get { Load(); return _defaultEmotes; } }

        /// <summary>
        /// Prices from economy.json-shaped text ("prices", "bundlePrices"). The server sends the prices in force at login and
        /// whenever the admin panel changes them, so the shop never shows a stale price from the copy built into the app.
        /// </summary>
        static string _serverPrices;

        public static void ApplyPrices(string json, bool replace = false)
        {
            Load();
            var root = MiniJson.Obj(MiniJson.Parse(json));
            if (root == null) return;
            if (replace) _serverPrices = json;   // applied again if the server's catalog replaces the items
            if (replace)   // the server's list is complete: anything missing from it is not for sale now
            {
                foreach (CatalogEntry e in _items) { e.chalk = 0; e.gold = 0; }
                foreach (BundleEntry b in _bundles) { b.price = 0; b.list = 0; b.usd = 0; }
            }
            object o;
            if (root.TryGetValue("prices", out o))
                foreach (var kv in MiniJson.Obj(o))
                {
                    CatalogEntry e;
                    if (!_byId.TryGetValue(kv.Key, out e)) continue;
                    var p = MiniJson.Obj(kv.Value);
                    e.chalk = MiniJson.Int(p, "chalk"); e.gold = MiniJson.Int(p, "gold");
                }
            if (root.TryGetValue("bundlePrices", out o))
                foreach (BundleEntry b in _bundles)
                {
                    object bp;
                    if (!MiniJson.Obj(o).TryGetValue(b.id, out bp)) continue;
                    var p = MiniJson.Obj(bp);
                    b.price = MiniJson.Int(p, "gold"); b.list = MiniJson.Int(p, "list");
                    object usd;
                    if (p.TryGetValue("usd", out usd) && usd is double) b.usd = (float)(double)usd;
                }
        }

        /// <summary>The fingerprint of the catalog in use (as the server computes it); sent with "catalog" so the text comes only when it differs.</summary>
        public static string Hash { get { Load(); return _hash; } }
        static string _hash;

        static string ServerCopyPath { get { return System.IO.Path.Combine(Application.persistentDataPath, "catalog.server.json"); } }

        static string HashOf(string text)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text ?? ""));
                return BitConverter.ToString(h, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>
        /// The server's catalog (new items without an app update). Kept on disk for the next start, stamped with the
        /// app version so an updated app falls back to its own newer copy until the server answers.
        /// </summary>
        public static void UseServerCatalog(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            CatalogFile cf;
            try { cf = JsonUtility.FromJson<CatalogFile>(json); } catch (Exception) { return; }
            if (cf == null || cf.items == null || cf.items.Length == 0) return;
            try { System.IO.File.WriteAllText(ServerCopyPath, Application.version + "\n" + json); } catch (Exception) { }
            _items = null;
            Load(json);
        }

        static void Load() { Load(null); }

        static void Load(string serverJson)
        {
            if (_items != null) return;
            var cat = Resources.Load<TextAsset>("catalog");
            var econ = Resources.Load<TextAsset>("economy");
            string catText = serverJson ?? (cat != null ? cat.text : null);
            if (serverJson == null)
            {
                try
                {
                    // the copy the server sent last time, if it was saved by this version of the app
                    if (System.IO.File.Exists(ServerCopyPath))
                    {
                        string saved = System.IO.File.ReadAllText(ServerCopyPath);
                        int nl = saved.IndexOf('\n');
                        if (nl > 0 && saved.Substring(0, nl) == Application.version) catText = saved.Substring(nl + 1);
                    }
                }
                catch (Exception) { }
            }
            _hash = HashOf(catText);
            CatalogFile cf = catText != null ? JsonUtility.FromJson<CatalogFile>(catText) : new CatalogFile();
            _items = new List<CatalogEntry>(cf.items ?? new CatalogEntry[0]);
            _bundles = new List<BundleEntry>(cf.bundles ?? new BundleEntry[0]);
            _defaultEmotes = cf.defaultEmotes ?? new string[0];
            EconomyFile file = econ != null ? JsonUtility.FromJson<EconomyFile>(econ.text) : new EconomyFile();
            _packs = file.goldPacks ?? new GoldPackEntry[0];
            _leagues = file.leagues ?? new LeagueEntry[0];
            _vip = file.vip != null && !string.IsNullOrEmpty(file.vip.product) ? file.vip : null;
            _byId = new Dictionary<string, CatalogEntry>();
            foreach (CatalogEntry e in _items) _byId[e.id] = e;
            // prices are keyed by id in economy.json, which JsonUtility cannot read
            if (econ != null) ApplyPrices(econ.text);
            if (_serverPrices != null) ApplyPrices(_serverPrices, true);
            _styles = new Dictionary<string, CosmeticStyle>();
            var st = Resources.Load<TextAsset>("cosmetics-style");
            if (st != null) foreach (CosmeticStyle c in JsonUtility.FromJson<StyleFile>(st.text).entries ?? new CosmeticStyle[0]) _styles[c.id] = c;
            // the catalog's own styles (edited in the admin panel) win over the copy built into the app
            if (cf.styles != null) foreach (CosmeticStyle c in cf.styles) if (c != null && !string.IsNullOrEmpty(c.id)) _styles[c.id] = c;
        }

        /// <summary>An item's name in the player's language: the admin panel's EN/RU/TR name, else the locale files, else Azerbaijani.</summary>
        public static string LocalName(string az, string en, string ru, string tr)
        {
            string own = Loc.Lang == "en" ? en : Loc.Lang == "ru" ? ru : Loc.Lang == "tr" ? tr : null;
            if (!string.IsNullOrEmpty(own)) return own;
            string t = Loc.T(az);
            if (Loc.Lang != "az" && t == az && !string.IsNullOrEmpty(en)) return en;   // no translation anywhere: English reads better than Azerbaijani
            return t;
        }

        public static CosmeticStyle Style(string id)
        {
            Load();
            CosmeticStyle s;
            return id != null && _styles.TryGetValue(id, out s) ? s : null;
        }

        public static BundleEntry Bundle(string id)
        {
            foreach (BundleEntry b in Bundles) if (b.id == id) return b;
            return null;
        }

        /// <summary>
        /// What a bundle costs this player, as the server charges it (Economy.BundlePrice): its price times the share of
        /// its value still missing. An item's value is its own gold price; chalk-priced items split what the list price
        /// leaves; bundle-only items and the aura are worth nothing. <paramref name="ownsAll"/>: nothing of value is missing.
        /// </summary>
        public static int BundlePrice(BundleEntry b, out bool ownsAll)
        {
            ownsAll = true;
            if (b.list <= 0 && b.price <= 0) { foreach (string id in b.items) if (!Me.Owns(id)) ownsAll = false; return b.price; }
            var values = new Dictionary<string, int>();
            var shared = new List<string>();
            int sum = 0;
            foreach (string id in b.items)
            {
                CatalogEntry e = Get(id);
                if (e == null || e.bundleOnly || e.type == "collection_aura") values[id] = 0;
                else if (e.gold > 0) { values[id] = e.gold; sum += e.gold; }
                else shared.Add(id);
            }
            int left = Mathf.Max(0, b.list - sum);
            foreach (string id in shared) values[id] = left / shared.Count;
            long total = 0, missing = 0;
            foreach (var kv in values) { total += kv.Value; if (!Me.Owns(kv.Key)) missing += kv.Value; }
            if (total <= 0)   // only bundle-only items (a LiveOps event shop): each is an equal share, as on the server
                foreach (string id in new HashSet<string>(b.items)) { total++; if (!Me.Owns(id)) missing++; }
            if (missing <= 0 || total <= 0) return 0;
            ownsAll = false;
            return Mathf.Max(1, (int)System.Math.Round((double)b.price * missing / total, System.MidpointRounding.AwayFromZero));
        }

        public static LeagueEntry[] Leagues { get { Load(); return _leagues; } }

        /// <summary>The league a rating is in, and the next one (null at the top).</summary>
        public static LeagueEntry League(int rating, out LeagueEntry next)
        {
            Load();
            next = null;
            LeagueEntry cur = _leagues.Length > 0 ? _leagues[0] : null;
            for (int i = 0; i < _leagues.Length; i++)
                if (rating >= _leagues[i].from) { cur = _leagues[i]; next = i + 1 < _leagues.Length ? _leagues[i + 1] : null; }
            return cur;
        }

        /// <summary>"Platin IV-ə": the league's name with its numeral and the dative ending the numeral takes when read aloud.</summary>
        public static string Towards(LeagueEntry l)
        {
            if (l == null) return "";
            string ending = l.roman == "II" ? "-yə" : l.roman == "VI" ? "-ya" : "-ə";
            return l.name + " " + l.roman + ending;
        }

        /// <summary>A league name in the dative ("Platinə", "Gümüşə", "Qızıla", "Ustaya"): vowel harmony on the last vowel.</summary>
        public static string Dative(string word)
        {
            if (string.IsNullOrEmpty(word)) return word;
            const string vowels = "aıoueəiöüAIOUEƏİÖÜ", back = "aıouAIOU";
            char last = '\0';
            foreach (char ch in word) if (vowels.IndexOf(ch) >= 0) last = ch;
            string suffix = back.IndexOf(last) >= 0 ? "a" : "ə";
            return word + (vowels.IndexOf(word[word.Length - 1]) >= 0 ? "y" : "") + suffix;
        }

        /// <summary>The picture of an item drawn in the design's style (tools/design/art.mjs); a placeholder while it downloads.</summary>
        public static Texture2D Art(string id)
        {
            return ArtLoader.LoadOrPlaceholder("DesignArt/" + id.Replace('.', '-'));
        }

        /// <summary>The item on its stage, as on the designer's card (cosmetics.mjs).</summary>
        public static Texture2D Card(string id) { return ArtLoader.LoadOrPlaceholder("DesignArt/card-" + id) ?? Art(id); }

        /// <summary>What kind of thing an item is, by its type (or by its slot, for the old callers).</summary>
        public static string SlotName(string typeOrSlot)
        {
            switch (typeOrSlot)
            {
                case "cue": return Loc.T("Kiy");
                case "table": return Loc.T("Stol");
                case "ball_set": case "balls": return Loc.T("Daş dəsti");
                case "pocket_effect": case "pocket": return Loc.T("Luza effekti");
                case "break_trail": case "trail": return Loc.T("Qırış izi");
                case "aim_line_style": case "aim": return Loc.T("Nişan xətti");
                case "victory_effect": case "victory": return Loc.T("Qələbə effekti");
                case "avatar_frame": case "frame": return Loc.T("Avatar çərçivəsi");
                case "avatar_pic": case "avatar": return Loc.T("Avatar şəkli");
                case "emote": return Loc.T("Emosiya");
                case "emote_pack": return Loc.T("Emosiya paketi");
                case "nameplate": return Loc.T("Ad lövhəsi");
                case "room_decor": return Loc.T("Otaq dekoru");
                case "collection_aura": case "aura": return Loc.T("Kolleksiya aurası");
                default: return Loc.T("Paket");
            }
        }

        public static CatalogEntry Get(string id)
        {
            Load();
            CatalogEntry e;
            return id != null && _byId.TryGetValue(id, out e) ? e : null;
        }

        public static string DefaultFor(string slot)
        {
            foreach (CatalogEntry e in Items) if (e.slot == slot && e.isDefault) return e.id;
            if (slot.StartsWith("emote") && slot.Length == 6) { int k = slot[5] - '1'; return k >= 0 && k < DefaultEmotes.Length ? DefaultEmotes[k] : null; }
            return null;
        }

        public static Color Hex(string hex)
        {
            Color c;
            return hex != null && ColorUtility.TryParseHtmlString(hex, out c) ? c : Color.magenta;
        }

        /// <summary>Rarity colours of the design (tokens.json → Tokens.g.cs).</summary>
        public static Color RarityColor(string rarity)
        {
            switch (rarity)
            {
                case "rare": return Kiy.Design.Tokens.RarityRare;
                case "epic": return Kiy.Design.Tokens.RarityEpic;
                case "legendary": return Kiy.Design.Tokens.RarityLegendary;
                case "mythic": return Kiy.Design.Tokens.RarityMythic;
                default: return Kiy.Design.Tokens.RarityCommon;
            }
        }

        /// <summary>The rarity in the player's language.</summary>
        public static string RarityName(string rarity) { return Loc.T(RarityKey(rarity)); }

        /// <summary>The rarity's Azerbaijani name (the translation key).</summary>
        public static string RarityKey(string rarity)
        {
            switch (rarity)
            {
                case "rare": return "NADİR";
                case "epic": return "EPİK";
                case "legendary": return "ƏFSANƏVİ";
                case "mythic": return "MİFİK";
                default: return "ADİ";
            }
        }
    }

    /// <summary>What this device's player owns and wears, as the server last said (kept for offline practice).</summary>
    public static class Me
    {
        public static int Chalk, Gold, Rating = 1000, Wins, Losses;
        /// <summary>The rating in each game (Games.All order: 8-ball, 9-ball, pyramid, snooker); 8-ball is also <see cref="Rating"/>.</summary>
        public static int[] Ratings = { 1000, 1000, 1000, 1000 };
        /// <summary>Wins with each cue (cue mastery), by item id.</summary>
        public static readonly Dictionary<string, int> Mastery = new Dictionary<string, int>();

        public static int RatingFor(Kiy.Core.GameMode game)
        {
            int i = (int)game;
            return game == Kiy.Core.GameMode.EightBall ? Rating : Ratings != null && i < Ratings.Length ? Ratings[i] : 1000;
        }

        public static void SetRatings(int[] ratings)
        {
            if (ratings == null || ratings.Length < 4) return;
            Ratings = (int[])ratings.Clone();
            Rating = ratings[0];
        }
        /// <summary>How many times its gold the next gold pack gives (the first one of an account; 0 = used).</summary>
        public static int FirstBonus;
        /// <summary>How many players like this player's profile room.</summary>
        public static int Likes;
        public static string Name = "", Id = "";
        public static readonly Dictionary<string, int> Owned = new Dictionary<string, int>();   // item → serial (0 = not numbered)
        /// <summary>Everything worn, slot → item (cue, table, balls, pocket, trail, aim, victory, frame, nameplate, room_*, emote1..4, aura, avatar).</summary>
        public static readonly Dictionary<string, string> Loadout = Parse(PlayerPrefs.GetString("kiy.loadout", ""));
        public static string Cue { get { return Equipped("cue"); } }
        public static string Table { get { return Equipped("table"); } }
        public static string Balls { get { return Equipped("balls"); } }
        /// <summary>The VIP subscription runs: the server puts the badge ("vip") in the loadout only then.</summary>
        public static bool IsVip { get { string v; return Loadout.TryGetValue("vip", out v) && !string.IsNullOrEmpty(v); } }
        public static event Action Changed;

        public static void From(Kiy.Core.Msg m)
        {
            Chalk = m.chalk; Gold = m.gold; FirstBonus = m.reward; Likes = m.likes;
            Rating = m.rating; Wins = m.wins; Losses = m.losses;
            SetRatings(m.ratings);
            if (m.mastery != null)
            {
                Mastery.Clear();
                foreach (string kv in m.mastery)
                {
                    int eq = kv.LastIndexOf('=');
                    int wins;
                    if (eq > 0 && int.TryParse(kv.Substring(eq + 1), out wins)) Mastery[kv.Substring(0, eq)] = wins;
                }
            }
            if (!string.IsNullOrEmpty(m.name)) Name = m.name;
            if (!string.IsNullOrEmpty(m.id)) Id = m.id;
            Owned.Clear();
            if (m.items != null)
                for (int i = 0; i < m.items.Length; i++) Owned[m.items[i]] = m.serials != null && i < m.serials.Length ? m.serials[i] : 0;
            Loadout.Clear();
            if (m.loadout != null) foreach (var kv in Parse(string.Join(";", m.loadout))) Loadout[kv.Key] = kv.Value;
            if (!string.IsNullOrEmpty(m.cue)) Loadout["cue"] = m.cue;
            if (!string.IsNullOrEmpty(m.table)) Loadout["table"] = m.table;
            if (!string.IsNullOrEmpty(m.balls)) Loadout["balls"] = m.balls;
            var pairs = new List<string>();
            foreach (var kv in Loadout) pairs.Add(kv.Key + "=" + kv.Value);
            PlayerPrefs.SetString("kiy.loadout", string.Join(";", pairs));
            if (Changed != null) Changed();
        }

        /// <summary>"slot=item;slot=item" (the profile's loadout, joined) → slot → item.</summary>
        public static Dictionary<string, string> Parse(string pairs)
        {
            var d = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(pairs)) return d;
            foreach (string p in pairs.Split(';'))
            {
                int eq = p.IndexOf('=');
                if (eq > 0 && eq < p.Length - 1) d[p.Substring(0, eq)] = p.Substring(eq + 1);
            }
            return d;
        }

        public static Dictionary<string, string> Parse(string[] loadout) { return Parse(loadout != null ? string.Join(";", loadout) : ""); }

        public static bool Owns(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (Owned.ContainsKey(id)) return true;
            CatalogEntry e = Catalog.Get(id);
            return e != null && (e.free || e.isDefault);
        }

        public static string Equipped(string slot)
        {
            string v;
            return Loadout.TryGetValue(slot, out v) && !string.IsNullOrEmpty(v) ? v : Catalog.DefaultFor(slot);
        }

        /// <summary>The emote slot an emote sits in, or null.</summary>
        public static string EmoteSlot(string id)
        {
            for (int i = 1; i <= 4; i++) if (Equipped("emote" + i) == id) return "emote" + i;
            return null;
        }

        /// <summary>Is the item worn (in its own slot, any emote slot for emotes)?</summary>
        public static bool Wears(CatalogEntry e)
        {
            if (e == null) return false;
            if (e.type == "emote") return EmoteSlot(e.id) != null;
            return Equipped(e.slot) == e.id;
        }
    }
}
