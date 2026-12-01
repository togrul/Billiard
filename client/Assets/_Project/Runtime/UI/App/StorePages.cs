using System;
using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The store's shelves (Kiylər, Stollar, Daşlar, Effektlər, Profil, Kolleksiyalar), the bundle page, the emote
    /// slots and "Kolleksiyam" (everything worn). Every picture is the designer's own card (kiy-cosmetics-handoff, cut by
    /// tools/design/cosmetics.mjs); the single item page is the designed KiyDetal screen (Screens.Item).
    /// Everything sold is looks only: no item changes a shot (docs/adr/0003).
    /// </summary>
    public static partial class StorePages
    {
        static UiApp _ui;
        static Action<Msg> _send;
        static Action<string> _buyProduct, _openItem;

        public static void Init(UiApp ui, Action<Msg> send, Action<string> buyProduct, Action<string> openItem)
        {
            _ui = ui; _send = send; _buyProduct = buyProduct; _openItem = openItem;
        }

        // shelf id, title, the item types on it
        static readonly string[][] Shelves =
        {
            new[] { "cue", "Kiylər", "cue" },
            new[] { "table", "Stollar", "table" },
            new[] { "balls", "Daşlar", "ball_set" },
            new[] { "fx", "Effektlər", "pocket_effect,break_trail,aim_line_style,victory_effect" },
            new[] { "profile", "Profil", "avatar_pic,avatar_frame,nameplate,emote,emote_pack,room_decor" },
            new[] { "bundles", "Kolleksiyalar", "" },
        };

        static readonly Dictionary<string, string> Sections = new Dictionary<string, string>
        {
            { "pocket_effect", "Luza effektləri" }, { "break_trail", "Qırış izi" }, { "aim_line_style", "Nişan xətti üslubu" },
            { "victory_effect", "Qələbə effekti" }, { "avatar_pic", "Avatar şəkilləri" }, { "avatar_frame", "Avatar çərçivələri" }, { "nameplate", "Ad lövhələri" },
            { "emote", "Emosiyalar" }, { "room_decor", "Profil otağı" },
        };

        const float Width = 350f, GapX = 12f;

        /// <summary>A picture that fills its box, cropped (the tiles of effects and decor).</summary>
        public static void Cover(VisualElement e)
        {
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            e.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
            e.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Center);
        }

        /// <summary>A picture kept whole inside its box (a cue).</summary>
        public static void Fit(VisualElement e) { e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain); }

        // ---------------------------------------------------------------- shelves

        public static void Shelf(string shelf, bool mineOnly = false)
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Mağaza"), Loc.T(Title(shelf)), null, () => _ui.Pop(), out body);
            page.name = "shelf";
            string current = shelf;
            Action fill = null;
            fill = () =>
            {
                if (page.panel == null && body.childCount > 0) return;
                float scroll = body.scrollOffset.y;
                body.Clear();
                body.Add(Chips(current, s => { current = s; SetTitle(page, Title(s)); fill(); body.scrollOffset = Vector2.zero; }));
                body.Add(Wallet());
                if (current == "bundles") BundleShelf(body);
                else ItemShelf(body, current, mineOnly);
                body.Add(Note());
                body.schedule.Execute(() => body.scrollOffset = new Vector2(0, scroll));
            };
            Live(page, () => fill());
            fill();
            _ui.Push(page);
        }

        /// <summary>
        /// Keeps a page in step with the profile while it is on screen. The item page swaps the screen under the
        /// page layer, which takes pages off the panel for a moment: they listen again, and refresh, when they return.
        /// </summary>
        static void Live(VisualElement page, Action fill)
        {
            Action listener = () => fill();
            Me.Changed += listener;
            page.RegisterCallback<DetachFromPanelEvent>(_ => Me.Changed -= listener);
            page.RegisterCallback<AttachToPanelEvent>(_ => { Me.Changed -= listener; Me.Changed += listener; fill(); });
        }

        static string Title(string shelf)
        {
            foreach (string[] s in Shelves) if (s[0] == shelf) return s[1];
            return "Mağaza";
        }

        static void SetTitle(VisualElement page, string title)
        {
            // the page's serif title is the first big label of its head
            foreach (Label l in page.Query<Label>().ToList())
                if (l.style.fontSize.value.value >= 22f) { l.text = Loc.T(title); break; }
        }

        static VisualElement Chips(string current, Action<string> pick)
        {
            var sv = new ScrollView(ScrollViewMode.Horizontal);
            sv.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            sv.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            sv.style.height = 44; sv.style.marginTop = 4; sv.style.marginLeft = -Tokens.SpaceScreenX; sv.style.marginRight = -Tokens.SpaceScreenX;
            sv.contentContainer.style.flexDirection = FlexDirection.Row;
            sv.contentContainer.style.paddingLeft = Tokens.SpaceScreenX; sv.contentContainer.style.paddingRight = Tokens.SpaceScreenX;
            foreach (string[] s in Shelves)
            {
                string id = s[0];
                bool on = id == current;
                var chip = new VisualElement();
                chip.style.height = 36; chip.style.paddingLeft = 16; chip.style.paddingRight = 16; chip.style.marginRight = 8;
                chip.style.justifyContent = Justify.Center; chip.style.flexShrink = 0;
                Kit.Radius(chip, 18);
                if (on) chip.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.99f, 0.91f, 0.71f), new Color(0.85f, 0.66f, 0.31f), true));
                else { chip.style.backgroundColor = Tokens.Surface2; Kit.Border(chip, 1, Tokens.Hairline2); }
                chip.Add(Kit.Text(Loc.T(s[1]), 14, on ? new Color(0.14f, 0.09f, 0.02f) : Tokens.Ivory2, Kit.Inter(600)));
                Kit.Tap(chip, () => pick(id));
                sv.Add(chip);
            }
            return sv;
        }

        /// <summary>The balances; the gold opens the gold packs (with a small plus that says so).</summary>
        static VisualElement Wallet(bool toGold = true)
        {
            var row = Kit.Row();
            row.style.marginTop = 10; row.style.marginBottom = 4; row.style.justifyContent = Justify.FlexEnd;
            row.Add(Kit.Amount(Me.Chalk, 0, 14, Tokens.Ivory2));
            row.Add(Kit.Gap(14));
            var gold = Kit.Row();
            gold.Add(Kit.Amount(0, Me.Gold, 14, Tokens.Ivory2));
            if (toGold)
            {
                var plus = new VisualElement { pickingMode = PickingMode.Ignore };
                plus.style.width = 20; plus.style.height = 20; plus.style.marginLeft = 6;
                plus.style.alignItems = Align.Center; plus.style.justifyContent = Justify.Center;
                plus.style.backgroundColor = Tokens.Gold;
                Kit.Radius(plus, 10);
                plus.Add(Kit.Text("+", 15, new Color(0.1f, 0.07f, 0.02f), Kit.Inter(800), TextAnchor.MiddleCenter));
                gold.Add(plus);
                Kit.Tap(gold, GoldShop);
            }
            row.Add(gold);
            return row;
        }

        static Label Note()
        {
            Label l = Kit.Text("✓  " + Loc.T("Yalnız görünüş · zərbəyə təsir etmir"), 12, Tokens.Emerald, Kit.Inter(600));
            l.style.marginTop = 22;
            return l;
        }

        static void ItemShelf(ScrollView body, string shelf, bool mineOnly)
        {
            string types = "";
            foreach (string[] s in Shelves) if (s[0] == shelf) types = s[2];
            string[] list = types.Split(',');
            bool sections = list.Length > 1;
            foreach (string type in list)
            {
                var items = new List<CatalogEntry>();
                foreach (CatalogEntry e in Catalog.Items)
                    if (e.type == type && !((e.bundleOnly || e.hidden || e.acquisition == "vip") && !Me.Owns(e.id)) && (!mineOnly || Me.Owns(e.id))) items.Add(e);
                if (type == "emote_pack") { foreach (CatalogEntry e in items) body.Add(PackCard(e)); continue; }
                if (items.Count == 0) continue;
                string title;
                if (sections && Sections.TryGetValue(type, out title)) body.Add(Section(Loc.T(title)));
                int columns = type == "cue" ? 1 : type == "avatar_frame" || type == "avatar_pic" ? 3 : 2;
                float w = Mathf.Floor((Width - 2f - GapX * (columns - 1)) / columns);   // a little slack: exact widths wrap
                VisualElement grid = Grid();
                for (int i = 0; i < items.Count; i++)
                {
                    VisualElement card = ItemCard(items[i], w);
                    card.style.marginRight = (i % columns == columns - 1) ? 0 : GapX;
                    grid.Add(card);
                    Tween.FadeIn(card, 220, Mathf.Min(i, 8) * 30f, 8);
                }
                body.Add(grid);
            }
        }

        static VisualElement Grid()
        {
            var g = new VisualElement { pickingMode = PickingMode.Ignore };
            g.style.flexDirection = FlexDirection.Row;
            g.style.flexWrap = Wrap.Wrap;
            g.style.marginTop = 10;
            return g;
        }

        static Label Section(string text)
        {
            Label l = Kit.Caps("◆  " + text, Tokens.GoldText);
            l.style.marginTop = 22;
            return l;
        }

        /// <summary>A card on the designer's lines: rarity-tinted edge, the item on its stage, name, rarity, what it costs or that it's yours.</summary>
        static VisualElement ItemCard(CatalogEntry e, float w)
        {
            Color rc = Catalog.RarityColor(e.rarity);
            var card = Frame(w, rc, Me.Wears(e));
            card.style.marginBottom = GapX;
            float pad = 8, iw = w - pad * 2;
            VisualElement art;
            if (e.type == "emote") art = Emote(e, iw, 46);
            else if (e.type == "avatar_frame") art = FramedAvatar(Me.Name, iw * 0.62f, e.id);
            else if (e.type == "avatar_pic") art = Kit.Avatar(Me.Name, iw * 0.62f, Kit.ColorFor(Me.Name), false, e.id, false);
            else
            {
                Texture2D tex = e.type == "cue" ? Catalog.Art(e.id) : Catalog.Card(e.id);
                float ih = ArtHeight(e, iw, tex);
                art = Kit.Picture(tex, iw, ih);
                if (e.type == "cue") StorePages.Fit(art); else StorePages.Cover(art);
                if (e.type == "cue")
                {
                    // the cue lies on the designer's dark well
                    art.style.backgroundColor = new Color(0, 0, 0, 0.35f);
                    art.style.paddingLeft = 10; art.style.paddingRight = 10;
                }
            }
            var stage = new VisualElement { pickingMode = PickingMode.Ignore };
            stage.style.alignItems = Align.Center; stage.style.justifyContent = Justify.Center;
            stage.style.overflow = Overflow.Hidden;
            Kit.Radius(stage, 12);
            if (e.type == "avatar_frame" || e.type == "avatar_pic") { stage.style.height = iw * 0.9f; stage.style.backgroundColor = new Color(0, 0, 0, 0.3f); }
            stage.Add(art);
            card.Add(stage);

            var head = Kit.Row();
            head.style.marginTop = 8; head.style.justifyContent = Justify.SpaceBetween;
            Label name = Kit.Text(e.Name, w < 140 ? 13 : 16, e.rarity == "mythic" || e.rarity == "legendary" ? Tokens.GoldText : Tokens.Ivory, Kit.Serif());
            name.style.flexShrink = 1; name.style.overflow = Overflow.Hidden; name.style.textOverflow = TextOverflow.Ellipsis;
            head.Add(name);
            // a narrow card puts the rarity under the name, so the name keeps its room
            bool wide = w >= 220;
            if (wide) head.Add(Rarity(e.rarity));
            card.Add(head);
            if (!wide) { VisualElement r = Rarity(e.rarity); r.style.alignSelf = Align.FlexStart; r.style.marginTop = 5; card.Add(r); }

            VisualElement foot = Kit.Row();
            foot.style.marginTop = 8; foot.style.justifyContent = Justify.SpaceBetween;
            int mine;
            Me.Owned.TryGetValue(e.id, out mine);
            // a numbered item shows the player's own number when they have one ("№ 001 / 500"), else the edition
            string edition = !e.numbered ? Loc.F("Tiraj {0}", e.limited) : mine > 0 ? "№ " + mine.ToString("000") + " / " + e.limited : Loc.F("Tiraj {0}", e.limited);
            if (e.limited > 0 && w >= 120) foot.Add(Kit.Text(edition, 11, Tokens.RarityMythic, Kit.Inter(700)));
            else foot.Add(Kit.Gap(1));
            foot.Add(State(e, w < 140 ? 12 : 14));
            card.Add(foot);
            // pictures and frames are tried on in the avatar studio; the rest have their own page
            if (e.type == "avatar_pic" || e.type == "avatar_frame") Kit.Tap(card, () => Studio(e.id));
            else Kit.Tap(card, () => _openItem(e.id));
            return card;
        }

        static float ArtHeight(CatalogEntry e, float w, Texture2D tex)
        {
            if (e.type == "cue") return 40;
            if (tex == null) return w * 0.55f;
            return w * tex.height / tex.width;   // the designer's proportions (a crop would cut the effect)
        }

        static VisualElement Frame(float w, Color rc, bool worn)
        {
            var card = new VisualElement();
            card.style.width = w;
            card.style.paddingLeft = 8; card.style.paddingRight = 8; card.style.paddingTop = 8; card.style.paddingBottom = 10;
            card.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.09f, 0.09f, 0.106f), new Color(0.059f, 0.059f, 0.07f), true));
            Kit.Radius(card, 16);
            Kit.Border(card, worn ? 1.5f : 1f, worn ? Tokens.Emerald : new Color(rc.r, rc.g, rc.b, 0.42f));
            return card;
        }

        /// <summary>The rarity pill (design .tag): a wash of the rarity colour, a diamond and the name.</summary>
        public static VisualElement Rarity(string rarity)
        {
            Color c = Catalog.RarityColor(rarity);
            var tag = Kit.Row();
            tag.style.height = 20; tag.style.paddingLeft = 7; tag.style.paddingRight = 7; tag.style.flexShrink = 0;
            tag.style.backgroundColor = new Color(c.r, c.g, c.b, 0.13f);
            Kit.Radius(tag, 6);
            Kit.Border(tag, 1, new Color(c.r, c.g, c.b, 0.35f));
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.style.width = 5; dot.style.height = 5; dot.style.rotate = new Rotate(45); dot.style.backgroundColor = c; dot.style.marginRight = 6;
            tag.Add(dot);
            Label l = Kit.Text(Catalog.RarityName(rarity), 9, c, Kit.Inter(700));
            l.style.letterSpacing = 14f;
            tag.Add(l);
            return tag;
        }

        /// <summary>What the corner of a card says: worn, owned, the price, or how it is won.</summary>
        static VisualElement State(CatalogEntry e, float size)
        {
            if (Me.Wears(e)) return Kit.Text(Loc.T("Taxılıb"), size, Tokens.Emerald, Kit.Inter(700));
            if (Me.Owns(e.id)) return Kit.Text(Loc.T(e.free ? "Pulsuz" : "Sənindir"), size, Tokens.Emerald, Kit.Inter(700));
            if (e.ForSale) return Kit.Amount(e.chalk, e.gold, size);
            return Kit.Text(Loc.T(HowToGet(e)), size - 1, Tokens.GoldText, Kit.Inter(700));
        }

        public static string HowToGet(CatalogEntry e)
        {
            if (e.earnOnly)
            {
                string src = e.Tag("source");
                return src.StartsWith("grand_prix") ? "Qran-pri mükafatı" : src.StartsWith("season") ? "Mövsüm mükafatı" : "Qazanılır";
            }
            if (!string.IsNullOrEmpty(e.pack)) return "Emosiya paketində";
            if (e.type == "collection_aura") return "Dəst tam yığılanda";
            if (e.bundleOnly) return "Yalnız paketdə";
            return "Qazanılır";
        }

        // ---------------------------------------------------------------- emotes

        /// <summary>An emote as the match shows it: a speech bubble with its icon and words.</summary>
        public static VisualElement Emote(CatalogEntry e, float maxWidth, float height)
        {
            CosmeticStyle st = Catalog.Style(e.id);
            var b = Kit.Row();
            b.style.height = height; b.style.paddingLeft = 6; b.style.paddingRight = 14; b.style.maxWidth = maxWidth;
            b.style.backgroundColor = st != null ? Css(st.bubble, new Color(0.11f, 0.11f, 0.13f)) : new Color(0.11f, 0.11f, 0.13f);
            Kit.Radius(b, height / 2f);
            Kit.Border(b, 1, new Color(1, 1, 1, 0.08f));
            float icon = height - 12;
            VisualElement i = Kit.Picture(Catalog.Art(e.id), icon, icon);
            b.Add(i);
            b.Add(Kit.Gap(8));
            Label t = Kit.Text(e.Name, height * 0.34f, st != null ? Css(st.text, Tokens.Ivory) : Tokens.Ivory, Kit.Inter(700));
            t.style.flexShrink = 1; t.style.overflow = Overflow.Hidden; t.style.textOverflow = TextOverflow.Ellipsis;
            b.Add(t);
            if (e.Has("animated")) Tween.Run(1400, k => i.style.rotate = new Rotate(Mathf.Sin(k * Mathf.PI * 4) * 12 * (1 - k)), null, 300);
            return b;
        }

        static VisualElement PackCard(CatalogEntry pack)
        {
            var members = new List<CatalogEntry>();
            foreach (CatalogEntry e in Catalog.Items) if (e.pack == pack.id) members.Add(e);
            bool all = true;
            foreach (CatalogEntry e in members) if (!Me.Owns(e.id)) all = false;
            var card = Frame(Width, Catalog.RarityColor(pack.rarity), false);
            card.style.marginTop = 10;
            var head = Kit.Row();
            head.style.justifyContent = Justify.SpaceBetween;
            head.Add(Kit.Text(pack.Name, 17, Tokens.Ivory, Kit.Serif()));
            head.Add(Rarity(pack.rarity));
            card.Add(head);
            card.Add(Kit.Text(Loc.F("{0} emosiya birdən, bəziləri animasiyalı", members.Count), 12, Tokens.TextMuted, Kit.Inter(500)));
            var wrap = Grid();
            foreach (CatalogEntry e in members) { VisualElement em = Emote(e, 165, 34); em.style.marginRight = 6; em.style.marginBottom = 6; wrap.Add(em); }
            card.Add(wrap);
            var foot = Kit.Row();
            foot.style.marginTop = 4; foot.style.justifyContent = Justify.FlexEnd;
            foot.Add(all ? Kit.Text(Loc.T("Sənindir"), 14, Tokens.Emerald, Kit.Inter(700)) : Kit.Amount(pack.chalk, pack.gold, 15));
            card.Add(foot);
            Kit.Tap(card, () => _openItem(pack.id));
            return card;
        }

        /// <summary>Which of the four emote slots a new emote goes into: the player picks the one to replace.</summary>
        public static void EmoteSlots(CatalogEntry e)
        {
            var veil = new VisualElement();
            veil.style.position = Position.Absolute; veil.style.left = 0; veil.style.top = 0; veil.style.right = 0; veil.style.bottom = 0;
            veil.style.backgroundColor = new Color(0, 0, 0, 0.6f);
            veil.style.justifyContent = Justify.FlexEnd;
            var sheet = Kit.Card(true);
            sheet.style.marginLeft = 12; sheet.style.marginRight = 12; sheet.style.marginBottom = 30;
            sheet.style.paddingLeft = 18; sheet.style.paddingRight = 18; sheet.style.paddingTop = 18; sheet.style.paddingBottom = 18;
            sheet.Add(Kit.Text(Loc.T("Hansı yerə qoyulsun?"), 18, Tokens.Ivory, Kit.Serif()));
            sheet.Add(Kit.Text(Loc.T("Matçda 4 emosiya əlinin altında olur"), 12, Tokens.TextMuted, Kit.Inter(500)));
            for (int i = 1; i <= 4; i++)
            {
                string slot = "emote" + i;
                CatalogEntry cur = Catalog.Get(Me.Equipped(slot));
                var row = Kit.Row();
                row.style.height = 50; row.style.marginTop = 8; row.style.paddingLeft = 10; row.style.paddingRight = 10;
                row.style.backgroundColor = new Color(0, 0, 0, 0.3f);
                Kit.Radius(row, 12);
                row.Add(Kit.Text(i.ToString(), 14, Tokens.GoldText, Kit.Inter(800)));
                row.Add(Kit.Gap(12));
                if (cur != null) row.Add(Emote(cur, 230, 34)); else row.Add(Kit.Text(Loc.T("Boş"), 13, Tokens.TextMuted, Kit.Inter(600)));
                Kit.Tap(row, () => { _send(new Msg { t = "equip", code = e.id, slot = slot }); veil.RemoveFromHierarchy(); });
                sheet.Add(row);
            }
            veil.Add(sheet);
            Kit.Tap(veil, () => veil.RemoveFromHierarchy());
            sheet.RegisterCallback<ClickEvent>(ev => ev.StopPropagation());
            _ui.Layer.Add(veil);
            Tween.FadeIn(sheet, 220, 0, 30);
        }

        // ---------------------------------------------------------------- frames

        /// <summary>An avatar inside a frame from the catalog (no frame: the plain gold ring).</summary>
        public static VisualElement FramedAvatar(string name, float d, string frameId, Color? bg = null, string picture = null)
        {
            bool moving = Animated.Has(frameId);
            CosmeticStyle st = Catalog.Style(frameId);
            Texture2D ring = !moving && frameId != null ? Catalog.Art(frameId) : null;
            float hole = moving ? Animated.Hole(frameId) : st != null ? st.hole : 0f;
            if ((!moving && ring == null) || hole <= 0) return Kit.Avatar(name, d, bg ?? Kit.ColorFor(name), true, picture, false);
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.width = d; box.style.height = d; box.style.flexShrink = 0;
            float inner = d * 0.9f;
            VisualElement av = Kit.Avatar(name, inner, bg ?? Kit.ColorFor(name), false, picture, false);
            Kit.Abs(av, (d - inner) / 2f, (d - inner) / 2f);
            box.Add(av);
            // the picture has the avatar's hole at its centre: scale it so the hole is the avatar's size
            float size = inner / hole;
            VisualElement r = moving ? Animated.Make(frameId, size) : Kit.Picture(ring, size, size);
            Kit.Abs(r, (d - size) / 2f, (d - size) / 2f);
            box.Add(r);
            if (!moving && frameId != null && Catalog.Get(frameId) != null && Catalog.Get(frameId).rarity == "mythic")
                Spin(r);
            return box;
        }

        static void Spin(VisualElement e)
        {
            // the mythic frame turns slowly (design §3.8)
            Action loop = null;
            loop = () => Tween.Run(12000, k => e.style.rotate = new Rotate(k * 360f), Tween.Linear, 0, () => { if (e.panel != null) loop(); }, e);
            e.RegisterCallback<AttachToPanelEvent>(_ => loop());
        }

        // ---------------------------------------------------------------- nameplates

        /// <summary>The player's name in their nameplate's colour, glow and title (VS, profile, league table).</summary>
        public static void Nameplate(Label name, Label title, string plateId)
        {
            CosmeticStyle st = Catalog.Style(plateId);
            if (st == null) return;
            if (name != null)
            {
                name.style.color = st.gradient ? Tokens.GoldText : Css(st.color, Tokens.Ivory);
                if (!string.IsNullOrEmpty(st.shadow) && st.shadow != "none")
                {
                    Color g = Css(GlowColour(st.shadow), Tokens.Gold);
                    name.style.textShadow = new TextShadow { color = new Color(g.r, g.g, g.b, 0.8f), blurRadius = 8, offset = Vector2.zero };
                }
            }
            if (title != null && !string.IsNullOrEmpty(st.title))
            {
                title.text = Loc.T(st.title).ToLocaleUpper();
                title.style.color = Css(st.titleColor, Tokens.TextMuted);
            }
        }

        static string GlowColour(string shadow)
        {
            int a = shadow.IndexOf("rgb");
            if (a < 0) return null;
            int b = shadow.IndexOf(')', a);
            return b > a ? shadow.Substring(a, b - a + 1) : null;
        }

        /// <summary>"rgb(141, 179, 250)" / "rgba(…)" / "#RRGGBB" → a colour.</summary>
        public static Color Css(string css, Color fallback)
        {
            if (string.IsNullOrEmpty(css)) return fallback;
            if (css.StartsWith("#")) return Catalog.Hex(css);
            int a = css.IndexOf('('), b = css.IndexOf(')');
            if (a < 0 || b < a) return fallback;
            string[] p = css.Substring(a + 1, b - a - 1).Split(',');
            if (p.Length < 3) return fallback;
            float r, g, bl, al = 1f;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (!float.TryParse(p[0].Trim(), System.Globalization.NumberStyles.Float, inv, out r) ||
                !float.TryParse(p[1].Trim(), System.Globalization.NumberStyles.Float, inv, out g) ||
                !float.TryParse(p[2].Trim(), System.Globalization.NumberStyles.Float, inv, out bl)) return fallback;
            if (p.Length > 3) float.TryParse(p[3].Trim(), System.Globalization.NumberStyles.Float, inv, out al);
            return new Color(r / 255f, g / 255f, bl / 255f, al);
        }

        // ---------------------------------------------------------------- bundles

        static void BundleShelf(ScrollView body)
        {
            body.Add(Section(Loc.T("Tematik kolleksiyalar")));
            int i = 0;
            foreach (BundleEntry b in Catalog.Bundles)
            {
                if (b.hidden) continue;
                if (b.availability == "event" && !LiveEvents.IsOpen(b.@event)) continue;   // only events open for me now
                VisualElement card = BundleCard(b);
                Tween.FadeIn(card, 240, i++ * 40f, 10);
                body.Add(card);
            }
        }

        static VisualElement BundleCard(BundleEntry b)
        {
            bool ownsAll;
            int price = Catalog.BundlePrice(b, out ownsAll);
            var card = Frame(Width, Catalog.RarityColor(b.rarity), false);
            card.style.marginTop = 12;
            card.Add(BundlePicture(b, Width - 16, 140));
            var head = Kit.Row();
            head.style.marginTop = 10; head.style.justifyContent = Justify.SpaceBetween;
            head.Add(Kit.Text(b.Name, 20, Tokens.Ivory, Kit.Serif()));
            head.Add(Rarity(b.rarity));
            card.Add(head);
            CosmeticStyle st = Catalog.Style(b.id);
            if (st != null && !string.IsNullOrEmpty(st.desc))
            {
                Label d = Kit.Text(Loc.T(st.desc), 12, Tokens.TextMuted, Kit.Inter(500));
                d.style.whiteSpace = WhiteSpace.Normal; d.style.marginTop = 4;
                card.Add(d);
            }
            card.Add(Kit.Text(Loc.F("{0} əşya", b.items.Length) + (b.gold > 0 ? " + " + Loc.F("{0} Qızıl", b.gold) : "") + "  ·  " + Loc.T(Availability(b)), 12, Tokens.GoldText, Kit.Inter(600)));
            var foot = Kit.Row();
            foot.style.marginTop = 10; foot.style.justifyContent = Justify.SpaceBetween;
            foot.Add(PriceTag(b, price, ownsAll));
            card.Add(foot);
            Kit.Tap(card, () => Bundle(b.id));
            return card;
        }

        static string Availability(BundleEntry b)
        {
            switch (b.availability)
            {
                case "limited": return Loc.F("tiraj {0}", b.limited);
                case "event": return LiveEvents.Label(b.@event);   // already in the interface language
                case "once_per_account": return "hesaba bir dəfə";
                default: return string.IsNullOrEmpty(b.follows) ? "daimi" : "kiyin tirajı ilə";
            }
        }

        static VisualElement PriceTag(BundleEntry b, int price, bool ownsAll)
        {
            var row = Kit.Row();
            if (ownsAll) { row.Add(Kit.Text(Loc.T("Hamısı səndədir"), 14, Tokens.Emerald, Kit.Inter(700))); return row; }
            if (b.usd > 0) { row.Add(Kit.Text(b.usd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " $", 16, Tokens.Ivory, Kit.Inter(800))); return row; }
            if (b.list > price && price > 0)
            {
                // the list price, struck through (a box round the label: a child inside a Label would upset its width)
                var oldBox = new VisualElement { pickingMode = PickingMode.Ignore };
                oldBox.Add(Kit.Text(Screens.Num(b.list), 13, Tokens.TextMuted, Kit.Inter(600)));
                var strike = new VisualElement { pickingMode = PickingMode.Ignore };
                strike.style.position = Position.Absolute; strike.style.left = -2; strike.style.right = -2; strike.style.top = Length.Percent(52); strike.style.height = 1.5f;
                strike.style.backgroundColor = Tokens.Ruby;
                oldBox.Add(strike);
                row.Add(oldBox);
                row.Add(Kit.Gap(10));
            }
            row.Add(Kit.Amount(0, price, 16));
            return row;
        }

        /// <summary>A bundle: its picture, every item in it (with what you already own ticked), and one button.</summary>
        public static void Bundle(string id)
        {
            BundleEntry b = Catalog.Bundle(id);
            if (b == null) return;
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Kolleksiya paketi"), b.Name, null, () => _ui.Pop(), out body);
            Action fill = null;
            fill = () =>
            {
                if (page.panel == null && body.childCount > 0) return;
                body.Clear();
                VisualElement hero = BundlePicture(b, Width, 150);
                hero.style.marginTop = 4;
                body.Add(hero);
                var tags = Kit.Row();
                tags.style.marginTop = 12;
                tags.Add(Rarity(b.rarity));
                tags.Add(Kit.Gap(8));
                tags.Add(Kit.Text(Loc.T(Availability(b)).ToLocaleUpper(), 10, Tokens.TextMuted, Kit.Inter(700)));
                body.Add(tags);
                CosmeticStyle st = Catalog.Style(b.id);
                if (st != null && !string.IsNullOrEmpty(st.desc))
                {
                    Label d = Kit.Text(Loc.T(st.desc), 14, Tokens.Ivory2, Kit.Inter(500));
                    d.style.whiteSpace = WhiteSpace.Normal; d.style.marginTop = 10;
                    body.Add(d);
                }
                body.Add(Section(Loc.T("İçində")));
                foreach (string itemId in b.items) body.Add(BundleRow(Catalog.Get(itemId)));
                if (b.gold > 0)
                {
                    var g = Kit.Row(); g.style.height = 50;
                    g.Add(Kit.Icon("coin", 30)); g.Add(Kit.Gap(12));
                    g.Add(Kit.Text(Loc.F("{0} Qızıl", b.gold), 15, Tokens.Ivory, Kit.Inter(700)));
                    body.Add(g);
                }
                bool ownsAll;
                int price = Catalog.BundlePrice(b, out ownsAll);
                var foot = Kit.Row();
                foot.style.marginTop = 16; foot.style.justifyContent = Justify.SpaceBetween;
                foot.Add(PriceTag(b, price, ownsAll));
                body.Add(foot);
                if (!ownsAll)
                {
                    string text = b.usd > 0 ? Loc.T("Al") : Loc.T("Paketi al");
                    VisualElement buy = Kit.Button(text, "gold", () =>
                    {
                        string usd = b.usd > 0 ? "$" + b.usd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : null;
                        if (usd == null && Me.Gold < price) { _ui.Toast(Loc.T("Qızıl çatmır")); GoldShop(); return; }
                        Confirm(BundleArt(b), b.Name, Loc.F("{0} əşya birdən", b.items.Length), 0, usd == null ? price : 0, usd,
                            () => { if (usd != null) _buyProduct(b.product); else _send(new Msg { t = "buy", code = b.id, key = Guid.NewGuid().ToString("N") }); });
                    });
                    buy.style.marginTop = 12;
                    body.Add(buy);
                    if (b.list > 0 && price < b.price)
                    {
                        Label why = Kit.Text(Loc.T("Səndə olan əşyaların payı qiymətdən çıxılıb"), 12, Tokens.TextMuted, Kit.Inter(500));
                        why.style.marginTop = 8;
                        body.Add(why);
                    }
                }
                body.Add(Note());
            };
            Live(page, () => fill());
            fill();
            _ui.Push(page);
        }

        static VisualElement BundleRow(CatalogEntry e)
        {
            var row = Kit.Row();
            row.style.height = 60; row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
            if (e == null) return row;
            var thumb = new VisualElement { pickingMode = PickingMode.Ignore };
            thumb.style.width = 64; thumb.style.height = 44; thumb.style.flexShrink = 0;
            thumb.style.backgroundColor = new Color(0, 0, 0, 0.35f);
            thumb.style.overflow = Overflow.Hidden;
            Kit.Radius(thumb, 10);
            Texture2D tex = e.type == "cue" ? Catalog.Art(e.id) : Catalog.Card(e.id);
            if (tex != null)
            {
                VisualElement p = Kit.Picture(tex, e.type == "cue" ? 60 : 64, 44);
                if (e.type == "cue") StorePages.Fit(p); else StorePages.Cover(p);
                if (e.type == "cue") { p.style.rotate = new Rotate(-28); p.style.left = 2; }
                thumb.Add(p);
            }
            else thumb.Add(Kit.Text("✦", 18, Catalog.RarityColor(e.rarity), Kit.Inter(700), TextAnchor.MiddleCenter));
            row.Add(thumb);
            row.Add(Kit.Gap(12));
            var col = new VisualElement { pickingMode = PickingMode.Ignore };
            col.style.flexGrow = 1;
            col.Add(Kit.Text(e.Name, 15, Tokens.Ivory, Kit.Inter(700)));
            col.Add(Kit.Text(Catalog.SlotName(e.type) + " · " + Catalog.RarityName(e.rarity), 11, Catalog.RarityColor(e.rarity), Kit.Inter(600)));
            row.Add(col);
            if (Me.Owns(e.id)) row.Add(Kit.Text("✓ " + Loc.T("Səndə"), 12, Tokens.Emerald, Kit.Inter(700)));
            if (e.type != "collection_aura") Kit.Tap(row, () => _openItem(e.id));
            return row;
        }

        /// <summary>A bundle's picture for the confirmation.</summary>
        static VisualElement BundleArt(BundleEntry b)
        {
            Texture2D tex = Catalog.Card(b.id);
            if (tex == null) return BundlePicture(b, 220, 112);
            VisualElement pic = Kit.Picture(tex, 220, 112);
            Cover(pic);
            Kit.Radius(pic, 12);
            return pic;
        }

        /// <summary>
        /// A bundle's picture: its own card art, or, when it has none (the LiveOps event packs), the cards of its first
        /// items side by side, so the pack never shows an empty frame.
        /// </summary>
        static VisualElement BundlePicture(BundleEntry b, float width, float height)
        {
            Texture2D tex = Catalog.Card(b.id);
            if (tex != null || b.items == null || b.items.Length == 0)
            {
                VisualElement hero = Kit.Picture(tex, width, tex != null ? width * tex.height / tex.width : height);
                Kit.Radius(hero, 12);
                return hero;
            }
            var row = Kit.Row();
            row.style.width = width; row.style.height = height;
            row.style.justifyContent = Justify.SpaceBetween;
            int n = Mathf.Min(3, b.items.Length);
            const float gap = 6f;
            for (int i = 0; i < n; i++)
            {
                VisualElement pic = Kit.Picture(Catalog.Card(b.items[i]), (width - gap * (n - 1)) / n, height);
                Cover(pic);
                Kit.Radius(pic, 12);
                row.Add(pic);
            }
            return row;
        }

        // ---------------------------------------------------------------- what you wear

        static readonly string[][] Slots =
        {
            new[] { "cue", "Kiy", "cue" }, new[] { "table", "Stol", "table" }, new[] { "balls", "Daş dəsti", "balls" },
            new[] { "pocket", "Luza effekti", "fx" }, new[] { "trail", "Qırış izi", "fx" }, new[] { "aim", "Nişan xətti", "fx" },
            new[] { "victory", "Qələbə effekti", "fx" }, new[] { "avatar", "Avatar şəkli", "studio" }, new[] { "frame", "Avatar çərçivəsi", "studio" }, new[] { "nameplate", "Ad lövhəsi", "profile" },
            new[] { "emote1", "Emosiya 1", "profile" }, new[] { "emote2", "Emosiya 2", "profile" }, new[] { "emote3", "Emosiya 3", "profile" }, new[] { "emote4", "Emosiya 4", "profile" },
            new[] { "room_wall", "Otaq · divar", "profile" }, new[] { "room_light", "Otaq · işıq", "profile" }, new[] { "room_floor", "Otaq · döşəmə", "profile" }, new[] { "room_shelf", "Otaq · rəf", "profile" },
        };

        /// <summary>A rival's ball set is drawn as the standard one (for players who read the classic colours best).</summary>
        public static bool PlainRivalBalls
        {
            get { return PlayerPrefs.GetInt("kiy.plainballs", 0) == 1; }
            set { PlayerPrefs.SetInt("kiy.plainballs", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>"Kolleksiyam": every slot with what is worn in it; a tap opens the shelf with what you own.</summary>
        public static void Mine()
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Sənin əşyaların"), Loc.T("Kolleksiyam"), null, () => _ui.Pop(), out body);
            Action fill = null;
            fill = () =>
            {
                if (page.panel == null && body.childCount > 0) return;
                body.Clear();
                int owned = 0, total = 0;
                foreach (CatalogEntry e in Catalog.Items) if (e.type != "emote_pack") { total++; if (Me.Owns(e.id)) owned++; }
                var top = Kit.Row();
                top.style.marginTop = 4;
                top.Add(Kit.Text(Loc.F("{0} / {1} əşya", owned, total), 15, Tokens.Ivory, Kit.Inter(700)));
                body.Add(top);
                VisualElement bar = Kit.Bar(owned / (float)Mathf.Max(1, total));
                bar.style.marginTop = 8;
                body.Add(bar);
                CatalogEntry aura = Catalog.Get(Me.Equipped("aura"));
                if (aura != null && Me.Owns(aura.id))
                {
                    Label a = Kit.Text("✦ " + aura.Name, 13, Tokens.RarityMythic, Kit.Inter(700));
                    a.style.marginTop = 10;
                    body.Add(a);
                }
                body.Add(Section(Loc.T("Taxılanlar")));
                foreach (string[] s in Slots) body.Add(SlotRow(s[0], s[1], s[2]));
                body.Add(Section(Loc.T("Matçda")));
                var opt = Kit.Row();
                opt.style.height = 54; opt.style.justifyContent = Justify.SpaceBetween;
                Label ol = Kit.Text(Loc.T("Rəqibin daş dəstini standart göstər"), 14, Tokens.Ivory, Kit.Inter(600));
                opt.Add(ol);
                opt.Add(Kit.Text(Loc.T(PlainRivalBalls ? "Açıq" : "Bağlı"), 14, PlainRivalBalls ? Tokens.Emerald : Tokens.TextMuted, Kit.Inter(700)));
                Kit.Tap(opt, () => { PlainRivalBalls = !PlainRivalBalls; fill(); });
                body.Add(opt);
            };
            Live(page, () => fill());
            fill();
            _ui.Push(page);
        }

        static VisualElement SlotRow(string slot, string label, string shelf)
        {
            CatalogEntry e = Catalog.Get(Me.Equipped(slot));
            var row = Kit.Row();
            row.style.height = 58; row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
            var col = new VisualElement { pickingMode = PickingMode.Ignore };
            col.style.width = 132; col.style.flexShrink = 0;
            col.Add(Kit.Caps(Loc.T(label), Tokens.TextMuted, 8.5f));
            row.Add(col);
            if (e == null) row.Add(Kit.Text(Loc.T("Boş"), 14, Tokens.TextMuted2, Kit.Inter(600)));
            else if (e.type == "emote") row.Add(Emote(e, 200, 32));
            else if (e.type == "avatar_pic" || e.type == "avatar_frame")
            {
                VisualElement thumb = e.type == "avatar_pic" ? Kit.Avatar(Me.Name, 38, Kit.ColorFor(Me.Name), false, e.id, false) : FramedAvatar(Me.Name, 42, e.id, null, "avatar_monoqram");
                var box = new VisualElement { pickingMode = PickingMode.Ignore };
                box.style.width = 52; box.style.height = 44; box.style.alignItems = Align.Center; box.style.justifyContent = Justify.Center;
                box.Add(thumb);
                row.Add(box);
                row.Add(Kit.Gap(10));
                Label n = Kit.Text(e.Name, 14, Tokens.Ivory, Kit.Inter(700));
                n.style.flexShrink = 1; n.style.overflow = Overflow.Hidden; n.style.textOverflow = TextOverflow.Ellipsis;
                row.Add(n);
            }
            else
            {
                Texture2D tex = e.type == "cue" ? Catalog.Art(e.id) : Catalog.Card(e.id);
                var thumb = Kit.Picture(tex, e.type == "cue" ? 90 : 52, 34);
                if (e.type == "cue") StorePages.Fit(thumb); else StorePages.Cover(thumb);
                Kit.Radius(thumb, 8);
                row.Add(thumb);
                row.Add(Kit.Gap(10));
                Label n = Kit.Text(e.Name, 14, Tokens.Ivory, Kit.Inter(700));
                n.style.flexShrink = 1; n.style.overflow = Overflow.Hidden; n.style.textOverflow = TextOverflow.Ellipsis;
                row.Add(n);
            }
            var grow = new VisualElement { pickingMode = PickingMode.Ignore }; grow.style.flexGrow = 1;
            row.Add(grow);
            row.Add(Kit.Text("›", 22, Tokens.TextMuted, Kit.Inter(500)));
            Kit.Tap(row, () => { if (shelf == "studio") Studio(e != null ? e.id : null); else Shelf(shelf, true); });
            return row;
        }
    }
}
