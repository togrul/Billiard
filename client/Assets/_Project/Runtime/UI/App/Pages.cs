using System;
using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// Pages the design kit does not draw, built in its style (Kit): the career road, achievements, daily quests
    /// with the win-streak ladder, and the quick cup. Each one refreshes itself when new progress arrives.
    /// </summary>
    public static class Pages
    {
        static UiApp _ui;
        static Action<Msg> _send;
        static Func<double> _now;

        public static void Init(UiApp ui, Action<Msg> send, Func<double> now) { _ui = ui; _send = send; _now = now; }

        /// <summary>Azerbaijani ordinal ("10-cu", "40-cı", "3-cü"): the suffix follows the vowel of the number's last word.</summary>
        public static string Ordinal(int n)
        {
            int d = n % 10, t = n % 100;
            string suffix = d != 0 ? (d == 3 || d == 4 ? "cü" : d == 6 ? "cı" : d == 9 ? "cu" : "ci")
                : t == 10 || t == 30 ? "cu" : t == 40 || t == 60 || t == 90 ? "cı" : t == 0 ? "cü" : "ci";
            return Loc.F("{0}-" + suffix, n);
        }

        /// <summary>"3-cü yer": a place, as one phrase so each language can word it its own way.</summary>
        public static string Place(int n) { return Loc.F(OrdinalKey(n) + " yer", n); }

        /// <summary>A cup place: those out in the same round share it ("5–8-ci yer", "33–64-cü yer").</summary>
        public static string CupPlace(int place) { return place <= 2 ? Place(place) : PlaceRange(place, 2 * (place - 1)); }

        static string OrdinalKey(int n)
        {
            int d = n % 10, t = n % 100;
            string suffix = d != 0 ? (d == 3 || d == 4 ? "cü" : d == 6 ? "cı" : d == 9 ? "cu" : "ci")
                : t == 10 || t == 30 ? "cu" : t == 40 || t == 60 || t == 90 ? "cı" : t == 0 ? "cü" : "ci";
            return "{0}-" + suffix;
        }

        /// <summary>Rebuilds the page's content whenever progress changes, while the page is open.</summary>
        static void Live(VisualElement page, Action fill)
        {
            Action changed = () => { if (page.panel != null) fill(); };
            Prog.Changed += changed;
            page.RegisterCallback<DetachFromPanelEvent>(_ => Prog.Changed -= changed);
            fill();
        }

        // ================================================================ career road

        /// <summary>The career road is a map now (MapPage).</summary>
        public static void Road() { MapPage.Open(); }

        /// <summary>A soft glow that breathes while it is on screen.</summary>
        static void Pulse(VisualElement e)
        {
            Tween.Run(1400, t =>
            {
                float k = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f);
                e.style.opacity = 0.45f + 0.55f * k;
                float sc = 0.9f + 0.15f * k;
                e.style.scale = new Scale(new Vector3(sc, sc, 1f));
            }, Tween.Linear, 0f, () => { if (e.panel != null) Pulse(e); }, e);
        }

        // ================================================================ achievements

        public static void Achievements()
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Nailiyyətlər"), Loc.T("Nailiyyət"), Loc.T("divarı"), () => _ui.Pop(), out body);
            Live(page, () =>
            {
                body.Clear();
                int got = Prog.UnlockedTiers(), all = Mathf.Max(1, Prog.TotalTiers());
                VisualElement head = Kit.Card(true);
                head.style.height = 104; head.style.marginTop = 4;
                Label count = Kit.Text(got.ToString(), 40, Tokens.Ivory, Kit.Serif());
                Kit.Abs(count, 20, 18);
                head.Add(count);
                Tween.Count(count, 0, got, 600, 100);
                Label of = Kit.Text("/ " + all, 16, Tokens.TextMuted, Kit.Inter(600));
                Kit.Abs(of, 20 + 22 * got.ToString().Length + 12, 40);
                head.Add(of);
                Label cap = Kit.Caps(Loc.T("Açılmış pillələr"), Tokens.GoldText, 10);
                Kit.Abs(cap, 150, 26);
                head.Add(cap);
                VisualElement bar = Kit.Bar(0f, 6f);
                Kit.Abs(bar, 150, 50, 160);
                head.Add(bar);
                Tween.Run(Tokens.MotionSlow, t => Kit.SetBar(bar, t * got / all), Tween.EaseOut, 150f, null, bar);
                Label pct = Kit.Text(Mathf.RoundToInt(100f * got / all) + "%", 12, Tokens.Ivory2, Kit.Inter(600));
                Kit.Abs(pct, 150, 64);
                head.Add(pct);
                body.Add(head);

                int i = 0;
                foreach (AchInfo a in Prog.State.achievements) body.Add(AchievementCard(a, i++));
            });
            _ui.Push(page);
        }

        static VisualElement AchievementCard(AchInfo a, int index)
        {
            bool complete = a.tier >= a.tiers;
            VisualElement card = Kit.Card(complete);
            card.style.height = 92; card.style.marginTop = 12;
            VisualElement medal = a.tier > 0 ? Kit.Gem(Mathf.Min(a.tier - 1 + (a.tiers <= 3 ? 1 : 0), 6), 44) : Kit.Hex("", 44, false);
            Kit.Abs(medal, 16, 20);
            card.Add(medal);
            Label name = Kit.Text(Loc.T(a.name), 16, Tokens.Ivory, Kit.Inter(700));
            Kit.Abs(name, 74, 16);
            card.Add(name);
            Label text = Kit.Text(Loc.F(a.text, Screens.Num(a.next)), 12, Tokens.TextMuted, Kit.Inter(500));
            Kit.Abs(text, 74, 38);
            card.Add(text);
            VisualElement bar = Kit.Bar(complete ? 1f : a.value / (float)Mathf.Max(1, a.next), 5f, complete);
            Kit.Abs(bar, 74, 64, 190);
            card.Add(bar);
            Label num = Kit.Text(complete ? Loc.T("Tamam") : Screens.Num(Mathf.Min(a.value, a.next)) + " / " + Screens.Num(a.next), 11, complete ? Tokens.Emerald : Tokens.Ivory2, Kit.Inter(700), TextAnchor.MiddleRight);
            Kit.Abs(num, 200, 18, 130);
            card.Add(num);
            // one pip per tier
            var pips = Kit.Row();
            Kit.Abs(pips, 274, 60);
            for (int t = 0; t < a.tiers; t++)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.style.width = 7; pip.style.height = 7; pip.style.marginLeft = 4;
                pip.style.rotate = new Rotate(45);
                pip.style.backgroundColor = t < a.tier ? Tokens.Gold : new Color(1f, 1f, 1f, 0.12f);
                pips.Add(pip);
            }
            card.Add(pips);
            Tween.FadeIn(card, 220, 40 * index);
            return card;
        }

        // ================================================================ quests and the streak ladder

        public static void Quests()
        {
            ScrollView body;
            VisualElement page = Kit.Page(Loc.T("Hər gün yenilənir"), Loc.T("Gündəlik"), Loc.T("tapşırıqlar"), () => _ui.Pop(), out body);
            Live(page, () =>
            {
                body.Clear();
                body.Add(StreakCard());
                var head = Kit.Row();
                head.style.marginTop = 26; head.style.marginBottom = 4;
                head.style.justifyContent = Justify.SpaceBetween;
                head.Add(Kit.Caps("◆  " + Loc.T("Bu günün tapşırıqları"), Tokens.GoldText));
                Label timer = Kit.Text("", 12, Tokens.TextMuted, Kit.Inter(600), TextAnchor.MiddleRight);
                head.Add(timer);
                body.Add(head);
                head.schedule.Execute(() => timer.text = Loc.F("Yenilənmə {0}", Prog.Clock(Prog.Left(Prog.State.questSeconds, _now())))).Every(500);
                int i = 0;
                foreach (QuestInfo q in Prog.State.quests) body.Add(QuestCard(q, i++));
            });
            _ui.Push(page);
        }

        static VisualElement QuestCard(QuestInfo q, int index)
        {
            bool ready = q.Done && !q.claimed;
            VisualElement card = Kit.Card(ready);
            card.style.height = 104; card.style.marginTop = 12;
            string[] stars = { "◆", "◆◆", "◆◆◆" };
            // a LiveOps event's quest carries the event's name instead of the difficulty stars
            Label tier = string.IsNullOrEmpty(q.ev) ? Kit.Text(stars[Mathf.Clamp(index, 0, 2)], 10, Tokens.Gold, Kit.Inter(700))
                : Kit.Text("◆ " + LiveEvents.Name(q.ev).ToUpperInvariant(), 10, Tokens.Gold, Kit.Inter(700));
            Kit.Abs(tier, 18, 16);
            card.Add(tier);
            Label text = Kit.Text(Loc.F(q.text, q.target), 16, q.claimed ? Tokens.TextMuted : Tokens.Ivory, Kit.Inter(700));
            Kit.Abs(text, 18, 32);
            card.Add(text);
            VisualElement bar = Kit.Bar(q.progress / (float)Mathf.Max(1, q.target), 5f, q.Done);
            Kit.Abs(bar, 18, 66, 170);
            card.Add(bar);
            Label prog = Kit.Text(Mathf.Min(q.progress, q.target) + " / " + q.target, 11, Tokens.Ivory2, Kit.Inter(700));
            Kit.Abs(prog, 196, 59);
            card.Add(prog);
            var reward = Kit.Row();
            reward.Add(Kit.Amount(q.chalk, 0, 13));
            reward.Add(Kit.Gap(8));
            reward.Add(Kit.Text("+" + q.xp + " XP", 12, Tokens.Emerald, Kit.Inter(700)));
            Kit.Abs(reward, 18, 80);
            card.Add(reward);
            if (ready)
            {
                VisualElement claim = Kit.Button(Loc.T("Al"), "gold", () => _send(new Msg { t = "quest_claim", code = q.idx.ToString() }), 40);
                Kit.Abs(claim, 246, 32, 86);
                card.Add(claim);
                Pulse(claim);
            }
            else if (q.claimed)
            {
                Label done = Kit.Caps("✓ " + Loc.T("Alındı"), Tokens.Emerald, 10);
                Kit.Abs(done, 250, 44);
                card.Add(done);
                card.style.opacity = 0.7f;
            }
            Tween.FadeIn(card, 220, 60 * index);
            return card;
        }

        /// <summary>The streak: current wins in a row, the multiplier now, and the ladder of tiers ahead.</summary>
        public static VisualElement StreakCard()
        {
            ProgressInfo s = Prog.State;
            StreakTierDef[] tiers = Prog.StreakTiers;
            VisualElement card = Kit.Card(s.streak >= 3);
            card.style.height = 176; card.style.marginTop = 4;
            Label cap = Kit.Caps("◆  " + Loc.T("Qələbə seriyası"), Tokens.GoldText, 10);
            Kit.Abs(cap, 18, 16);
            card.Add(cap);
            Label num = Kit.Text(s.streak.ToString(), 44, Tokens.Ivory, Kit.Serif());
            Kit.Abs(num, 18, 34);
            card.Add(num);
            Label dal = Kit.Text(Loc.T("dalbadal"), 13, Tokens.TextMuted, Kit.Inter(600));
            Kit.Abs(dal, 22 + 26 * s.streak.ToString().Length, 60);
            card.Add(dal);
            // the multiplier, glowing when it is on
            var pill = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(pill, 234, 38, 98, 40);
            Kit.Radius(pill, 20);
            pill.style.backgroundImage = new StyleBackground(Kit.Gradient(s.mult > 1f ? new Color(0.86f, 0.33f, 0.16f) : Tokens.Surface3, s.mult > 1f ? Tokens.Amber : Tokens.Surface2));
            Label mult = Kit.Text("×" + s.mult.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), 19, s.mult > 1f ? new Color(0.14f, 0.06f, 0.01f) : Tokens.TextMuted, Kit.Inter(800), TextAnchor.MiddleCenter);
            Kit.Abs(mult, 0, 0, 98, 40);
            pill.Add(mult);
            card.Add(pill);
            if (s.mult > 1f) Pulse(pill);
            string tierLine = !string.IsNullOrEmpty(s.tier) ? Loc.T(s.tier) : Loc.T("Seriya hələ başlamayıb");
            if (s.nextTierAt > 0) tierLine += " · " + Loc.F("{0} qələbədə ×{1}", s.nextTierAt, s.nextMult.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            Label line = Kit.Text(tierLine, 12, Tokens.Ivory2, Kit.Inter(600));
            Kit.Abs(line, 18, 90);
            card.Add(line);

            // ladder: one step per tier, lit up to the current streak
            float x0 = 30, x1 = 320, y = 134;
            var rail = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(rail, x0, y - 1.5f, x1 - x0, 3);
            rail.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f);
            card.Add(rail);
            int maxAt = tiers.Length > 0 ? tiers[tiers.Length - 1].at : 20;
            var lit = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(lit, x0, y - 1.5f, 0, 3);
            lit.style.backgroundImage = new StyleBackground(Kit.Gradient(Tokens.GoldLo, Tokens.GoldHi));
            card.Add(lit);
            float litTo = (x1 - x0) * Mathf.Clamp01(s.streak / (float)maxAt);
            Tween.Run(Tokens.MotionSlow, t => lit.style.width = litTo * t, Tween.EaseOut, 200f, null, lit);
            foreach (StreakTierDef t in tiers)
            {
                float x = x0 + (x1 - x0) * t.at / maxAt;
                bool on = s.streak >= t.at;
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(dot, x - 9, y - 9, 18, 18);
                dot.style.rotate = new Rotate(45);
                Kit.Radius(dot, 3);
                dot.style.backgroundColor = on ? Tokens.Gold : Tokens.Surface3;
                Kit.Border(dot, 1.5f, on ? Tokens.GoldHi : new Color(1f, 1f, 1f, 0.15f));
                card.Add(dot);
                Label at = Kit.Text(t.at.ToString(), 10, on ? Tokens.Ivory : Tokens.TextMuted, Kit.Inter(700), TextAnchor.MiddleCenter);
                Kit.Abs(at, x - 15, y - 24, 30, 12);
                card.Add(at);
                Label m = Kit.Text("×" + t.mult.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), 10, on ? Tokens.GoldText : Tokens.TextMuted2, Kit.Inter(700), TextAnchor.MiddleCenter);
                Kit.Abs(m, x - 20, y + 12, 40, 12);
                card.Add(m);
                if (t.gold > 0)
                {
                    VisualElement g = Kit.Amount(0, t.gold, 9, on ? Tokens.Ivory2 : Tokens.TextMuted2);
                    Kit.Abs(g, x - 16, y + 25);
                    card.Add(g);
                }
            }
            Tween.FadeIn(card);
            return card;
        }

        // ================================================================ quick cup

        public static void Cup()
        {
            if (_ui.TopPage != null && _ui.TopPage.name == "cup") return;
            ScrollView body;
            VisualElement page = Prog.CupDaily
                ? Kit.Page(Loc.F("Pley-off · {0} nəfər", Prog.CupSize), Loc.T("Günün"), Loc.T("kuboku"), () => _ui.Pop(), out body)
                : Kit.Page(Loc.T("Pley-off · 8 nəfər"), Loc.T("Sürətli"), Loc.T("kubok"), () => _ui.Pop(), out body);
            page.name = "cup";
            Live(page, () =>
            {
                body.Clear();
                try { BuildCup(body); }
                catch (Exception e) { Debug.LogError("[KIY] cup page failed at '" + _cupStep + "': " + e); }
            });
            _ui.Push(page);
        }

        /// <summary>The round's name, counted from the final backwards: final, semi-final, quarter-final, 1/8, 1/16, 1/32.</summary>
        public static string RoundName(int round, int size = 8)
        {
            int rounds = Mathf.RoundToInt(Mathf.Log(Mathf.Max(2, size), 2));
            int fromFinal = rounds - Mathf.Max(1, round);
            if (fromFinal <= 0) return Loc.T("Final");
            if (fromFinal == 1) return Loc.T("Yarımfinal");
            if (fromFinal == 2) return Loc.T("Çeyrək final");
            return Loc.F("1/{0} final", 1 << fromFinal);
        }

        static string _cupStep = "";

        static void BuildCup(ScrollView body)
        {
            _cupStep = "start";
            string[] names = Prog.CupNames ?? new string[0];
            int[] places = Prog.CupPlaces ?? new int[0];
            int size = Prog.CupSize;

            _cupStep = "place card";
            if (Prog.CupPlace > 0) body.Add(CupPlaceCard(Prog.CupPlace));
            _cupStep = "after place card";

            if (Prog.CupRound == 0 && Prog.CupPlace == 0)
            {
                // gathering players
                VisualElement card = Kit.Card(true);
                card.style.height = 236; card.style.marginTop = 4;
                Label t = Kit.Text(Loc.T("Oyunçular toplanır"), 22, Tokens.Ivory, Kit.Serif());
                Kit.Abs(t, 20, 18);
                card.Add(t);
                Label n = Kit.Text(names.Length + " / " + size, 15, Tokens.Emerald, Kit.Inter(700), TextAnchor.MiddleRight);
                Kit.Abs(n, 220, 24, 112);
                card.Add(n);
                for (int i = 0; i < size; i++)
                {
                    float x = 20 + (i % 4) * 80, y = 66 + (i / 4) * 74;
                    if (i < names.Length)
                    {
                        VisualElement av = Kit.Avatar(names[i], 44, Kit.ColorFor(names[i]), names[i] == Me.Name);
                        Kit.Abs(av, x + 8, y);
                        card.Add(av);
                        Label nm = Kit.Text(names[i], 11, Tokens.Ivory2, Kit.Inter(600), TextAnchor.MiddleCenter);
                        Kit.Abs(nm, x - 10, y + 48, 80, 14);
                        card.Add(nm);
                        if (i == names.Length - 1) Tween.Pop(av);
                    }
                    else
                    {
                        var empty = new VisualElement { pickingMode = PickingMode.Ignore };
                        Kit.Abs(empty, x + 8, y, 44, 44);
                        Kit.Radius(empty, 22);
                        Kit.Border(empty, 1.5f, new Color(1f, 1f, 1f, 0.12f));
                        card.Add(empty);
                    }
                }
                Label wait = Kit.Text("", 12, Tokens.TextMuted, Kit.Inter(500));
                Kit.Abs(wait, 20, 210);
                card.Add(wait);
                int fill = Prog.Tournaments.quickCup != null ? Prog.Tournaments.quickCup.fillSeconds : 25;
                wait.schedule.Execute(() =>
                {
                    int left = Mathf.Max(0, fill - (int)(_now() - Prog.CupJoinedAt));
                    wait.text = left > 0 ? Loc.F("{0} san sonra boş yerlərə məşq rəqibləri gəlir", left) : Loc.T("Kubok başlayır…");
                }).Every(250);
                body.Add(card);
                VisualElement leave = Kit.Button(Loc.T("Kubokdan çıx"), "line", () => { _send(new Msg { t = "cup_leave" }); Prog.CupNames = null; _ui.Pop(); });
                leave.style.marginTop = 16;
                body.Add(leave);
                body.Add(CupPrizes(Prog.Tournaments.quickCup != null ? Prog.Tournaments.quickCup.prizes : null));
                return;
            }

            // the bracket: quarter-finals, semi-finals, final, champion
            Label status = Kit.Caps("◆  " + (Prog.CupPlace > 0 ? Loc.T("Kubok cədvəli") : RoundName(Prog.CupRound, size)), Tokens.GoldText);
            status.style.marginTop = 10;
            body.Add(status);
            if (size > 8)
            {
                // a big cup: the whole field at a glance, who is still in, who is out
                _cupStep = "field";
                body.Add(Field(names, places));
                body.Add(CupPrizes(Prog.Tournaments.dailyCup != null ? Prog.Tournaments.dailyCup.prizes : null));
                return;
            }
            var rounds = new List<List<int>>();
            var first = new List<int>();
            for (int i = 0; i < names.Length; i++) first.Add(i);
            rounds.Add(first);
            int[] outPlace = { 5, 3, 2 };
            for (int r = 0; r < 3; r++)
            {
                var winners = new List<int>();
                List<int> cur = rounds[r];
                for (int i = 0; i + 1 < cur.Count; i += 2)
                {
                    int a = cur[i], b = cur[i + 1];
                    if (a < 0 || b < 0) { winners.Add(-1); continue; }   // the pair itself is not known yet
                    int pa = a < places.Length ? places[a] : 0, pb = b < places.Length ? places[b] : 0;
                    if (pa == outPlace[r]) winners.Add(b);
                    else if (pb == outPlace[r]) winners.Add(a);
                    else winners.Add(-1);   // not decided yet
                }
                rounds.Add(winners);
            }
            _cupStep = "bracket";
            var bracket = new VisualElement { pickingMode = PickingMode.Ignore };
            bracket.style.height = 8 * 46 + 20; bracket.style.marginTop = 14;
            var lines = new BracketLines { pickingMode = PickingMode.Ignore };
            Kit.Abs(lines, 0, 0, 350, 8 * 46 + 20);
            bracket.Add(lines);
            float[] colX = { 0, 120, 240 };
            for (int r = 0; r < 3; r++)
            {
                List<int> col = rounds[r];
                float step = 46f * (1 << r);
                for (int i = 0; i < col.Count; i++)
                {
                    float y = step * i + step / 2f - 18f;
                    int who = col[i];
                    VisualElement slot = BracketSlot(who >= 0 && who < names.Length ? names[who] : null,
                        who >= 0 && who < places.Length && places[who] > 0 && places[who] == outPlace[r]);
                    Kit.Abs(slot, colX[r], y, 108, 36);
                    bracket.Add(slot);
                    lines.Slots.Add(new Rect(colX[r], y, 108, 36));
                    Tween.FadeIn(slot, 220, 30 * (r * 8 + i));
                }
            }
            body.Add(bracket);
            _cupStep = "champion";
            int champ = rounds[3].Count > 0 ? rounds[3][0] : -1;
            if (champ >= 0)
            {
                VisualElement won = Kit.Card(true);
                won.style.height = 64; won.style.marginTop = 8;
                VisualElement trophy = Kit.Gem(6, 30, false);
                Kit.Abs(trophy, 18, 14);
                won.Add(trophy);
                Label wn = Kit.Text(Loc.F("Qalib: {0}", names[champ]), 17, Tokens.GoldText, Kit.Serif(true));
                Kit.Abs(wn, 62, 20);
                won.Add(wn);
                body.Add(won);
                Tween.Pop(won);
            }
            _cupStep = "prizes";
            body.Add(CupPrizes(Prog.Tournaments.quickCup != null ? Prog.Tournaments.quickCup.prizes : null));
        }

        static VisualElement BracketSlot(string name, bool lost)
        {
            var slot = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Radius(slot, 10);
            bool me = name != null && name == Me.Name;
            slot.style.backgroundColor = me ? new Color(0.89f, 0.74f, 0.42f, 0.14f) : Tokens.Surface2;
            Kit.Border(slot, 1f, me ? new Color(0.89f, 0.74f, 0.42f, 0.6f) : Tokens.Hairline2);
            if (name == null)
            {
                Label q = Kit.Text("—", 13, Tokens.TextMuted2, Kit.Inter(600), TextAnchor.MiddleCenter);
                Kit.Abs(q, 0, 0, 108, 36);
                slot.Add(q);
                return slot;
            }
            VisualElement av = Kit.Avatar(name, 24, Kit.ColorFor(name), me);
            Kit.Abs(av, 6, 6);
            slot.Add(av);
            Label n = Kit.Text(name, 12, me ? Tokens.GoldText : Tokens.Ivory, Kit.Inter(me ? 700 : 600));
            Kit.Abs(n, 36, 10, 68, 16);
            n.style.overflow = Overflow.Hidden;
            slot.Add(n);
            if (lost) slot.style.opacity = 0.38f;
            return slot;
        }

        /// <summary>A big cup's field: every player as a small pill, those still in bright, those out dimmed with their place.</summary>
        static VisualElement Field(string[] names, int[] places)
        {
            int alive = 0;
            for (int i = 0; i < names.Length; i++) if (i >= places.Length || places[i] == 0) alive++;
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            Label count = Kit.Text(Loc.F("{0} oyunçu qalıb", alive), 15, Tokens.Ivory, Kit.Inter(700));
            count.style.marginTop = 8; count.style.marginBottom = 12;
            box.Add(count);
            var grid = new VisualElement { pickingMode = PickingMode.Ignore };
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap;
            for (int i = 0; i < names.Length; i++)
            {
                bool outd = i < places.Length && places[i] > 0, me = names[i] == Me.Name;
                var pill = new VisualElement { pickingMode = PickingMode.Ignore };
                pill.style.width = 83; pill.style.height = 30; pill.style.marginRight = (i % 4 == 3) ? 0 : 5; pill.style.marginBottom = 6;
                pill.style.flexDirection = FlexDirection.Row; pill.style.alignItems = Align.Center;
                Kit.Radius(pill, 15);
                pill.style.backgroundColor = me ? new Color(0.89f, 0.74f, 0.42f, 0.16f) : Tokens.Surface2;
                Kit.Border(pill, 1, me ? new Color(0.89f, 0.74f, 0.42f, 0.6f) : Tokens.Hairline2);
                VisualElement av = Kit.Avatar(names[i], 22, Kit.ColorFor(names[i]), me);
                av.style.marginLeft = 4;
                pill.Add(av);
                Label n = Kit.Text(names[i], 10, me ? Tokens.GoldText : Tokens.Ivory2, Kit.Inter(600));
                n.style.marginLeft = 5; n.style.width = 48; n.style.overflow = Overflow.Hidden;
                pill.Add(n);
                if (outd) pill.style.opacity = 0.32f;
                grid.Add(pill);
            }
            box.Add(grid);
            return box;
        }

        static string PlaceRange(int from, int to)
        {
            return from == to ? Pages.Place(from) : Loc.F(OrdinalKey(to) + " yer", from + "–" + to);
        }

        static VisualElement CupPrizes(PrizeDef[] prizes)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.marginTop = 22;
            box.Add(Kit.Caps("◆  " + Loc.T("Mükafatlar"), Tokens.GoldText));
            if (prizes == null) return box;
            for (int k = 0; k < prizes.Length; k++)
            {
                PrizeDef p = prizes[k];
                int to = k + 1 < prizes.Length ? prizes[k + 1].place - 1 : (Prog.CupSize > 8 ? Prog.CupSize : 8);
                var row = Kit.Row();
                row.style.height = 36;
                row.style.borderBottomWidth = 1; row.style.borderBottomColor = Tokens.Hairline;
                Label pl = Kit.Text(PlaceRange(p.place, to), 14, p.place == 1 ? Tokens.GoldText : Tokens.Ivory2, Kit.Inter(600));
                pl.style.width = 140;
                row.Add(pl);
                row.Add(Kit.Amount(p.chalk, p.gold, 13));
                if (p.trophy) { row.Add(Kit.Gap(10)); row.Add(Kit.Text("+ " + Loc.T("kubok"), 13, Tokens.GoldText, Kit.Inter(600))); }
                box.Add(row);
            }
            return box;
        }

        static VisualElement CupPlaceCard(int place)
        {
            VisualElement card = Kit.Card(place <= 2);
            card.style.height = 150; card.style.marginTop = 4;
            var rays = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(rays, 175 - 120, -40, 240, 240);
            rays.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.99f, 0.85f, 0.45f, place == 1 ? 0.5f : 0.22f)));
            card.Add(rays);
            Pulse(rays);
            VisualElement gem = Kit.Gem(place == 1 ? 6 : place == 2 ? 2 : place <= 4 ? 1 : 0, 50, false);
            Kit.Abs(gem, 20, 30);
            card.Add(gem);
            // out in a round shares the place with everyone out in it: 3–4, 5–8, 9–16 …
            Label t = Kit.Text(place == 1 ? Loc.F("{0}-ci yer!", 1) : PlaceRange(place, place <= 2 ? place : 2 * (place - 1)), 30, place == 1 ? Tokens.GoldText : Tokens.Ivory, Kit.Serif(place == 1));
            Kit.Abs(t, 88, 24);
            card.Add(t);
            Label sub = Kit.Text(place == 1 ? Loc.T("Kubok sənindir") : Loc.T("Sən çıxdın, kubok davam edir"), 13, Tokens.TextMuted, Kit.Inter(500));
            Kit.Abs(sub, 88, 68);
            card.Add(sub);
            // the daily cup is a scheduled event: no "join again" (tomorrow's sign-up is on the tournaments screen)
            VisualElement again = Kit.Button(Loc.T(Prog.CupDaily ? "Turnirlərə qayıt" : "Yenidən qoşul"), "gold", Prog.CupDaily ? (Action)(() => _ui.Pop()) : () => { Prog.CupPlace = 0; Prog.CupNames = new string[0]; Prog.CupRound = 0; Prog.CupJoinedAt = _now(); _send(new Msg { t = "cup_join", game = Kiy.Core.Games.Name(Prog.PickedGame) }); }, 40);
            Kit.Abs(again, 88, 96, 150);
            card.Add(again);
            Tween.Pop(card, 520, 0, 0.8f);
            return card;
        }
    }

    /// <summary>Connectors of the cup bracket: each pair of slots joins into the slot of the next round.</summary>
    sealed class BracketLines : VisualElement
    {
        public readonly List<Rect> Slots = new List<Rect>();

        public BracketLines() { generateVisualContent += Draw; }

        void Draw(MeshGenerationContext ctx)
        {
            var g = ctx.painter2D;
            g.strokeColor = new Color(0.89f, 0.74f, 0.42f, 0.35f); g.lineWidth = 1.5f;
            // slots come column by column: 8, 4, 2
            int[] counts = { 8, 4, 2 };
            int start = 0;
            for (int c = 0; c < 2; c++)
            {
                int next = start + counts[c];
                for (int i = 0; i + 1 < counts[c] && next + i / 2 < Slots.Count && start + i + 1 < Slots.Count; i += 2)
                {
                    Rect a = Slots[start + i], b = Slots[start + i + 1], to = Slots[next + i / 2];
                    float x = a.xMax + 6f;
                    g.BeginPath();
                    g.MoveTo(new Vector2(a.xMax, a.center.y)); g.LineTo(new Vector2(x, a.center.y));
                    g.LineTo(new Vector2(x, b.center.y)); g.LineTo(new Vector2(b.xMax, b.center.y));
                    g.MoveTo(new Vector2(x, to.center.y)); g.LineTo(new Vector2(to.xMin, to.center.y));
                    g.Stroke();
                }
                start = next;
            }
        }
    }
}
