using System;
using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>The server's VIP state ("vip" message, VipDto).</summary>
    [Serializable]
    public sealed class VipInfo
    {
        public bool active, autoRenew, claimable, monthOwned;
        public long expiresAt;
        public string state, store, product, monthItem, badge;
        public int dailyGold, periodDays;
        public float priceUsd;
    }

    /// <summary>
    /// VIP: the monthly subscription (economy.json "vip"). Its page in the store (benefits, price, the auto-renew terms the stores
    /// require, subscribe, restore, manage), the daily gold in the lobby, the badge by a name and the extra showcase shelf.
    /// Looks and convenience only: no shot, match-up or rating changes (docs/adr/0003).
    /// </summary>
    public static partial class StorePages
    {
        public static VipInfo VipState;
        /// <summary>Set by the game: asks the phone's store again for purchases (subscriptions included).</summary>
        public static Action RestorePurchases;
        /// <summary>Set by the game: the store's own price string for a product, or null before the store answered.</summary>
        public static Func<string, string> StorePrice;
        static string _vipOfferedDay;

        /// <summary>A "vip" or "vip_claimed" message from the server.</summary>
        public static void VipReceived(Msg m)
        {
            if (m.t == "vip_claimed")
            {
                _ui.Toast(Loc.F("+{0} qızıl · VIP", m.gold), 2.6f);
                Haptics.Play(Haptics.Kind.Success);
                return;
            }
            if (string.IsNullOrEmpty(m.data)) return;
            bool was = VipState != null && VipState.active;
            VipState = JsonUtility.FromJson<VipInfo>(m.data);
            if (!was && VipState.active && !string.IsNullOrEmpty(m.receipt)) { _ui.Toast(Loc.T("VIP aktivdir · xoş gəldin"), 3f); Haptics.Play(Haptics.Kind.Success); }
            if (_ui.IsOn("Lobbi")) VipLobby();
            VipChanged?.Invoke();
        }

        static event Action VipChanged;

        /// <summary>The lobby is up: a VIP who has not taken today's gold is offered it (once a session per day).</summary>
        public static void VipLobby()
        {
            VipInfo v = VipState;
            if (v == null || !v.active || !v.claimable || v.dailyGold <= 0) return;
            string day = DateTime.UtcNow.ToString("yyyy-MM-dd");
            if (_vipOfferedDay == day) return;
            _vipOfferedDay = day;
            Choose(Loc.T("VIP · günün qızılı"), Loc.F("Bu gün üçün {0} qızıl hazırdır", v.dailyGold), new[]
            {
                new Choice(Loc.F("+{0} qızıl götür", v.dailyGold), "gold", () => _send(new Msg { t = "vip_claim" })),
                new Choice(Loc.T("Sonra"), "line", () => { }),
            });
        }

        /// <summary>The VIP card at the top of the gold page: opens the VIP page.</summary>
        static VisualElement VipBanner()
        {
            VipEntry cfg = Catalog.Vip;
            if (cfg == null) return null;
            bool on = VipState != null && VipState.active;
            var b = Kit.Row();
            b.style.marginTop = 10; b.style.height = 64; b.style.paddingLeft = 16; b.style.paddingRight = 14;
            b.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.24f, 0.18f, 0.08f), new Color(0.08f, 0.07f, 0.05f), false));
            Kit.Radius(b, 16);
            Kit.Border(b, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.55f));
            b.Add(VipPill(16));
            b.Add(Kit.Gap(12));
            var col = new VisualElement { pickingMode = PickingMode.Ignore };
            col.style.flexGrow = 1;
            col.Add(Kit.Text(on ? Loc.T("VIP aktivdir") : Loc.T("Kiy VIP"), 15, Tokens.Ivory, Kit.Inter(700)));
            col.Add(Kit.Text(Loc.F("Hər gün {0} qızıl · nişan · əlavə vitrin", cfg.dailyGold), 11, Tokens.Ivory2, Kit.Inter(500)));
            b.Add(col);
            b.Add(Kit.Text("›", 22, Tokens.GoldText, Kit.Inter(500)));
            Kit.Tap(b, VipShop);
            return b;
        }

        /// <summary>The gold "VIP" pill: by a name, on the VIP page.</summary>
        public static VisualElement VipPill(float height)
        {
            var p = new VisualElement { name = "vip-badge", pickingMode = PickingMode.Ignore };
            p.style.height = height; p.style.paddingLeft = height * 0.4f; p.style.paddingRight = height * 0.4f;
            p.style.justifyContent = Justify.Center; p.style.flexShrink = 0;
            p.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.99f, 0.91f, 0.71f), new Color(0.85f, 0.66f, 0.31f), true));
            Kit.Radius(p, height / 2f);
            Label l = Kit.Text("VIP", height * 0.58f, new Color(0.14f, 0.09f, 0.01f), Kit.Inter(800), TextAnchor.MiddleCenter);
            l.style.letterSpacing = 8f;
            p.Add(l);
            return p;
        }

        /// <summary>
        /// The badge after a name label of a designed screen (lobby, profile, VS, league table), or none. With the plain nameplate
        /// the name also takes the VIP colour (the badge item's style).
        /// </summary>
        public static void VipMark(Label name, bool vip, string plateId = null)
        {
            if (name == null || name.parent == null) return;
            VisualElement old = name.parent.Q("vip-badge-" + name.GetHashCode());
            if (old != null) old.RemoveFromHierarchy();
            if (!vip) return;
            CosmeticStyle st = Catalog.Vip != null ? Catalog.Style(Catalog.Vip.badge) : null;
            if (st != null && (string.IsNullOrEmpty(plateId) || plateId == Catalog.DefaultFor("nameplate"))) name.style.color = Css(st.color, Tokens.GoldText);
            float size = Mathf.Clamp(name.resolvedStyle.fontSize > 0 ? name.resolvedStyle.fontSize * 0.75f : 12f, 11f, 16f);
            VisualElement pill = VipPill(size);
            pill.name = "vip-badge-" + name.GetHashCode();
            pill.style.position = Position.Absolute;
            name.parent.Add(pill);
            // after the name's own width, on its middle line (laid out once the text is measured)
            name.schedule.Execute(() =>
            {
                float w = name.MeasureTextSize(name.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                Rect r = name.layout;
                bool centred = name.resolvedStyle.unityTextAlign == TextAnchor.MiddleCenter || name.resolvedStyle.unityTextAlign == TextAnchor.UpperCenter;
                float left = centred ? r.x + r.width / 2f + w / 2f : r.x + w;
                pill.style.left = left + 6;
                pill.style.top = r.y + (r.height - size) / 2f;
            });
        }

        /// <summary>The VIP page: what it gives, what it costs, how it renews; subscribe, restore, manage; today's gold; the extra shelf.</summary>
        public static void VipShop()
        {
            VipEntry cfg = Catalog.Vip;
            if (cfg == null) return;
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Mağaza"), "Kiy", "VIP", () => _ui.Pop(), out body);
            page.name = "vip";
            Action fill = null;
            fill = () =>
            {
                if (page.panel == null && body.childCount > 0) return;
                body.Clear();
                VipInfo v = VipState;
                bool on = v != null && v.active;
                string price = VipPriceText(cfg);
                body.Add(Wallet(false));
                body.Add(VipHero(cfg, v, price));

                body.Add(VipSection(Loc.T("Nə verir")));
                body.Add(VipBenefit("coin", Loc.F("Hər gün {0} qızıl", cfg.dailyGold), Loc.T("Lobbidə gündə bir dəfə götür")));
                body.Add(VipBenefit(null, Loc.T("VIP nişanı və ad rəngi"), Loc.T("Rəqiblər VS-də, matçda və liqa cədvəlində görür")));
                body.Add(VipBenefit("chalk", Loc.T("Profil otağında əlavə vitrin"), Loc.T("İkinci rəf: daha bir dekor göstər")));
                CatalogEntry month = v != null && !string.IsNullOrEmpty(v.monthItem) ? Catalog.Get(v.monthItem) : null;
                body.Add(VipBenefit(null, Loc.T("Ayın VIP əşyası"), month != null
                    ? Loc.F("{0}: həmişəlik səndə qalır", month.Name) + (v.monthOwned ? "  ✓" : "")
                    : Loc.T("Hər ay yalnız VIP üçün çərçivə və ya ad lövhəsi; həmişəlik qalır")));

                if (on && v.claimable && v.dailyGold > 0)
                {
                    VisualElement claim = Kit.Button(Loc.F("+{0} qızıl götür", v.dailyGold), "gold", () => _send(new Msg { t = "vip_claim" }), 50);
                    claim.style.marginTop = 16;
                    body.Add(claim);
                }
                if (on) body.Add(VipExtraShelf());
                if (!on)
                {
                    VisualElement buy = Kit.Button(Loc.F("Abunə ol · {0}", Loc.F("{0} / ay", price)), "gold", () =>
                        Confirm(VipPill(30), Loc.T("Kiy VIP"), Loc.T("Aylıq abunə · avtomatik yenilənir"), 0, 0, Loc.F("{0} / ay", price), () => _buyProduct(cfg.product)), 54);
                    buy.style.marginTop = 18;
                    body.Add(buy);
                }

                var row = Kit.Row();
                row.style.marginTop = 12;
                VisualElement restore = Kit.Button(Loc.T("Alışları bərpa et"), "line", () =>
                {
                    if (RestorePurchases != null) RestorePurchases();
                    _send(new Msg { t = "vip" });
                }, 44);
                restore.style.flexGrow = 1; restore.style.flexBasis = 0;
                VisualElement manage = Kit.Button(Loc.T("Abunəliyi idarə et"), "line", () => Application.OpenURL(VipManageUrl(cfg.product)), 44);
                manage.style.flexGrow = 1; manage.style.flexBasis = 0; manage.style.marginLeft = 10;
                row.Add(restore); row.Add(manage);
                body.Add(row);

                body.Add(VipTerms(price, cfg));
                body.Add(Note());
            };
            Action changed = () => fill();
            VipChanged += changed;
            page.RegisterCallback<DetachFromPanelEvent>(_ => VipChanged -= changed);
            Live(page, () => fill());
            fill();
            _ui.Push(page);
            _send(new Msg { t = "vip" });
        }

        static string VipPriceText(VipEntry cfg)
        {
            string store = StorePrice != null ? StorePrice(cfg.product) : null;
            return !string.IsNullOrEmpty(store) ? store : "$" + cfg.priceUsd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        static VisualElement VipHero(VipEntry cfg, VipInfo v, string price)
        {
            var card = new VisualElement();
            card.style.marginTop = 12; card.style.paddingTop = 20; card.style.paddingBottom = 18; card.style.paddingLeft = 18; card.style.paddingRight = 18;
            card.style.alignItems = Align.Center;
            card.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.2f, 0.15f, 0.07f), new Color(0.06f, 0.055f, 0.05f), true));
            Kit.Radius(card, 22);
            Kit.Border(card, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.5f));
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(glow, 175 - 110 - 18, -60, 220, 200);
            glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.95f, 0.78f, 0.42f, 0.28f)));
            card.Add(glow);
            card.Add(VipPill(34));
            Label name = Kit.Text(Me.Name, 22, Tokens.Ivory, Kit.Serif(), TextAnchor.MiddleCenter);
            name.style.marginTop = 12;
            CosmeticStyle st = Catalog.Style(cfg.badge);
            if (st != null) name.style.color = Css(st.color, Tokens.GoldText);
            card.Add(name);
            string line;
            if (v != null && v.active)
            {
                string until = DateTimeOffset.FromUnixTimeSeconds(v.expiresAt).ToLocalTime().ToString("dd.MM.yyyy");
                line = v.state == "canceled" ? Loc.F("Ləğv edilib · {0} tarixinədək qalır", until)
                    : v.state == "grace" ? Loc.F("Ödəniş gözlənilir · {0} tarixinədək davam edir", until)
                    : Loc.F("Aktivdir · {0} tarixində yenilənir", until);
            }
            else if (v != null && v.state == "refunded") line = Loc.T("Ödəniş geri qaytarılıb");
            else if (v != null && v.state == "expired") line = Loc.T("Müddəti bitib");
            else line = Loc.F("{0} / ay · istədiyin vaxt ləğv et", price);
            Label l = Kit.Text(line, 12.5f, v != null && v.active ? Tokens.Emerald : Tokens.Ivory2, Kit.Inter(600), TextAnchor.MiddleCenter);
            l.style.marginTop = 6; l.style.whiteSpace = WhiteSpace.Normal;
            card.Add(l);
            return card;
        }

        static Label VipSection(string title)
        {
            Label s = Kit.Caps("◆  " + title, Tokens.GoldText);
            s.style.marginTop = 22; s.style.marginBottom = 4;
            return s;
        }

        static VisualElement VipBenefit(string icon, string title, string sub)
        {
            var row = Kit.Row();
            row.style.paddingTop = 10; row.style.paddingBottom = 10;
            row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            mark.style.width = 34; mark.style.height = 34; mark.style.alignItems = Align.Center; mark.style.justifyContent = Justify.Center;
            mark.style.backgroundColor = new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.12f);
            Kit.Radius(mark, 17);
            mark.Add(icon != null ? Kit.Icon(icon, 20) : VipPill(14));
            row.Add(mark);
            row.Add(Kit.Gap(12));
            var col = new VisualElement { pickingMode = PickingMode.Ignore };
            col.style.flexShrink = 1;
            col.Add(Kit.Text(title, 14.5f, Tokens.Ivory, Kit.Inter(700)));
            Label s = Kit.Text(sub, 11.5f, Tokens.TextMuted, Kit.Inter(500));
            s.style.whiteSpace = WhiteSpace.Normal;
            col.Add(s);
            row.Add(col);
            return row;
        }

        /// <summary>The extra showcase: put one more owned shelf in the profile room (slot room_shelf2), or take it off.</summary>
        static VisualElement VipExtraShelf()
        {
            var box = new VisualElement();
            box.Add(VipSection(Loc.T("Əlavə vitrin")));
            string now = Me.Loadout.ContainsKey("room_shelf2") ? Me.Loadout["room_shelf2"] : null;
            var shelves = new List<CatalogEntry>();
            foreach (CatalogEntry e in Catalog.Items) if (e.slot == "room_shelf" && Me.Owns(e.id) && e.id != Me.Equipped("room_shelf")) shelves.Add(e);
            if (shelves.Count == 0)
            {
                Label none = Kit.Text(Loc.T("Profil rəfi al və burada ikinci vitrinə qoy"), 12, Tokens.TextMuted, Kit.Inter(500));
                none.style.whiteSpace = WhiteSpace.Normal;
                box.Add(none);
                return box;
            }
            foreach (CatalogEntry e in shelves)
            {
                CatalogEntry item = e;
                bool worn = now == e.id;
                var row = Kit.Row();
                row.style.height = 48; row.style.justifyContent = Justify.SpaceBetween;
                row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
                row.Add(Kit.Text(e.Name, 14, Tokens.Ivory, Kit.Inter(600)));
                VisualElement b = Kit.Button(worn ? Loc.T("Çıxart") : Loc.T("Qoy"), worn ? "line" : "gold",
                    () => _send(new Msg { t = "equip", code = worn ? "" : item.id, slot = "room_shelf2" }), 34);
                b.style.width = 96;
                row.Add(b);
                box.Add(row);
            }
            return box;
        }

        /// <summary>What the App Store and Google Play want said next to a subscription: length, price, auto-renewal, how to cancel.</summary>
        static VisualElement VipTerms(string price, VipEntry cfg)
        {
            var box = new VisualElement();
            box.style.marginTop = 18;
            bool apple = Application.platform == RuntimePlatform.IPhonePlayer;
            string account = apple ? Loc.T("Apple ID hesabından") : Loc.T("Google Play hesabından");
            Label t = Kit.Text(Loc.F("Kiy VIP aylıq abunədir: {0} hər ay {1} çıxılır. Cari dövr bitməzdən ən azı 24 saat əvvəl ləğv edilməsə, abunə avtomatik yenilənir. Ləğv etmək və idarə etmək üçün: mağaza hesabının Abunəliklər bölməsi. Ləğv etsən, VIP ödənilmiş dövrün sonunadək qalır.", price, account),
                11, Tokens.TextMuted, Kit.Inter(500));
            t.style.whiteSpace = WhiteSpace.Normal;
            box.Add(t);
            var links = Kit.Row();
            links.style.marginTop = 8;
            if (!string.IsNullOrEmpty(cfg.termsUrl)) links.Add(VipLink(Loc.T("İstifadə şərtləri"), cfg.termsUrl));
            if (!string.IsNullOrEmpty(cfg.privacyUrl)) { links.Add(Kit.Gap(16)); links.Add(VipLink(Loc.T("Məxfilik siyasəti"), cfg.privacyUrl)); }
            box.Add(links);
            return box;
        }

        static Label VipLink(string text, string url)
        {
            Label l = Kit.Text(text, 11.5f, Tokens.GoldText, Kit.Inter(600));
            l.pickingMode = PickingMode.Position;
            l.RegisterCallback<ClickEvent>(_ => Application.OpenURL(url));
            return l;
        }

        static string VipManageUrl(string product)
        {
            if (Application.platform == RuntimePlatform.Android)
                return "https://play.google.com/store/account/subscriptions?sku=" + Uri.EscapeDataString(product) + "&package=" + Uri.EscapeDataString(Application.identifier);
            return "https://apps.apple.com/account/subscriptions";
        }
    }
}
