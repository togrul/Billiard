using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Gold for real money (economy.json goldPacks, the phone's store) and the confirmation every purchase passes through.
    /// Gold buys looks only and never turns back into money (docs/adr/0003).
    /// </summary>
    public static partial class StorePages
    {
        // the packs' ribbons, by their place in the list (cheapest first)
        static readonly string[] PackRibbon = { "", "Populyar", "", "Ən sərfəli", "", "" };

        /// <summary>The gold packs: six cards, the first pack of an account doubled when the server says so.</summary>
        public static void GoldShop()
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Mağaza"), Loc.T("Qızıl"), null, () => _ui.Pop(), out body);
            page.name = "gold";
            Action fill = null;
            fill = () =>
            {
                if (page.panel == null && body.childCount > 0) return;
                body.Clear();
                body.Add(Wallet(false));
                VisualElement vip = VipBanner();   // Kiy VIP: the monthly subscription (StorePages.Vip.cs)
                if (vip != null) body.Add(vip);
                if (Me.FirstBonus > 1) body.Add(FirstBanner(Me.FirstBonus));
                GoldPackEntry[] packs = Catalog.GoldPacks;
                VisualElement grid = Grid();
                float w = Mathf.Floor((Width - 2f - GapX) / 2f);
                for (int i = 0; i < packs.Length; i++)
                {
                    VisualElement card = PackTile(packs[i], i, packs.Length, w);
                    card.style.marginRight = i % 2 == 1 ? 0 : GapX;
                    grid.Add(card);
                    Tween.FadeIn(card, 220, i * 35f, 8);
                }
                body.Add(grid);
                Label note = Kit.Text(Loc.T("Qızıl yalnız görünüş əşyalarına xərclənir, pula çevrilmir və başqasına verilmir"), 12, Tokens.TextMuted, Kit.Inter(500));
                note.style.marginTop = 14; note.style.whiteSpace = WhiteSpace.Normal;
                body.Add(note);
                body.Add(Note());
            };
            Live(page, () => fill());
            fill();
            _ui.Push(page);
        }

        static VisualElement FirstBanner(int times)
        {
            var b = Kit.Row();
            b.style.marginTop = 10; b.style.height = 58; b.style.paddingLeft = 16; b.style.paddingRight = 16;
            b.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.07f, 0.36f, 0.24f), new Color(0.04f, 0.2f, 0.14f), false));
            Kit.Radius(b, 16);
            Kit.Border(b, 1, new Color(Tokens.Emerald.r, Tokens.Emerald.g, Tokens.Emerald.b, 0.55f));
            Label x = Kit.Text("×" + times, 26, Tokens.GoldText, Kit.Serif(), TextAnchor.MiddleLeft);
            x.style.width = 52;
            b.Add(x);
            var col = new VisualElement { pickingMode = PickingMode.Ignore };
            col.Add(Kit.Text(Loc.T("İlk alış ikiqat"), 15, Tokens.Ivory, Kit.Inter(700)));
            col.Add(Kit.Text(Loc.T("Hansı paketi alsan, qızılı iki dəfə çox gəlir"), 11, new Color(0.8f, 0.92f, 0.86f), Kit.Inter(500)));
            b.Add(col);
            return b;
        }

        /// <summary>A pack: a pile of coins that grows with the pack, the gold, the bonus, the price.</summary>
        static VisualElement PackTile(GoldPackEntry p, int index, int count, float w)
        {
            float t = count > 1 ? index / (count - 1f) : 0f;
            Color edge = Color.Lerp(new Color(0.55f, 0.45f, 0.28f), Tokens.Gold, t);
            var card = new VisualElement();
            card.style.width = w; card.style.marginBottom = GapX;
            card.style.paddingTop = 12; card.style.paddingBottom = 12; card.style.paddingLeft = 10; card.style.paddingRight = 10;
            card.style.alignItems = Align.Center;
            card.style.backgroundImage = new StyleBackground(Kit.Gradient(Color.Lerp(new Color(0.09f, 0.09f, 0.1f), new Color(0.16f, 0.12f, 0.06f), t), new Color(0.059f, 0.059f, 0.07f), true));
            Kit.Radius(card, 18);
            Kit.Border(card, 1, new Color(edge.r, edge.g, edge.g * 0.8f, 0.35f + 0.4f * t));

            string ribbon = index < PackRibbon.Length ? PackRibbon[index] : "";
            if (!string.IsNullOrEmpty(ribbon))
            {
                var r = new VisualElement { pickingMode = PickingMode.Ignore };
                r.style.position = Position.Absolute; r.style.top = -1; r.style.right = 12;
                r.style.paddingLeft = 8; r.style.paddingRight = 8; r.style.height = 20; r.style.justifyContent = Justify.Center;
                r.style.backgroundColor = index == 3 ? Tokens.Emerald : Tokens.Gold;
                r.style.borderBottomLeftRadius = 8; r.style.borderBottomRightRadius = 8;
                Label rl = Kit.Text(Loc.T(ribbon).ToLocaleUpper(), 8.5f, new Color(0.08f, 0.06f, 0.02f), Kit.Inter(800));
                rl.style.letterSpacing = 12f;
                r.Add(rl);
                card.Add(r);
            }

            // the pile: 1 to 6 coins, the bigger packs a little taller, with a soft glow under them
            var pile = new VisualElement { pickingMode = PickingMode.Ignore };
            pile.style.width = w - 20; pile.style.height = 86; pile.style.marginTop = 6;
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(glow, (w - 20) / 2f - 60, -14, 120, 120);
            glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.89f, 0.74f, 0.42f, 0.15f + 0.25f * t)));
            pile.Add(glow);
            int coins = Mathf.Clamp(index + 1, 1, 6);
            float size = 34 + 10 * t;
            for (int k = 0; k < coins; k++)
            {
                // a small stack, left to right and up, the last one in front
                float x = (w - 20) / 2f - size / 2f + (k % 3 - 1) * size * 0.42f;
                float y = 86 - size - (k / 3) * size * 0.45f - (k % 2) * 4;
                VisualElement c = Kit.Icon("coin", size);
                Kit.Abs(c, x, y);
                pile.Add(c);
            }
            card.Add(pile);

            bool doubled = Me.FirstBonus > 1;
            Label amount = Kit.Text(Screens.Num(doubled ? p.gold * Me.FirstBonus : p.gold), 24, Tokens.GoldText, Kit.Serif(), TextAnchor.MiddleCenter);
            amount.style.marginTop = 6;
            card.Add(amount);
            Label sub = Kit.Text(doubled ? Loc.F("{0} + {1} bonus", Screens.Num(p.gold), Screens.Num(p.gold * (Me.FirstBonus - 1))) : Loc.T("qızıl"),
                11, doubled ? Tokens.Emerald : Tokens.TextMuted, Kit.Inter(600), TextAnchor.MiddleCenter);
            card.Add(sub);
            string price = "$" + p.priceUsd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            VisualElement buy = Kit.Button(price, index >= 3 ? "gold" : "line", null, 40);
            buy.style.marginTop = 10; buy.style.alignSelf = Align.Stretch;
            buy.pickingMode = PickingMode.Ignore;
            card.Add(buy);
            Kit.Tap(card, () =>
            {
                VisualElement art = Kit.Icon("coin", 64);
                Confirm(art, Loc.F("{0} qızıl", Screens.Num(doubled ? p.gold * Me.FirstBonus : p.gold)),
                    doubled ? Loc.T("İlk alış: qızıl ikiqat") : Loc.T("Qızıl paketi"), 0, 0, price,
                    () => _buyProduct(p.product));
            });
            return card;
        }

        // ---------------------------------------------------------------- confirmation

        /// <summary>
        /// The confirmation before any purchase: what it is, what it costs, what is left after, Ləğv et / Al.
        /// <paramref name="usd"/>: a real-money price (the phone's store asks again); otherwise chalk or gold from the wallet.
        /// </summary>
        public static void Confirm(VisualElement art, string title, string subtitle, int chalk, int gold, string usd, Action yes)
        {
            var veil = new VisualElement();
            veil.style.position = Position.Absolute; veil.style.left = 0; veil.style.top = 0; veil.style.right = 0; veil.style.bottom = 0;
            veil.style.backgroundColor = new Color(0, 0, 0, 0.66f);
            veil.style.justifyContent = Justify.FlexEnd;
            var sheet = new VisualElement();
            sheet.style.marginLeft = 10; sheet.style.marginRight = 10; sheet.style.marginBottom = 26;
            sheet.style.paddingLeft = 20; sheet.style.paddingRight = 20; sheet.style.paddingTop = 22; sheet.style.paddingBottom = 18;
            sheet.style.alignItems = Align.Center;
            sheet.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.1f, 0.09f, 0.08f), new Color(0.05f, 0.05f, 0.055f), true));
            Kit.Radius(sheet, 26);
            Kit.Border(sheet, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.3f));
            sheet.RegisterCallback<ClickEvent>(ev => ev.StopPropagation());

            var grab = new VisualElement { pickingMode = PickingMode.Ignore };
            grab.style.width = 40; grab.style.height = 4; grab.style.backgroundColor = new Color(1, 1, 1, 0.15f);
            Kit.Radius(grab, 2);
            grab.style.marginBottom = 14;
            sheet.Add(grab);
            sheet.Add(Kit.Caps("◆  " + Loc.T("Alışı təsdiqlə"), Tokens.GoldText));

            var stage = new VisualElement { pickingMode = PickingMode.Ignore };
            stage.style.height = 124; stage.style.alignSelf = Align.Stretch; stage.style.marginTop = 12;
            stage.style.alignItems = Align.Center; stage.style.justifyContent = Justify.Center;
            stage.style.backgroundColor = new Color(0, 0, 0, 0.3f);
            Kit.Radius(stage, 18);
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            glow.style.position = Position.Absolute; glow.style.width = 180; glow.style.height = 180;
            glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.89f, 0.74f, 0.42f, 0.2f)));
            stage.Add(glow);
            if (art != null) stage.Add(art);
            sheet.Add(stage);

            Label t = Kit.Text(title, 22, Tokens.Ivory, Kit.Serif(), TextAnchor.MiddleCenter);
            t.style.marginTop = 14; t.style.whiteSpace = WhiteSpace.Normal;
            sheet.Add(t);
            if (!string.IsNullOrEmpty(subtitle))
            {
                Label s = Kit.Text(subtitle, 12, Tokens.TextMuted, Kit.Inter(600), TextAnchor.MiddleCenter);
                s.style.marginTop = 4;
                sheet.Add(s);
            }

            var lines = new VisualElement { pickingMode = PickingMode.Ignore };
            lines.style.alignSelf = Align.Stretch; lines.style.marginTop = 16;
            lines.style.borderTopWidth = 1; lines.style.borderTopColor = Tokens.Hairline;
            if (!string.IsNullOrEmpty(usd))
            {
                lines.Add(Line(Loc.T("Qiymət"), Kit.Text(usd, 15, Tokens.Ivory, Kit.Inter(700))));
                lines.Add(Line(Loc.T("Ödəniş"), Kit.Text(Loc.T(Application.platform == RuntimePlatform.Android ? "Google Play" : "App Store"), 14, Tokens.Ivory2, Kit.Inter(600))));
            }
            else
            {
                lines.Add(Line(Loc.T("Qiymət"), Kit.Amount(chalk, gold, 15)));
                lines.Add(Line(Loc.T("Sonra qalacaq"), Kit.Amount(chalk > 0 ? Me.Chalk - chalk : 0, gold > 0 ? Me.Gold - gold : 0, 14, Tokens.Ivory2)));
            }
            sheet.Add(lines);

            var buttons = Kit.Row();
            buttons.style.alignSelf = Align.Stretch; buttons.style.marginTop = 16;
            VisualElement no = Kit.Button(Loc.T("Ləğv et"), "line", () => Close(veil), 50);
            no.style.flexGrow = 1; no.style.flexBasis = 0;
            VisualElement ok = Kit.Button(Loc.T("Al"), "gold", () => { Close(veil); yes(); }, 50);
            ok.style.flexGrow = 1.4f; ok.style.flexBasis = 0; ok.style.marginLeft = 10;
            buttons.Add(no); buttons.Add(ok);
            sheet.Add(buttons);
            Label safe = Kit.Text("✓  " + Loc.T("Yalnız görünüş · zərbəyə təsir etmir"), 11, Tokens.Emerald, Kit.Inter(600), TextAnchor.MiddleCenter);
            safe.style.marginTop = 12;
            sheet.Add(safe);

            veil.Add(sheet);
            Kit.Tap(veil, () => Close(veil));
            // a sheet over whatever is open, not a page: it rises in place and leaves the page stack alone
            _ui.Layer.Add(veil);
            Tween.FadeIn(sheet, 240, 0, 40);
        }

        static void Close(VisualElement veil) { veil.RemoveFromHierarchy(); }

        /// <summary>
        /// A question that needs an answer before something happens (leave a club, delete the account, pay for the
        /// pass): a card in the middle of a dimmed screen with a badge, a title, what will happen and two buttons.
        /// <paramref name="danger"/> paints the yes-button and the badge ruby. Tapping outside is "no".
        /// </summary>
        public static void Ask(string title, string body, string yesLabel, bool danger, Action yes, VisualElement extra = null)
        {
            var veil = new VisualElement();
            veil.style.position = Position.Absolute; veil.style.left = 0; veil.style.top = 0; veil.style.right = 0; veil.style.bottom = 0;
            veil.style.backgroundColor = new Color(0, 0, 0, 0.7f);
            veil.style.justifyContent = Justify.Center;
            veil.style.alignItems = Align.Center;

            var card = new VisualElement();
            card.style.width = 330;
            card.style.paddingLeft = 22; card.style.paddingRight = 22; card.style.paddingTop = 26; card.style.paddingBottom = 20;
            card.style.alignItems = Align.Center;
            card.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.105f, 0.095f, 0.085f), new Color(0.05f, 0.05f, 0.055f), true));
            Kit.Radius(card, 26);
            Color accent = danger ? Tokens.Ruby : Tokens.Gold;
            Kit.Border(card, 1, new Color(accent.r, accent.g, accent.b, 0.32f));
            card.RegisterCallback<ClickEvent>(ev => ev.StopPropagation());

            var badge = new Notice.Badge { pickingMode = PickingMode.Ignore };
            badge.style.width = 54; badge.style.height = 54;
            badge.Set(danger ? Notice.Kind.Problem : Notice.Kind.Confirm, danger ? Tokens.Ruby : Tokens.Amber);
            card.Add(badge);

            Label t = Kit.Text(title, 22, Tokens.Ivory, Kit.Serif(), TextAnchor.MiddleCenter);
            t.style.marginTop = 14; t.style.whiteSpace = WhiteSpace.Normal;
            card.Add(t);
            if (!string.IsNullOrEmpty(body))
            {
                Label b = Kit.Text(body, 14, Tokens.Ivory2, Kit.Inter(500), TextAnchor.MiddleCenter);
                b.style.marginTop = 8; b.style.whiteSpace = WhiteSpace.Normal;
                card.Add(b);
            }
            if (extra != null) { extra.style.alignSelf = Align.Stretch; extra.style.marginTop = 14; card.Add(extra); }

            var buttons = Kit.Row();
            buttons.style.alignSelf = Align.Stretch; buttons.style.marginTop = 20;
            VisualElement no = Kit.Button(Loc.T("Ləğv et"), "line", () => Dismiss(veil, card), 50);
            no.style.flexGrow = 1; no.style.flexBasis = 0;
            VisualElement ok = Kit.Button(yesLabel, danger ? "dark" : "gold", () => { Dismiss(veil, card); yes(); }, 50);
            ok.style.flexGrow = 1.3f; ok.style.flexBasis = 0; ok.style.marginLeft = 10;
            if (danger)
            {
                Kit.Border(ok, 1, new Color(Tokens.Ruby.r, Tokens.Ruby.g, Tokens.Ruby.b, 0.6f));
                // the border follows the pill: no sliced "dark" picture under it (its own outline showed through), a radius instead
                ok.style.backgroundImage = new StyleBackground((Texture2D)null);
                Kit.Radius(ok, 25);
                ok.style.backgroundColor = new Color(Tokens.Ruby.r, Tokens.Ruby.g, Tokens.Ruby.b, 0.16f);
                Label l = ok.Q<Label>("label");
                if (l != null) l.style.color = Tokens.Ruby;
            }
            buttons.Add(no); buttons.Add(ok);
            card.Add(buttons);

            veil.Add(card);
            Kit.Tap(veil, () => Dismiss(veil, card));
            _ui.Layer.Add(veil);
            // the screen dims, the card pops up a touch
            veil.style.opacity = 0f;
            Tween.Run(180, e => veil.style.opacity = e, Tween.EaseOut);
            Tween.Pop(card, 360, 0, 0.9f);
        }

        public sealed class Choice
        {
            public readonly string Label, Kind;
            public readonly Action Act;
            public Choice(string label, string kind, Action act) { Label = label; Kind = kind; Act = act; }
        }

        /// <summary>A sheet with a title, a line about it and a few ways to go (the 9-ball and pyramid cards).</summary>
        public static void Choose(string title, string body, Choice[] choices)
        {
            var veil = new VisualElement();
            veil.style.position = Position.Absolute; veil.style.left = 0; veil.style.top = 0; veil.style.right = 0; veil.style.bottom = 0;
            veil.style.backgroundColor = new Color(0, 0, 0, 0.66f);
            veil.style.justifyContent = Justify.FlexEnd;
            var sheet = new VisualElement();
            sheet.style.marginLeft = 10; sheet.style.marginRight = 10; sheet.style.marginBottom = 26;
            sheet.style.paddingLeft = 20; sheet.style.paddingRight = 20; sheet.style.paddingTop = 22; sheet.style.paddingBottom = 18;
            sheet.style.alignItems = Align.Center;
            sheet.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.1f, 0.09f, 0.08f), new Color(0.05f, 0.05f, 0.055f), true));
            Kit.Radius(sheet, 26);
            Kit.Border(sheet, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.3f));
            sheet.RegisterCallback<ClickEvent>(ev => ev.StopPropagation());
            var grab = new VisualElement { pickingMode = PickingMode.Ignore };
            grab.style.width = 40; grab.style.height = 4; grab.style.backgroundColor = new Color(1, 1, 1, 0.15f);
            Kit.Radius(grab, 2);
            grab.style.marginBottom = 14;
            sheet.Add(grab);
            Label t = Kit.Text(title, 26, Tokens.Ivory, Kit.Serif(), TextAnchor.MiddleCenter);
            sheet.Add(t);
            Label b = Kit.Text(body, 13.5f, Tokens.Ivory2, Kit.Inter(500), TextAnchor.MiddleCenter);
            b.style.whiteSpace = WhiteSpace.Normal; b.style.marginTop = 8; b.style.marginBottom = 18;
            sheet.Add(b);
            foreach (Choice c in choices)
            {
                Choice pick = c;
                VisualElement btn = Kit.Button(c.Label, c.Kind, () => { Dismiss(veil, sheet); pick.Act(); }, 52);
                btn.style.alignSelf = Align.Stretch; btn.style.marginTop = 10;
                sheet.Add(btn);
            }
            veil.Add(sheet);
            Kit.Tap(veil, () => Dismiss(veil, sheet));
            _ui.Layer.Add(veil);
            veil.style.opacity = 0f;
            Tween.Run(180, e => veil.style.opacity = e, Tween.EaseOut);
            Tween.FadeIn(sheet, 240, 0, 40);
        }

        static void Dismiss(VisualElement veil, VisualElement card)
        {
            veil.pickingMode = PickingMode.Ignore;
            Tween.Run(160, e => { veil.style.opacity = 1f - e; card.style.scale = new Scale(new Vector3(1f - 0.04f * e, 1f - 0.04f * e, 1f)); }, Tween.EaseOut,
                0f, () => veil.RemoveFromHierarchy());
        }

        static VisualElement Line(string label, VisualElement value)
        {
            var row = Kit.Row();
            row.style.height = 40; row.style.justifyContent = Justify.SpaceBetween;
            row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
            row.Add(Kit.Text(label, 13, Tokens.TextMuted, Kit.Inter(600)));
            row.Add(value);
            return row;
        }
    }
}
