using System.Collections.Generic;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Puts live data into the designed screens. The designs carry sample data (HANDOFF §11): every sample
    /// text is found by what it says in the design and replaced; parts whose systems do not exist yet are
    /// left as designed (they are listed in docs/TASKS.md).
    /// </summary>
    public static partial class Screens
    {
        public static string Num(int v) { return v.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' '); }

        static Texture2D Gem(LeagueEntry l, bool small) { return l == null ? null : Catalog.Art("league." + l.id + (small ? ".small" : "")); }

        /// <summary>A label written by code in the design's type (the design's own label is the model).</summary>
        /// <summary>
        /// Words the design baked into gold-gradient pictures ("duel", "Qələbə", "Həftəsonu Qran-prisi"…): in Azerbaijani the
        /// picture stays; in another language it hides and the translation is written over its place in the same serif.
        /// </summary>
        public static void BakedWords(DesignView v)
        {
            bool az = Loc.Lang == "az";
            foreach (DNode n in v.Nodes)
            {
                // numbers in gold ("№ 348", "+24", the countdown) are live labels the screens write themselves
                if (!n.HasClass("gt") || n.HasClass("num") || string.IsNullOrEmpty(n.alt)) continue;
                string word = Loc.T(n.alt);
                VisualElement box = v.Node(n.id);
                VisualElement img = box != null ? box.Q("img") : null;
                if (img == null) continue;
                Label tr = box.Q<Label>("baked-tr");
                bool translate = !az && word != n.alt;
                img.style.visibility = translate ? Visibility.Hidden : Visibility.Visible;
                if (!translate) { if (tr != null) tr.style.display = DisplayStyle.None; continue; }
                if (tr == null)
                {
                    tr = Overlay(box, word, null, Tokens.GoldText);
                    tr.name = "baked-tr";
                    bool italic = n.HasClass("disp-i");
                    tr.style.unityFontDefinition = FontDefinition.FromFont(DesignFonts.Get("Playfair Display", italic ? 600 : 700, italic));
                    // the picture is the glyphs' own box: the font a little larger than its height
                    tr.style.fontSize = Mathf.Max(12f, (n.imgRect != null ? n.imgRect.h : n.h * 0.6f) * 1.2f);
                    tr.style.unityTextAlign = n.w > 150 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
                    tr.style.right = -80;
                    tr.style.textShadow = new TextShadow { color = new Color(0.89f, 0.74f, 0.42f, 0.45f), blurRadius = 10, offset = Vector2.zero };
                }
                tr.text = word;
                // the result screen shows its own title after a loss: follow the picture's own display
                tr.style.display = img.style.display == DisplayStyle.None ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        static Label Overlay(VisualElement over, string text, Label model, Color color)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.style.position = Position.Absolute;
            l.style.left = 0; l.style.right = 0; l.style.top = 0; l.style.bottom = 0;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            if (model != null)
            {
                l.style.unityFontDefinition = model.style.unityFontDefinition;
                l.style.fontSize = model.style.fontSize;
                l.style.letterSpacing = model.style.letterSpacing;
            }
            l.style.color = color;
            over.Add(l);
            return l;
        }

        static void SetBar(VisualElement bar, float fraction)
        {
            if (bar == null || bar.childCount == 0) return;
            VisualElement fill = null;
            foreach (VisualElement c in bar.Children()) if (c.name != "img") { fill = c; break; }
            if (fill == null) return;
            // the fill's picture (with its glow) is wider than the fill: pin it by its edges so it stretches along
            VisualElement pic = fill.Q("img");
            if (pic != null && pic.style.width.keyword != StyleKeyword.Auto)
            {
                float w0 = fill.style.width.value.value, left = pic.style.left.value.value;
                float right = w0 - (left + pic.style.width.value.value);
                pic.style.width = StyleKeyword.Auto;
                pic.style.right = right;
            }
            fill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
            fill.style.visibility = fraction > 0.004f ? Visibility.Visible : Visibility.Hidden;   // its glow would show at zero
        }

        /// <summary>
        /// The result bar's fill is drawn dark gold with the match's gain in light gold over its last 30%.
        /// Scaling the picture moves that split: the light part shows only what this match added.
        /// </summary>
        static void SetGain(VisualElement bar, float before, float after)
        {
            if (bar == null) return;
            VisualElement fill = null;
            foreach (VisualElement c in bar.Children()) if (c.name != "img") { fill = c; break; }
            VisualElement pic = fill != null ? fill.Q("img") : null;
            if (pic == null) return;
            const float split = 0.7f;   // where the design's gradient turns light
            float keep = after > 0.001f && after > before ? Mathf.Clamp01(before / after) : 1f;
            float k = Mathf.Max(1f, keep / split + (keep >= 1f ? 0.02f : 0f));
            pic.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(Length.Percent(k * 100f), Length.Percent(100)));
            pic.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Left);
        }

        // ---------------------------------------------------------------- 02 Lobbi

        public static void Lobbi(DesignView v)
        {
            LeagueEntry next, l = Catalog.League(Me.Rating, out next);
            v.SetText("Toğrul", Me.Name);
            v.SetText("T", Initial(Me.Name));
            FrameAvatar(v, "T", Me.Equipped("frame"), Me.Equipped("avatar"));
            PlateName(v, "Toğrul", Me.Equipped("nameplate"), null, Me.IsVip);
            v.SetText("Qızıl III ·", l.name + " " + l.roman + " ·");
            v.SetText("1 842", Num(Me.Rating));
            FollowLeft(v, v.Text("Qızıl III ·"), v.Text("1 842"));   // the rating follows the league name's real width
            v.SetText("12 450", Num(Me.Chalk));
            v.SetText("860", Num(Me.Gold));
            // the small gem before the league name (the Klub Pass gem further down is a level badge, not a league)
            SetGem(v.Around("Qızıl III ·", "safe") ?? v.Root, Gem(l, true));
            if (next != null)
            {
                v.SetText("Platin IV-ə", Catalog.Towards(next));
                v.SetText("58 xal", Loc.F("{0} xal", Num(next.from - Me.Rating)));
                SetBar(v.Around("Platin IV-ə", "card") != null ? FindBar(v, "Platin IV-ə") : null, (Me.Rating - l.from) / (float)Mathf.Max(1, next.from - l.from));
            }
        }

        static void SetGem(VisualElement within, Texture2D gem)
        {
            VisualElement g = within != null ? within.Q(className: "d-lg") : null;
            VisualElement pic = g != null ? g.Q("img") : null;
            if (pic != null && gem != null) pic.style.backgroundImage = new StyleBackground(gem);
        }

        static VisualElement FindBar(DesignView v, string near)
        {
            Label label = v.Text(near);
            for (VisualElement e = label; e != null; e = e.parent)
            {
                var bar = e.Q(className: "d-bar");
                if (bar != null) return bar;
            }
            return null;
        }

        public static string Initial(string name) { return string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant(); }

        // ---------------------------------------------------------------- 03 Oyna (modes)

        /// <summary>Practice difficulty segment: 0 easy, 1 medium, 2 hard. Moves the highlighted pill.</summary>
        public static void Level(DesignView v, int level)
        {
            string[] names = { "Asan", "Orta", "Çətin" };
            DNode onData = v.Find(n => n.HasClass("on") && v.Data(n.parent) != null && v.Data(n.parent).HasClass("seg"));
            Label target = v.Text(names[level]);
            if (onData == null || target == null) return;
            VisualElement on = v.Node(onData.id);
            DNode t = (DNode)target.userData;
            on.style.left = t.x + t.w / 2f - onData.w / 2f - v.Data(onData.parent).x;
            foreach (string name in names) { Label l = v.Text(name); if (l != null) l.style.color = name == names[level] ? Tokens.Ivory : Tokens.TextMuted; }
        }

        public static void Searching(DesignView v, bool on, float seconds = 0f, int window = 0)
        {
            VisualElement panel = v.Around("Rəqib axtarılır", "glass");
            if (panel != null) panel.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) return;
            int s = (int)seconds;
            Label t = v.Text("00:08 · ±60 xal pəncərəsi");
            if (t != null) t.text = (s / 60).ToString("00") + ":" + (s % 60).ToString("00") + " · " + Loc.F("±{0} xal pəncərəsi", window);
            Label title = v.Text("Rəqib axtarılır");
            if (title != null) title.text = Loc.T(seconds >= 8f ? "Məşq rəqibi tapılır…" : "Rəqib axtarılır");
            VisualElement ball = panel != null ? panel.Q(className: "d-b") : null;
            if (ball != null) ball.style.rotate = new Rotate(seconds * 240f % 360f);
        }

        // ---------------------------------------------------------------- 04 VS

        public static Label Versus(DesignView v, string me, int myRating, string myCue, string myBalls, string them, string themSub, int theirRating, string theirCue, string theirBalls, string tableName, bool iHost)
        {
            LeagueEntry next, l = Catalog.League(myRating, out next);
            v.SetText("Toğrul", me); v.SetText("T", Initial(me));
            v.SetText("Qızıl III · Bakı", l.name + " " + l.roman);
            v.SetText("Nigar.k", them); v.SetText("N", Initial(them));
            Label sub = v.Text("Qızıl II · Gəncə");
            if (sub != null)
            {
                sub.text = themSub;
                // the design's line ends at the gem on its right: keep that edge, grow to the left
                DNode sn = (DNode)sub.userData;
                if (sn != null) { sub.style.left = sn.x - 120f - v.Data(sn.parent).x; sub.style.width = sn.w + 120f; }
                sub.style.unityTextAlign = TextAnchor.MiddleRight;
            }
            SetGem(v.Holder("Qızıl III · Bakı"), Gem(l, true));
            LeagueEntry theirNext, tl = Catalog.League(theirRating, out theirNext);
            SetGem(v.Holder("Qızıl II · Gəncə"), Gem(tl, true));
            VisualElement host = v.Around("EV SAHİBİ STOLU", "tag");
            if (host != null) host.style.display = iHost ? DisplayStyle.Flex : DisplayStyle.None;
            ShowCue(v, "Şahdağ Kəhrəbası", myCue, myBalls, "Ustalıq · 214 qələbə", "Ustalıq · " + Me.Wins + " qələbə");
            ShowCue(v, "Gecə Bənövşəsi", theirCue, theirBalls, "Ustalıq · 88 qələbə", null);
            v.SetText("ZÜMRÜD GECƏ STOLU · 1-Cİ FREYM", (tableName + " stolu · 1-ci freym").ToLocaleUpper());
            // the countdown digit is drawn in gold in the design; a live label takes its place
            DNode d = v.Find(n => n.HasClass("gt") && n.HasClass("num"));
            if (d == null) return null;
            VisualElement box = v.Node(d.id);
            box.Q("img").style.display = DisplayStyle.None;
            Label count = box.Q<Label>("count") ?? Overlay(box, "3", v.Text("Başlayır"), Tokens.GoldText);
            count.name = "count";
            count.style.unityFontDefinition = FontDefinition.FromFont(DesignFonts.Get("Playfair Display", 700, false));
            count.style.fontSize = 24;
            return count;
        }

        static void ShowCue(DesignView v, string sampleName, string itemId, string ballsId, string sampleMastery, string mastery)
        {
            CatalogEntry item = Catalog.Get(itemId) ?? Catalog.Get(Catalog.DefaultFor("cue"));
            VisualElement card = v.Around(sampleName, "card");
            if (card == null || item == null) return;
            v.SetText(sampleName, item.Name);
            VisualElement cue = card.Q(className: "d-cue");
            if (cue != null) cue.Q("img").style.backgroundImage = new StyleBackground(Catalog.Art(item.id));
            RarityTag(card.Q(className: "d-tag"), item.rarity);
            // the four small balls are the player's own ball set
            string set = ballsId ?? Catalog.DefaultFor("balls");
            int bi = 0;
            foreach (VisualElement b in card.Query(className: "d-b").ToList())
            {
                Texture2D mini = Catalog.Art(set + ".mini" + bi++);
                VisualElement pic = b.Q("img");
                if (pic != null && mini != null) pic.style.backgroundImage = new StyleBackground(mini);
            }
            Label m = v.Text(sampleMastery);
            if (m != null) { if (mastery == null) m.style.display = DisplayStyle.None; else m.text = mastery; }
        }

        /// <summary>
        /// A rarity pill (design .tag.rN): a 13% wash of the rarity colour, radius 7, a small diamond and the name.
        /// Drawn here rather than from the baked sample so colour and width follow the item. The right edge stays.
        /// </summary>
        static void RarityTag(VisualElement tag, string rarity, bool keepLeft = false, System.Action<float> placed = null)
        {
            if (tag == null) return;
            Label t = tag.Q<Label>();
            if (t == null) return;
            Color c = Catalog.RarityColor(rarity);
            VisualElement pic = tag.Q("img");
            if (pic != null) pic.style.display = DisplayStyle.None;
            tag.style.backgroundColor = new Color(c.r, c.g, c.b, 0.13f);
            tag.style.borderTopLeftRadius = 7; tag.style.borderTopRightRadius = 7; tag.style.borderBottomLeftRadius = 7; tag.style.borderBottomRightRadius = 7;
            VisualElement dot = tag.Q("dot");
            if (dot == null)
            {
                dot = new VisualElement { name = "dot", pickingMode = PickingMode.Ignore };
                dot.style.position = Position.Absolute;
                dot.style.width = 6; dot.style.height = 6; dot.style.left = 9; dot.style.top = 8;
                dot.style.rotate = new Rotate(45);
                tag.Add(dot);
            }
            dot.style.backgroundColor = c;
            t.text = Catalog.RarityName(rarity);
            t.style.color = c;
            FitTag(tag, t, 20f, 9f, keepLeft, placed);
        }

        /// <summary>
        /// Sizes a pill to its text after layout. It keeps the design's right edge (a tag in a card's corner) or,
        /// with <paramref name="keepLeft"/>, its left edge (tags in a row); <paramref name="placed"/> gets the new right edge.
        /// </summary>
        static void FitTag(VisualElement tag, Label t, float padLeft, float padRight, bool keepLeft, System.Action<float> placed)
        {
            if (tag.userData == null)   // the design's edges, kept across refills
                tag.userData = new Vector2(tag.style.left.value.value, tag.style.left.value.value + tag.style.width.value.value);
            // a baked pill picture stretches with the pill: pin it by its edges
            VisualElement pic = tag.Q("img");
            if (pic != null && pic.style.width.keyword != StyleKeyword.Auto)
            {
                float right = tag.style.width.value.value - (pic.style.left.value.value + pic.style.width.value.value);
                pic.style.width = StyleKeyword.Auto;
                pic.style.right = right;
            }
            Vector2 edges = (Vector2)tag.userData;
            t.schedule.Execute(() =>
            {
                float w = t.MeasureTextSize(t.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                float width = padLeft + w + padRight;
                float left = keepLeft ? edges.x : edges.y - width;
                tag.style.left = left; tag.style.width = width;
                t.style.left = padLeft; t.style.width = w + 2f;
                if (placed != null) placed(left + width);
            });
        }

        // ---------------------------------------------------------------- 06 Nəticə

        public sealed class Stats { public int Shots, Potted, BestRun; public float Seconds; }

        public static void Result(DesignView v, bool won, string why, int delta, int rating, int reward, Stats s)
        {
            LeagueEntry next, l = Catalog.League(rating, out next);
            // a loss: neutral room, ivory title, no rays or laurels (HANDOFF §6 Nəticə)
            foreach (string c in new[] { "rays", "halo", "emblem" }) foreach (VisualElement e in v.ByClass(c)) e.style.display = won ? DisplayStyle.Flex : DisplayStyle.None;
            DNode title = v.Find(n => n.HasClass("disp") && n.HasClass("gt"));
            if (title != null)
            {
                VisualElement box = v.Node(title.id);
                box.Q("img").style.display = won ? DisplayStyle.Flex : DisplayStyle.None;
                Label t = box.Q<Label>("title");
                if (t == null)
                {
                    t = Overlay(box, Loc.T("Məğlubiyyət"), null, Tokens.Ivory);
                    t.name = "title";
                    t.style.unityFontDefinition = FontDefinition.FromFont(DesignFonts.Get("Playfair Display", 700, false));
                    t.style.fontSize = 44;
                    t.style.left = -60; t.style.right = -60;
                }
                t.style.display = won ? DisplayStyle.None : DisplayStyle.Flex;
            }
            Label sub = FirstItalic(v);
            if (sub != null)
            {
                sub.text = why;
                // "8 nömrəli top seçilməyən luzaya düşdü · <name>" is longer than the design's line: it shrinks to the screen
                DNode sn = sub.userData as DNode;
                if (sn != null && sn.font != null && sn.font.size > 0f) DesignView.FitLabel(sub, sn.font.size, 390f - 2 * Tokens.SpaceScreenX);
            }
            v.SetText("Qızıl III", l.name + " " + l.roman);
            foreach (VisualElement g in v.ByClass("lg")) { var pic = g.Q("img"); if (pic != null) pic.style.backgroundImage = new StyleBackground(Gem(l, true)); break; }
            // the rating change: the design's gold "+24" picture becomes a live number
            DNode change = v.Find(n => n.HasClass("num") && n.HasClass("gt"));
            if (change != null)
            {
                VisualElement box = v.Node(change.id);
                box.Q("img").style.display = DisplayStyle.None;
                Label d = box.Q<Label>("delta") ?? Overlay(box, "", v.Text("Qızıl III") ?? v.Text(l.name + " " + l.roman), Tokens.GoldText);
                d.name = "delta";
                d.style.unityFontDefinition = FontDefinition.FromFont(DesignFonts.Get("Playfair Display", 700, false));
                d.style.fontSize = 24;
                d.style.unityTextAlign = TextAnchor.MiddleRight;
                d.text = delta == 0 ? "±0" : (delta > 0 ? "+" : "") + delta;
                d.style.color = delta < 0 ? Tokens.Ruby : Tokens.GoldText;
            }
            v.SetText("1 866 xal", Loc.F("{0} xal", Num(rating)));
            if (next != null)
            {
                v.SetText("Platin IV-ə", Catalog.Towards(next)); v.SetText("34", Num(next.from - rating));
                TailRight(v, v.Text("Platin IV-ə"), v.Text("34"));   // found by the design's sample text
            }
            float span = next != null ? Mathf.Max(1, next.from - l.from) : 1f;
            float after = next != null ? (rating - l.from) / span : 1f, before = next != null ? (rating - delta - l.from) / span : 1f;
            VisualElement bar = FindBar(v, "Platin IV-ə");
            SetBar(bar, after);
            SetGain(bar, Mathf.Max(0f, before), after);
            v.SetText("+180", "+" + reward);
            // systems not built yet: cue mastery and pass XP rows stay hidden until they exist
            Hide(v.Around("Kiy ustalığı", "well")); Hide(v.Around("Klub Pass XP", "well"));
            v.SetText("82%", (s.Shots > 0 ? Mathf.RoundToInt(100f * s.Potted / s.Shots) : 0) + "%");
            v.SetText("4", s.BestRun.ToString());
            int secs = Mathf.RoundToInt(s.Seconds);
            v.SetText("2:48", (secs / 60) + ":" + (secs % 60).ToString("00"));
        }

        /// <summary>
        /// A text and the number after it on one line ("Platin IV-ə 34"): the number keeps the design's right
        /// edge and the text ends just before it, however long either becomes. Measured after layout.
        /// </summary>
        static void TailRight(DesignView v, Label text, Label num, float gap = 3f)
        {
            if (text == null || num == null) return;
            DNode nn = (DNode)num.userData, np = v.Data(nn.parent);
            DNode tn = (DNode)text.userData, tp = v.Data(tn.parent);
            float right = nn.x + nn.w;   // in the design frame
            num.schedule.Execute(() =>
            {
                Vector2 size = num.MeasureTextSize(num.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                num.style.left = right - size.x - np.x; num.style.width = size.x + 1f;
                num.style.unityTextAlign = TextAnchor.MiddleLeft;
                const float wide = 220f;
                text.style.left = right - size.x - gap - wide - tp.x; text.style.width = wide;
                text.style.unityTextAlign = TextAnchor.MiddleRight;
            });
        }

        static Label FirstItalic(DesignView v)
        {
            foreach (Label l in v.Labels) { var n = (DNode)l.userData; if (n.font != null && n.font.italic) return l; }
            return null;
        }

        static void Hide(VisualElement e) { if (e != null) e.style.display = DisplayStyle.None; }

        // ---------------------------------------------------------------- 09 Mağaza

        /// <summary>
        /// The design's shop window: the numbered mythic hero, three daily offers and the starter club, with real items
        /// and prices. The shelf chips open the full shelves (StorePages). Keys: an item id, "shelf:&lt;id&gt;" or "bundle:&lt;id&gt;".
        /// </summary>
        public static Dictionary<VisualElement, string> Shop(DesignView v, int day)
        {
            var targets = new Dictionary<VisualElement, string>();
            v.SetText("12 450", Num(Me.Chalk)); v.SetText("860", Num(Me.Gold));
            // hero: a numbered mythic cue still on sale
            CatalogEntry hero = null;
            foreach (CatalogEntry e in Catalog.Items) if (e.type == "cue" && e.rarity == "mythic" && e.numbered && e.ForSale && hero == null) hero = e;
            VisualElement heroCard = v.Around("Xəzər Gecəsi", "card");
            if (hero != null && heroCard != null)
            {
                v.SetText("Xəzər Gecəsi", hero.Name);
                v.SetText("Nömrəli kiy · tiraj 500", Loc.T("Nömrəli kiy") + (hero.limited > 0 ? " · " + Loc.F("tiraj {0}", hero.limited) : ""));
                v.SetText("2 400", Num(hero.Price));
                Hide(v.Holder("Qalıb")); Hide(v.Holder("153 / 500")); Hide(heroCard.Q(className: "d-bar"));
                VisualElement cue = heroCard.Q(className: "d-cue");
                if (cue != null) ArtInto(cue, hero, -30f);
                targets[heroCard] = hero.id;
            }
            // daily offers: an epic cue, a rare table and a legendary ball set, changing every day
            Offer(v, targets, "Gecə", "Bənövşəsi", "cue", "epic", day, "480");
            Offer(v, targets, "Gecə mavisi", "stol", "table", "rare", day, "3 200");
            Offer(v, targets, "Saray daşları", null, "balls", "legendary", day, "1 100");
            // their countdown: to the next UTC day, when the offers change (the design's "14:22:05" stood still)
            Label offersClock = v.Text("14:22:05");
            if (offersClock != null)
            {
                System.Func<string> left = () => Prog.Clock((int)(System.DateTime.UtcNow.Date.AddDays(1) - System.DateTime.UtcNow).TotalSeconds);
                offersClock.text = left();
                Once(offersClock, "ticking", () => offersClock.schedule.Execute(() => offersClock.text = left()).Every(1000));
            }
            // the starter club: a real-money bundle, once per account
            BundleEntry starter = null;
            foreach (BundleEntry b in Catalog.Bundles) if (b.availability == "once_per_account" && !b.hidden) starter = b;
            VisualElement starterCard = v.Around("Başlanğıc paketi", "card");
            bool ownsAll = true;
            if (starter != null) Catalog.BundlePrice(starter, out ownsAll);
            if (starterCard != null)
            {
                starterCard.style.display = starter != null && !ownsAll ? DisplayStyle.Flex : DisplayStyle.None;
                if (starter != null)
                {
                    v.SetText("Başlanğıc paketi", starter.Name);
                    v.SetText("1.99 $", starter.usd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " $");
                    targets[starterCard] = "bundle:" + starter.id;
                }
            }
            // the shelf chips: Kiylər, Stollar, Daşlar, Effektlər (the rest are a swipe away on the shelf page)
            foreach (var chip in new[] { new[] { "Kiylər", "cue" }, new[] { "Stollar", "table" }, new[] { "Daşlar", "balls" }, new[] { "Effektlər", "fx" } })
            {
                Label l = v.Text(chip[0]);
                if (l != null && l.parent != null) targets[l.parent] = "shelf:" + chip[1];
            }
            return targets;
        }

        static void Offer(DesignView v, Dictionary<VisualElement, string> targets, string line1, string line2, string slot, string rarity, int day, string samplePrice)
        {
            var pool = new List<CatalogEntry>();
            foreach (CatalogEntry e in Catalog.Items) if (e.slot == slot && e.rarity == rarity && e.ForSale) pool.Add(e);
            if (pool.Count == 0) foreach (CatalogEntry e in Catalog.Items) if (e.slot == slot && e.ForSale) pool.Add(e);
            VisualElement card = v.Around(line1, "item");
            if (card == null || pool.Count == 0) return;
            CatalogEntry item = pool[day % pool.Count];
            v.SetText(line1, item.Name);
            if (line2 != null) v.SetText(line2, "");
            v.SetText(samplePrice, Num(item.Price));
            // the design draws a chalk cube or a coin by its sample: the item's own currency decides
            Label pl = v.Text(samplePrice);
            for (VisualElement b = pl != null ? pl.parent : null; b != null && b != card.parent; b = b.parent)
            {
                VisualElement icon = b.Q(className: "d-coin") ?? b.Q(className: "d-chalk");
                if (icon == null) continue;
                VisualElement ip = icon.Q("img") ?? icon;
                ip.style.backgroundImage = new StyleBackground(Kit.Art(item.gold > 0 ? "coin" : "chalk"));
                break;
            }
            AlignPrice(card, pl);
            VisualElement art = card.Q(className: slot == "cue" ? "d-cue" : slot == "table" ? "d-tbl" : "d-b");
            if (art != null)
            {
                // the design shows a few sample balls; the item's own picture takes the first place, the rest go
                if (slot == "balls")
                {
                    foreach (VisualElement b in card.Query(className: "d-b").ToList()) if (b != art) b.style.display = DisplayStyle.None;
                    // the set's picture (three balls) fills the thumbnail, centred
                    art.style.left = Length.Percent(8); art.style.top = 0; art.style.width = Length.Percent(84); art.style.height = Length.Percent(100);
                    VisualElement pic = art.Q("img");
                    if (pic != null) { pic.style.left = 0; pic.style.top = 0; pic.style.width = Length.Percent(100); pic.style.height = Length.Percent(100); }
                }
                ArtInto(art, item, slot == "cue" ? -30f : 0f);
            }
            targets[card] = item.id;
        }

        /// <summary>
        /// The design's three offer cards put the price under a one- or two-line name, with a coin or a smaller chalk
        /// cube: real names take one line, so every card gets the same price row (same height, same icon, same gap).
        /// </summary>
        static void AlignPrice(VisualElement card, Label price)
        {
            VisualElement row = price != null ? price.parent : null;
            while (row != null && row != card && !row.ClassListContains("d-price")) row = row.parent;
            if (row == null || row == card) return;
            const float top = 172f, size = 15f, glow = size * 23.33f / 16f;
            row.style.top = top;
            row.style.height = size;
            VisualElement icon = row.Q(className: "d-coin") ?? row.Q(className: "d-chalk");
            if (icon != null)
            {
                icon.style.left = 0; icon.style.top = 0; icon.style.width = size; icon.style.height = size;
                VisualElement ip = icon.Q("img");
                if (ip != null)
                {
                    ip.style.left = (size - glow) / 2f; ip.style.top = (size - glow) / 2f;
                    ip.style.width = glow; ip.style.height = glow;
                }
            }
            price.style.left = size + 8f;
            price.style.top = -1f;
            price.style.height = size + 2f;
            price.style.unityTextAlign = TextAnchor.MiddleLeft;
        }

        static void ArtInto(VisualElement holder, CatalogEntry item, float rotate)
        {
            VisualElement pic = holder.Q("img");
            Texture2D art = Catalog.Art(item.id);
            if (pic == null || art == null) return;
            pic.style.backgroundImage = new StyleBackground(art);
            pic.style.rotate = new Rotate(rotate);
            // keep the art's proportions inside the space the design gave the picture
            pic.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
        }

        // ---------------------------------------------------------------- 10 Əşya

        /// <summary>Slots that may stay empty: an item worn there can be taken off again.</summary>
        public static bool Optional(CatalogEntry e)
        {
            return e.slot == "pocket" || e.slot == "trail" || e.slot == "victory" || e.slot == "room_light" || e.slot == "room_floor" || e.slot == "room_shelf";
        }

        /// <summary>
        /// The cue's mastery ladder. The design draws 4 sample stops (0/50/150/300: Baza, Həkk, Parıltı, Aura); the real
        /// ladder is the base plus progression.json cueMastery.levels (10/30/75/150/300), 6 stops. The 4 design stops
        /// show a window of them around the player's level (the reached one before the next, then the next goals), each
        /// stop wearing the design's own three looks: reached (gold disc), next (gold ring), locked (grey ring); the
        /// track fills to the wins so far.
        /// </summary>
        static void MasteryLadder(DesignView v, int wins)
        {
            string[] samples = { "0", "50", "150", "300" }, names = { "Baza", "Həkk", "Parıltı", "Aura" };
            var circles = new VisualElement[4];
            var stopNodes = new DNode[4];
            var digits = new Label[4];
            for (int i = 0; i < 4; i++)
            {
                digits[i] = v.Text(samples[i]);
                stopNodes[i] = digits[i] != null ? v.Data(((DNode)digits[i].userData).parent) : null;
                circles[i] = stopNodes[i] != null ? v.Node(stopNodes[i].id) : null;
                if (circles[i] == null || v.Text(names[i]) == null) return;   // the design changed: leave it as drawn
            }
            int[] levels = Prog.MasteryLevels;
            var stops = new List<int> { 0 };
            stops.AddRange(levels);
            int next;
            int level = Prog.MasteryLevel(wins, out next);
            int first = Mathf.Clamp(level - 1, 0, Mathf.Max(0, stops.Count - 4));

            // the design's looks, from its own drawing: stop 1 reached, stop 2 next, stop 3 locked
            DNode[] looks = { stopNodes[0], stopNodes[1], stopNodes[2] };
            string[] colors = { ((DNode)digits[0].userData).font.color, ((DNode)digits[1].userData).font.color, ((DNode)digits[2].userData).font.color };
            for (int i = 0; i < 4; i++)
            {
                int at = first + i;
                bool here = at < stops.Count;
                VisualElement slot = v.Node(stopNodes[i].parent);
                if (slot != null) slot.style.visibility = here ? Visibility.Visible : Visibility.Hidden;
                if (!here) continue;
                int look = at <= level ? 0 : at == level + 1 ? 1 : 2;
                VisualElement img = circles[i].Q("img");
                Texture2D tex = DesignTexture(v, looks[look].img);
                if (img != null && tex != null && looks[look].imgRect != null && looks[look].imgRect.w > 0f)
                {
                    // each look keeps its own picture box (the reached disc's glow reaches past the disc)
                    DRect r = looks[look].imgRect;
                    img.style.backgroundImage = new StyleBackground(tex);
                    img.style.left = r.x - looks[look].x; img.style.top = r.y - looks[look].y;
                    img.style.width = r.w; img.style.height = r.h;
                }
                digits[i].text = stops[at].ToString();
                digits[i].style.color = CssColor.Parse(colors[look]);
                // the sample's box fits "0" or "300": the real number sits in the middle of the whole disc
                CenterIn(v, digits[i], stopNodes[i]);
                DesignView.FitLabel(digits[i], ((DNode)digits[i].userData).font.size, stopNodes[i].w - 6f);
                Label name = v.Text(names[i]);
                CenterIn(v, name, v.Data(stopNodes[i].parent));
                v.FitText(names[i], at == 0 ? "Baza" : Loc.F("Səviyyə {0}", at));
            }

            // the gold track: from the first stop to the wins so far (a stop is one step of the track)
            DNode firstStop = stopNodes[0], lastStop = stopNodes[3];
            DNode slotNode = v.Data(firstStop.parent);
            int row = slotNode != null ? slotNode.parent : -1;
            DNode fill = v.Find(n => n.parent == row && n.h <= 3 && n.bake == "own");
            VisualElement bar = fill != null ? v.Node(fill.id) : null;
            if (bar == null) return;
            float step = (lastStop.x - firstStop.x) / 3f;
            float done = level - first;
            if (level < stops.Count - 1)
            {
                int from = stops[level], to = stops[level + 1];
                done += Mathf.Clamp01((wins - from) / (float)Mathf.Max(1, to - from));
            }
            float width = Mathf.Clamp(done, 0f, 3f) * step;
            bar.style.display = width > 0.5f ? DisplayStyle.Flex : DisplayStyle.None;
            bar.style.width = width;
            // the baked gold line has its glow round it: its picture grows with the line
            VisualElement line = bar.Q("img");
            if (line != null && fill.imgRect != null && fill.imgRect.w > 0f) line.style.width = width + (fill.imgRect.w - fill.w);
        }

        /// <summary>A design label spread over a whole box (its sample text's own box is only as wide as the sample), centred.</summary>
        static void CenterIn(DesignView v, Label l, DNode box)
        {
            DNode parent = v.Data(((DNode)l.userData).parent);
            if (box == null || parent == null) return;
            l.style.left = box.x - parent.x;
            l.style.width = box.w;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
        }

        static Texture2D DesignTexture(DesignView v, string img)
        {
            if (string.IsNullOrEmpty(img)) return null;
            string file = System.IO.Path.GetFileNameWithoutExtension(img);
            return Resources.Load<Texture2D>("Design/" + v.Screen + "/" + file) ?? Resources.Load<Texture2D>("Design/_shared/" + file);
        }

        public static void Item(DesignView v, CatalogEntry item, bool owned, bool equipped, int serial, bool confirming)
        {
            v.SetText("Xəzər Gecəsi", item.Name);
            // the rarity pill and the kind pill sit in a row: each as wide as its word, the second after the first
            VisualElement kindTag = v.Around("KİY", "tag");
            Label kind = v.Text("KİY");
            if (kind != null) kind.text = Catalog.SlotName(item.type).ToLocaleUpper();
            RarityTag(v.Around("MİFİK", "tag"), item.rarity, true, right =>
            {
                if (kindTag == null || kind == null) return;
                kindTag.userData = new Vector2(right + 8f, right + 8f);
                FitTag(kindTag, kind, 9f, 9f, true, null);
            });
            CosmeticStyle st = Catalog.Style(item.id);
            v.SetText("Qara ebonit, yaqut lak və qızılı birləşmə həlqəsi. Hər", Describe(item, st));
            v.SetText("nüsxə nömrəlidir; tiraj bitəndə bir daha satılmır.", item.limited > 0
                ? Loc.F(item.numbered ? "Hər nüsxə nömrəlidir; tiraj {0}, bitəndə bir daha satılmır." : "Tiraj {0} nüsxə; bitəndə bir daha satılmır.", item.limited) : "");
            // three facts: the designer's own (Naxış, Sarğı, Mahud, Bort…) where there are some, else kind, rarity, edition
            var facts = new List<string[]>();
            if (st != null && st.specs != null) foreach (string sp in st.specs) { string[] kv = sp.Split('|'); if (kv.Length == 2 && facts.Count < 3) facts.Add(kv); }
            if (facts.Count < 3) facts.Add(new[] { "Nadirlik", Catalog.RarityName(item.rarity) });
            if (facts.Count < 3) facts.Add(new[] { "Tiraj", item.limited > 0 ? item.limited.ToString() : "—" });
            if (facts.Count < 3) facts.Insert(0, new[] { "Növ", Catalog.SlotName(item.type) });
            string[][] samples = { new[] { "MATERİAL", "Ebonit" }, new[] { "UC", "13 mm" }, new[] { "EFFEKT", "Yaqut iz" } };
            // a column is ~100 wide: a long value ("Xalça haşiyəsi: qırmızı, laciverd, zəfəran") takes up to three
            // lines, and the glass box grows to hold them instead of the text running over its edge
            float tallest = 16f;
            for (int i = 0; i < 3; i++)
            {
                v.SetText(samples[i][0], Loc.T(facts[i][0]).ToLocaleUpper());
                Label val = v.Text(samples[i][1]);
                if (val == null) continue;
                val.text = Loc.T(facts[i][1]);
                float size = 15f, height = 16f;
                if (val.text.Length > 11)
                {
                    int two = SpecLines(val.text, 15);
                    if (two <= 2) { size = 12.5f; height = 15f * two; }
                    else { size = 11.5f; height = 13.5f * SpecLines(val.text, 17); }
                }
                val.style.width = 100;
                val.style.whiteSpace = WhiteSpace.Normal;
                val.style.fontSize = size;
                val.style.height = height;
                val.style.unityTextAlign = TextAnchor.UpperLeft;
                tallest = Mathf.Max(tallest, height);
            }
            GrowSpecs(v, tallest - 16f);
            // the mastery ladder (Baza → Həkk → Parıltı → Aura) is the cue's: a nameplate, table or frame has no mastery
            VisualElement ladder = v.Around("USTALIQ · QƏLƏBƏLƏRLƏ AÇILIR", "card");
            if (ladder != null) ladder.style.display = item.type == "cue" ? DisplayStyle.Flex : DisplayStyle.None;
            if (item.type == "cue")
            {
                int ladderWins = 0;
                if (owned) Me.Mastery.TryGetValue(item.id, out ladderWins);
                MasteryLadder(v, ladderWins);
            }
            VisualElement cue = v.ByClass("cue").Count > 0 ? v.ByClass("cue")[0] : null;
            if (cue != null)
            {
                VisualElement pic = cue.Q("img");
                if (item.type == "cue") ArtInto(cue, item, -37f);
                else if (pic != null)
                {
                    // everything but a cue: the designer's card picture, kept inside the ring
                    Texture2D tex = item.type == "table" || item.type == "ball_set" || item.type == "avatar_frame" ? Catalog.Art(item.id) : Catalog.Card(item.id);
                    if (item.type == "emote_pack") tex = Catalog.Art(FirstOfPack(item));
                    pic.style.backgroundImage = new StyleBackground(tex);
                    pic.style.rotate = new Rotate(0);
                    pic.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Contain));
                }
                if (pic != null) pic.style.scale = new Scale(item.type == "cue" ? Vector3.one : new Vector3(0.66f, 0.66f, 1f));
            }
            // an owned cue without a serial shows its mastery in the serial's place: level and wins to the next
            bool mastery = serial <= 0 && owned && item.type == "cue";
            int masteryWins = 0, masteryNext = 0, masteryLevel = 0;
            if (mastery) { Me.Mastery.TryGetValue(item.id, out masteryWins); masteryLevel = Prog.MasteryLevel(masteryWins, out masteryNext); }
            v.SetText("NÖMRƏN", serial > 0 ? "NÖMRƏN" : mastery ? Loc.T("USTALIQ") : "");
            // the design's "№ 348" is a picture of a sample: it goes for good, and the real number is a live label in
            // its place (lining figures: the serif's old-style "001" read as "OO1")
            DNode noNode = v.Find(n => n.kind == "img" && n.alt != null && n.alt.StartsWith("№"));
            if (noNode != null)
            {
                VisualElement box = v.Node(noNode.id);
                VisualElement pic = box != null ? box.Q("img") : null;
                if (pic != null) pic.style.display = DisplayStyle.None;
                Label no = box != null ? box.Q<Label>("serial-live") : null;
                if (box != null && no == null)
                {
                    no = Kit.Text("", 19, Tokens.GoldText, DesignFonts.Get("Inter", 800, false));
                    no.name = "serial-live";
                    no.style.position = Position.Absolute;
                    no.style.left = 0; no.style.top = 0; no.style.right = 0; no.style.bottom = 0;
                    no.style.unityTextAlign = TextAnchor.MiddleLeft;
                    no.style.whiteSpace = WhiteSpace.NoWrap;
                    no.style.letterSpacing = 2f;
                    box.Add(no);
                }
                if (no != null)
                {
                    no.style.fontSize = mastery ? 14 : 19;
                    no.style.letterSpacing = mastery ? 0f : 2f;
                    no.text = serial > 0 ? "№ " + serial.ToString("000")
                        : !mastery ? ""
                        : masteryNext > 0 ? Loc.F("Səviyyə {0} · {1}/{2} qələbə", masteryLevel, masteryWins, masteryNext)
                        : Loc.F("Səviyyə {0} · ən yüksək", masteryLevel);
                }
            }
            Label amount = v.Text("2 400"), act = v.Text("· Al");
            if (amount == null || act == null) return;
            if (equipped) { amount.text = ""; act.text = Loc.T(Optional(item) ? "Taxılıb · çıxar" : "Taxılıb"); }
            else if (owned && item.type == "emote_pack") { amount.text = ""; act.text = Loc.T("Sənindir"); }
            else if (owned && item.type == "collection_aura") { amount.text = ""; act.text = Loc.T("Açılıb"); }
            else if (owned) { amount.text = ""; act.text = Loc.T("Tax"); }
            else if (!item.ForSale) { amount.text = ""; act.text = Loc.T(StorePages.HowToGet(item)); }
            else { amount.text = Num(item.Price); act.text = Loc.T(confirming ? "· Təsdiqlə" : "· Al"); }
            // a price reads "(coin) 2 400 · Al" as in the design; a word alone ("Taxılıb", "Tax") sits in the button's middle
            CenterAction(act, amount.text.Length == 0);
            // the coin on the button: only with a price, and the chalk cube for chalk prices
            for (VisualElement b = act.parent; b != null && b != v.Root; b = b.parent)
            {
                VisualElement coin = b.Q(className: "d-coin");
                if (coin == null) continue;
                coin.style.visibility = !owned && item.ForSale ? Visibility.Visible : Visibility.Hidden;
                VisualElement cp = coin.Q("img") ?? coin;
                cp.style.backgroundImage = new StyleBackground(Kit.Art(item.gold > 0 ? "coin" : "chalk"));
                break;
            }
        }

        /// <summary>Lines a spec value takes in its 100-wide column, <paramref name="perLine"/> letters a line, broken at spaces.</summary>
        static int SpecLines(string text, int perLine)
        {
            if (string.IsNullOrEmpty(text)) return 1;
            int lines = 1, run = 0;
            foreach (string word in text.Split(' '))
            {
                int add = run == 0 ? word.Length : run + 1 + word.Length;
                if (add > perLine && run > 0) { lines++; run = word.Length; }
                else run = add;
            }
            return Mathf.Min(lines, 3);
        }

        /// <summary>
        /// The glass box of the three specs, taller by <paramref name="extra"/>: its picture stretches only in the middle
        /// (nine-slice, so the rounded corners keep their shape) and the "Yalnız görünüş" line below moves down with it.
        /// </summary>
        static void GrowSpecs(DesignView v, float extra)
        {
            DNode glass = v.Find(n => n.HasClass("glass") && n.y > 500f && n.y < 560f);
            if (glass == null) return;
            VisualElement box = v.Node(glass.id);
            if (box == null) return;
            box.style.height = glass.h + extra;
            VisualElement pic = box.Q("img");
            if (pic != null && glass.imgRect != null)
            {
                pic.style.height = glass.imgRect.h + extra;
                // slices in the texture's pixels: the corners plus the shadow round them (more below than above)
                Texture2D tex = pic.style.backgroundImage.value.texture;
                float scale = tex != null && glass.imgRect.h > 0f ? tex.height / glass.imgRect.h : 3f;
                pic.style.unitySliceTop = Mathf.RoundToInt(30f * scale);
                pic.style.unitySliceBottom = Mathf.RoundToInt(52f * scale);
                pic.style.unitySliceLeft = Mathf.RoundToInt(36f * scale);
                pic.style.unitySliceRight = Mathf.RoundToInt(36f * scale);
                pic.style.unitySliceScale = 1f / scale;
            }
            DNode note = v.Find(n => n.kind == "text" && n.text == "Yalnız görünüş · zərbəyə təsir etmir");
            VisualElement line = note != null && v.Text(note.text) != null ? v.Text(note.text).parent : null;
            if (line != null) line.style.translate = new Translate(0, extra);
        }

        static readonly Dictionary<Label, Vector2> _actPlace = new Dictionary<Label, Vector2>();

        static void CenterAction(Label act, bool alone)
        {
            // the design's own place (left, width), kept from the first call to go back to it
            if (!_actPlace.ContainsKey(act)) _actPlace[act] = new Vector2(act.style.left.value.value, act.style.width.value.value);
            Vector2 place = _actPlace[act];
            if (alone) { act.style.left = 0; act.style.width = Length.Percent(100); }
            else { act.style.left = place.x; act.style.width = place.y; }
            act.style.unityTextAlign = TextAnchor.MiddleCenter;
        }

        static string FirstOfPack(CatalogEntry pack)
        {
            foreach (CatalogEntry e in Catalog.Items) if (e.pack == pack.id) return e.id;
            return pack.id;
        }

        static string Describe(CatalogEntry item, CosmeticStyle st)
        {
            if (st != null && !string.IsNullOrEmpty(st.desc)) return Loc.T(st.desc);
            switch (item.type)
            {
                case "cue": return Loc.T("Əl işi kiy: rəqib sənin növbəndə onu görür.");
                case "table": return Loc.T("Ev sahibi olduğun freymdə rəqib də bu stolda oynayır.");
                case "ball_set": return Loc.T("Bütün 16 daş bu üslubda; düzlər, zolaqlılar və 8 aydın seçilir.");
                case "pocket_effect": return Loc.T("Daş luzaya düşəndə bir anlıq effekt.");
                case "break_trail": return Loc.T("Güclü zərbədə (70%+) ağ daşın arxasında iz.");
                case "aim_line_style": return Loc.T("Nişan xəttinin rəngi və naxışı; uzunluğu hamı üçün eynidir.");
                case "victory_effect": return Loc.T("Qələbə anında başlığın ətrafında; rəqib də qısaca görür.");
                case "avatar_frame": return Loc.T("Avatarının ətrafında: lobbidə, VS-də, cədvəldə.");
                case "emote": return Loc.T("Matçda zərbələr arasında göndərilir.");
                case "emote_pack": return Loc.T("Beş emosiya birdən.");
                case "nameplate": return Loc.T("Adının rəngi və titulun: VS-də, profildə, cədvəldə.");
                case "room_decor": return Loc.T("Profil otağını bəzəyir; qonaqların görür.");
                default: return Loc.T("Dəst tam yığılanda öz-özünə açılır.");
            }
        }

        /// <summary>The block right under the screen's frame (the design's root node) that holds <paramref name="inside"/>.</summary>
        static VisualElement TopLevel(DesignView v, VisualElement inside)
        {
            for (VisualElement e = inside; e != null; e = e.parent)
                if (e.parent != null && e.parent.parent == v.Root) return e;
            return null;
        }

        // ---------------------------------------------------------------- 14 Dostlar

        public static Label Friends(DesignView v)
        {
            Hide(v.Around("Elvin.cue duelə", "card"));
            foreach (string s in new[] { "ONLAYN · 3", "OFLAYN" }) Hide(v.Holder(s));
            foreach (string name in new[] { "Sevda", "Aysel", "Kamran_77", "Nigar.k" })
            {
                Label l = v.Text(name);
                for (VisualElement e = l; e != null; e = e.parent)
                    if (e.parent != null && e.parent.ClassListContains("d-ph")) { e.style.display = DisplayStyle.None; break; }
                    else if (e.Q(className: "d-av") != null && e.Q(className: "d-btn") != null) { e.style.display = DisplayStyle.None; break; }
            }
            v.SetText("OYUNÇU AXTAR", "DOSTUN KODU İLƏ QOŞUL");
            // the hidden invitation card leaves a hole under the title: the code card and the join field move up into it
            VisualElement invite = v.Around("Elvin.cue duelə", "card");
            float invited = invite != null ? invite.style.top.value.value : 0f;
            foreach (VisualElement block in new[] { TopLevel(v, v.Text("DOST DUELİ YARAT")), TopLevel(v, v.Text("OYUNÇU AXTAR")) })
                if (block != null && invite != null) block.style.translate = new Translate(0, invited - v.Around("DOST DUELİ YARAT", "card").style.top.value.value);
            VisualElement code = v.ByClass("code")[0];
            // the design's sample code (text and its baked picture) leaves the layout: hiding it by visibility alone
            // let a later pass show it again, under the live code
            foreach (VisualElement c in code.Children())
                if (c.name != "code-live") c.style.display = DisplayStyle.None;
            Label live = code.Q<Label>("code-live");
            if (live == null)
            {
                live = Overlay(code, "· · ·", null, Tokens.GoldText);
                live.name = "code-live";
                live.style.visibility = Visibility.Visible;
                live.style.unityFontDefinition = FontDefinition.FromFont(DesignFonts.Get("Inter", 800, false));
                live.style.fontSize = 22;
                live.style.letterSpacing = 30f;
            }
            Label ph = v.Root.Q<Label>("placeholder");
            if (ph != null) ph.text = Loc.T("5 simvollu kod");
            return live;
        }

        // ---------------------------------------------------------------- 15 Ayarlar

        public static void Settings(DesignView v, string playerId, bool zoom, bool vibrate)
        {
            v.SetText("Kiy 1.0.0 · ID 4821-0937", "Kiy " + Application.version + " · ID " + (playerId.Length > 10 ? playerId.Substring(2, 4) + "-" + playerId.Substring(6, 4) : playerId).ToUpperInvariant());
            // accounts aren't linked to Apple yet: the design's green "Bağlıdır" becomes the same gold "Bağla" as Google
            Label apple = v.Text("Bağlıdır"), google = v.Text("Bağla");
            if (apple != null)
            {
                apple.text = Loc.T("Bağla");
                apple.style.unityTextAlign = TextAnchor.MiddleRight;   // both end at the same right edge in the design
                apple.style.left = apple.style.left.value.value - 6f;  // labels carry 6px of slack on the right
                if (google != null) apple.style.color = google.resolvedStyle.color;
            }
            v.SetText("Azərbaycanca", Loc.LangName);
            Toggle(v, "Zərbədə yaxınlaşma", zoom);
            Toggle(v, "Vibrasiya", vibrate);
            HideMessagesRow(v);
        }

        /// <summary>
        /// "Rəqib mesajlarını gizlət" (QuickChat.HideAll, the same kiy.hideOpp the match tray switches): the design has no
        /// row for it, so the Vibrasiya row is copied as a fourth row of the OYUN card, the card's picture grows by one
        /// row (sliced so the rounded corners keep their shape) and the groups below move down, closing their gaps a little.
        /// </summary>
        public static void HideMessagesRow(DesignView v)
        {
            if (v.Root.Q("hide-opp") != null) return;
            VisualElement card = v.Node(9);
            if (card == null || v.Node(15) == null) return;
            const float Row = 46f;
            VisualElement row = v.Clone(15, card, 0f, 92f);
            if (row == null) return;
            row.name = "hide-opp";
            Label l = DesignView.CopyText(row, "Vibrasiya");
            if (l != null) { l.text = Loc.T("Rəqib mesajlarını gizlət"); l.style.width = 220; }
            // the copied Vibrasiya phone becomes a chat bubble struck through (kit-ic-chat-off, tools/design/art.mjs): the
            // picture is cut at the svg's whole 15px box, so it fills that box rather than the phone's trimmed rectangle
            VisualElement svg = null;
            VisualElement ic = row.Q(className: "d-ic");
            if (ic != null) foreach (VisualElement c in ic.Children()) if (c.name != "img") { svg = c; break; }
            VisualElement glyph = svg?.Q("img");
            Texture2D chatOff = Kit.Art("ic-chat-off");
            if (glyph != null && chatOff != null)
            {
                glyph.style.left = 0; glyph.style.top = 0; glyph.style.width = svg.style.width; glyph.style.height = svg.style.height;
                glyph.style.backgroundImage = new StyleBackground(chatOff);
            }
            card.style.height = card.style.height.value.value + Row;
            VisualElement pic = card.Q("img");
            if (pic != null)
            {
                float w = pic.style.width.value.value;
                pic.style.height = pic.style.height.value.value + Row;
                // the slice is counted in texture pixels; the picture is drawn at 2-3x, so scale it back to points
                // (without this the 40px corners come out as 40pt and the frame shrinks inside the card)
                Texture2D tex = pic.style.backgroundImage.value.texture;
                float scale = tex != null && w > 0 ? w / tex.width : 1f;
                pic.style.unitySliceTop = 40; pic.style.unitySliceBottom = 40;
                pic.style.unitySliceLeft = 40; pic.style.unitySliceRight = 40;
                pic.style.unitySliceScale = scale;
            }
            // SƏS +46, HESAB +40, the legal card +34, the version line +30: each gap between groups gives up 6px
            int[] ids = { 28, 30, 45, 47, 80, 89 };
            float[] dy = { Row, Row, Row - 6, Row - 6, Row - 12, Row - 16 };
            for (int i = 0; i < ids.Length; i++)
            {
                VisualElement e = v.Node(ids[i]);
                if (e != null) e.style.translate = new Translate(0, dy[i]);
            }
            VisualElement tg = row.Q(className: "d-tg");
            Switch(tg, QuickChat.HideAll);
            row.pickingMode = PickingMode.Position;
            row.RegisterCallback<ClickEvent>(ev => { QuickChat.HideAll = !QuickChat.HideAll; Switch(tg, QuickChat.HideAll); });
        }

        /// <summary>The design draws the switches on; off is the same switch, dimmed and grey (HANDOFF §5.8).</summary>
        public static void Toggle(DesignView v, string row, bool on)
        {
            Label l = v.Text(row);
            if (l == null) return;
            VisualElement r = l.parent;
            while (r != null && r.Q(className: "d-tg") == null) r = r.parent;
            VisualElement tg = r != null ? r.Q(className: "d-tg") : null;
            Switch(tg, on);
        }

        /// <summary>Paints one designed switch on (the design's green picture) or off (grey track, knob left).</summary>
        public static void Switch(VisualElement tg, bool on)
        {
            if (tg == null) return;
            // on: the design's green switch; off: a quiet grey track with the knob on the left (iOS-like)
            VisualElement pic = tg.Q("img");
            if (pic != null) pic.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            VisualElement off = tg.Q("off");
            if (off == null)
            {
                float w = tg.style.width.value.value, h = tg.style.height.value.value;
                off = new VisualElement { name = "off", pickingMode = PickingMode.Ignore };
                off.style.position = Position.Absolute;
                off.style.left = 0; off.style.top = 0; off.style.width = w; off.style.height = h;
                off.style.backgroundColor = new Color(1f, 1f, 1f, 0.09f);
                SetRadius(off, h / 2f);
                var knob = new VisualElement { pickingMode = PickingMode.Ignore };
                knob.style.position = Position.Absolute;
                knob.style.left = 3; knob.style.top = 3; knob.style.width = h - 6; knob.style.height = h - 6;
                knob.style.backgroundColor = new Color(0.62f, 0.61f, 0.6f);
                SetRadius(knob, (h - 6) / 2f);
                off.Add(knob);
                tg.Add(off);
            }
            off.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
        }

        static void SetRadius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r; e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
        }

        // ---------------------------------------------------------------- 12 Profil

        public static void Profile(DesignView v)
        {
            LeagueEntry next, l = Catalog.League(Me.Rating, out next);
            v.SetText("Toğrul", Me.Name); v.SetText("T", Initial(Me.Name));
            FitWidth(v.Text("Toğrul"), 160f);
            v.SetText("Qızıl III · Bakı", l.name + " " + l.roman);
            SetGem(v.Holder("Qızıl III · Bakı"), Gem(l, true));
            Hide(v.Around("VIP", "tag"));
            ProfileLooks(v);
            int games = Me.Wins + Me.Losses;
            v.SetText("642", Num(games));
            v.SetText("58%", (games > 0 ? Mathf.RoundToInt(100f * Me.Wins / games) : 0) + "%");
            v.SetText("QƏLƏBƏ", "QƏLƏBƏ %");
            v.SetText("12", Num(Me.Wins)); v.SetText("SERİYA", "QƏLƏBƏ");
            v.SetText("4", "0");                 // trophies: none until tournaments exist (M5)
            v.SetText("1 284", Num(Me.Likes));   // likes: other players who liked this profile room
            FollowLeft(v, v.Text("1 284"), v.Text("bəyənmə"));
            // the trophy shelf and the numbered prize plaque are rewards nobody has yet: the shelf stays empty
            foreach (int id in new[] { 15, 16, 17 }) if (v.Data(id) != null && v.Data(id).parent == 1) v.Show(id, false);
            CueRack(v);
            int[] owned = new int[3], total = new int[3];
            string[] slots = { "cue", "table", "balls" };
            foreach (CatalogEntry e in Catalog.Items)
                for (int i = 0; i < 3; i++)
                    if (e.slot == slots[i]) { total[i]++; if (Me.Owns(e.id)) owned[i]++; }
            string[] sampleOwned = { "9", "4", "3" }, sampleTotal = { "/ 40", "/ 15", "/ 12" }, labels = { "Kiy", "Stol", "Daş dəsti" };
            for (int i = 0; i < 3; i++)
            {
                VisualElement card = v.Around(labels[i], "col");
                // "4" is also the trophy count (first): the table's "4" is the second one
                v.SetText(sampleOwned[i], owned[i].ToString(), sampleOwned[i] == "4" ? 1 : 0);
                v.SetText(sampleTotal[i], "/ " + total[i]);
                if (card != null) SetBar(card.Q(className: "d-bar"), owned[i] / (float)Mathf.Max(1, total[i]));
            }
        }

        // ---------------------------------------------------------------- cosmetics on designed screens

        /// <summary>
        /// A frame from the catalog round a designed avatar, found by the design's sample initial ("T", "N"): the ring
        /// picture, centred, the avatar in its hole. An animated picture (slot "avatar") plays in the disc instead of the initial.
        /// </summary>
        public static void FrameAvatar(DesignView v, string initialSample, string frameId, string picture = null)
        {
            VisualElement av = v.Around(initialSample, "av");
            if (av == null) return;
            float d = av.style.width.value.value;
            VisualElement old = av.Q("frame");
            if (old != null) old.RemoveFromHierarchy();
            AvatarPicture(av, v.Text(initialSample), d, picture);
            bool moving = Animated.Has(frameId);
            CosmeticStyle st = Catalog.Style(frameId);
            Texture2D ring = !moving && frameId != null ? Catalog.Art(frameId) : null;
            float hole = moving ? Animated.Hole(frameId) : st != null ? st.hole : 0f;
            if ((!moving && ring == null) || hole <= 0) return;
            float size = d * 0.94f / hole;
            VisualElement r = moving ? Animated.Make(frameId, size) : Kit.Picture(ring, size, size);
            r.name = "frame";
            Kit.Abs(r, (d - size) / 2f, (av.style.height.value.value - size) / 2f);
            av.style.overflow = Overflow.Visible;
            av.Insert(0, r);   // under the avatar's own layers (its level badge stays on top); the disc sits in the hole
        }

        /// <summary>
        /// A designed avatar disc (found by the design's sample initial) wearing a player's picture and frame, as the
        /// server's lists said (Faces); a player with neither keeps the initial.
        /// </summary>
        public static void DesignedFace(DesignView v, string sampleInitial, string name)
        {
            Label initial = v.Text(sampleInitial);
            if (initial == null || initial.parent == null) return;
            VisualElement av = initial.parent;
            float d = av.resolvedStyle.width > 0 ? av.resolvedStyle.width : av.style.width.value.value;
            if (d <= 0) return;
            AvatarPicture(av, initial, d, Faces.Avatar(name));
            VisualElement old = av.Q("frame");
            if (old != null) old.RemoveFromHierarchy();
            Kit.WearFrame(av, d, Faces.Frame(name));
        }

        /// <summary>
        /// The avatar's picture (animated, or an uploaded still one) in a designed avatar disc, in place of its initial
        /// (which hides); none, or the default monogram: the initial again. <paramref name="d"/>: the disc's box; the picture fills <paramref name="share"/> of it.
        /// </summary>
        public static void AvatarPicture(VisualElement av, Label initial, float d, string picture, float share = 0.91f)
        {
            VisualElement old = av.Q("pic");
            if (old != null) old.RemoveFromHierarchy();
            VisualElement anim = Kit.AvatarFace(picture, d * share);
            if (initial != null) initial.style.visibility = anim != null ? Visibility.Hidden : Visibility.Visible;
            if (anim == null) return;
            var pic = new VisualElement { name = "pic", pickingMode = PickingMode.Ignore };
            Kit.Abs(pic, d * (1f - share) / 2f, d * (1f - share) / 2f, d * share, d * share);
            pic.Add(anim);
            // over the disc, under whatever comes after the initial (the level badge)
            // right after the initial's own layer (the initial may sit inside a child of the disc), so the level badge stays on top
            VisualElement layer = initial;
            while (layer != null && layer.parent != av) layer = layer.parent;
            int at = layer != null ? av.IndexOf(layer) + 1 : av.childCount;
            // the profile's pen badge stays on top of the picture
            VisualElement pen = av.Q("pen");
            if (pen != null && pen.parent == av) at = Mathf.Min(at, av.IndexOf(pen));
            av.Insert(at, pic);
        }

        /// <summary>The name in the nameplate's colour and glow, and its title in a small line.</summary>
        /// <param name="nameSample">the design's sample name ("Toğrul"), whatever the label says now</param>
        public static void PlateName(DesignView v, string nameSample, string plateId, string titleUnder = null, bool vip = false)
        {
            Label name = v.Text(nameSample);
            if (name == null) return;
            Label title = name.parent.Q<Label>("plate-title");
            if (title == null && titleUnder != null)
            {
                title = Kit.Text("", 9, Tokens.TextMuted, Kit.Inter(700));
                title.name = "plate-title";
                title.style.letterSpacing = 18f;
                title.style.position = Position.Absolute;
                name.parent.Add(title);
            }
            if (title != null)
            {
                // a small line just above the name (under it is the league)
                title.style.left = name.style.left; title.style.top = name.style.top.value.value - 10;
                title.text = "";
            }
            StorePages.Nameplate(name, title, plateId);
            StorePages.VipMark(name, vip, plateId);   // the VIP badge (and colour, over the plain plate) after the name
        }

        /// <summary>The profile room: the worn wall, light, floor and shelf (decor slots), the frame and the nameplate.</summary>
        static void ProfileLooks(DesignView v)
        {
            FrameAvatar(v, "T", Me.Equipped("frame"), Me.Equipped("avatar"));
            PlateName(v, "Toğrul", Me.Equipped("nameplate"), "title", Me.IsVip);
            VisualElement room = v.Root.Q("room-decor");
            if (room == null)
            {
                room = new VisualElement { name = "room-decor", pickingMode = PickingMode.Ignore };
                room.style.position = Position.Absolute;
                room.style.left = 0; room.style.right = 0; room.style.top = 0; room.style.height = 330;
                room.style.overflow = Overflow.Hidden;
                // inside the room's own block, just over its wall picture and under the rack, trophies and likes
                DNode roomNode = v.Find(n => n.parent == 0 && Mathf.Abs(n.w - 390) < 1 && Mathf.Abs(n.h - 400) < 1);
                VisualElement block = roomNode != null ? v.Node(roomNode.id) : v.Root;
                int at = 0;
                while (at < block.childCount && block[at].name == "img") at++;
                block.Insert(at, room);
            }
            room.Clear();
            // the wall: anything but the default walnut (the design's own wall) covers the room
            string wall = Me.Equipped("room_wall");
            bool ownWall = wall != null && wall != Catalog.DefaultFor("room_wall");
            // the likes pill and the settings button are clear glass over the design's two brass lamps: on the dark
            // walnut that reads, on a light wall the lamp shows through the words, so they get a dark backing there
            foreach (VisualElement glass in new[] { v.Around("bəyənmə", "glass"), v.Node(29) })
                if (glass != null)
                {
                    if (ownWall) glass.style.backgroundColor = new Color(0.055f, 0.045f, 0.035f, 0.86f);
                    else glass.style.backgroundColor = StyleKeyword.Null;
                }
            // the two brass lamps (nodes 3, 4) belong to the walnut wall: on an own wall their ends would still stick out past the pill
            foreach (int lamp in new[] { 3, 4 })
                if (v.Node(lamp) is VisualElement l) l.style.display = ownWall ? DisplayStyle.None : DisplayStyle.Flex;
            if (ownWall)
            {
                VisualElement w = Kit.Picture(Catalog.Art(wall), 390, 330);
                StorePages.Cover(w);
                w.style.position = Position.Absolute;
                room.Add(w);
                // the room stays a dim, warm place whatever the wall: a veil keeps the cues and the gold readable
                var veil = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(veil, 0, 0, 390, 330);
                veil.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.03f, 0.02f, 0.01f, 0.35f), new Color(0.03f, 0.02f, 0.01f, 0.7f), true));
                room.Add(veil);
            }
            string light = Me.Equipped("room_light");
            if (light == "decor_isiq_neon")
            {
                foreach (var line in new[] { new { y = 58f, c = new Color(0.24f, 0.9f, 1f) }, new { y = 316f, c = new Color(1f, 0.31f, 0.85f) } })
                {
                    var glow = new VisualElement { pickingMode = PickingMode.Ignore };
                    Kit.Abs(glow, 20, line.y - 14, 350, 28);
                    glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(line.c.r, line.c.g, line.c.b, 0.55f)));
                    room.Add(glow);
                    var bar = new VisualElement { pickingMode = PickingMode.Ignore };
                    Kit.Abs(bar, 40, line.y - 1, 310, 2);
                    bar.style.backgroundColor = line.c;
                    room.Add(bar);
                }
            }
            else if (light != null)
            {
                // a brass lamp: a warm pool of light from the top of the room
                var pool = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(pool, -40, -140, 470, 380);
                pool.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(1f, 0.82f, 0.5f, 0.38f)));
                room.Add(pool);
            }
            string floor = Me.Equipped("room_floor");
            if (floor != null)
            {
                // the carpet along the foot of the wall: the middle of the designer's carpet tile
                VisualElement f = Kit.Picture(Catalog.Art(floor), 390, 44);
                StorePages.Cover(f);
                Kit.Abs(f, 0, 330 - 44);
                f.style.opacity = 0.9f;
                room.Add(f);
            }
            string shelf = Me.Equipped("room_shelf");
            if (shelf != null)
            {
                // the cue rack's case: brass or glass
                var edge = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(edge, 44, 96, 158, 226);
                Kit.Radius(edge, 6);
                Kit.Border(edge, 2, shelf == "decor_ref_pirinc" ? new Color(0.89f, 0.74f, 0.42f, 0.9f) : new Color(0.85f, 0.95f, 1f, 0.35f));
                if (shelf != "decor_ref_pirinc") edge.style.backgroundColor = new Color(0.8f, 0.9f, 1f, 0.05f);
                room.Add(edge);
            }
            // VIP: the extra showcase shelf, on the right of the room (the server sends it only while VIP)
            string vipShelf = Me.Loadout.ContainsKey("room_shelf2") ? Me.Loadout["room_shelf2"] : null;
            if (!string.IsNullOrEmpty(vipShelf))
            {
                var edge2 = new VisualElement { name = "shelf2", pickingMode = PickingMode.Ignore };
                Kit.Abs(edge2, 214, 96, 132, 226);
                Kit.Radius(edge2, 6);
                Kit.Border(edge2, 2, vipShelf == "decor_ref_pirinc" ? new Color(0.89f, 0.74f, 0.42f, 0.9f) : new Color(0.85f, 0.95f, 1f, 0.35f));
                if (vipShelf != "decor_ref_pirinc") edge2.style.backgroundColor = new Color(0.8f, 0.9f, 1f, 0.05f);
                room.Add(edge2);
            }
            // the collection's aura: a faint carpet-coloured glow behind the avatar
            if (Me.Owns("aura_xalca_collection"))
            {
                VisualElement av = v.Around("T", "av");
                if (av != null && av.Q("aura") == null)
                {
                    var aura = new VisualElement { name = "aura", pickingMode = PickingMode.Ignore };
                    float d = av.style.width.value.value;
                    Kit.Abs(aura, -d * 0.6f, -d * 0.6f, d * 2.2f, d * 2.2f);
                    aura.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.94f, 0.47f, 0.43f, 0.45f)));
                    av.Insert(0, aura);
                }
            }
            // "Vitrini düzəlt" opens what you own and wear
            Label edit = v.Text("Vitrini düzəlt");
            if (edit != null) edit.text = Loc.T("Kolleksiyam");
            VisualElement button = edit != null ? edit.parent : null;
            if (button != null && !button.ClassListContains("wired-mine")) { button.AddToClassList("wired-mine"); Kit.Tap(button, StorePages.Mine); }
            // the three collection cards open their shelves
            string[] labels = { "Kiy", "Stol", "Daş dəsti" }, shelves = { "cue", "table", "balls" };
            for (int i = 0; i < 3; i++)
            {
                VisualElement card = v.Around(labels[i], "col");
                string shelf2 = shelves[i];
                if (card != null && !card.ClassListContains("wired-shelf")) { card.AddToClassList("wired-shelf"); Kit.Tap(card, () => StorePages.Shelf(shelf2)); }
            }
        }

        /// <summary>The wall rack holds four cues: the player's own, equipped first; empty hooks stay bare.</summary>
        static void CueRack(DesignView v)
        {
            var cues = new List<CatalogEntry>();
            CatalogEntry eq = Catalog.Get(Me.Equipped("cue"));
            if (eq != null) cues.Add(eq);
            foreach (CatalogEntry e in Catalog.Items)
                if (e.slot == "cue" && e != eq && Me.Owns(e.id)) cues.Add(e);
            // the four drawn cues: 8 × 190 bars hanging from the hooks
            var slots = new List<DNode>();
            foreach (DNode n in v.Nodes) if (n.kind == "box" && Mathf.Abs(n.w - 8) < 0.5f && Mathf.Abs(n.h - 190) < 0.5f) slots.Add(n);
            for (int i = 0; i < slots.Count; i++)
            {
                VisualElement slot = v.Node(slots[i].id);
                VisualElement pic = slot != null ? slot.Q("img") : null;
                if (pic == null) continue;
                if (i >= cues.Count) { slot.style.display = DisplayStyle.None; continue; }
                slot.style.display = DisplayStyle.Flex;
                Texture2D art = Catalog.Art(cues[i].id);
                if (art == null) continue;
                // the picture is a horizontal cue (tip on the left), cut to its edges: turn it upright, as long as the slot
                float w = slots[i].h, h = w * art.height / art.width;
                pic.style.backgroundImage = new StyleBackground(art);
                pic.style.width = w; pic.style.height = h;
                pic.style.left = slots[i].w / 2f - w / 2f; pic.style.top = slots[i].h / 2f - h / 2f;
                pic.style.rotate = new Rotate(90);
            }
        }

        /// <summary>A number and the word after it ("0 bəyənmə"): the word follows the number's real width.</summary>
        /// <summary>A long player name gets smaller rather than running into what stands next to it.</summary>
        static void FitWidth(Label l, float max)
        {
            if (l == null) return;
            if (!(l.userData is DNode n) || n.font == null) return;
            l.style.fontSize = n.font.size;
            l.schedule.Execute(() =>
            {
                float w = l.MeasureTextSize(l.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                if (w > max) l.style.fontSize = Mathf.Max(14f, n.font.size * max / w);
                l.style.width = Mathf.Min(max, w) + 6f;
            });
        }

        static void FollowLeft(DesignView v, Label num, Label text)
        {
            if (num == null || text == null) return;
            DNode nn = (DNode)num.userData, tn = (DNode)text.userData;
            float gap = tn.x - (nn.x + nn.w);
            DNode tp = v.Data(tn.parent);
            num.schedule.Execute(() =>
            {
                float w = num.MeasureTextSize(num.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                text.style.left = nn.x + w + gap - tp.x;
            });
        }

        // ---------------------------------------------------------------- 07 Liqa

        public static void League(DesignView v)
        {
            // the rating of the game whose table is shown (each game has its own; the league follows it)
            int rating = Me.RatingFor(Kiy.Core.Games.Parse(Prog.BoardGame));
            LeagueEntry next, l = Catalog.League(rating, out next);
            v.SetText("Qızıl III", l.name + " " + l.roman);
            // "1 866" is shown twice (league card and your row); once replaced, the next one is the first again
            v.SetText("1 866", Num(rating));
            v.SetText("1 866", Num(rating), 1);   // your own row at the bottom
            foreach (VisualElement g in v.ByClass("lg")) { var pic = g.Q("img"); if (pic != null) pic.style.backgroundImage = new StyleBackground(Gem(l, false)); break; }
            if (next != null)
            {
                v.SetText("Platinə", Catalog.Dative(next.name)); v.SetText("34", Num(next.from - rating));
                TailRight(v, v.Text("Platinə"), v.Text("34"));
            }
            v.SetText("Sən", Me.Name);
            v.SetText("T", Initial(Me.Name));
        }
    }

    static class TextExt
    {
        /// <summary>Capitals by the language's rules: the dotted capital İ only in Azerbaijani and Turkish.</summary>
        public static string ToLocaleUpper(this string s)
        {
            // the runtime's invariant upper case leaves the dotless ı as it is ("BAKı"), so both i's are mapped by hand
            return Loc.Lang == "az" || Loc.Lang == "tr" ? s.Replace("i", "İ").Replace("ı", "I").ToUpperInvariant() : s.ToUpperInvariant();
        }
    }
}
