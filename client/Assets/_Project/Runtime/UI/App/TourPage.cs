using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// "Bakı turu": the tour map. Six venues in order, from the Old City club in Baku to the final in Istanbul, each a card
    /// in its own tint with its masters, their stars and a play button. A venue opens when the stars of the whole tour
    /// reach its count (progression.json "tour"); its prize, a table or a cue, is shown on the card. Works offline: stars
    /// are kept on the phone (<see cref="TourProgress"/>) and the wins are claimed when the server is reachable.
    /// Venue card art: see docs/TOUR.md (what a designer should paint for each venue).
    /// </summary>
    public static class TourPage
    {
        sealed class Look { public Color Tint, Deep; public string Table; }

        // each venue reuses a table of the catalog for its matches, and has a tint of its own on the map
        static Look LookOf(string venue)
        {
            switch (venue)
            {
                case "gence": return new Look { Tint = Hex("#56D3A4"), Deep = Hex("#0A2A1F"), Table = "table_klassik_zumrud" };
                case "seki": return new Look { Tint = Hex("#8DB3FA"), Deep = Hex("#0B1A33"), Table = "table_gece_mavisi" };
                case "lenkeran": return new Look { Tint = Hex("#8ED9CF"), Deep = Hex("#08262A"), Table = "table_xezer" };
                case "naxcivan": return new Look { Tint = Hex("#E0B98A"), Deep = Hex("#2A1C10"), Table = "table_qum_sehrasi" };
                case "istanbul": return new Look { Tint = Hex("#FCE9B6"), Deep = Hex("#2E0B14"), Table = "table_mermer_saray" };
                default: return new Look { Tint = Hex("#F2B45A"), Deep = Hex("#2B1406"), Table = "table_bordo_klub" };
            }
        }

        static Color Hex(string h) { Color c; ColorUtility.TryParseHtmlString(h, out c); return c; }

        /// <summary>The catalog table a venue's matches are played on.</summary>
        public static string VenueTable(string venue) { return LookOf(venue).Table; }

        public static Color VenueTint(string venue) { return LookOf(venue).Tint; }

        public static string GameName(GameMode m)
        {
            return m == GameMode.NineBall ? "9-top" : m == GameMode.Pyramid ? "Piramida" : m == GameMode.Snooker ? "Snuker" : "8-top";
        }

        static UiApp _ui;
        static Action<TourMaster> _play;
        static ScrollView _body;
        static VisualElement _page;

        public static void Init(UiApp ui, Action<TourMaster> play)
        {
            _ui = ui;
            _play = play;
            TourProgress.Changed += () => { if (_page != null && _page.panel != null) Fill(); };
        }

        public static void Open()
        {
            if (_ui == null) return;
            _page = Kit.Page(Loc.T("Tək oyunçu karyerası"), Loc.T("Bakı"), Loc.T("turu"), () => { _page = null; _ui.Pop(); }, out _body);
            _page.name = "tour";
            Fill();
            _ui.Push(_page);
            // open on the venue being played
            TourVenue at = TourProgress.Current;
            if (at.Index > 0) _body.schedule.Execute(() => { VisualElement card = _body.Q("venue-" + at.Id); if (card != null) _body.ScrollTo(card); }).StartingIn(60);
        }

        static void Fill()
        {
            _body.Clear();
            _body.Add(Summary());
            foreach (TourVenue v in TourCatalog.Venues)
            {
                _body.Add(Kit.Gap(0, 14));
                _body.Add(VenueCard(v));
            }
        }

        static VisualElement Summary()
        {
            var card = Kit.Card(true);
            card.style.height = 70;
            card.pickingMode = PickingMode.Ignore;
            var star = new StarMark(true, Tokens.Gold);
            Kit.Abs(star, 16, 17, 36, 36);
            card.Add(star);
            Label total = Kit.Text(TourProgress.Total + " / " + TourCatalog.MaxStars, 22, Tokens.Ivory, Kit.Inter(800));
            Kit.Abs(total, 64, 12, 160, 28);
            card.Add(total);
            int pending = TourProgress.Pending.Length;
            string sub = pending > 0 ? Loc.F("{0} qələbə internet olanda hesablanacaq", pending) : Loc.T("İnternetsiz də oynanılır");
            Label s = Kit.Text(sub, 11, pending > 0 ? Tokens.Amber : Tokens.TextMuted, Kit.Inter(600));
            Kit.Abs(s, 64, 40, 270, 16);
            card.Add(s);
            return card;
        }

        static VisualElement VenueCard(TourVenue v)
        {
            Look look = LookOf(v.Id);
            bool open = TourProgress.IsOpen(v);
            TourVenueDef def = TourProgress.Venue(v.Id);
            var card = new VisualElement { name = "venue-" + v.Id };
            Kit.Radius(card, Tokens.RadiusMd);
            Kit.Border(card, 1, new Color(look.Tint.r, look.Tint.g, look.Tint.b, open ? 0.45f : 0.16f));
            card.style.backgroundImage = new StyleBackground(Kit.Gradient(look.Deep, Tokens.Surface1, true));
            card.style.overflow = Overflow.Hidden;
            card.style.paddingLeft = 16; card.style.paddingRight = 16; card.style.paddingTop = 14; card.style.paddingBottom = 14;

            // head: the stop number, city and club, the venue's stars
            var head = Kit.Row(Align.Center);
            head.style.height = 46;
            VisualElement num = Kit.Hex((v.Index + 1).ToString(), 30, open);
            head.Add(num);
            head.Add(Kit.Gap(12));
            var names = new VisualElement { pickingMode = PickingMode.Ignore };
            names.style.flexGrow = 1;
            var cityRow = Kit.Row(Align.Center);
            cityRow.Add(Kit.Text(Loc.T(v.City), 22, open ? Tokens.Ivory : Tokens.TextMuted, Kit.Serif()));
            if (v.Final) { cityRow.Add(Kit.Gap(8)); cityRow.Add(Kit.Caps(Loc.T("Final"), look.Tint, 10)); }
            names.Add(cityRow);
            names.Add(Kit.Text(Loc.T(v.Club), 11, open ? look.Tint : Tokens.TextMuted2, Kit.Inter(600)));
            head.Add(names);
            if (open)
            {
                head.Add(new StarMark(true, Tokens.Gold) { style = { width = 14, height = 14 } });
                head.Add(Kit.Gap(5));
                head.Add(Kit.Text(TourProgress.VenueStars(v) + "/" + v.Masters.Length * 3, 13, Tokens.Ivory2, Kit.Inter(700)));
            }
            card.Add(head);

            if (!open)
            {
                var lockRow = Kit.Row(Align.Center);
                lockRow.style.marginTop = 10;
                lockRow.Add(new LockMark { style = { width = 14, height = 16 } });
                lockRow.Add(Kit.Gap(8));
                lockRow.Add(Kit.Text(Loc.F("Açmaq üçün {0} ulduz lazımdır", def.unlockStars), 12, Tokens.TextMuted, Kit.Inter(600)));
                card.Add(lockRow);
                card.style.opacity = 0.78f;
            }
            else
            {
                foreach (TourMaster m in v.Masters)
                {
                    card.Add(Kit.Gap(0, 10));
                    card.Add(MasterRow(m, look));
                }
            }

            // the venue's prize for beating all its masters
            CatalogEntry prize = string.IsNullOrEmpty(def.item) ? null : Catalog.Get(def.item);
            if (prize != null)
            {
                var row = Kit.Row(Align.Center);
                row.style.marginTop = 12;
                row.style.paddingTop = 10;
                row.style.borderTopWidth = 1; row.style.borderTopColor = Tokens.Hairline;
                row.Add(Kit.Caps(Loc.T("Mükafat"), Tokens.GoldText, 9));
                row.Add(Kit.Gap(10));
                Label what = Kit.Text(Catalog.LocalName(prize.name, prize.nameEn, prize.nameRu, prize.nameTr) + " · " + Loc.T(prize.slot == "cue" ? "kiy" : "stol"), 12, Tokens.Ivory2, Kit.Inter(700));
                what.style.flexGrow = 1;
                row.Add(what);
                if (TourProgress.Cleared(v)) row.Add(Kit.Text("✓", 14, Tokens.Emerald, Kit.Inter(800)));
                card.Add(row);
            }
            return card;
        }

        static VisualElement MasterRow(TourMaster m, Look look)
        {
            var row = new VisualElement();
            row.style.height = 62;
            Kit.Radius(row, Tokens.RadiusSm);
            row.style.backgroundColor = new Color(0f, 0f, 0f, 0.28f);
            Kit.Border(row, 1, Tokens.Hairline);

            VisualElement av = Kit.Avatar(Loc.T(m.Name), 38, Color.Lerp(look.Deep, look.Tint, 0.35f), m.Index == 3 || m.Id.StartsWith("istanbul"), null, false);
            Kit.Abs(av, 10, 12);
            row.Add(av);
            Label name = Kit.Text(Loc.T(m.Name), 14, Tokens.Ivory, Kit.Inter(700));
            Kit.Abs(name, 58, 8, 150, 20);
            row.Add(name);
            Label game = Kit.Caps(Loc.T(GameName(m.Game)), look.Tint, 9);
            Kit.Abs(game, 58, 28);
            row.Add(game);
            Label trait = Kit.Text(Loc.T(m.Trait), 10, Tokens.TextMuted, Kit.Inter(500));
            Kit.Abs(trait, 58, 41, 170, 14);
            trait.style.overflow = Overflow.Hidden;
            trait.style.textOverflow = TextOverflow.Ellipsis;
            row.Add(trait);

            int best = TourProgress.Best(m.Id);
            for (int i = 0; i < 3; i++)
            {
                var s = new StarMark(i < best, i < best ? Tokens.Gold : Tokens.TextMuted2);
                Kit.Abs(s, 232 + i * 15, 9, 13, 13);
                row.Add(s);
            }
            VisualElement play = Kit.Button(Loc.T(best > 0 ? "Yenə" : "Oyna"), best > 0 ? "line" : "gold", () => { if (_play != null) _play(m); }, 32);
            Kit.Abs(play, 228, 26, 84, 32);
            row.Add(play);
            return row;
        }

        // ---------------------------------------------------------------- result

        /// <summary>
        /// On the result screen of a tour match: the stars it earned with what each is for (in place of the league block,
        /// which a tour match does not touch).
        /// </summary>
        public static void Result(DesignView v, TourMaster m, int stars, bool won, bool noFoul, bool par, bool queued)
        {
            if (v == null || v.Root == null) return;
            var card = Kit.Card(true);
            card.name = "tour-result";
            Kit.Abs(card, Tokens.SpaceScreenX, 344, 350, 112);
            card.style.backgroundColor = Tokens.Surface1;
            Kit.Radius(card, Tokens.RadiusMd);
            Label head = Kit.Caps("◆  " + Loc.T(TourCatalog.Venue(m.Venue).City) + " · " + Loc.T(m.Name), VenueTint(m.Venue), 10);
            Kit.Abs(head, 16, 12);
            card.Add(head);
            string[] why = { "Qələbə", "Faulsuz", Loc.F("{0} gedişə qədər", m.ParVisits) };
            bool[] got = { won, won && noFoul, won && par };
            // three equal columns across the card, each star over its label in the column's middle
            const float col = 350f / 3f;
            for (int i = 0; i < 3; i++)
            {
                var star = new StarMark(got[i], got[i] ? Tokens.Gold : Tokens.TextMuted2);
                Kit.Abs(star, i * col + (col - 28f) / 2f, 34, 28, 28);
                card.Add(star);
                Label l = Kit.Text(i < 2 ? Loc.T(why[i]) : why[i], 10, got[i] ? Tokens.Ivory2 : Tokens.TextMuted2, Kit.Inter(600), TextAnchor.MiddleCenter);
                Kit.Abs(l, i * col + 4f, 66, col - 8f, 14);
                DesignView.FitLabel(l, 10);
                card.Add(l);
                if (got[i]) Tween.Pop(star, 420f, 200f + i * 160f);
            }
            string note = !won ? Loc.T("Yenidən cəhd et: ulduz yalnız qələbə ilə gəlir")
                : queued ? Loc.T("Mükafat internet olanda hesablanacaq") : Loc.T("Mükafat yoxlanılır…");
            Label n = Kit.Text(note, 10, Tokens.TextMuted, Kit.Inter(500), TextAnchor.MiddleCenter);
            Kit.Abs(n, 0, 88, 350, 14);
            card.Add(n);
            v.Root.Add(card);
            Tween.FadeIn(card, Tokens.MotionBase);
        }

        // ---------------------------------------------------------------- marks

        /// <summary>A five-point star, filled or as an outline.</summary>
        public sealed class StarMark : VisualElement
        {
            readonly bool _fill;
            readonly Color _c;

            public StarMark(bool fill, Color c)
            {
                _fill = fill; _c = c;
                pickingMode = PickingMode.Ignore;
                style.flexShrink = 0;
                generateVisualContent += Draw;
            }

            void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                float cx = r.width / 2f, cy = r.height / 2f + r.height * 0.04f, ro = Mathf.Min(r.width, r.height) / 2f, ri = ro * 0.45f;
                Painter2D g = ctx.painter2D;
                g.BeginPath();
                for (int i = 0; i < 10; i++)
                {
                    float a = -Mathf.PI / 2f + i * Mathf.PI / 5f, rad = i % 2 == 0 ? ro : ri;
                    var p = new Vector2(cx + Mathf.Cos(a) * rad, cy + Mathf.Sin(a) * rad);
                    if (i == 0) g.MoveTo(p); else g.LineTo(p);
                }
                g.ClosePath();
                if (_fill) { g.fillColor = _c; g.Fill(); }
                else { g.strokeColor = _c; g.lineWidth = Mathf.Max(1f, ro * 0.14f); g.Stroke(); }
            }
        }

        /// <summary>A small padlock.</summary>
        sealed class LockMark : VisualElement
        {
            public LockMark() { pickingMode = PickingMode.Ignore; style.flexShrink = 0; generateVisualContent += Draw; }

            void Draw(MeshGenerationContext ctx)
            {
                Rect r = contentRect;
                Painter2D g = ctx.painter2D;
                g.strokeColor = Tokens.TextMuted;
                g.lineWidth = 1.6f;
                g.BeginPath();
                g.Arc(new Vector2(r.width / 2f, r.height * 0.42f), r.width * 0.3f, 180f, 360f);
                g.Stroke();
                g.fillColor = Tokens.TextMuted;
                g.BeginPath();
                g.MoveTo(new Vector2(0, r.height * 0.42f));
                g.LineTo(new Vector2(r.width, r.height * 0.42f));
                g.LineTo(new Vector2(r.width, r.height));
                g.LineTo(new Vector2(0, r.height));
                g.ClosePath();
                g.Fill();
            }
        }
    }
}
