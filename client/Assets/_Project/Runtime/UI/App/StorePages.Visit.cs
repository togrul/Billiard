using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Someone else's profile room (a tap on them in the league table or a club): their avatar and frame, name in their
    /// nameplate, league and numbers, what they play with, and a heart to like the room (tap again to take it back).
    /// </summary>
    public static partial class StorePages
    {
        static string _visiting;

        public static void RequestVisit(string handle)
        {
            if (string.IsNullOrEmpty(handle)) return;
            _visiting = handle;
            _send(new Msg { t = "visit", code = handle });
        }

        /// <summary>The server's answer to visit / like: the page opens, or the open one refreshes.</summary>
        public static void ShowVisit(VisitInfo v)
        {
            if (v == null || v.handle != _visiting) return;
            var look = Me.Parse(v.loadout);
            string Wears(string slot) { string id; return look.TryGetValue(slot, out id) && !string.IsNullOrEmpty(id) ? id : Catalog.DefaultFor(slot); }
            Faces.Set(v.name, Wears("avatar"), Wears("frame"));

            VisualElement open = _ui.Layer.Q("visit");
            ScrollView body;
            VisualElement page;
            if (open != null && open.userData as string == v.handle) { page = open; body = page.Q<ScrollView>(); body.Clear(); }
            else
            {
                page = Kit.Page(Loc.T("Profil otağı"), v.name, null, () => { _visiting = null; _ui.Pop(); }, out body);
                page.name = "visit";
                page.userData = v.handle;
                _ui.Push(page);
            }

            // the room: their wall behind them, the avatar in its frame, the name in its plate
            var hero = new VisualElement { pickingMode = PickingMode.Ignore };
            hero.style.marginTop = 4; hero.style.height = 290; hero.style.alignItems = Align.Center;
            hero.style.overflow = Overflow.Hidden;
            Kit.Radius(hero, 22);
            Kit.Border(hero, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.22f));
            Texture2D wall = Catalog.Art(Wears("room_wall"));
            if (wall != null)
            {
                VisualElement w = Kit.Picture(wall, Width, 290);
                Cover(w);
                w.style.position = Position.Absolute;
                hero.Add(w);
                var veil = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(veil, 0, 0, Width, 290);
                veil.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.03f, 0.02f, 0.01f, 0.35f), new Color(0.03f, 0.02f, 0.01f, 0.92f), true));
                hero.Add(veil);
            }
            else hero.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.08f, 0.071f, 0.063f), new Color(0.043f, 0.039f, 0.035f), true));
            VisualElement av = FramedAvatar(v.name, 132, Wears("frame"), null, Wears("avatar"));
            av.style.marginTop = 26;
            hero.Add(av);
            Label title = Kit.Text("", 9, Tokens.TextMuted, Kit.Inter(700), TextAnchor.MiddleCenter);
            title.style.letterSpacing = 18f; title.style.marginTop = 10;
            hero.Add(title);
            Label name = Kit.Text(v.name, 26, Tokens.Ivory, Kit.Serif(), TextAnchor.MiddleCenter);
            hero.Add(name);
            Nameplate(name, title, Wears("nameplate"));
            if (string.IsNullOrEmpty(title.text)) title.style.display = DisplayStyle.None;
            LeagueEntry next, league = Catalog.League(v.rating, out next);
            string place = string.IsNullOrEmpty(v.city) ? v.country : v.city;
            Label sub = Kit.Text(Loc.T(league.name) + " " + league.roman + " · " + Screens.Num(v.rating) + (string.IsNullOrEmpty(place) ? "" : " · " + place),
                13, Tokens.GoldText, Kit.Inter(600), TextAnchor.MiddleCenter);
            sub.style.marginTop = 2;
            hero.Add(sub);
            body.Add(hero);

            // the heart
            var like = Kit.Row();
            like.style.marginTop = 14; like.style.height = 54; like.style.justifyContent = Justify.Center;
            like.style.backgroundColor = v.liked ? new Color(0.9f, 0.28f, 0.3f, 0.16f) : new Color(1, 1, 1, 0.04f);
            Kit.Radius(like, 16);
            Kit.Border(like, 1, v.liked ? new Color(0.9f, 0.28f, 0.3f, 0.6f) : Tokens.Hairline2);
            Label heart = Kit.Text(v.liked ? "♥" : "♡", 22, v.liked ? new Color(0.95f, 0.36f, 0.38f) : Tokens.Ivory2, Kit.Inter(700), TextAnchor.MiddleCenter);
            like.Add(heart);
            like.Add(Kit.Gap(10));
            like.Add(Kit.Text(Loc.F("{0} bəyənmə", Screens.Num(v.likes)), 15, Tokens.Ivory, Kit.Inter(700)));
            if (!v.me)
            {
                like.Add(Kit.Gap(10));
                like.Add(Kit.Text(Loc.T(v.liked ? "· bəyəndin" : "· bəyən"), 13, Tokens.TextMuted, Kit.Inter(600)));
                Kit.Tap(like, () => { Tween.Pop(heart, 320, 0, 0.6f); _send(new Msg { t = "like", code = v.handle }); });
            }
            body.Add(like);

            // numbers
            var stats = Kit.Row();
            stats.style.marginTop = 14; stats.style.justifyContent = Justify.SpaceAround;
            int games = v.wins + v.losses;
            foreach (var s in new[] { new[] { Screens.Num(games), "MATÇ" }, new[] { (games > 0 ? Mathf.RoundToInt(100f * v.wins / games) : 0) + "%", "QƏLƏBƏ %" }, new[] { Screens.Num(v.wins), "QƏLƏBƏ" }, new[] { v.level.ToString(), "SƏVİYYƏ" } })
            {
                var col = new VisualElement { pickingMode = PickingMode.Ignore };
                col.style.alignItems = Align.Center;
                col.Add(Kit.Text(s[0], 20, Tokens.Ivory, Kit.Inter(800), TextAnchor.MiddleCenter));
                Label cap = Kit.Text(Loc.T(s[1]), 9, Tokens.TextMuted, Kit.Inter(700), TextAnchor.MiddleCenter);
                cap.style.letterSpacing = 14f; cap.style.marginTop = 4;
                col.Add(cap);
                stats.Add(col);
            }
            body.Add(stats);

            // what they play with
            body.Add(Section(Loc.T("Oynadığı")));
            foreach (var slot in new[] { new[] { "cue", "Kiy" }, new[] { "table", "Stol" }, new[] { "balls", "Daş dəsti" } })
            {
                CatalogEntry e = Catalog.Get(Wears(slot[0]));
                if (e == null) continue;
                var row = Kit.Row();
                row.style.height = 66; row.style.marginTop = 8; row.style.paddingLeft = 10; row.style.paddingRight = 12;
                row.style.backgroundColor = new Color(1, 1, 1, 0.035f);
                Kit.Radius(row, 14);
                Texture2D tex = e.type == "cue" ? Catalog.Art(e.id) : Catalog.Card(e.id);
                VisualElement pic = Kit.Picture(tex, e.type == "cue" ? 120 : 74, e.type == "cue" ? 26 : 50);
                if (e.type == "cue") Fit(pic); else Cover(pic);
                Kit.Radius(pic, 8);
                row.Add(pic);
                row.Add(Kit.Gap(12));
                var col = new VisualElement { pickingMode = PickingMode.Ignore };
                col.style.flexShrink = 1;
                col.Add(Kit.Caps(Loc.T(slot[1]), Tokens.TextMuted, 8.5f));
                Label n = Kit.Text(e.Name, 15, e.rarity == "mythic" || e.rarity == "legendary" ? Tokens.GoldText : Tokens.Ivory, Kit.Inter(700));
                n.style.marginTop = 3;
                col.Add(n);
                row.Add(col);
                var grow = new VisualElement { pickingMode = PickingMode.Ignore }; grow.style.flexGrow = 1;
                row.Add(grow);
                row.Add(Rarity(e.rarity));
                body.Add(row);
            }
            body.Add(Note());
        }
    }
}
