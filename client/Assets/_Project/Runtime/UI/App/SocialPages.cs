using System;
using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Where you play from (country and city, for the league table's country and city lists) and your club
    /// (create, join with a code, members, leave). Both are drawn in the design's style with Kit.
    /// </summary>
    public static class SocialPages
    {
        static UiApp _ui;
        static Action<Msg> _send;

        public static void Init(UiApp ui, Action<Msg> send) { _ui = ui; _send = send; }

        // the countries most players will come from first; the code is ISO 3166 alpha-2
        static readonly string[][] Countries =
        {
            new[] { "AZ", "Azərbaycan" }, new[] { "TR", "Türkiyə" }, new[] { "RU", "Rusiya" }, new[] { "GE", "Gürcüstan" },
            new[] { "KZ", "Qazaxıstan" }, new[] { "UZ", "Özbəkistan" }, new[] { "UA", "Ukrayna" }, new[] { "DE", "Almaniya" },
            new[] { "GB", "Böyük Britaniya" }, new[] { "US", "ABŞ" },
        };

        static readonly string[] AzCities = { "Bakı", "Gəncə", "Sumqayıt", "Mingəçevir", "Naxçıvan", "Şirvan", "Lənkəran", "Şəki", "Quba", "Xırdalan", "Şamaxı", "Qəbələ" };

        public static string CountryName(string code)
        {
            foreach (string[] c in Countries) if (c[0] == code) return Loc.T(c[1]);
            return code;
        }

        // ---------------------------------------------------------------- country and city

        public static void Place()
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Liqa cədvəli üçün"), Loc.T("Haradan"), Loc.T("oynayırsan?"), () => _ui.Pop(), out body);
            string country = string.IsNullOrEmpty(Prog.State.country) ? "AZ" : Prog.State.country;
            string city = Prog.State.city ?? "";
            TextField cityField = null;
            Action fill = null;
            fill = () =>
            {
                body.Clear();
                body.Add(Section(Loc.T("Ölkə")));
                var wrap = Wrap();
                foreach (string[] c in Countries)
                {
                    string code = c[0];
                    wrap.Add(Chip(Loc.T(c[1]), code == country, () => { country = code; if (code != "AZ" && Array.IndexOf(AzCities, city) >= 0) city = ""; fill(); }));
                }
                body.Add(wrap);
                body.Add(Section(Loc.T("Şəhər")));
                if (country == "AZ")
                {
                    var cities = Wrap();
                    foreach (string c in AzCities)
                    {
                        string name = c;
                        cities.Add(Chip(Loc.T(c), name == city, () => { city = name; fill(); }));
                    }
                    body.Add(cities);
                }
                cityField = Field(Loc.T("Şəhərin adı"), city, 32);
                cityField.RegisterValueChangedCallback(ev => city = ev.newValue);
                body.Add(cityField);
                VisualElement save = Kit.Button(Loc.T("Yadda saxla"), "gold", () =>
                {
                    string c = (city ?? "").Trim();
                    if (c.Length == 0) { _ui.Toast(Loc.T("Şəhəri seç və ya yaz")); return; }
                    _send(new Msg { t = "set_place", country = country, city = c });
                    _send(new Msg { t = "progress" });
                    if (Prog.BoardScope == "country" || Prog.BoardScope == "city") _send(new Msg { t = "leaderboard", code = Prog.BoardScope, game = Prog.BoardGame });
                    _ui.Pop();
                });
                save.style.marginTop = 22;
                body.Add(save);
            };
            fill();
            _ui.Push(page);
        }

        // ---------------------------------------------------------------- club

        public static void Club()
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Birlikdə oynayın"), Loc.T("Sənin"), Loc.T("klubun"), () => _ui.Pop(), out body);
            page.name = "club";
            Action changed = null;
            changed = () =>
            {
                if (page.panel == null && body.childCount > 0) return;
                body.Clear();
                ClubInfo c = Prog.Club;
                if (c == null || string.IsNullOrEmpty(c.name)) { NoClub(body); return; }

                VisualElement head = Kit.Card(true);
                head.style.height = 128; head.style.marginTop = 4;
                VisualElement gem = Kit.Gem(2, 52, false);
                Kit.Abs(gem, 18, 20);
                head.Add(gem);
                Label name = Kit.Text(c.name, 24, Tokens.Ivory, Kit.Serif());
                Kit.Abs(name, 86, 18, 250, 34);
                head.Add(name);
                Label members = Kit.Text(Loc.F("{0} üzv", c.members.Length), 12, Tokens.TextMuted, Kit.Inter(600));
                Kit.Abs(members, 86, 54);
                head.Add(members);
                // the code friends use to join
                var code = Kit.Row();
                Kit.Abs(code, 86, 82);
                code.Add(Kit.Caps(Loc.T("Kod"), Tokens.TextMuted, 9));
                code.Add(Kit.Gap(8));
                code.Add(Kit.Text(c.code, 18, Tokens.GoldText, Kit.Inter(800)));
                head.Add(code);
                VisualElement copy = Kit.Button(Loc.T("Köçür"), "line", () => { GUIUtility.systemCopyBuffer = c.code; _ui.Toast(Loc.T("Kod köçürüldü")); }, 36);
                Kit.Abs(copy, 246, 78, 86);
                head.Add(copy);
                body.Add(head);

                body.Add(Section(Loc.T("Üzvlər")));
                int rank = 0;
                var sorted = new List<MemberInfo>(c.members);
                sorted.Sort((a, b) => b.rating.CompareTo(a.rating));
                foreach (MemberInfo m in sorted) body.Add(MemberRow(++rank, m));
                if (c.week != null) WeekLeague(body, c.week);   // the club weekly league
                body.Add(ClubFeedView.Section(_send));   // what the members did, newest first

                VisualElement leave = Kit.Button(Loc.T("Klubdan çıx"), "dark", () =>
                {
                    StorePages.Ask(Loc.T("Klubdan çıxırsan?"), Loc.F("{0} klubundan çıxacaqsan. Yenidən qoşulmaq üçün kod lazım olacaq.", c.name),
                        Loc.T("Çıx"), true, () => _send(new Msg { t = "club_leave" }));
                }, 48);
                leave.style.marginTop = 22;
                body.Add(leave);
            };
            Prog.Changed += changed;
            page.RegisterCallback<DetachFromPanelEvent>(_ => Prog.Changed -= changed);
            changed();
            _send(new Msg { t = "club" });
            _ui.Push(page);
        }

        static void NoClub(ScrollView body)
        {
            VisualElement create = Kit.Card(true);
            create.style.height = 178; create.style.marginTop = 4;
            Label t = Kit.Text(Loc.T("Klub yarat"), 20, Tokens.Ivory, Kit.Serif());
            Kit.Abs(t, 18, 16);
            create.Add(t);
            Label s = Kit.Text(Loc.T("30 nəfərə qədər; klub cədvəlində birlikdə yarışırsınız"), 12, Tokens.TextMuted, Kit.Inter(500));
            Kit.Abs(s, 18, 46);
            create.Add(s);
            TextField name = Field(Loc.T("Klubun adı"), "", 20);
            Kit.Abs(name, 18, 72, 314, 44);
            create.Add(name);
            VisualElement go = Kit.Button(Loc.T("Yarat"), "gold", () =>
            {
                string n = (name.value ?? "").Trim();
                if (n.Length < 3) { _ui.Toast(Loc.T("Ad ən azı 3 hərf olmalıdır")); return; }
                _send(new Msg { t = "club_create", name = n });
            }, 44);
            Kit.Abs(go, 18, 124, 314);
            create.Add(go);
            body.Add(create);

            VisualElement join = Kit.Card(false);
            join.style.height = 150; join.style.marginTop = 14;
            Label jt = Kit.Text(Loc.T("Kluba qoşul"), 20, Tokens.Ivory, Kit.Serif());
            Kit.Abs(jt, 18, 16);
            join.Add(jt);
            TextField code = Field(Loc.T("6 simvollu kod"), "", 6);
            Kit.Abs(code, 18, 50, 314, 44);
            join.Add(code);
            VisualElement j = Kit.Button(Loc.T("Qoşul"), "line", () =>
            {
                string c = (code.value ?? "").Trim().ToUpperInvariant();
                if (c.Length != 6) { _ui.Toast(Loc.T("Kod 6 simvoldur")); return; }
                _send(new Msg { t = "club_join", code = c });
            }, 44);
            Kit.Abs(j, 18, 100, 314);
            join.Add(j);
            body.Add(join);
        }

        /// <summary>The club weekly league: this club's points and place, then the top clubs (members' wins score; the result goes to the feed).</summary>
        static void WeekLeague(VisualElement body, ClubWeekInfo w)
        {
            body.Add(Section(Loc.T("Həftəlik liqa")));
            string line = w.place > 0 ? Loc.F("{0} xal · {1}. yer", w.points, w.place) : Loc.T("Bu həftə hələ xal yoxdur: üzvlərin qələbələri klubuna xal gətirir");
            Label mine = Kit.Text(line, 13, Tokens.TextMuted, Kit.Inter(600));
            mine.style.marginBottom = 6; mine.style.whiteSpace = WhiteSpace.Normal;
            body.Add(mine);
            foreach (ClubWeekRow r in w.top)
            {
                var row = Kit.Row();
                row.style.height = 40;
                row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
                Label place = Kit.Text(r.place.ToString(), 14, r.place <= 3 ? Tokens.GoldText : Tokens.TextMuted, Kit.Inter(800));
                place.style.width = 30;
                row.Add(place);
                Label n = Kit.Text(r.name, 15, r.mine ? Tokens.GoldText : Tokens.Ivory, Kit.Inter(700));
                n.style.flexGrow = 1; n.style.flexShrink = 1;
                // a long club name ends in "…" and leaves room for the points
                n.style.overflow = Overflow.Hidden; n.style.textOverflow = TextOverflow.Ellipsis;
                row.Add(n);
                Label pts = Kit.Text(Screens.Num(r.points), 15, Tokens.Ivory, Kit.Inter(700));
                pts.style.flexShrink = 0; pts.style.marginLeft = 10;
                row.Add(pts);
                body.Add(row);
            }
        }

        static VisualElement MemberRow(int rank, MemberInfo m)
        {
            var row = Kit.Row();
            row.style.height = 52;
            row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
            bool me = m.name == Me.Name;
            row.Add(Kit.Text(rank.ToString(), 14, rank <= 3 ? Tokens.GoldText : Tokens.TextMuted, Kit.Inter(800)));
            row[0].style.width = 30;
            VisualElement av = Kit.Avatar(m.name, 34, Kit.ColorFor(m.name), me);
            row.Add(av);
            Screens.TapVisit(row, m.handle, me);
            row.Add(Kit.Gap(12));
            Label n = Kit.Text(m.name, 15, me ? Tokens.GoldText : Tokens.Ivory, Kit.Inter(700));
            n.style.flexGrow = 1;
            row.Add(n);
            if (m.online)
            {
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.style.width = 8; dot.style.height = 8; dot.style.marginRight = 10;
                Kit.Radius(dot, 4);
                dot.style.backgroundColor = Tokens.Emerald;
                row.Add(dot);
            }
            row.Add(Kit.Text(Screens.Num(m.rating), 15, Tokens.Ivory, Kit.Inter(700)));
            return row;
        }

        // ---------------------------------------------------------------- pieces

        static Label Section(string text)
        {
            Label l = Kit.Caps("◆  " + text, Tokens.GoldText);
            l.style.marginTop = 22; l.style.marginBottom = 10;
            return l;
        }

        static VisualElement Wrap()
        {
            var w = new VisualElement { pickingMode = PickingMode.Ignore };
            w.style.flexDirection = FlexDirection.Row;
            w.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap;
            return w;
        }

        static VisualElement Chip(string text, bool on, Action tap)
        {
            var chip = new VisualElement();
            chip.style.height = 34; chip.style.paddingLeft = 14; chip.style.paddingRight = 14;
            chip.style.marginRight = 8; chip.style.marginBottom = 8;
            chip.style.justifyContent = Justify.Center;
            Kit.Radius(chip, 17);
            if (on) chip.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.99f, 0.91f, 0.71f), new Color(0.85f, 0.66f, 0.31f), true));
            else { chip.style.backgroundColor = Tokens.Surface2; Kit.Border(chip, 1, Tokens.Hairline2); }
            Label l = Kit.Text(text, 14, on ? new Color(0.14f, 0.09f, 0.02f) : Tokens.Ivory2, Kit.Inter(600));
            chip.Add(l);
            Kit.Tap(chip, tap);
            return chip;
        }

        public static TextField Field(string placeholder, string value, int max)
        {
            var f = new TextField { value = value ?? "", maxLength = max };
            f.textEdition.placeholder = placeholder;
            f.style.height = 44; f.style.marginLeft = 0; f.style.marginRight = 0;
            f.style.unityFontDefinition = FontDefinition.FromFont(Kit.Inter(600));
            f.style.fontSize = 15;
            VisualElement box = f.Q(className: TextField.inputUssClassName);
            if (box != null)
            {
                box.style.backgroundColor = new Color(0, 0, 0, 0.32f);
                Kit.Border(box, 1, Tokens.Hairline2);
                Kit.Radius(box, 12);
                box.style.paddingLeft = 14;
                box.style.color = Tokens.Ivory;
                box.style.unityFontDefinition = FontDefinition.FromFont(Kit.Inter(600));
                box.style.fontSize = 15;
            }
            return f;
        }
    }
}
