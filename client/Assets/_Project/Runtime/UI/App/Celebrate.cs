using System;
using System.Collections.Generic;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Rewards should feel like rewards (HANDOFF §8: slow 420 ms, spring, haptic success): a win throws
    /// confetti and punches the title in, the result rows count up, and every level, achievement, finished
    /// quest and streak tier gets its own banner, one after another. Reaching a new stage of the career road
    /// stops the screen for a moment of its own.
    /// </summary>
    public static class Celebrate
    {
        static UiApp _ui;
        static readonly Queue<Action> _banners = new Queue<Action>();
        static bool _showing;
        static readonly System.Random _rng = new System.Random();

        static readonly Color[] Confetti =
        {
            new Color(0.99f, 0.91f, 0.71f), new Color(0.89f, 0.74f, 0.42f), new Color(0.94f, 0.81f, 0.51f),
            new Color(0.96f, 0.93f, 0.87f), new Color(0.34f, 0.83f, 0.64f), new Color(0.55f, 0.70f, 0.98f), new Color(0.89f, 0.40f, 0.37f),
        };

        public static void Init(UiApp ui) { _ui = ui; }

        static float R(float a, float b) { return a + (float)_rng.NextDouble() * (b - a); }

        /// <summary>Paper and gold flakes falling over everything for a couple of seconds.</summary>
        public static void ConfettiBurst(int count = 70, float spread = 1f)
        {
            if (_ui == null) return;
            VisualElement layer = _ui.Layer;
            for (int i = 0; i < count; i++)
            {
                var p = new VisualElement { pickingMode = PickingMode.Ignore };
                bool flake = _rng.NextDouble() < 0.35;
                float w = flake ? R(5, 8) : R(6, 10), h = flake ? w : R(10, 16);
                p.style.position = Position.Absolute;
                p.style.width = w; p.style.height = h;
                p.style.backgroundColor = Confetti[_rng.Next(Confetti.Length)];
                if (flake) Kit.Radius(p, w / 2f);
                float x0 = R(-20, 410), y0 = R(-120, -20), x1 = x0 + R(-80, 80) * spread, y1 = R(650, 900);
                float spin = R(-720, 720), sway = R(10, 30), phase = R(0, 6.28f);
                float dur = R(1800, 2800), delay = R(0, 450);
                p.style.left = x0; p.style.top = y0;
                layer.Add(p);
                Tween.Run(dur, t =>
                {
                    float y = Mathf.Lerp(y0, y1, t * t * 0.6f + t * 0.4f);
                    float x = Mathf.Lerp(x0, x1, t) + Mathf.Sin(phase + t * 9f) * sway;
                    p.style.left = x; p.style.top = y;
                    p.style.rotate = new Rotate(spin * t);
                    p.style.scale = new Scale(new Vector3(Mathf.Abs(Mathf.Cos(phase + t * 7f)) * 0.7f + 0.3f, 1f, 1f));
                    p.style.opacity = t < 0.8f ? 1f : (1f - t) / 0.2f;
                }, Tween.Linear, delay, () => p.RemoveFromHierarchy());
            }
        }

        // ================================================================ the result screen

        /// <summary>A win: the gold title springs in, the rays turn slowly, confetti falls.</summary>
        public static void Win(DesignView v)
        {
            DNode title = v.Find(n => n.HasClass("disp") && n.HasClass("gt"));
            if (title != null) Tween.Pop(v.Node(title.id), 620, 80, 0.5f);
            foreach (VisualElement rays in v.ByClass("rays")) Spin(rays);
            ConfettiBurst();
            Haptics.Play(Haptics.Kind.Success);
        }

        /// <summary>
        /// The winner's victory effect (kiy-cosmetics-handoff §3.7): 1.5–2 s round the title; the loser's screen
        /// shows a 1 s small version of the rival's.
        /// </summary>
        public static void Victory(DesignView v, string id, bool small)
        {
            CatalogEntry e = Catalog.Get(id);
            if (e == null || e.type != "victory_effect" || _ui == null) return;
            VisualElement layer = _ui.Layer;
            float cx = 195, cy = 250;
            DNode title = v != null ? v.Find(n => n.HasClass("disp") && n.HasClass("gt")) : null;
            if (title != null) { cx = title.x + title.w / 2f; cy = title.y + title.h / 2f; }
            float scale = small ? 0.55f : 1f, life = small ? 1000f : 1900f;
            switch (id)
            {
                case "victory_qizil_konfeti":
                    ConfettiBurst(small ? 30 : 120, small ? 0.6f : 1.3f);
                    break;
                case "victory_sua_partlayisi":
                {
                    // rays of light bursting out of the title and turning
                    var rays = new VisualElement { pickingMode = PickingMode.Ignore };
                    float d = 520 * scale;
                    Kit.Abs(rays, cx - d / 2f, cy - d / 2f, d, d);
                    rays.style.backgroundImage = new StyleBackground(Rays());
                    layer.Add(rays);
                    Tween.Run(life, t =>
                    {
                        rays.style.rotate = new Rotate(t * 40f);
                        rays.style.scale = new Scale(Vector3.one * Mathf.Lerp(0.3f, 1.1f, Tween.EaseOut(Mathf.Min(1, t * 2))));
                        rays.style.opacity = t < 0.7f ? 1f : (1f - t) / 0.3f;
                    }, Tween.Linear, 0f, () => rays.RemoveFromHierarchy());
                    break;
                }
                case "victory_defne_taci":
                {
                    // the designer's laurel crown round the word
                    Texture2D tex = Catalog.Art(id);
                    float w = 300 * scale, h = tex != null ? w * tex.height / tex.width : w * 0.47f;
                    VisualElement crown = Kit.Picture(tex, w, h);
                    Kit.Abs(crown, cx - w / 2f, cy - h / 2f);
                    layer.Add(crown);
                    Tween.Pop(crown, 520, 60, 0.5f);
                    Tween.Run(400, t => crown.style.opacity = 1f - t, Tween.Linear, life, () => crown.RemoveFromHierarchy());
                    break;
                }
                case "victory_atesfesanliq":
                {
                    // fireworks: bursts of sparks across the top of the screen
                    Fireworks(layer, new[] { new Color(1f, 0.82f, 0.4f), new Color(0.31f, 0.9f, 1f), new Color(1f, 0.31f, 0.85f), new Color(0.34f, 0.83f, 0.64f), Color.white }, small, scale);
                    break;
                }
                default:
                {
                    // one made in the admin's item studio has only its colour and an id of its own: fireworks in that
                    // colour (lighter and deeper shades of it) instead of nothing
                    Color c = e.Primary;
                    Fireworks(layer, new[] { c, Color.Lerp(c, Color.white, 0.45f), Color.Lerp(c, Color.black, 0.2f), Color.Lerp(c, Color.white, 0.75f) }, small, scale);
                    break;
                }
            }
        }

        /// <summary>Bursts of sparks across the top of the screen, one colour per burst in turn.</summary>
        static void Fireworks(VisualElement layer, Color[] colours, bool small, float scale)
        {
            int bursts = small ? 2 : 5, sparks = small ? 14 : 22;
            for (int b = 0; b < bursts; b++)
            {
                float bx = R(60, 330), by = R(90, 330), delay = b * 280f;
                Color c = colours[b % colours.Length];
                for (int k = 0; k < sparks; k++)
                {
                    var p = new VisualElement { pickingMode = PickingMode.Ignore };
                    float sz = R(3, 6);
                    Kit.Abs(p, bx, by, sz, sz);
                    Kit.Radius(p, sz / 2f);
                    p.style.backgroundColor = c;
                    p.style.opacity = 0;
                    layer.Add(p);
                    float a = k / (float)sparks * Mathf.PI * 2f + R(-0.1f, 0.1f), dist = R(50, 90) * scale;
                    Tween.Run(1100, t =>
                    {
                        float ease = Tween.EaseOut(t);
                        p.style.left = bx + Mathf.Cos(a) * dist * ease;
                        p.style.top = by + Mathf.Sin(a) * dist * ease + t * t * 30f;
                        p.style.opacity = 1f - t;
                    }, Tween.Linear, delay, () => p.RemoveFromHierarchy());
                }
            }
        }

        static Texture2D _rays;

        /// <summary>Soft golden rays from the centre (the design's .rays, stronger).</summary>
        static Texture2D Rays()
        {
            if (_rays != null) return _rays;
            const int n = 128;
            _rays = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x / (n - 1f) - 0.5f, dy = y / (n - 1f) - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float ang = Mathf.Atan2(dy, dx);
                    float ray = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 8f)), 10f);
                    float a = Mathf.Clamp01((ray * 0.8f + 0.25f * (1f - r)) * (1f - r)) * 0.85f;
                    _rays.SetPixel(x, y, new Color(1f, 0.86f, 0.55f, a));
                }
            _rays.Apply();
            return _rays;
        }

        static void Spin(VisualElement e)
        {
            Tween.Run(24000, t => e.style.rotate = new Rotate(t * 360f), Tween.Linear, 0f, () => { if (e.panel != null) Spin(e); }, e);
        }

        /// <summary>
        /// The match report arrived: the result screen's reward rows count up (chalk with the streak multiplier,
        /// the streak itself, XP towards the next level), then the banners follow.
        /// </summary>
        public static void Result(DesignView v, ReportInfo r)
        {
            if (v != null && r.kind == "match")
            {
                // chalk: the whole amount earned, counted up; the multiplier shows next to it while a streak is on
                Label chalk = v.Text("+180");
                if (chalk != null) Tween.Count(chalk, r.chalkBase, r.chalk, 700, 200, "+");
                VisualElement streakRow = v.Around("Kiy ustalığı", "well");
                VisualElement xpRow = v.Around("Klub Pass XP", "well");
                if (streakRow != null)
                {
                    bool on = r.won && r.streak >= 2;
                    streakRow.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                    if (on)
                    {
                        // JsonUtility gives "" for a missing name, never null
                        v.SetText("Kiy ustalığı", !string.IsNullOrEmpty(r.tier) ? Loc.F("{0} · {1} dalbadal", Loc.T(r.tier), r.streak) : Loc.F("Seriya · {0} dalbadal", r.streak));
                        Label m = v.Text("215 / 300");
                        if (m != null)
                        {
                            if (r.mult > 1f) m.text = "×" + r.mult.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                            else
                            {
                                // no bonus yet: show where the first one starts
                                StreakTierDef first = Prog.StreakTiers.Length > 0 ? Prog.StreakTiers[0] : null;
                                m.text = first != null ? Loc.F("{0}-də ×{1}", first.at, first.mult.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)) : "";
                            }
                            m.style.color = r.mult > 1f ? Tokens.Amber : Tokens.TextMuted;
                            m.style.unityTextAlign = TextAnchor.MiddleRight;
                            DNode mn = (DNode)m.userData;
                            if (mn != null) { m.style.left = mn.x - 80f - v.Data(mn.parent).x; m.style.width = mn.w + 86f; }
                        }
                        VisualElement cue = streakRow.Q(className: "d-cue");
                        if (cue != null) cue.style.display = DisplayStyle.None;
                        Tween.FadeIn(streakRow, 300, 350);
                    }
                }
                if (xpRow != null)
                {
                    xpRow.style.display = DisplayStyle.Flex;
                    v.SetText("Klub Pass XP", r.levelTo > r.levelFrom ? Loc.F("XP · yeni səviyyə {0}!", r.levelTo) : Loc.F("XP · səviyyə {0}", r.levelTo));
                    Label xp = v.Text("+60");
                    if (xp != null) Tween.Count(xp, 0, r.xp, 600, 500, "+");
                    Tween.FadeIn(xpRow, 300, 500);
                    if (r.levelTo > r.levelFrom) Tween.Run(900, t => xpRow.style.unityBackgroundImageTintColor = Color.Lerp(new Color(1.6f, 1.4f, 0.9f), Color.white, t), Tween.EaseOut, 1100);
                    Kit.Tap(xpRow, Pages.Road);
                }
            }
            Queue(r);
        }

        // ================================================================ banners

        /// <summary>Everything the report unlocked, as banners in order of importance.</summary>
        public static void Queue(ReportInfo r)
        {
            if (r == null) return;
            if (r.kind == "login" && r.day > 0) _banners.Enqueue(() => LoginWeek(r));
            StreakTierDef reached = null;
            if (r.won) foreach (StreakTierDef t in Prog.StreakTiers) if (t.at == r.streak) reached = t;
            if (reached != null)
                Enqueue(Hot(reached.mult), Loc.T(reached.name) + "!", Loc.F("{0} qələbə dalbadal · qazanc ×{1}", reached.at, reached.mult.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)), 0, reached.gold);
            // the season closed: the league it ended in, and its reward
            if (r.kind == "season" && !string.IsNullOrEmpty(r.label))
                Enqueue(Kit.Gem(6, 40), Loc.T("Mövsüm bitdi!"), r.label + (r.tier == "name_mevsum_ustasi" ? " · " + Loc.T("Mövsüm ustası lövhəsi") : ""), r.chalk, r.gold);
            // a cue got a new mastery level (the engraving on it grows)
            if (!string.IsNullOrEmpty(r.masteryItem) && r.masteryLevel > 0)
            {
                CatalogEntry cue = Catalog.Get(r.masteryItem);
                Enqueue(Kit.Hex(r.masteryLevel.ToString(), 40), Loc.F("Kiy ustalığı: səviyyə {0}", r.masteryLevel), cue != null ? Loc.T(cue.name) : "", 0, 0);
            }
            if (r.kind == "cup" && r.place > 0)
                Enqueue(Kit.Gem(r.place == 1 ? 6 : 2, 40), r.place == 1 ? Loc.T("Kubok sənindir!") : Loc.T("Kubok bitdi"), Pages.CupPlace(r.place), r.chalk, r.gold);
            if (r.levelRewards != null)
                foreach (RewardInfo lv in r.levelRewards)
                {
                    StageDef stage = Prog.StageAt(lv.level);
                    if (stage != null && stage.from == lv.level && lv.level > 1) _banners.Enqueue(() => StageUp(stage, lv));
                    else Enqueue(Kit.Hex(lv.level.ToString(), 40), Loc.F("Səviyyə {0}!", lv.level), Prog.RewardText(lv.chalk, lv.gold, lv.item), 0, 0);
                }
            if (r.unlocked != null)
                foreach (UnlockInfo u in r.unlocked)
                    Enqueue(Kit.Gem(Mathf.Min(u.tier, 6), 36), Loc.F("Nailiyyət: {0}", Loc.T(u.name)), Loc.F(u.text, Screens.Num(u.at)), u.chalk, u.gold);
            if (r.questsDone != null)
                foreach (string q in r.questsDone)
                    Enqueue(Kit.Hex("✓", 40), Loc.T("Tapşırıq tamamlandı"), q + " · " + Loc.T("mükafatı götür"), 0, 0);
            Next();
        }

        static VisualElement Hot(float mult)
        {
            var pill = new VisualElement { pickingMode = PickingMode.Ignore };
            pill.style.width = 46; pill.style.height = 46;
            Kit.Radius(pill, 23);
            pill.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.86f, 0.33f, 0.16f), Tokens.Amber, true));
            Label l = Kit.Text("×" + mult.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), 15, new Color(0.14f, 0.06f, 0.01f), Kit.Inter(800), TextAnchor.MiddleCenter);
            Kit.Abs(l, 0, 0, 46, 46);
            pill.Add(l);
            return pill;
        }

        static void Enqueue(VisualElement icon, string title, string sub, int chalk, int gold)
        {
            _banners.Enqueue(() => Banner(icon, title, sub, chalk, gold));
        }

        static void Next()
        {
            if (_showing || _banners.Count == 0 || _ui == null) return;
            _showing = true;
            _banners.Dequeue()();
        }

        static void Done() { _showing = false; Next(); }

        /// <summary>A card that drops in from the top, stays a moment and lifts away; a tap dismisses it.</summary>
        static void Banner(VisualElement icon, string title, string sub, int chalk, int gold)
        {
            VisualElement card = Kit.Card(true);
            Kit.Abs(card, Tokens.SpaceScreenX, 52, 390 - 2 * Tokens.SpaceScreenX, 76);
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(glow, -30, -50, 160, 170);
            glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.99f, 0.86f, 0.5f, 0.35f)));
            card.Add(glow);
            Kit.Abs(icon, 16, 38 - icon.resolvedStyle.height / 2f);
            icon.style.top = 15;
            card.Add(icon);
            Label t = Kit.Text(title, 16, Tokens.GoldText, Kit.Inter(700));
            Kit.Abs(t, 72, 15, 200, 22);
            card.Add(t);
            Label s = Kit.Text(sub, 12, Tokens.Ivory2, Kit.Inter(500));
            Kit.Abs(s, 72, 41, 240, 18);
            s.style.overflow = Overflow.Hidden;
            card.Add(s);
            if (chalk > 0 || gold > 0)
            {
                VisualElement amount = Kit.Amount(chalk, gold, 14);
                amount.style.position = Position.Absolute; amount.style.right = 16; amount.style.top = 18;
                card.Add(amount);
                Tween.Pop(amount, 420, 260);
            }
            _ui.Layer.Add(card);
            Haptics.Play(Haptics.Kind.Success);
            bool leaving = false;
            Action leave = () =>
            {
                if (leaving) return;
                leaving = true;
                Tween.Run(Tokens.MotionBase, k => { card.style.translate = new Translate(0, -110 * k); card.style.opacity = 1f - k; }, Tween.EaseOut, 0f,
                    () => { card.RemoveFromHierarchy(); Done(); }, card);
            };
            Kit.Tap(card, leave);
            Tween.Run(Tokens.MotionSlow, k => { card.style.translate = new Translate(0, -110 * (1f - k)); card.style.opacity = Mathf.Clamp01(k * 1.5f); }, Tween.Spring, 0f,
                () => Tween.Run(2300, _ => { }, Tween.Linear, 0f, leave, card), card);
        }

        // ================================================================ the daily login bonus

        /// <summary>The week of login rewards: past days ticked, today's lit and paid, the rest waiting; day 7 is gold.</summary>
        static void LoginWeek(ReportInfo r)
        {
            var veil = new VisualElement();
            veil.style.position = Position.Absolute;
            veil.style.left = 0; veil.style.top = 0; veil.style.right = 0; veil.style.bottom = 0;
            veil.style.backgroundColor = new Color(0.02f, 0.02f, 0.025f, 0.82f);
            veil.pickingMode = PickingMode.Position;
            VisualElement card = Kit.Card(true);
            Kit.Abs(card, 20, 210, 350, 340);
            veil.Add(card);
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(glow, 25, -120, 300, 300);
            glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.99f, 0.86f, 0.5f, 0.35f)));
            card.Add(glow);
            Label cap = Kit.Caps("◆  " + Loc.T("Gündəlik bonus"), Tokens.GoldText, 11);
            Kit.Abs(cap, 22, 22);
            card.Add(cap);
            Label title = Kit.Text(Loc.F("Gün {0}", r.day), 34, Tokens.Ivory, Kit.Serif());
            Kit.Abs(title, 22, 40);
            card.Add(title);
            Label sub = Kit.Text(r.streak > 1 ? Loc.F("{0} gün dalbadal gəlirsən", r.streak) : Loc.T("Hər gün gəl, mükafat böyüsün"), 13, Tokens.TextMuted, Kit.Inter(500));
            Kit.Abs(sub, 22, 88);
            card.Add(sub);
            LoginDayDef[] days = Prog.LoginDays;
            float w = 40f, gap = (350f - 44f - w * 7f) / 6f;
            for (int i = 0; i < days.Length && i < 7; i++)
            {
                LoginDayDef d = days[i];
                bool past = d.day < r.day, today = d.day == r.day, big = d.day == 7;
                var cell = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(cell, 22 + i * (w + gap), 126, w, 92);
                Kit.Radius(cell, 10);
                cell.style.backgroundColor = today ? new Color(0.89f, 0.74f, 0.42f, 0.18f) : Tokens.Surface2;
                Kit.Border(cell, today ? 1.5f : 1f, today ? Tokens.Gold : big ? new Color(0.89f, 0.74f, 0.42f, 0.4f) : Tokens.Hairline2);
                Label dn = Kit.Text(d.day.ToString(), 11, today ? Tokens.GoldText : Tokens.TextMuted, Kit.Inter(700), TextAnchor.MiddleCenter);
                Kit.Abs(dn, 0, 6, w, 14);
                cell.Add(dn);
                VisualElement icon = Kit.Icon(d.gold > 0 ? "coin" : "chalk", d.gold > 0 ? 20 : 17);
                Kit.Abs(icon, (w - (d.gold > 0 ? 20 : 17)) / 2f, 30);
                cell.Add(icon);
                Label amt = Kit.Text(Screens.Num(d.gold > 0 ? d.gold : d.chalk), 11, Tokens.Ivory, Kit.Inter(700), TextAnchor.MiddleCenter);
                Kit.Abs(amt, 0, 58, w, 14);
                cell.Add(amt);
                if (past)
                {
                    cell.style.opacity = 0.55f;
                    Label ok = Kit.Text("✓", 10, Tokens.Ink, Kit.Inter(800), TextAnchor.MiddleCenter);
                    Kit.Abs(ok, w / 2f - 8, 74, 16, 14);
                    Kit.Radius(ok, 7);
                    ok.style.backgroundColor = Tokens.Emerald;
                    cell.Add(ok);
                }
                card.Add(cell);
                if (today) Tween.Pop(cell, 620, 300 + i * 40, 0.6f);
                else Tween.FadeIn(cell, 220, 120 + i * 40, 8);
            }
            var got = Kit.Row();
            Kit.Abs(got, 22, 236);
            got.Add(Kit.Text(Loc.T("Bu gün"), 14, Tokens.Ivory2, Kit.Inter(600)));
            got.Add(Kit.Gap(10));
            VisualElement amount = Kit.Amount(r.chalk, r.gold, 16);
            got.Add(amount);
            card.Add(got);
            Tween.Pop(amount, 520, 700);
            VisualElement go = Kit.Button(Loc.T("Götür"), "gold", null);
            Kit.Abs(go, 22, 270, 306);
            card.Add(go);
            Kit.Tap(go, () => Tween.Run(Tokens.MotionBase, t => { veil.style.opacity = 1f - t; card.style.translate = new Translate(0, 30 * t); }, Tween.EaseOut, 0f, () => { veil.RemoveFromHierarchy(); Done(); }));
            _ui.Layer.Add(veil);
            Tween.FadeIn(veil, 260, 0, 0);
            Tween.Pop(card, 520, 60, 0.85f);
            Haptics.Play(Haptics.Kind.Success);
            if (r.day == 7) ConfettiBurst(90);
        }

        // ================================================================ a new stage of the road

        /// <summary>A new stage (Klub oyunçusu, Peşəkar, Ekspert, Elit, Əfsanə): the screen dims, the gem rises, the name lands.</summary>
        static void StageUp(StageDef stage, RewardInfo reward)
        {
            var veil = new VisualElement();
            veil.style.position = Position.Absolute;
            veil.style.left = 0; veil.style.top = 0; veil.style.right = 0; veil.style.bottom = 0;
            veil.style.backgroundColor = new Color(0.02f, 0.02f, 0.025f, 0.9f);
            var glow = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(glow, -105, 90, 600, 600);
            glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.99f, 0.82f, 0.42f, 0.55f)));
            veil.Add(glow);
            VisualElement hex = Kit.Hex(reward.level.ToString(), 120);
            Kit.Abs(hex, 135, 250);
            veil.Add(hex);
            Label cap = Kit.Caps("◆  " + Loc.T("Yeni mərhələ") + "  ◆", Tokens.GoldText, 12);
            cap.style.unityTextAlign = TextAnchor.MiddleCenter;
            Kit.Abs(cap, 0, 420, 390, 20);
            veil.Add(cap);
            Label name = Kit.Text(Loc.T(stage.name), 46, Tokens.GoldHi, Kit.Serif(true), TextAnchor.MiddleCenter);
            Kit.Abs(name, 0, 446, 390, 64);
            veil.Add(name);
            Label rw = Kit.Text(Prog.RewardText(reward.chalk, reward.gold, reward.item), 15, Tokens.Ivory2, Kit.Inter(600), TextAnchor.MiddleCenter);
            Kit.Abs(rw, 0, 516, 390, 22);
            veil.Add(rw);
            CatalogEntry item = reward.item != null ? Catalog.Get(reward.item) : null;
            if (item != null)
            {
                VisualElement art = Kit.Picture(Catalog.Art(item.id), item.slot == "cue" ? 300 : 120, item.slot == "cue" ? 26 : 90);
                Kit.Abs(art, item.slot == "cue" ? 45 : 135, 552);
                veil.Add(art);
                Tween.FadeIn(art, 500, 900, 20);
            }
            VisualElement go = Kit.Button(Loc.T("Davam et"), "gold", null);
            Kit.Abs(go, 60, 690, 270);
            veil.Add(go);
            Kit.Tap(go, () => Tween.Run(Tokens.MotionBase, t => veil.style.opacity = 1f - t, Tween.EaseOut, 0f, () => { veil.RemoveFromHierarchy(); Done(); }));
            _ui.Layer.Add(veil);
            veil.pickingMode = PickingMode.Position;

            Tween.FadeIn(veil, 300, 0, 0);
            Tween.Run(900, t => { glow.style.scale = new Scale(new Vector3(0.4f + 0.6f * t, 0.4f + 0.6f * t, 1f)); }, Tween.EaseOut);
            Tween.Pop(hex, 700, 150, 0.3f);
            Tween.FadeIn(cap, 300, 500);
            Tween.Pop(name, 620, 650, 0.7f);
            Tween.FadeIn(rw, 300, 900);
            Tween.FadeIn(go, 300, 1200);
            Haptics.Play(Haptics.Kind.Success);
            ConfettiBurst(110, 1.4f);
        }
    }
}
