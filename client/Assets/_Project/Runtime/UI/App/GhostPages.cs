using System;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kiy
{
    // ---------------------------------------------------------------- what the server sends (GhostDuels.cs)

    [Serializable]
    public sealed class GhostSideInfo
    {
        public string name, handle, avatar, frame;
        public bool played, done, ghost;
        public int cleared, strokes, fouls, seconds, penalized;
    }

    [Serializable]
    public sealed class GhostDuelInfo
    {
        public string id, game, kind, status, link, url, result;
        public int seat, reward, secondsLeft, maxStrokes, total;
        public bool myTurn;
        public GhostSideInfo me, them;
    }

    [Serializable]
    public sealed class GhostListInfo
    {
        public GhostDuelInfo[] items;
        public int open, maxOpen;
    }

    [Serializable]
    public sealed class GhostRunInfo
    {
        public string id, game;
        public long[] px, py;
        public bool[] on;
        public bool ballInHand, breakShot, done;
        public int strokes, fouls, cleared, total, maxStrokes, foul, potted, seconds;
    }

    [Serializable]
    public sealed class FriendInfo
    {
        public string name, handle, avatar, frame;
        public int rating;
        public bool online, me;
    }

    [Serializable]
    public sealed class FriendListInfo { public FriendInfo[] friends; }

    /// <summary>
    /// "Ruh dueli" (asynchronous duel): the page with the player's duels (play, see the result, watch the other run), a
    /// random rival, a challenge to send as a link, and the friends list with a "Çağır" button each. Both players clear
    /// the same rack alone; the server plays and scores every stroke (balls, then strokes + fouls, then time).
    /// </summary>
    public static class GhostPages
    {
        static UiApp _ui;
        static Action<Msg> _send;
        static Action<string> _play;
        static Action<string, int, string> _watch;   // duel, seat, name
        static VisualElement _page;
        static ScrollView _body;

        public static GhostListInfo List;
        public static FriendInfo[] Friends = new FriendInfo[0];
        /// <summary>8-ball or 9-ball: what a new challenge is played in.</summary>
        public static string Game = "8ball";

        public static void Init(UiApp ui, Action<Msg> send, Action<string> play, Action<string, int, string> watch)
        {
            _ui = ui; _send = send; _play = play; _watch = watch;
            Game = PlayerPrefs.GetString("kiy.ghost.game", "8ball");
        }

        /// <summary>Duels waiting for this player's run (the lobby pill's number).</summary>
        public static int Waiting
        {
            get
            {
                int n = 0;
                if (List != null && List.items != null) foreach (GhostDuelInfo d in List.items) if (d.myTurn) n++;
                return n;
            }
        }

        public static void Open()
        {
            _page = Kit.Page(Loc.T("Rəqib onlayn olmasa da"), Loc.T("Ruh"), Loc.T("dueli"), () => { _page = null; _ui.Pop(); }, out _body);
            _page.name = "ghost";
            _send(new Msg { t = "ghost_list" });
            _send(new Msg { t = "friends" });
            Refresh();
            _ui.Push(_page);
        }

        public static bool IsOpen { get { return _page != null && _page.panel != null; } }

        public static void Refresh()
        {
            if (_body == null || (_page != null && _page.panel == null && _body.childCount > 0)) return;
            _body.Clear();

            Label how = Kit.Text(Loc.T("Eyni düzülüşü hər biriniz tək təmizləyir. Server hər zərbəni yoxlayır: çox top, sonra az zərbə (faul +2), sonra az vaxt qalib gəlir."),
                13, Tokens.TextMuted, Kit.Inter(500));
            how.style.whiteSpace = WhiteSpace.Normal;
            how.style.marginTop = 4;
            _body.Add(how);

            _body.Add(Section(Loc.T("Oyun")));
            var games = Wrap();
            games.Add(Chip(Loc.T("8-top · stolu təmizlə"), Game == "8ball", () => Pick("8ball")));
            games.Add(Chip(Loc.T("9-top · sıra ilə"), Game == "9ball", () => Pick("9ball")));
            _body.Add(games);

            VisualElement random = Kit.Button(Loc.T("Təsadüfi rəqib"), "gold", () => _send(new Msg { t = "ghost_random", game = Game }));
            random.style.marginTop = 14;
            _body.Add(random);
            VisualElement link = Kit.Button(Loc.T("Link ilə çağır"), "line", () => _send(new Msg { t = "ghost_create", game = Game }));
            link.style.marginTop = 10;
            _body.Add(link);
            if (List != null)
            {
                Label cap = Kit.Text(Loc.F("Açıq çağırışlar: {0}/{1}", List.open, List.maxOpen), 12, Tokens.TextMuted2, Kit.Inter(600), TextAnchor.MiddleCenter);
                cap.style.marginTop = 8;
                _body.Add(cap);
            }

            if (List != null && List.items != null && List.items.Length > 0)
            {
                _body.Add(Section(Loc.T("Duellərin")));
                foreach (GhostDuelInfo d in List.items) _body.Add(DuelRow(d));
            }

            _body.Add(Section(Loc.T("Dostunu çağır")));
            int shown = 0;
            foreach (FriendInfo f in Friends)
            {
                if (f.me) continue;
                _body.Add(FriendRow(f));
                shown++;
            }
            if (shown == 0)
            {
                Label none = Kit.Text(Loc.T("Dost kodu ilə oynadığın oyunçular burada görünür. Linki isə istənilən adama göndərə bilərsən."), 13, Tokens.TextMuted, Kit.Inter(500));
                none.style.whiteSpace = WhiteSpace.Normal;
                _body.Add(none);
            }
        }

        static void Pick(string game)
        {
            Game = game;
            PlayerPrefs.SetString("kiy.ghost.game", game);
            Refresh();
        }

        static VisualElement FriendRow(FriendInfo f)
        {
            VisualElement row = Kit.Row();
            row.style.height = 56;
            row.Add(Kit.Avatar(f.name, 40, Kit.ColorFor(f.name), false, string.IsNullOrEmpty(f.avatar) ? null : f.avatar));
            row.Add(Kit.Gap(12));
            Label n = Kit.Text(f.name, 15, Tokens.Ivory, Kit.Inter(700));
            n.style.flexGrow = 1;
            row.Add(n);
            string handle = f.handle;
            row.Add(Pill(Loc.T("Çağır"), true, () => _send(new Msg { t = "ghost_create", game = Game, code = handle })));
            return row;
        }

        static VisualElement DuelRow(GhostDuelInfo d)
        {
            VisualElement card = Kit.Card(d.myTurn);
            card.style.paddingLeft = 14; card.style.paddingRight = 14; card.style.paddingTop = 12; card.style.paddingBottom = 12;
            card.style.marginBottom = 10;
            VisualElement top = Kit.Row();
            string rival = d.them == null || string.IsNullOrEmpty(d.them.name)
                ? Loc.T(d.kind == "random" ? "Rəqib axtarılır" : "Link hələ açılmayıb") : d.them.name;
            Label who = Kit.Text(rival, 16, Tokens.Ivory, Kit.Inter(700));
            who.style.flexGrow = 1;
            top.Add(who);
            top.Add(Kit.Caps(Loc.T(d.game == "9ball" ? "9-top" : "8-top"), Tokens.TextMuted, 10));
            card.Add(top);

            Label line = Kit.Text(Status(d), 13, Colour(d), Kit.Inter(600));
            line.style.whiteSpace = WhiteSpace.Normal;
            line.style.marginTop = 4;
            card.Add(line);
            if (d.me != null && d.me.done) card.Add(Numbers(Loc.T("Sən"), d.me, d.total));
            if (d.them != null && d.them.done && d.me != null && (d.me.done || d.status != "open")) card.Add(Numbers(d.them.name ?? "", d.them, d.total));

            VisualElement acts = Kit.Row();
            acts.style.marginTop = 10;
            string id = d.id;
            if (d.myTurn) acts.Add(Pill(Loc.T(d.me != null && d.me.played ? "Davam et" : "Oyna"), true, () => _play(id)));
            bool seeOther = d.them != null && d.them.played && (d.status != "open" || (d.me != null && d.me.done));
            if (seeOther)
            {
                int seat = 1 - d.seat;
                string name = d.them.name;
                acts.Add(Pill(Loc.T("Onun oyununa bax"), false, () => _watch(id, seat, name)));
            }
            if (d.me != null && d.me.played && d.me.done) { int mine = d.seat; acts.Add(Pill(Loc.T("Özünə bax"), false, () => _watch(id, mine, Loc.T("Sən")))); }
            if (d.kind == "link" && d.status == "open" && d.me != null && d.me.done && (d.them == null || string.IsNullOrEmpty(d.them.name)))
                acts.Add(Pill(Loc.T("Göndər"), false, () => Share(d)));
            if (acts.childCount > 0) card.Add(acts);
            return card;
        }

        static string Status(GhostDuelInfo d)
        {
            switch (d.status)
            {
                case "done":
                    string r = d.result == "win" ? Loc.T("Qalib gəldin") : d.result == "loss" ? Loc.T("Uduzdun") : Loc.T("Heç-heçə");
                    return d.reward > 0 ? r + " · " + Loc.F("+{0} Təbaşir", d.reward) : r;
                case "expired": return Loc.T("Vaxt doldu");
                case "pool": return Loc.T("Qaçışın hovuzdadır: rəqiblər onunla yarışacaq");
            }
            string left = Hours(d.secondsLeft);
            if (d.myTurn) return Loc.F("Növbə səndədir · {0}", left);
            if (d.me != null && d.me.done) return Loc.F("Rəqib oynayır · {0}", left);
            return Loc.F("Rəqib əvvəl oynayır · {0}", left);
        }

        static Color Colour(GhostDuelInfo d)
        {
            if (d.status == "done") return d.result == "win" ? Tokens.Emerald : d.result == "loss" ? Tokens.Ruby : Tokens.Ivory2;
            return d.myTurn ? Tokens.GoldText : Tokens.TextMuted;
        }

        static string Hours(int seconds)
        {
            int h = seconds / 3600, m = seconds % 3600 / 60;
            return h > 0 ? Loc.F("{0} saat qalıb", h) : Loc.F("{0} dəq qalıb", Mathf.Max(1, m));
        }

        static VisualElement Numbers(string who, GhostSideInfo s, int total)
        {
            VisualElement row = Kit.Row();
            row.style.marginTop = 6;
            Label n = Kit.Text(who, 12, Tokens.TextMuted, Kit.Inter(600));
            n.style.width = 110;
            row.Add(n);
            row.Add(Kit.Text(Loc.F("{0}/{1} top · {2} zərbə · {3} faul · {4} san", s.cleared, total, s.strokes, s.fouls, s.seconds), 12, Tokens.Ivory2, Kit.Inter(600)));
            return row;
        }

        /// <summary>The challenge's link through the phone's share sheet (the web page opens kiy://ghost/&lt;id&gt;).</summary>
        public static void Share(GhostDuelInfo d)
        {
            string url = (RemoteArt.HttpBase(Net.Url) ?? "") + d.url;
            if (!NativeShare.Share(Loc.T("Kiy-də Ruh dueli: eyni stolu məndən yaxşı təmizləyə bilərsən?"), url, url))
                _ui.Toast(Loc.T("Link kopyalandı: göndər, dostun oyunda açsın"), Notice.Kind.Info, 3f);
        }

        /// <summary>The connection, for the link's web address (set by MatchGame).</summary>
        public static GameClient Net;

        // ---------------------------------------------------------------- pieces

        static VisualElement Pill(string text, bool gold, Action tap)
        {
            var pill = Kit.Row();
            pill.style.height = 32; pill.style.paddingLeft = 14; pill.style.paddingRight = 14; pill.style.marginRight = 8;
            pill.style.justifyContent = Justify.Center;
            Kit.Radius(pill, 16);
            if (gold) pill.style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.99f, 0.91f, 0.71f), new Color(0.85f, 0.66f, 0.31f), true));
            else { pill.style.backgroundColor = Tokens.Surface2; Kit.Border(pill, 1, Tokens.Hairline2); }
            pill.Add(Kit.Text(text, 13, gold ? new Color(0.14f, 0.09f, 0.02f) : Tokens.Ivory2, Kit.Inter(700), TextAnchor.MiddleCenter));
            Kit.Tap(pill, tap);
            return pill;
        }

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
            chip.Add(Kit.Text(text, 14, on ? new Color(0.14f, 0.09f, 0.02f) : Tokens.Ivory2, Kit.Inter(600)));
            Kit.Tap(chip, tap);
            return chip;
        }

        /// <summary>
        /// The lobby's "Ruh dueli" pill: the number of duels waiting for the player. It sits in the hero card's empty top
        /// right corner, above the table art and clear of the season line on the left.
        /// </summary>
        public static void LobbyPill(DesignView v)
        {
            VisualElement old = v.Root.Q("ghost-pill");
            if (old != null) old.RemoveFromHierarchy();
            var pill = Kit.Row();
            pill.name = "ghost-pill";
            const float w = 124, h = 28;
            Kit.Abs(pill, 390 - Tokens.SpaceScreenX - 14 - w, 134, w, h);
            pill.style.paddingLeft = 10; pill.style.paddingRight = 10;
            pill.style.justifyContent = Justify.Center;
            Kit.Radius(pill, h / 2f);
            Kit.Border(pill, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.55f));
            pill.style.backgroundColor = new Color(0.067f, 0.063f, 0.067f, 0.85f);
            int n = Waiting;
            pill.Add(Kit.Text(n > 0 ? Loc.F("Ruh dueli · {0}", n) : Loc.T("Ruh dueli"), 13, n > 0 ? Tokens.GoldHi : Tokens.Ivory2, Kit.Inter(700), TextAnchor.MiddleCenter));
            Kit.Tap(pill, Open);
            v.Root.Add(pill);
        }
    }
}
