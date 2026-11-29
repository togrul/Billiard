using System;
using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The avatar studio (docs/design/kiy-animated/Animasiyali.html, the phone on the right): the player's avatar as
    /// others see it, a picture tab and a frame tab, and one button that wears, buys (two taps) or says it is worn.
    /// Opened by tapping the avatar on the profile. Looks only (docs/adr/0003).
    /// </summary>
    public static partial class StorePages
    {
        const string PictureType = "avatar_pic", FrameType = "avatar_frame";

        /// <param name="select">an item to start on (its tab opens with it chosen)</param>
        public static void Studio(string select = null)
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Profil"), Loc.T("Avatar"), null, () => _ui.Pop(), out body);
            page.name = "studio";
            // what the player is trying on: starts as what they wear
            string picture = Me.Equipped("avatar"), frame = Me.Equipped("frame"), tab = PictureType;
            CatalogEntry start = Catalog.Get(select);
            if (start != null && start.type == FrameType) { frame = start.id; tab = FrameType; }
            else if (start != null && start.type == PictureType) picture = start.id;
            float armed = -10f;
            Action fill = null;
            fill = () =>
            {
                if (page.panel == null && body.childCount > 0) return;
                float scroll = body.scrollOffset.y;
                body.Clear();
                body.Add(Wallet());
                body.Add(StudioHero(picture, frame));
                body.Add(Segments(tab, t => { tab = t; armed = -10f; fill(); }));
                CatalogEntry chosen = Catalog.Get(tab == PictureType ? picture : frame);
                body.Add(StudioGrid(tab, chosen != null ? chosen.id : null, picture, id =>
                {
                    if (tab == PictureType) picture = id; else frame = id;
                    armed = -10f;
                    fill();
                }));
                body.Add(StudioAction(chosen, Time.unscaledTime - armed < 3f, () => { armed = Time.unscaledTime; fill(); }, () => { armed = -10f; }));
                body.Add(Note());
                body.schedule.Execute(() => body.scrollOffset = new Vector2(0, scroll));
            };
            Live(page, () => fill());
            fill();
            _ui.Push(page);
        }

        /// <summary>The avatar as the others will see it, with the name in its nameplate.</summary>
        static VisualElement StudioHero(string picture, string frame)
        {
            var hero = new VisualElement { pickingMode = PickingMode.Ignore };
            hero.style.marginTop = 6;
            hero.style.alignItems = Align.Center;
            hero.style.paddingTop = 20; hero.style.paddingBottom = 18;
            hero.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.08f, 0.071f, 0.063f), new Color(0.043f, 0.039f, 0.035f), true));
            Kit.Radius(hero, 22);
            Kit.Border(hero, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.22f));
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(glow, 60, -30, 230, 230);
            glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.89f, 0.74f, 0.42f, 0.22f)));
            hero.Add(glow);
            hero.Add(FramedAvatar(Me.Name, 150, frame, null, picture));
            Label name = Kit.Text(string.IsNullOrEmpty(Me.Name) ? Loc.T("Sən") : Me.Name, 23, Tokens.Ivory, Kit.Serif(), TextAnchor.MiddleCenter);
            name.style.marginTop = 6;
            Label title = Kit.Text("", 9, Tokens.TextMuted, Kit.Inter(700), TextAnchor.MiddleCenter);
            title.style.letterSpacing = 18f;
            title.style.marginTop = 8;
            hero.Add(title);
            hero.Add(name);
            Nameplate(name, title, Me.Equipped("nameplate"));
            if (string.IsNullOrEmpty(title.text)) title.style.display = DisplayStyle.None;
            Label sub = Kit.Text(Loc.T("Lobbidə, VS-də, matçda və cədvəldə görünür"), 11, Tokens.TextMuted, Kit.Inter(600), TextAnchor.MiddleCenter);
            sub.style.marginTop = 4;
            hero.Add(sub);
            return hero;
        }

        /// <summary>Şəkil | Çərçivə, the design's gold pill on the chosen one.</summary>
        static VisualElement Segments(string tab, Action<string> pick)
        {
            var seg = Kit.Row();
            seg.style.marginTop = 16; seg.style.height = 44;
            seg.style.paddingLeft = 4; seg.style.paddingRight = 4; seg.style.paddingTop = 4; seg.style.paddingBottom = 4;
            seg.style.backgroundColor = new Color(0.071f, 0.071f, 0.078f);
            Kit.Radius(seg, 14);
            Kit.Border(seg, 1, new Color(1, 1, 1, 0.06f));
            foreach (var t in new[] { new[] { PictureType, "Şəkil" }, new[] { FrameType, "Çərçivə" } })
            {
                string id = t[0];
                bool on = id == tab;
                var b = new VisualElement();
                b.style.flexGrow = 1; b.style.flexBasis = 0; b.style.height = 34;
                b.style.alignItems = Align.Center; b.style.justifyContent = Justify.Center;
                Kit.Radius(b, 10);
                if (on) b.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.914f, 0.761f, 0.478f), new Color(0.725f, 0.541f, 0.243f), true));
                b.Add(Kit.Text(Loc.T(t[1]), 13, on ? new Color(0.102f, 0.071f, 0.024f) : Tokens.TextMuted, Kit.Inter(700), TextAnchor.MiddleCenter));
                if (!on) Kit.Tap(b, () => pick(id));
                seg.Add(b);
            }
            return seg;
        }

        /// <summary>Every picture or frame the player can wear or buy, three a row: animated ones first by price, then the rest.</summary>
        static VisualElement StudioGrid(string type, string chosen, string picture, Action<string> choose)
        {
            var items = new List<CatalogEntry>();
            foreach (CatalogEntry e in Catalog.Items)
                if (e.type == type && (Me.Owns(e.id) || e.ForSale)) items.Add(e);
            // the plain one first, then the moving ones from cheapest, then the still frames
            items.Sort((a, b) =>
            {
                int ka = a.isDefault ? 0 : Animated.Has(a.id) ? 1 : 2, kb = b.isDefault ? 0 : Animated.Has(b.id) ? 1 : 2;
                return ka != kb ? ka.CompareTo(kb) : a.Price.CompareTo(b.Price);
            });
            VisualElement grid = Grid();
            grid.style.marginTop = 14;
            const int columns = 3;
            const float gap = 10f;
            float w = Mathf.Floor((Width - 2f - gap * (columns - 1)) / columns);
            for (int i = 0; i < items.Count; i++)
            {
                CatalogEntry e = items[i];
                bool on = e.id == chosen;
                var tile = new VisualElement();
                tile.style.width = w; tile.style.marginRight = i % columns == columns - 1 ? 0 : gap; tile.style.marginBottom = gap;
                tile.style.paddingTop = 8; tile.style.paddingBottom = 9; tile.style.paddingLeft = 6; tile.style.paddingRight = 6;
                tile.style.alignItems = Align.Center;
                tile.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.09f, 0.09f, 0.102f), new Color(0.059f, 0.059f, 0.07f), true));
                Kit.Radius(tile, 14);
                Kit.Border(tile, on ? 1.5f : 1f, on ? Tokens.Gold : Me.Wears(e) ? new Color(Tokens.Emerald.r, Tokens.Emerald.g, Tokens.Emerald.b, 0.6f) : new Color(1, 1, 1, 0.07f));
                var stage = new VisualElement { pickingMode = PickingMode.Ignore };
                stage.style.height = 80; stage.style.alignSelf = Align.Stretch;
                stage.style.alignItems = Align.Center; stage.style.justifyContent = Justify.Center;
                stage.Add(type == FrameType ? FramedAvatar(Me.Name, 74, e.id, null, picture) : Kit.Avatar(Me.Name, 66, Kit.ColorFor(Me.Name), false, e.id, false));
                tile.Add(stage);
                Label n = Kit.Text(e.Name, 12, e.rarity == "mythic" || e.rarity == "legendary" ? Tokens.GoldText : Tokens.Ivory, Kit.Serif(), TextAnchor.MiddleCenter);
                n.style.marginTop = 4; n.style.overflow = Overflow.Hidden; n.style.textOverflow = TextOverflow.Ellipsis; n.style.maxWidth = w - 12;
                tile.Add(n);
                VisualElement st = State(e, 11);
                st.style.marginTop = 3;
                tile.Add(st);
                // a coloured hairline under the stage says how rare it is
                var line = new VisualElement { pickingMode = PickingMode.Ignore };
                Color rc = Catalog.RarityColor(e.rarity);
                Kit.Abs(line, w * 0.3f, 0, w * 0.4f, 2);
                line.style.backgroundColor = new Color(rc.r, rc.g, rc.b, e.isDefault ? 0f : 0.8f);
                Kit.Radius(line, 1);
                tile.Add(line);
                string id = e.id;
                Kit.Tap(tile, () => choose(id));
                grid.Add(tile);
                Tween.FadeIn(tile, 200, Mathf.Min(i, 9) * 25f, 6);
            }
            return grid;
        }

        /// <summary>The item as the confirmation shows it: a picture on the player's own disc, or a frame round it.</summary>
        static VisualElement Preview(CatalogEntry e)
        {
            if (e.type == FrameType) return FramedAvatar(Me.Name, 96, e.id, null, Me.Equipped("avatar"));
            if (e.type == PictureType) return Kit.Avatar(Me.Name, 92, Kit.ColorFor(Me.Name), true, e.id, false);
            Texture2D tex = Catalog.Card(e.id);
            VisualElement pic = Kit.Picture(tex, 200, 110);
            Cover(pic);
            Kit.Radius(pic, 12);
            return pic;
        }

        /// <summary>"Al ·" and the price with its coin (or chalk cube), as every price in the store is written.</summary>
        static VisualElement PriceButton(string words, CatalogEntry e, string kind, Action tap)
        {
            VisualElement b = Kit.Button("", kind, tap, 52);
            b.Q<Label>("label").RemoveFromHierarchy();
            Color ink = kind == "gold" ? new Color(0.141f, 0.090f, 0.020f) : Tokens.Gold;
            var row = Kit.Row();
            row.pickingMode = PickingMode.Ignore;
            row.Add(Kit.Text(Loc.T(words), 15, ink, Kit.Inter(700)));
            row.Add(Kit.Gap(8));
            row.Add(Kit.Amount(e.gold > 0 ? 0 : e.Price, e.gold > 0 ? e.Price : 0, 15, ink));
            b.Add(row);
            return b;
        }

        /// <summary>Taxılıb / Tax / Al · price, and "Təsdiqlə" on the second tap; not enough gold says so.</summary>
        static VisualElement StudioAction(CatalogEntry e, bool confirming, Action arm, Action disarm)
        {
            if (e == null) return Kit.Gap(1, 1);
            VisualElement b;
            if (Me.Wears(e))
            {
                b = Kit.Button("✓  " + Loc.T("Taxılıb"), "line", null, 52);
                b.pickingMode = PickingMode.Ignore;
            }
            else if (Me.Owns(e.id))
                b = Kit.Button(Loc.T("Tax"), "gold", () => _send(new Msg { t = "equip", code = e.id, slot = e.slot }), 52);
            else if (e.ForSale)
            {
                int have = e.gold > 0 ? Me.Gold : Me.Chalk;
                if (have < e.Price)
                    b = PriceButton("Al ·", e, "line", () => { _ui.Toast(Loc.F("{0} qızıl çatmır", e.Price - have)); if (e.gold > 0) GoldShop(); });
                else
                    b = PriceButton("Al ·", e, "gold", () => Confirm(Preview(e), e.Name, Catalog.RarityName(e.rarity) + " · " + Catalog.SlotName(e.type), e.chalk, e.gold, null,
                        () => _send(new Msg { t = "buy", code = e.id, key = Guid.NewGuid().ToString("N") })));
            }
            else
            {
                b = Kit.Button(Loc.T(HowToGet(e)), "line", null, 52);
                b.pickingMode = PickingMode.Ignore;
            }
            b.style.marginTop = 8;
            return b;
        }
    }
}
