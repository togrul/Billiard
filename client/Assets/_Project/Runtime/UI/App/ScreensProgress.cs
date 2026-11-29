using System;
using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The designed screens whose numbers come from progression: the lobby's season, quests, pass and cup
    /// tiles; the league table; tournaments; the Club Pass. Taps that the design has no link for are wired here.
    /// </summary>
    public static partial class Screens
    {
        static Action<Msg> _send;
        static Func<double> _now;
        static UiApp _app;

        public static void InitProgress(UiApp app, Action<Msg> send, Func<double> now) { _app = app; _send = send; _now = now; }

        static void Once(VisualElement e, string flag, Action wire)
        {
            if (e == null || e.ClassListContains(flag)) return;
            e.AddToClassList(flag);
            wire();
        }

        static string SeasonLine(bool withName)
        {
            PassInfo p = Prog.State.pass;
            string line = Loc.F("Mövsüm {0}", Mathf.Max(1, p.season));
            if (withName && !string.IsNullOrEmpty(p.name)) line += " · " + Loc.T(p.name);
            return line;
        }

        // ---------------------------------------------------------------- 02 Lobbi

        public static void LobbyProgress(DesignView v)
        {
            ProgressInfo s = Prog.State;
            v.SetText("MÖVSÜM 3 · 12 GÜN", (SeasonLine(false) + " · " + Prog.Days(s.pass.secondsLeft)).ToLocaleUpper());

            // the player's level on the avatar
            VisualElement av = v.Node(3);
            if (av != null)
            {
                VisualElement badge = av.Q("level");
                if (badge == null)
                {
                    badge = Kit.Hex("", 22);
                    badge.name = "level";
                    Kit.Abs(badge, 30, 28);
                    av.Add(badge);
                }
                badge.Q<Label>("num").text = s.level.ToString();
                // the badge opens the career map (a wider target than the 22 pt gem; it stops the profile link)
                VisualElement hit = av.Q("map-hit");
                if (hit == null)
                {
                    hit = new VisualElement { name = "map-hit" };
                    Kit.Abs(hit, 18, 18, 44, 44);
                    Kit.Tap(hit, MapPage.Open);
                    av.Add(hit);
                }
                Dot(av, MapPage.HasNews, 46, 24);
            }

            // quick cup tile
            v.SetText("5 / 8 nəfər", Prog.InCup ? Loc.F("{0} / {1} nəfər", Prog.CupNames.Length, Prog.CupSize) : Loc.T("Giriş pulsuz"));

            // Club Pass card: level on the gold hexagon, XP into this level
            VisualElement passCard = v.Node(68);
            if (passCard != null)
            {
                VisualElement pic = v.Node(69);
                if (pic != null) pic.style.display = DisplayStyle.None;
                VisualElement hex = passCard.Q("passhex");
                if (hex == null)
                {
                    hex = Kit.Hex("", 36);
                    hex.name = "passhex";
                    Kit.Abs(hex, 17, 14);
                    passCard.Add(hex);
                }
                hex.Q<Label>("num").text = Mathf.Max(1, s.pass.level).ToString();
                Dot(passCard, Prog.ClaimablePass() > 0, 324, 10);
            }
            v.SetText("640 / 1000", s.pass.level >= s.pass.levels ? Loc.T("Tamam") : Num(s.pass.into) + " / " + Num(s.pass.per));
            VisualElement passBar = v.Node(76);
            if (passBar != null) SetBar(passBar, s.pass.per > 0 ? s.pass.into / (float)s.pass.per : 0f);

            // daily quests: two rows; ready to claim first, then the ones in progress, then the claimed ones
            var order = new List<QuestInfo>(s.quests);
            order.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            QuestRow(v, 85, "3 matç qazan", null, "300", order.Count > 0 ? order[0] : null);
            QuestRow(v, 93, "Bort zərbəsi ilə 2 daş sal", "· 1/2", "200", order.Count > 1 ? order[1] : null);
            Label timer = v.Text("06:12:40");
            Once(timer, "ticking", () => timer.schedule.Execute(() => timer.text = Prog.Clock(Prog.Left(Prog.State.questSeconds, _now()))).Every(1000));
            if (timer != null) timer.text = Prog.Clock(Prog.Left(s.questSeconds, _now()));
            // the section title is only 14 pt tall: a wider, invisible target over it opens the quests page
            VisualElement section = v.Node(79);
            Once(section, "wired", () =>
            {
                var hit = new VisualElement { name = "quests-hit" };
                Kit.Abs(hit, 0, -12, 350, 36);
                Kit.Tap(hit, Pages.Quests);
                section.Add(hit);
            });
            int ready = Prog.ClaimableQuests();
            v.SetText("GÜNDƏLİK TAPŞIRIQLAR", ready > 0 ? (Loc.T("Gündəlik tapşırıqlar") + " · " + Loc.F("{0} hazır", ready)).ToLocaleUpper() : Loc.T("Gündəlik tapşırıqlar").ToLocaleUpper());
        }

        static int Rank(QuestInfo q) { return q.Done && !q.claimed ? 0 : !q.Done ? 1 : 2; }

        /// <summary>A small emerald dot: something here is ready to collect.</summary>
        static void Dot(VisualElement on, bool show, float x, float y)
        {
            VisualElement dot = on.Q("ready");
            if (dot == null)
            {
                dot = new VisualElement { name = "ready", pickingMode = PickingMode.Ignore };
                Kit.Abs(dot, x, y, 9, 9);
                Kit.Radius(dot, 4.5f);
                dot.style.backgroundColor = Tokens.Emerald;
                Kit.Border(dot, 1.5f, Tokens.Ink);
                on.Add(dot);
            }
            dot.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        static void QuestRow(DesignView v, int rowId, string sampleText, string sampleCount, string sampleReward, QuestInfo q)
        {
            VisualElement row = v.Node(rowId);
            if (row == null) return;
            row.style.display = q != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (q == null) return;
            // the design's icons (a finished check, a half ring) become one live ring
            foreach (VisualElement c in row.Children()) if (c.name == "n" + (rowId + 1)) c.style.display = DisplayStyle.None;
            QuestRing ring = row.Q<QuestRing>();
            if (ring == null)
            {
                ring = new QuestRing { pickingMode = PickingMode.Ignore };
                Kit.Abs(ring, 14, 14, 22, 22);
                row.Add(ring);
            }
            ring.Set(q.progress / (float)Mathf.Max(1, q.target), q.Done, q.claimed);
            Label text = v.Text(sampleText);
            if (text != null)
            {
                string t = Loc.F(q.text, q.target);
                if (sampleCount == null && !q.Done) t += " · " + Mathf.Min(q.progress, q.target) + "/" + q.target;
                text.text = q.claimed ? "<s>" + t + "</s>" : t;
                text.style.color = q.claimed ? Tokens.TextMuted : Tokens.Ivory;
            }
            if (sampleCount != null)
            {
                Label count = v.Text(sampleCount);
                if (count != null)
                {
                    count.text = q.Done ? "" : "· " + Mathf.Min(q.progress, q.target) + "/" + q.target;
                    FollowLeft(v, text, count);
                }
            }
            v.SetText(sampleReward, Num(q.chalk));
            Once(row, "wired", () => Kit.Tap(row, () =>
            {
                QuestInfo now = null;
                foreach (QuestInfo x in Prog.State.quests) if (x.idx == (int)row.userData) now = x;
                if (now != null && now.Done && !now.claimed) _send(new Msg { t = "quest_claim", code = now.idx.ToString() });
                else Pages.Quests();
            }));
            row.userData = q.idx;
            // ready to claim: the reward pill breathes
            VisualElement pill = v.Node(rowId == 85 ? 90 : 99);
            if (pill != null)
            {
                Tween.Cancel(pill);
                pill.style.scale = new Scale(Vector3.one);
                if (q.Done && !q.claimed) Breathe(pill);
            }
        }

        static void Breathe(VisualElement e)
        {
            Tween.Run(1100, t =>
            {
                float k = 1f + 0.06f * Mathf.Sin(t * Mathf.PI * 2f);
                e.style.scale = new Scale(new Vector3(k, k, 1f));
            }, Tween.Linear, 0f, () => { if (e.panel != null) Breathe(e); }, e);
        }

        // ---------------------------------------------------------------- 07 Liqa: the table

        public static void LeagueTable(DesignView v)
        {
            ProgressInfo s = Prog.State;
            v.SetText("MÖVSÜM 3", SeasonLine(false).ToLocaleUpper());
            v.SetText("12 gün qalıb", Loc.F("{0} qalıb", Prog.Days(s.pass.secondsLeft)));

            // scope chips: the whole game, your country, your city, your friends, your club
            string[] samples = { "Qlobal", "Azərbaycan", "Bakı", "Dostlar", "Klub" };
            string[] scopes = { "global", "country", "city", "friends", "club" };
            for (int i = 0; i < samples.Length; i++)
            {
                Label l = v.Text(samples[i]);
                if (l == null) continue;
                VisualElement chip = l.parent;
                string scope = scopes[i];
                bool on = Prog.BoardScope == scope;
                // the country and city chips say where you play from, once you have said it
                if (scope == "country") l.text = !string.IsNullOrEmpty(s.country) ? SocialPages.CountryName(s.country) : Loc.T("Ölkə");
                if (scope == "city") l.text = !string.IsNullOrEmpty(s.city) ? s.city : Loc.T("Şəhər");
                VisualElement pic = chip.Q("img");
                if (pic != null) pic.style.display = DisplayStyle.None;
                Kit.Radius(chip, 17);
                chip.style.backgroundImage = on ? new StyleBackground(Kit.Gradient(new Color(0.99f, 0.91f, 0.71f), new Color(0.85f, 0.66f, 0.31f), true)) : new StyleBackground((Texture2D)null);
                chip.style.backgroundColor = on ? Color.clear : Tokens.Surface2;
                Kit.Border(chip, on ? 0 : 1, Tokens.Hairline2);
                l.style.color = on ? new Color(0.14f, 0.09f, 0.02f) : Tokens.Ivory2;
                // the chips are as wide as their words (translated and real names differ from the design's)
                FitChip(chip, l);
                Once(chip, "wired", () => Kit.Tap(chip, () => PickScope(scope)));
            }

            GameTabs(v);
            League(v);   // the card and your row follow the chosen game's rating

            Leaderboard b = Prog.Board;
            LeaderRow[] top = b != null ? b.top : new LeaderRow[0];
            // podium: 2nd left, 1st middle, 3rd right
            Podium(v, top, 1, "Elvin.cue", "2 301", "E", 43);
            Podium(v, top, 0, "Rauf_8ball", "2 418", "R", 54);
            Podium(v, top, 2, "Sevda", "2 255", "S", 64);
            Row(v, top, 3, "Kamran_77", "Almaz", "2 140", "K", 75);
            Row(v, top, 4, "Aysel", "Almaz", "2 096", "A", 89);
            // the player's own row at the bottom wears their picture and frame too
            DesignedFace(v, "T", Me.Name);
            if (b == null) v.SetText("148", "—");   // the table is on its way (another game was just picked)
            if (b != null)
            {
                v.SetText("148", Num(b.myRank));
                int d = b.weekDelta;
                Label delta = v.Text("+96");
                if (delta != null)
                {
                    delta.text = d == 0 ? "±0" : (d > 0 ? "+" : "") + d;
                    delta.style.color = d < 0 ? Tokens.Ruby : d > 0 ? Tokens.Emerald : Tokens.TextMuted;
                }
            }
        }

        // the measured label width of each scope chip (design nodes keep their DNode in userData)
        static readonly Dictionary<VisualElement, float> ChipText = new Dictionary<VisualElement, float>();

        /// <summary>Sizes a scope chip to its label after layout; the chips follow each other in a row.</summary>
        static void FitChip(VisualElement chip, Label l)
        {
            l.schedule.Execute(() =>
            {
                float w = l.MeasureTextSize(l.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                ChipText[chip] = w;
                // lay the row out again; long names (a city, a country) would push the last chip off the
                // screen, so the padding and the gap shrink until the row fits
                VisualElement row = chip.parent;
                if (row == null) return;
                var chips = new List<VisualElement>();
                float text = 0;
                foreach (VisualElement c in row.Children())
                {
                    if (!c.ClassListContains("d-chip")) continue;
                    chips.Add(c);
                    text += ChipText.TryGetValue(c, out float f) ? f : 40f;
                }
                float avail = row.resolvedStyle.width > 100 ? row.resolvedStyle.width : 350f;
                float pad = 14, gap = 8;
                while (pad > 7 && text + chips.Count * (pad * 2 + 4) + (chips.Count - 1) * gap > avail) { pad -= 1; if (gap > 5) gap -= 0.5f; }
                float x = 0;
                foreach (VisualElement c in chips)
                {
                    float tw = ChipText.TryGetValue(c, out float f) ? f : 40f;
                    c.style.left = x;
                    c.style.width = tw + pad * 2 + 4;
                    Label cl = c.Q<Label>();
                    if (cl != null) { cl.style.left = pad; cl.style.width = tw + 4; }
                    x += tw + pad * 2 + 4 + gap;
                }
            });
        }

        /// <summary>A scope chip was tapped: country and city need a place, the club scope needs a club; tapping the club chip again opens the club.</summary>
        static void PickScope(string scope)
        {
            ProgressInfo s = Prog.State;
            if ((scope == "country" || scope == "city") && (string.IsNullOrEmpty(s.country) || string.IsNullOrEmpty(s.city))) { SocialPages.Place(); return; }
            if (scope == "club" && string.IsNullOrEmpty(s.clubName)) { SocialPages.Club(); return; }
            if (scope == "club" && Prog.BoardScope == "club") { SocialPages.Club(); return; }
            if ((scope == "country" || scope == "city") && Prog.BoardScope == scope) { SocialPages.Place(); return; }
            Prog.BoardScope = scope;
            _send(new Msg { t = "leaderboard", code = scope, game = Prog.BoardGame });
            Prog.SetBoard(Prog.Board);
        }

        static readonly string[] BoardGames = { "8ball", "9ball", "pyramid", "snooker" };
        static readonly string[] BoardGameNames = { "8-top", "9-top", "Piramida", "Snuker" };

        /// <summary>
        /// Which game's table this is: a segmented control in the free band between the Liqa / Turnirlər switch and the
        /// league card (the card follows the chosen game's rating, so the choice sits above it). Each game wears its ball;
        /// the gold thumb slides to the chosen one. Each game has its own rating: a snooker player is ranked with snooker players.
        /// </summary>
        static string _tabsShown;

        static void GameTabs(DesignView v)
        {
            const float X = 20, Y = 156, W = 350, H = 36, Pad = 3;
            float seg = (W - Pad * 2) / BoardGames.Length;
            VisualElement track = v.Root.Q("game-tabs");
            if (track == null)
            {
                track = Kit.Abs(new VisualElement { name = "game-tabs" }, X, Y, W, H);
                track.style.backgroundColor = Tokens.Surface2;
                Kit.Radius(track, H / 2);
                Kit.Border(track, 1, Tokens.Hairline2);
                v.Root.Add(track);
                // the thumb under the chosen game: the gold of the selected scope chip, with a warm glow under it
                var glow = Kit.Abs(new VisualElement { name = "thumb-glow" }, Pad - 10, Pad - 8, seg + 20, H - Pad * 2 + 16);
                glow.style.backgroundImage = new StyleBackground(Kit.Glow(new Color(0.95f, 0.74f, 0.35f, 0.35f)));
                glow.pickingMode = PickingMode.Ignore;
                track.Add(glow);
                var thumb = Kit.Abs(new VisualElement { name = "thumb" }, Pad, Pad, seg, H - Pad * 2 - 2);
                thumb.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.99f, 0.91f, 0.71f), new Color(0.85f, 0.66f, 0.31f), true));
                Kit.Radius(thumb, (H - Pad * 2) / 2);
                thumb.pickingMode = PickingMode.Ignore;
                track.Add(thumb);
                for (int i = 0; i < BoardGames.Length; i++)
                {
                    string game = BoardGames[i];
                    var tab = Kit.Abs(new VisualElement { name = "tab-" + game }, Pad + seg * i, Pad, seg, H - Pad * 2 - 2);
                    tab.style.flexDirection = FlexDirection.Row;
                    tab.style.alignItems = Align.Center;
                    tab.style.justifyContent = Justify.Center;
                    tab.Add(BallMark(game));
                    Label l = Kit.Text(Loc.T(BoardGameNames[i]), 12.5f, Tokens.Ivory2, Kit.Inter(700), TextAnchor.MiddleCenter);
                    l.name = "label";
                    l.style.position = Position.Relative;
                    l.style.marginLeft = 5;
                    tab.Add(l);
                    track.Add(tab);
                    Kit.Tap(tab, () => PickGame(game));
                }
            }
            // the screen may be built again when the table arrives: the thumb slides from the game shown before
            int on = Mathf.Max(0, System.Array.IndexOf(BoardGames, Prog.BoardGame));
            int was = _tabsShown == null ? on : Mathf.Max(0, System.Array.IndexOf(BoardGames, _tabsShown));
            _tabsShown = Prog.BoardGame;
            VisualElement th = track.Q("thumb"), gl = track.Q("thumb-glow");
            float to = Pad + seg * on, from = Pad + seg * was;
            Tween.Cancel(th);
            if (Mathf.Abs(from - to) < 0.5f) { th.style.left = to; gl.style.left = to - 10; }
            else Tween.Run(260, t => { float x = Mathf.Lerp(from, to, t); th.style.left = x; gl.style.left = x - 10; }, Tween.EaseOut, owner: th);
            for (int i = 0; i < BoardGames.Length; i++)
            {
                VisualElement tab = track.Q("tab-" + BoardGames[i]);
                bool sel = i == on;
                tab.Q<Label>("label").style.color = sel ? new Color(0.14f, 0.09f, 0.02f) : Tokens.Ivory2;
                tab.Q("ball").style.opacity = sel ? 1f : 0.75f;
            }
        }

        /// <summary>A small ball for each game: the black 8, the striped yellow 9, the ivory pyramid ball, the red snooker ball.</summary>
        static VisualElement BallMark(string game)
        {
            const float D = 13;
            var ball = new VisualElement { name = "ball" };
            ball.style.width = D; ball.style.height = D;
            ball.style.flexShrink = 0;
            Kit.Radius(ball, D / 2);
            ball.style.overflow = Overflow.Hidden;
            Color body = game == "8ball" ? new Color(0.07f, 0.07f, 0.08f) : game == "9ball" ? new Color(0.97f, 0.95f, 0.9f)
                : game == "pyramid" ? new Color(0.93f, 0.89f, 0.8f) : new Color(0.78f, 0.12f, 0.12f);
            ball.style.backgroundColor = body;
            Kit.Border(ball, 1, new Color(0f, 0f, 0f, 0.35f));
            if (game == "9ball")
            {
                var band = Kit.Abs(new VisualElement(), 0, D * 0.25f, D, D * 0.5f);
                band.style.backgroundColor = new Color(0.98f, 0.76f, 0.16f);
                ball.Add(band);
            }
            if (game == "8ball" || game == "9ball")
            {
                float d = D * 0.46f;
                var dot = Kit.Abs(new VisualElement(), (D - d) / 2 - 1, (D - d) / 2 - 1, d, d);
                dot.style.backgroundColor = new Color(0.98f, 0.97f, 0.94f);
                Kit.Radius(dot, d / 2);
                ball.Add(dot);
            }
            // a soft highlight, top left
            var shine = Kit.Abs(new VisualElement(), D * 0.18f, D * 0.12f, D * 0.32f, D * 0.22f);
            shine.style.backgroundColor = new Color(1f, 1f, 1f, game == "8ball" ? 0.35f : 0.55f);
            Kit.Radius(shine, D * 0.12f);
            ball.Add(shine);
            return ball;
        }

        static void PickGame(string game)
        {
            if (Prog.BoardGame == game) return;
            Prog.BoardGame = game;
            Prog.Board = null;   // the other game's rows must not show under this one
            _send(new Msg { t = "leaderboard", code = Prog.BoardScope, game = game });
            Prog.SetBoard(null);
        }

        static void Podium(DesignView v, LeaderRow[] top, int i, string sampleName, string sampleRating, string sampleInitial, int avId)
        {
            bool has = i < top.Length;
            foreach (string sample in new[] { sampleName, sampleRating }) { Label l = v.Text(sample); if (l != null) l.parent.style.visibility = has ? Visibility.Visible : Visibility.Hidden; }
            VisualElement av = v.Node(avId);
            if (av != null) av.style.visibility = has ? Visibility.Visible : Visibility.Hidden;
            Label init = v.Text(sampleInitial);
            if (init != null) init.style.visibility = has ? Visibility.Visible : Visibility.Hidden;   // an empty table shows no sample letters
            if (!has) return;
            v.SetText(sampleName, top[i].name);
            v.SetText(sampleRating, Num(top[i].rating));
            v.SetText(sampleInitial, Initial(top[i].name));
            Screens.DesignedFace(v, sampleInitial, top[i].name);
            StorePages.VipMark(v.Text(sampleName), top[i].vip);
            TapVisit(av, top[i].handle, top[i].me);
        }

        /// <summary>Tapping someone in a list opens their profile room (not one's own: that is the Profil tab).</summary>
        public static void TapVisit(VisualElement e, string handle, bool me)
        {
            if (e == null) return;
            e.userData = me ? null : handle;
            if (e.ClassListContains("visit-tap")) return;
            e.AddToClassList("visit-tap");
            e.pickingMode = PickingMode.Position;
            e.RegisterCallback<ClickEvent>(_ => { if (e.userData is string h && h.Length > 0) StorePages.RequestVisit(h); });
        }

        static void Row(DesignView v, LeaderRow[] top, int i, string sampleName, string sampleLeague, string sampleRating, string sampleInitial, int rowId)
        {
            VisualElement row = v.Node(rowId);
            if (row != null) row.style.display = i < top.Length ? DisplayStyle.Flex : DisplayStyle.None;
            if (i >= top.Length) return;
            LeagueEntry next, l = Catalog.League(top[i].rating, out next);
            v.SetText(sampleName, top[i].name);
            v.SetText(sampleLeague, Loc.T(l.name));
            v.SetText(sampleRating, Num(top[i].rating));
            v.SetText(sampleInitial, Initial(top[i].name));
            Screens.DesignedFace(v, sampleInitial, top[i].name);
            StorePages.VipMark(v.Text(sampleName), top[i].vip);
            TapVisit(row, top[i].handle, top[i].me);
        }

        // ---------------------------------------------------------------- 08 Turnirlər

        public static void Tournaments(DesignView v)
        {
            GpInfo gp = Prog.State.gp;
            // a finalist counts down to the live final; everyone else to the end (or the start) of the qualifier
            bool finalist = gp.finalIn >= 0;
            v.SetText("SEÇMƏ GEDİR", (finalist ? Loc.F("Finala çıxdın · ilk {0}", gp.finalSize) : gp.open ? Loc.T("Seçmə gedir") : Loc.T("Seçmə bağlıdır")).ToLocaleUpper());
            // the weekend plays one game in turn: it leads the description
            v.SetText("Ən yaxşı 10 oyunun xalı sayılır. İlk 16 nəfər", Loc.F("{0} · ən yaxşı {1} oyunun xalı sayılır.", Prog.GameName(gp.game), gp.countBest));
            v.SetText("canlı finala çıxır.", Loc.F("İlk {0} nəfər canlı finala çıxır.", gp.finalSize));
            Label clock = v.Text("34:12:08");
            Once(clock, "ticking", () => clock.schedule.Execute(() =>
            {
                GpInfo g = Prog.State.gp;
                clock.text = Prog.Clock(Prog.Left(g.finalIn >= 0 ? g.finalIn : g.secondsLeft, _now()));
            }).Every(1000));
            if (clock != null) clock.text = Prog.Clock(Prog.Left(finalist ? gp.finalIn : gp.secondsLeft, _now()));
            v.SetText("27", gp.rank > 0 ? Num(gp.rank) : "—");
            v.SetText("/ 2 184", gp.players > 0 ? "/ " + Num(Mathf.Max(gp.players, gp.rank)) : "");
            v.SetText("612", Num(gp.points));
            v.SetText("7", Mathf.Min(gp.played, gp.countBest).ToString());
            v.SetText("/10", "/" + gp.countBest);
            FollowLeft(v, v.Text("27"), v.Text("/ 2 184"));
            FollowLeft(v, v.Text("7"), v.Text("/10"));
            v.SetText("Seçmə oyna", gp.open ? Loc.T("Seçmə oyna") : Loc.T("Cümə açılır"));

            // quick cup: who is in, and join
            string[] names = Prog.InCup ? Prog.CupNames : new string[0];
            v.SetText("5 / 8", names.Length + " / " + Prog.CupSize);
            // the cup gathers in the game picked on Oyna (or the one already joined)
            string cupGame = Prog.GameName(Prog.InCup ? Prog.CupGame : Kiy.Core.Games.Name(Prog.PickedGame));
            v.SetText("8 nəfər · pley-off · ~15 dəq", cupGame + " · " + Loc.F("{0} nəfər · pley-off", Prog.CupSize));
            string[] initials = { "T", "E", "S", "K", "A" };
            int[] avatars = { 62, 65, 68, 71, 74 };
            for (int i = 0; i < avatars.Length; i++)
            {
                VisualElement av = v.Node(avatars[i]);
                bool has = i < names.Length;
                Label init = v.Text(initials[i]);
                if (init != null) init.text = has ? Initial(names[i]) : "";
                if (av != null) av.style.opacity = has ? 1f : 0.18f;
            }
            v.SetText("Qoşuldun", Prog.InCup ? Loc.T("Qoşuldun") : Loc.T("Qoşul"));
            Label joined = v.Text("Qoşuldun");
            if (joined != null) joined.style.color = Prog.InCup ? Tokens.Emerald : Tokens.GoldText;
            VisualElement cupCard = v.Node(52);
            Once(cupCard, "wired", () => Kit.Tap(cupCard, () =>
            {
                if (!Prog.InCup)
                {
                    Prog.CupNames = new string[0]; Prog.CupPlaces = new int[0]; Prog.CupRound = 0; Prog.CupPlace = 0;
                    Prog.CupJoinedAt = _now();
                    _send(new Msg { t = "cup_join", game = Kiy.Core.Games.Name(Prog.PickedGame) });   // the game picked on Oyna
                }
                Pages.Cup();
            }));

            // the daily cup: register before it starts; it runs at its hour with whoever is online
            DailyInfo d = Prog.State.daily ?? new DailyInfo();
            DailyCupDef dc = Prog.Tournaments.dailyCup;
            int size = dc != null && dc.size > 0 ? dc.size : 64;
            string at = dc != null ? dc.hour.ToString("00") + ":" + dc.minute.ToString("00") : "20:00";
            Label dailySub = v.Text("64 nəfər · bu gün 20:00");
            if (dailySub != null)
            {
                dailySub.text = Prog.GameName(d.game) + " · " + (d.running ? Loc.F("Gedir · {0} nəfər", size)
                    : Loc.F("{0} nəfər · {1}", size, at) + " · " + Loc.F("{0} yazılıb", d.players));
                Once(dailySub, "ticking", () => dailySub.schedule.Execute(() =>
                {
                    DailyInfo dd = Prog.State.daily ?? new DailyInfo();
                    if (dd.running) return;
                    int left = Prog.Left(dd.secondsToStart, _now());
                    dailySub.text = Prog.GameName(dd.game) + " · " + Loc.F("{0} sonra", Prog.Clock(left)) + " · " + Loc.F("{0} yazılıb", dd.players);
                }).Every(1000));
            }
            v.SetText("Xatırlat", d.running ? Loc.T("Gedir") : d.registered ? Loc.T("Yazıldın") : Loc.T("Yazıl"));
            Label dailyBtn = v.Text("Xatırlat");
            if (dailyBtn != null) dailyBtn.style.color = d.registered ? Tokens.Emerald : Tokens.Gold;
            VisualElement daily = v.Node(88);
            if (daily != null)
            {
                daily.style.opacity = 1f;
                Once(daily, "wired", () => Kit.Tap(daily, () =>
                {
                    DailyInfo now = Prog.State.daily ?? new DailyInfo();
                    if (now.running) { Pages.Cup(); return; }
                    _send(new Msg { t = now.registered ? "daily_leave" : "daily_join" });
                    if (!now.registered) _app.Toast(Loc.F("Yazıldın: kubok {0}-da başlayır, oyunda ol", at));
                }));
            }

            // live: the best match being played now (the daily cup final first); tap to watch
            LiveRoom live = Prog.Live != null && Prog.Live.rooms != null && Prog.Live.rooms.Length > 0 ? Prog.Live.rooms[0] : null;
            VisualElement liveCard = v.Node(90);
            WatchInfo week = Prog.ShotWeek;
            if (liveCard != null) liveCard.style.display = live != null || Weekly.Info != null || week != null ? DisplayStyle.Flex : DisplayStyle.None;
            // nothing live: the card is the weekly contest (Həftənin zərbəsi), else the most watched stroke shared these 7 days
            if (live == null && !WeeklyCard(v) && week != null)
            {
                v.SetText("Canlı · Bakı kuboku finalı", Loc.T("Ən çox baxılan zərbə") + " · " + Prog.GameName(week.game));
                v.SetText("Rauf_8ball – Elvin.cue · 1 240 izləyici", week.name + " · " + Loc.F("{0} top bir zərbədə", week.potted) + " · " + Loc.F("{0} baxış", week.views));
            }
            if (live != null)
            {
                string kind = live.kind == "gp_final" ? Loc.T("Qran-pri finalı") : live.kind == "daily_final" ? Loc.T("Günün kuboku finalı") : live.kind == "cup" ? Loc.T("Kubok matçı") : live.kind == "ranked" ? Loc.T("Reytinqli duel") : Loc.T("Duel");
                v.SetText("Canlı · Bakı kuboku finalı", Loc.T("Canlı") + " · " + kind);
                v.SetText("Rauf_8ball – Elvin.cue · 1 240 izləyici", live.name0 + " – " + live.name1 + " · " + Loc.F("{0} izləyici", live.spectators));
            }
        }

        // ---------------------------------------------------------------- 11 Klub Pass


        public static void Pass(DesignView v)
        {
            PassInfo p = Prog.State.pass;
            v.SetText("MÖVSÜM 3 · XƏZƏR GECƏSİ", SeasonLine(true).ToLocaleUpper());
            v.SetText("12 gün", Prog.Days(p.secondsLeft));
            VisualElement gem = v.Node(12);
            if (gem != null)
            {
                gem.style.visibility = Visibility.Hidden;
                VisualElement box = v.Node(11);
                VisualElement hex = box.Q("passhex");
                if (hex == null)
                {
                    hex = Kit.Hex("", 50);
                    hex.name = "passhex";
                    Kit.Abs(hex, 0, 0);
                    box.Add(hex);
                }
                hex.Q<Label>("num").text = p.level.ToString();
            }
            bool maxed = p.level >= p.levels;
            v.SetText("15-ci səviyyəyə", maxed ? Loc.T("Son səviyyə") : Loc.F("{0} səviyyəyə", Pages.Ordinal(p.level + 1)));
            v.SetText("640", Num(maxed ? p.per : p.into));
            v.SetText("/ 1000 XP", "/ " + Num(p.per) + " XP");
            FollowLeft(v, v.Text("640"), v.Text("/ 1000 XP"));
            VisualElement bar = v.Node(21);
            if (bar != null) SetBar(bar, maxed ? 1f : p.into / (float)Mathf.Max(1, p.per));

            // the levels: the design's five sample rows become the season's whole track, scrollable
            VisualElement rows = v.Node(29);
            if (rows != null)
            {
                foreach (VisualElement c in rows.Children()) if (c.name != "track") c.style.display = DisplayStyle.None;
                ScrollView track = rows.Q<ScrollView>("track");
                bool fresh = track == null;
                if (fresh)
                {
                    track = new ScrollView(ScrollViewMode.Vertical) { name = "track" };
                    track.style.position = Position.Absolute;
                    track.style.left = 0; track.style.top = 0; track.style.right = 0; track.style.bottom = 0;
                    track.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                    track.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                    track.touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic;
                    rows.style.overflow = Overflow.Hidden;
                    rows.Add(track);
                }
                track.Clear();
                var line = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(line, 174, 0, 2, p.levels * 70f);
                line.style.backgroundColor = new Color(1f, 1f, 1f, 0.07f);
                var lit = new VisualElement { pickingMode = PickingMode.Ignore };
                Kit.Abs(lit, 0, 0, 2, Mathf.Clamp(p.level - 0.5f, 0, p.levels) * 70f);
                lit.style.backgroundColor = Tokens.Gold;
                line.Add(lit);
                var inner = new VisualElement { pickingMode = PickingMode.Ignore };
                inner.style.height = p.levels * 70f;
                inner.Add(line);
                for (int lv = 1; lv <= p.levels; lv++) inner.Add(PassRow(lv, p));
                track.Add(inner);
                if (fresh) track.schedule.Execute(() => track.scrollOffset = new Vector2(0, Mathf.Max(0, (FirstOpen(p) - 2) * 70f))).StartingIn(30);
            }

            // premium is opened with gold: two taps, like every purchase
            bool owned = p.premium > 0;
            v.SetText("Premium aç", owned ? Loc.T("Premium açıqdır") : Loc.T("Premium aç"));
            v.SetText("4.99 $", owned ? "✓" : Loc.F("{0} Qızıl", Num(p.premiumGold)));
            v.SetText("Premium+", p.premium >= 2 ? Loc.T("Premium+ açıqdır") : "Premium+");
            int plusPrice = p.premiumPlusGold - (p.premium == 1 ? p.premiumGold : 0);
            v.SetText("9.99 $ · +10 səv.", p.premium >= 2 ? "✓" : Loc.F("{0} Qızıl · +{1} səv.", Num(plusPrice), p.plusLevels));
            VisualElement buy = v.Node(97), plus = v.Node(102);
            if (buy != null) buy.style.opacity = owned ? 0.55f : 1f;
            if (plus != null) plus.style.opacity = p.premium >= 2 ? 0.55f : 1f;
            Once(buy, "wired", () => Kit.Tap(buy, () => BuyPass("premium")));
            Once(plus, "wired", () => Kit.Tap(plus, () => BuyPass("plus")));
        }

        static void BuyPass(string which)
        {
            PassInfo p = Prog.State.pass;
            if ((which == "premium" && p.premium > 0) || (which == "plus" && p.premium >= 2)) return;
            int price = which == "plus" ? p.premiumPlusGold - (p.premium == 1 ? p.premiumGold : 0) : p.premiumGold;
            if (Me.Gold < price) { _app.Toast(Loc.F("Qızıl çatmır: {0} lazımdır", Num(price))); return; }
            // a real question, with what it costs and what is left after
            var lines = new VisualElement();
            lines.style.borderTopWidth = 1; lines.style.borderTopColor = Tokens.Hairline;
            foreach (var row in new[] { new { k = Loc.T("Qiymət"), v = Kit.Amount(0, price, 15) }, new { k = Loc.T("Sonra qalacaq"), v = Kit.Amount(0, Me.Gold - price, 14, Tokens.Ivory2) } })
            {
                var r = Kit.Row();
                r.style.height = 40; r.style.justifyContent = Justify.SpaceBetween;
                r.style.borderBottomWidth = 1; r.style.borderBottomColor = Tokens.Hairline;
                r.Add(Kit.Text(row.k, 13, Tokens.TextMuted, Kit.Inter(600)));
                r.Add(row.v);
                lines.Add(r);
            }
            string name = which == "plus" ? "Klub Pass Premium+" : "Klub Pass Premium";
            string what = which == "plus"
                ? Loc.F("Bu mövsümün bütün premium mükafatları və +{0} səviyyə.", p.plusLevels)
                : Loc.T("Bu mövsümün bütün premium mükafatları açılır.");
            StorePages.Ask(name, what, Loc.T("Aç"), false, () =>
            {
                _send(new Msg { t = "pass_buy", code = which });
                Celebrate.ConfettiBurst(60);
            }, lines);
        }

        static int FirstOpen(PassInfo p)
        {
            for (int lv = 1; lv <= p.level; lv++)
                if ((Prog.PassReward(false, lv) != null && !Prog.Claimed(false, lv)) || (p.premium > 0 && Prog.PassReward(true, lv) != null && !Prog.Claimed(true, lv))) return lv;
            return Mathf.Max(1, p.level);
        }

        static VisualElement PassRow(int lv, PassInfo p)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(row, 0, (lv - 1) * 70f, 350, 64);
            bool reached = lv <= p.level, current = lv == p.level + 1;
            row.Add(PassCell(lv, false, reached, p.premium > 0));
            row.Add(PassCell(lv, true, reached, p.premium > 0));
            // the level on the track
            float d = current ? 40 : 34;
            var node = new VisualElement { pickingMode = PickingMode.Ignore };
            Kit.Abs(node, 175 - d / 2f, 32 - d / 2f, d, d);
            Kit.Radius(node, d / 2f);
            if (reached) node.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.99f, 0.91f, 0.71f), new Color(0.85f, 0.66f, 0.31f), true));
            else node.style.backgroundColor = Tokens.Surface2;
            Kit.Border(node, current ? 2 : 1, current ? Tokens.Gold : reached ? Tokens.GoldHi : Tokens.Hairline2);
            Label n = Kit.Number(lv.ToString(), current ? 15 : 13, reached ? new Color(0.14f, 0.09f, 0.02f) : Tokens.Ivory2, d - (current ? 4 : 2), d - (current ? 4 : 2));
            node.Add(n);
            row.Add(node);
            return row;
        }

        static VisualElement PassCell(int lv, bool premium, bool reached, bool premiumOwned)
        {
            PassRewardDef r = Prog.PassReward(premium, lv);
            var cell = premium ? Kit.Card(true) : Kit.Card(false);
            Kit.Abs(cell, premium ? 200 : 0, 4, 150, 56);
            if (r == null) { cell.style.opacity = 0.3f; return cell; }
            bool claimed = Prog.Claimed(premium, lv);
            bool locked = premium && !premiumOwned;
            bool ready = reached && !claimed && !locked;
            CatalogEntry item = r.item != null ? Catalog.Get(r.item) : null;
            VisualElement icon = item != null ? Kit.Picture(Catalog.Art(item.id), item.slot == "cue" ? 46 : 28, item.slot == "cue" ? 8 : 26)
                : r.gold > 0 ? Kit.Icon("coin", 22) : Kit.Icon("chalk", 19);
            Kit.Abs(icon, 10, item != null && item.slot == "cue" ? 24 : 17);
            cell.Add(icon);
            string text = item != null ? Loc.T(item.name) : r.gold > 0 ? Loc.F("{0} Qızıl", Num(r.gold)) : Loc.F("{0} Təbaşir", Num(r.chalk));
            Label t = Kit.Text(text, 13, claimed ? Tokens.TextMuted : Tokens.Ivory, Kit.Inter(600));
            Kit.Abs(t, item != null && item.slot == "cue" ? 62 : 40, 12, 100, 32);
            t.style.whiteSpace = WhiteSpace.Normal;
            cell.Add(t);
            if (item != null)
            {
                Label rar = Kit.Caps(Catalog.RarityName(item.rarity), Catalog.RarityColor(item.rarity), 8);
                Kit.Abs(rar, item.slot == "cue" ? 62 : 40, 38);
                cell.Add(rar);
            }
            if (claimed)
            {
                Label ok = Kit.Text("✓", 12, Tokens.Ink, Kit.Inter(800), TextAnchor.MiddleCenter);
                Kit.Abs(ok, 126, 6, 18, 18);
                Kit.Radius(ok, 9);
                ok.style.backgroundColor = Tokens.Emerald;
                cell.Add(ok);
                cell.style.opacity = 0.6f;
            }
            else if (locked)
            {
                var lk = new Lock { pickingMode = PickingMode.Ignore };
                Kit.Abs(lk, 130, 8, 12, 15);
                cell.Add(lk);
            }
            else if (ready)
            {
                Kit.Border(cell, 1.5f, Tokens.Emerald);
                Kit.Radius(cell, Tokens.RadiusMd);
                Label al = Kit.Caps(Loc.T("Al"), Tokens.Ink, 10);
                al.style.unityTextAlign = TextAnchor.MiddleCenter;
                Kit.Abs(al, 108, -8, 38, 18);
                Kit.Radius(al, 6);
                al.style.backgroundColor = Tokens.Emerald;
                cell.Add(al);
                Kit.Tap(cell, () => _send(new Msg { t = "pass_claim", code = (premium ? "premium:" : "free:") + lv }));
                Breathe(cell);
            }
            else cell.style.opacity = 0.8f;
            return cell;
        }
    }

    /// <summary>A small padlock for the premium track while it is closed.</summary>
    sealed class Lock : VisualElement
    {
        public Lock() { generateVisualContent += Draw; }

        void Draw(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            var p = ctx.painter2D;
            p.strokeColor = Tokens.GoldText; p.lineWidth = 1.6f; p.lineCap = LineCap.Round;
            p.BeginPath();
            p.Arc(new Vector2(r.center.x, r.yMin + r.height * 0.42f), r.width * 0.32f, 180f, 360f);
            p.Stroke();
            p.fillColor = Tokens.GoldText;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin + r.height * 0.42f));
            p.LineTo(new Vector2(r.xMax, r.yMin + r.height * 0.42f));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Fill();
        }
    }

    /// <summary>A quest's progress: a thin ring that fills, and a check once it is done.</summary>
    sealed class QuestRing : VisualElement
    {
        float _f; bool _done, _claimed;

        public QuestRing() { generateVisualContent += Draw; }

        public void Set(float fraction, bool done, bool claimed) { _f = Mathf.Clamp01(fraction); _done = done; _claimed = claimed; MarkDirtyRepaint(); }

        void Draw(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            var p = ctx.painter2D;
            float rad = Mathf.Min(r.width, r.height) / 2f - 1.5f;
            if (_done)
            {
                p.fillColor = _claimed ? new Color(0.34f, 0.83f, 0.64f, 0.35f) : Tokens.Emerald;
                p.BeginPath(); p.Arc(r.center, rad + 1.5f, 0f, 360f); p.Fill();
                p.strokeColor = Tokens.Ink; p.lineWidth = 2f; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                p.BeginPath();
                p.MoveTo(new Vector2(r.xMin + r.width * 0.28f, r.center.y));
                p.LineTo(new Vector2(r.xMin + r.width * 0.44f, r.yMin + r.height * 0.66f));
                p.LineTo(new Vector2(r.xMin + r.width * 0.72f, r.yMin + r.height * 0.34f));
                p.Stroke();
                return;
            }
            p.strokeColor = new Color(1f, 1f, 1f, 0.1f); p.lineWidth = 2.5f;
            p.BeginPath(); p.Arc(r.center, rad, 0f, 360f); p.Stroke();
            if (_f <= 0f) return;
            p.strokeColor = Tokens.Gold; p.lineCap = LineCap.Round;
            p.BeginPath(); p.Arc(r.center, rad, -90f, -90f + 360f * _f); p.Stroke();
        }
    }
}

namespace Kiy
{
    public static partial class Screens
    {
        // ---------------------------------------------------------------- 12 Profil: the road and the achievements

        /// <summary>Two cards under the collection (the design leaves the space empty): the career road and the achievement wall.</summary>
        public static void ProfileProgress(DesignView v)
        {
            ProgressInfo s = Prog.State;
            v.SetText("4", Num(s.trophies));
            VisualElement holder = v.Root.Q("progress-cards");
            if (holder == null)
            {
                holder = new VisualElement { name = "progress-cards", pickingMode = PickingMode.Ignore };
                holder.style.position = Position.Absolute;
                holder.style.left = Tokens.SpaceScreenX; holder.style.right = Tokens.SpaceScreenX;
                holder.style.bottom = 844 - 650 - 84;   // above the bottom bar, like the design's lower blocks
                holder.style.height = 84;
                holder.style.flexDirection = FlexDirection.Row;
                holder.style.justifyContent = Justify.SpaceBetween;
                v.Root.Add(holder);
            }
            holder.Clear();

            VisualElement road = Kit.Card(true);
            road.style.width = 171; road.style.height = 84;
            VisualElement hex = Kit.Hex(s.level.ToString(), 38);
            Kit.Abs(hex, 12, 14);
            road.Add(hex);
            Label rt = Kit.Text(Loc.T("Karyera xəritəsi"), 13, Tokens.Ivory, Kit.Inter(700));
            Kit.Abs(rt, 60, 14);
            road.Add(rt);
            Label st = Kit.Text(Loc.T(s.stage), 12, Tokens.GoldText, Kit.Serif(true));
            Kit.Abs(st, 60, 33);
            road.Add(st);
            VisualElement bar = Kit.Bar(s.need > 0 ? s.into / (float)s.need : 1f, 4f);
            Kit.Abs(bar, 60, 60, 96);
            road.Add(bar);
            Kit.Tap(road, Pages.Road);
            holder.Add(road);

            VisualElement ach = Kit.Card(false);
            ach.style.width = 171; ach.style.height = 84;
            int got = Prog.UnlockedTiers(), all = Mathf.Max(1, Prog.TotalTiers());
            VisualElement gem = Kit.Gem(Mathf.Clamp(got / 6, 0, 6), 34);
            Kit.Abs(gem, 14, 16);
            ach.Add(gem);
            Label at = Kit.Text(Loc.T("Nailiyyətlər"), 13, Tokens.Ivory, Kit.Inter(700));
            Kit.Abs(at, 60, 14);
            ach.Add(at);
            Label an = Kit.Text(got + " / " + all, 12, Tokens.Ivory2, Kit.Inter(600));
            Kit.Abs(an, 60, 33);
            ach.Add(an);
            VisualElement abar = Kit.Bar(got / (float)all, 4f);
            Kit.Abs(abar, 60, 60, 96);
            ach.Add(abar);
            Kit.Tap(ach, Pages.Achievements);
            holder.Add(ach);
        }
    }
}
