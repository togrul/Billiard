using System.Collections.Generic;
using Kiy.Core;
using Kiy.Design;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Kiy
{
    /// <summary>
    /// The game screen. Two ways to drive it:
    /// - Practice: everything on the device, the Core plays the bot and applies the rules.
    /// - Online: the server is the referee. This device sends what the player wants to do and
    ///   animates strokes with the same Core; after every stroke it takes the server's table as the
    ///   truth and checks that its own animation ended on the same fingerprint.
    /// </summary>
    public sealed partial class MatchGame : MonoBehaviour
    {
        public GameArt Art;
        public Camera Cam;

        const float CameraFov = 26f, StrikeTime = 0.09f, DropTime = 0.3f, TurnSeconds = 30f, AimSendEvery = 0.1f;
        const int MaxStepsPerFrame = 60;
        const float VersusSeconds = 3f;

        enum Mode { Practice, Online }
        enum Phase { Home, Aiming, Striking, Rolling, Waiting, Over }
        enum Drag { None, Aim, Power, Wheel, Spin, Place }

        TableSpec _spec;
        PhysicsParams _p;
        Ball[] _balls;
        ShotSim _sim;
        Rules _rules;
        Rng _rng;
        float _radius;

        Transform _world;
        Transform[] _ballT, _shadowT;
        Quaternion[] _spinRot;
        float[] _drop;          // seconds since the ball dropped, -1 while on the table
        Vector3[] _dropFrom;
        CueView _cue;
        AimGuide _guide;
        UiApp _ui;
        MatchHud _hud;
        Looks _looks;
        RenderTexture _tableRt;
        IapStore _iap;
        Sfx _sfx;
        GameClient _net;
        string _myCue, _oppCue;   // cues on show in this match
        // what each seat wears in this match (slot → item): cue, aim line, trail and pocket effect follow the shooter
        readonly Dictionary<string, string>[] _seatLook = { new Dictionary<string, string>(), new Dictionary<string, string>() };
        CosmeticFx _fx;
        CameraRig _rig;
        // two-finger zoom and pan of the table, and the double tap that brings back the whole table
        bool _gesture;
        float _pinchStart = -1f, _lastTapAt = -10f;
        Vector2 _pinchMid, _lastTapPos;

        Mode _mode;
        Phase _phase = Phase.Home;
        Drag _drag;
        int _you;                       // the seat of this device in the rules
        string _opponentName = "";
        float _aim = Mathf.PI / 2, _power, _strikeClock, _aimGrabOffset, _wheelTurns, _lastAspect;
        Vector2 _spin, _pressPos, _lastPos;
        double _simClock;
        int _eventsSeen;
        bool _built, _groupsAnnounced;
        // the game being played (8-ball, 9-ball, free pyramid) and the ball the cue strikes (always the cue ball
        // except in pyramid, where the player taps the ball to strike)
        GameMode _game = GameMode.EightBall, _builtGame;
        int _striker;
        GameMode _friendGame = GameMode.EightBall;
        bool _strikerHinted;

        // the stroke being animated: what is struck, and (online) the server's verdict on it
        Shot _shot;
        DailyShotInfo _puzzle;
        bool _pushAsked;   // playing today's Günün zərbəsi (one shot on its own layout)
        bool _shotPlacesCue;
        FxVec2 _shotCue;
        Msg _verdict;                   // server message for the stroke being animated
        bool _awaitingEcho;             // we sent a stroke and have not heard back yet
        string _localHash;
        Msg _lastState;                 // last table the server confirmed
        int _mismatches;

        // online timing and live aiming
        double _deadlineAt = -1;
        float _aimSendClock, _aimTarget = float.NaN;
        readonly List<GameClient.Incoming> _inbox = new List<GameClient.Incoming>();
        GameClient.Link _shownLink = (GameClient.Link)(-1);
        string _myName = "Sən";
        int _myRating = 1000;

        // screens around the match
        int _practiceLevel = 1;
        bool _searching;
        double _searchStarted, _versusEnds = -1, _matchStarted;
        Label _versusCount;
        string _itemOpen;                 // the item on the item page
        string _beforeItem;               // the screen under it (the store, or the profile with its collection)
        float _buyArmed = -10f;
        Dictionary<VisualElement, string> _shopTargets = new Dictionary<VisualElement, string>();
        string _shelf = "Vitrin";
        Label _friendCode;
        bool _lastWasPractice;
        bool _lastWasCup;
        bool _spectating;               // watching someone else's match: no input, both names from the server
        string[] _seatNames = { "", "" };
        ReportInfo _pendingReport;   // a match report that arrived before the result screen was up
        Msg _lastEnd;

        // for the result screen
        int _myShots, _myPots, _run, _bestRun;

        // the practice bot's turn, acted out so the player can follow it
        float _botClock, _botAimFrom, _botAimTo, _botPower;
        bool _botReady;
        BotDecision _botDecision;

        // only a session that vanishes in the foreground is reported as a crash
        void OnApplicationPause(bool paused) { CrashReporter.Foreground(!paused, _ui != null && _ui.Current != null ? _ui.Current.Screen : ""); }

        void OnApplicationQuit() { CrashReporter.Foreground(false); }

        void Awake()
        {
            CrashReporter.Install();
            // kiy://watch/<id> links open a shared stroke (at start, or while running)
            Application.deepLinkActivated += OnDeepLink;
            if (!string.IsNullOrEmpty(Application.absoluteURL)) OnDeepLink(Application.absoluteURL);
            InstallReferrer.Start();   // Android: a friend's invite that came through Google Play (MatchGame.Social)
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            _looks = new Looks(Art);   // before the world is built: meshes take its material copies
            BuildWorld();
            _sfx = new Sfx(gameObject);
            _ui = new UiApp(gameObject);
            _ui.Link = OnLink;
            _ui.Shown += Fill;
            _hud = new MatchHud(_ui);
            var iapFlag = Resources.Load<TextAsset>("iap");
            if (iapFlag != null && iapFlag.text.Trim() == "1")
                _iap = new IapStore(Catalog.GoldPacks, (store, product, receipt) => _net.Send(new Msg { t = "iap", store = store, product = product, receipt = receipt }));
            _net = GameClient.ForThisDevice();
            _net.Start();
            RemoteArt.Start(this, _net.Url);   // store art, new and changed cosmetic pictures from the server (ArtLoader)
            ArtLoader.Hook();                  // pictures that arrive fade in on the screens showing their placeholder
            // progression: pages drawn in code, the designed screens' live numbers, celebrations, languages
            Pages.Init(_ui, m => { if (Online()) _net.Send(m); }, () => GameClient.Now);
            Screens.InitProgress(_ui, m => { if (Online()) _net.Send(m); }, () => GameClient.Now);
            Celebrate.Init(_ui);
            MapPage.Init(_ui);
            TourPage.Init(_ui, StartTour);
            SocialPages.Init(_ui, m => { if (Online()) _net.Send(m); });
            GhostInit();
            StorePages.Init(_ui, m => { if (Online()) _net.Send(m); }, product => { if (Online()) BuyGold(product); }, OpenItem);
            StorePages.RestorePurchases = () => { if (_iap != null) _iap.Restore(); else _ui.Toast(Loc.T("Bu cihazda mağaza alışı yoxdur")); };
            StorePages.StorePrice = product => _iap != null ? _iap.Price(product) : null;
            _ui.Shown += v => { if (v != null && v.Screen == "Lobbi") StorePages.VipLobby(); };   // VIP: today's gold
            Prog.Reported += OnReport;
            Prog.Changed += () =>
            {
                DesignView cur = _ui.Current;
                if (cur != null && cur.Screen != MatchHud.Screen && cur.Screen != "VS" && cur.Screen != "Netice" && cur.Screen != "Splash") FillProgress(cur);
            };
            Loc.Changed += () => { _ui.Pop(true); _ui.Rebuild(); _hud = new MatchHud(_ui); };
            if (Debug.isDebugBuild) SelfCheck();
            _practiceLevel = PlayerPrefs.GetInt("kiy.level", 1);
            if (PlayerPrefs.GetInt("kiy.started", 0) == 1) GoHome();
            else { Cam.enabled = false; _ui.Show("Splash"); }
        }

        void OnDestroy() { _net?.Dispose(); }

        /// <summary>
        /// A link in a designed screen was tapped. Links that mean an action (queue, practice, buy, delete…)
        /// are done here; the rest just change the screen.
        /// </summary>
        bool OnLink(string screen, string target, string label)
        {
            // shop cards open their own item (OpenShop wires each card); the design's link would open a blank page
            if (screen == "Magaza" && target == "KiyDetal") return true;
            if (target == "Dostlar") _friendGame = screen == "Rejimler" ? Pick : GameMode.EightBall;   // the modes screen duels in the game picked there
            if (target == "Dostlar" && screen == "Rejimler" && !RulesSeen(Pick)) { _ui.Show("Dostlar"); ShowRules(Pick); return true; }
            switch (screen + "|" + label)
            {
                case "Splash|Qonaq kimi başla":
                    PlayerPrefs.SetInt("kiy.started", 1);
                    PlayerPrefs.Save();
                    GoHome();
                    if (!TutorialDone) StartTutorial();   // a new player learns the table first
                    return true;
                case "Splash|Apple ilə davam et":
                case "Splash|Google ilə davam et":
                case "Ayarlar|Google":
                case "Ayarlar|Apple":
                    _ui.Toast("Hesab bağlama tezliklə; indi qonaq hesabı ilə oynayırsan");
                    return true;
                case "Rejimler|Reytinqli duel":
                    WithRules(Pick, () => Queue(Pick));   // a game played for the first time: its rules first
                    return true;
                case "Rejimler|Ləğv et":
                    _net.Send(new Msg { t = "cancel" });
                    _searching = false;
                    Screens.Searching(_ui.Current, false);
                    return true;
                case "Rejimler|Başla":
                    if (!TutorialDone && Pick == GameMode.EightBall) StartTutorial(); else WithRules(Pick, () => StartPractice(Pick));
                    return true;
                case "Netice|Revanş":
                    if (TourRematch()) return true;
                    if (_lastWasCup && _mode == Mode.Online) { _ui.Show("Turnirler"); Pages.Cup(); return true; }
                    if (_lastWasPractice) StartPractice(_game);
                    else { _ui.Show("Rejimler"); Queue(_game); }
                    return true;
                case "Netice|Lobbiyə qayıt":
                    if (TourBack()) return true;
                    GoHome();
                    // levels gained: the map opens and the pin walks to its new place
                    if (MapPage.HasNews) MapPage.Open();
                    return true;
                case "KiyDetal|":
                    if (target == "Magaza") { _ui.Show(_beforeItem ?? "Magaza"); return true; }
                    TryOn(_itemOpen);
                    return true;
                case "Ayarlar|Hesabı sil":
                    StorePages.Ask(Loc.T("Hesab silinsin?"), Loc.T("Hesab, reytinq, əşyalar və alınan Qızıl həmişəlik silinəcək. Bunu geri qaytarmaq olmur."),
                        Loc.T("Hesabı sil"), true, () => { if (Online()) _net.Send(new Msg { t = "delete_account" }); });
                    return true;
                case "Ayarlar|Alışları bərpa et":
                    if (_iap != null) _iap.Restore();
                    _ui.Toast(Loc.T(_iap != null ? "Alışlar mağazadan yoxlanılır" : "Bu cihazda mağaza alışı yoxdur"));
                    return true;
                case "Turnirler|Canlı · Bakı kuboku finalı":
                    if (!Online()) return true;
                    LiveRoom live = Prog.Live != null && Prog.Live.rooms != null && Prog.Live.rooms.Length > 0 ? Prog.Live.rooms[0] : null;
                    // nothing live: the card is the weekly contest, else the most watched shared stroke
                    if (live == null && Weekly.Info != null) { OpenWeekly(); return true; }
                    if (live == null && Prog.ShotWeek != null) { _net.Send(new Msg { t = "watch", code = Prog.ShotWeek.id }); return true; }
                    _net.Send(new Msg { t = "spectate", code = live != null ? live.id : "" });
                    return true;
                case "Ayarlar|Dil":
                    Loc.Next();
                    _ui.Toast(Loc.LangName);
                    return true;
                case "Dostlar|Qəbul":
                case "Dostlar|Duel":
                case "Dostlar|İzlə":
                case "GununZerbesi|Zərbəni qur":
                    if (Weekly.Mode) WeeklyButton(); else StartPuzzle();
                    return true;
            }
            if (target == "#") { _ui.Toast("Tezliklə"); return true; }
            if (target == "Magaza") { OpenShop("Vitrin"); return true; }
            if (target == "Lobbi" && screen != "Splash") { GoHome(); return true; }
            return false;
        }

        bool Online()
        {
            if (_net.Status == GameClient.Link.Online) return true;
            _ui.Toast("Serverə qoşulmaq olmur");
            return false;
        }

        /// <summary>A screen went up: put live data in it.</summary>
        void Fill(DesignView v)
        {
            CrashReporter.OnScreen(v.Screen);
            FillScreen(v);
            Screens.BakedWords(v);
        }

        string _trackedScreen;

        void FillScreen(DesignView v)
        {
            if (v.Screen != _trackedScreen) { _trackedScreen = v.Screen; Track("screen", "name=" + v.Screen); }
            if (v.Screen != "GununZerbesi") Weekly.Mode = false;   // the daily screen shows the week's puzzle only when opened for it
            WireGold(v);
            switch (v.Screen)
            {
                case "Lobbi":
                    Screens.Lobbi(v); FillProgress(v); GhostLobby(v);
                    DailyShotInfo ds = Prog.DShot;
                    v.SetText("Yeni · 6 gün", ds == null ? Loc.T("Yeni") : ds.solvedToday >= 4 ? Loc.T("Həll olundu ✓")
                        : ds.solvedToday > 0 ? Loc.F("{0}/4 həll · {1} gün", ds.solvedToday, ds.streak) : ds.streak > 0 ? Loc.F("Yeni · {0} gün", ds.streak) : Loc.T("Yeni"));
                    break;
                case "GununZerbesi":
                    if (FillWeekly(v)) break;
                    Screens.DailyShot(v, PickPuzzleTable);
                    Screens.WeeklyEntry(v, OpenWeekly);
                    AskPuzzle(false);
                    AskWeekly(false);
                    break;
                case "Turnirler":
                    FillProgress(v);
                    if (_net.Status == GameClient.Link.Online) { _net.Send(new Msg { t = "progress" }); _net.Send(new Msg { t = "live" }); _net.Send(new Msg { t = "shot_week" }); AskWeekly(false); }
                    break;
                case "KlubPass": FillProgress(v); break;
                case "Rejimler":
                    Screens.Level(v, _practiceLevel);
                    Screens.Searching(v, _searching, (float)(GameClient.Now - _searchStarted));
                    WireLevels(v);
                    WireCancel(v);
                    GamePicker(v);
                    TourEntry(v);
                    break;
                case "ProfilOtagi": Screens.Profile(v); WireRename(v); WireAvatar(v); FillProgress(v); break;
                case "Liqalar":
                    Screens.League(v); FillProgress(v);
                    if (_net.Status == GameClient.Link.Online) _net.Send(new Msg { t = "leaderboard", code = Prog.BoardScope, game = Prog.BoardGame });
                    break;
                case "Ayarlar":
                    Screens.Settings(v, Me.Id, PlayerPrefs.GetInt("kiy.zoom", 1) == 1, PlayerPrefs.GetInt("kiy.vibrate", 1) == 1);
                    WireToggles(v);
                    A11y.SettingsButton(v, _ui);
                    break;
                case "Dostlar":
                    _friendCode = Screens.Friends(v);
                    if (Online()) _net.Send(new Msg { t = "friend_create", game = Games.Name(_friendGame) });
                    if (_friendGame != GameMode.EightBall) _ui.Toast(Loc.F("Bu kodla {0} oynanılır", Loc.T(GameTitle(_friendGame))));
                    WireFriends(v);
                    break;
                case "KiyDetal": FillItem(); break;
            }
        }

        /// <summary>The numbers that come from progression (season, quests, pass, league table, tournaments).</summary>
        void FillProgress(DesignView v)
        {
            switch (v.Screen)
            {
                case "Lobbi": Screens.LobbyProgress(v); break;
                case "Liqalar": Screens.LeagueTable(v); break;
                case "Turnirler": Screens.Tournaments(v); break;
                case "KlubPass": Screens.Pass(v); break;
                case "ProfilOtagi": Screens.ProfileProgress(v); break;
            }
        }

        /// <summary>Something paid out (a match, a claim, a cup place): the result screen counts it up, banners follow.</summary>
        void OnReport(ReportInfo r)
        {
            if (r.kind == "match" && !_ui.IsOn("Netice")) { _pendingReport = r; return; }
            if (r.kind == "match" && PlayMoment(_ui.Current, r)) return;
            Celebrate.Result(r.kind == "match" ? _ui.Current : null, r);
        }

        /// <summary>Asan / Orta / Çətin and the cancel button carry no link in the design; they get their taps here.</summary>
        void WireLevels(DesignView v)
        {
            string[] names = { "Asan", "Orta", "Çətin" };
            for (int i = 0; i < 3; i++)
            {
                Label l = v.Text(names[i]);
                if (l == null || l.userData == null || l.parent.ClassListContains("wired")) continue;
                int level = i;
                VisualElement hit = l.parent;
                hit.AddToClassList("wired");
                hit.pickingMode = PickingMode.Position;
                l.pickingMode = PickingMode.Position;
                l.RegisterCallback<ClickEvent>(ev =>
                {
                    _practiceLevel = level;
                    PlayerPrefs.SetInt("kiy.level", level);
                    PlayerPrefs.Save();
                    Screens.Level(v, level);
                });
            }
        }

        void WireCancel(DesignView v)
        {
            Label l = v.Text("Ləğv et");
            if (l == null || l.ClassListContains("wired")) return;
            l.AddToClassList("wired");
            VisualElement button = l.parent;
            button.pickingMode = PickingMode.Position;
            button.RegisterCallback<ClickEvent>(ev => OnLink("Rejimler", "", "Ləğv et"));
        }

        void WireToggles(DesignView v)
        {
            foreach (string row in new[] { "Zərbədə yaxınlaşma", "Vibrasiya" })
            {
                Label l = v.Text(row);
                if (l == null || l.ClassListContains("wired")) continue;
                l.AddToClassList("wired");
                string key = row == "Vibrasiya" ? "kiy.vibrate" : "kiy.zoom";
                VisualElement r = l.parent;
                r.pickingMode = PickingMode.Position;
                r.RegisterCallback<ClickEvent>(ev =>
                {
                    int on = 1 - PlayerPrefs.GetInt(key, 1);
                    PlayerPrefs.SetInt(key, on);
                    Screens.Toggle(v, row, on == 1);
                });
            }
        }

        /// <summary>
        /// The name on the profile is tappable: a field takes its place with the same font, and Return
        /// (or tapping elsewhere) sends it. The server cleans the name and answers with a new profile.
        /// </summary>
        /// <summary>The gold balance of a designed screen (the design's sample "860": lobby, shop) opens the gold packs.</summary>
        void WireGold(DesignView v)
        {
            Label gold = v.Text("860");
            VisualElement pill = gold != null ? gold.parent : null;
            if (pill == null || pill.ClassListContains("wired-gold")) return;
            pill.AddToClassList("wired-gold");
            Kit.Tap(pill, () => StorePages.GoldShop());
        }

        /// <summary>The profile's avatar opens the avatar studio (animated pictures and frames); a small gold pen says so.</summary>
        void WireAvatar(DesignView v)
        {
            VisualElement av = v.Around("T", "av");
            if (av == null || av.ClassListContains("wired")) return;
            av.AddToClassList("wired");
            float d = av.style.width.value.value;
            var pen = new PenBadge();
            Kit.Abs(pen, d - 22, d - 22, 24, 24);
            av.style.overflow = Overflow.Visible;
            av.Add(pen);
            Kit.Tap(av, () => StorePages.Studio());
        }

        /// <summary>A gold disc with a dark pen on it: "change this".</summary>
        sealed class PenBadge : VisualElement
        {
            public PenBadge()
            {
                name = "pen";
                pickingMode = PickingMode.Ignore;
                style.backgroundImage = new StyleBackground(Kit.Gradient(new Color(0.94f, 0.80f, 0.52f), new Color(0.72f, 0.54f, 0.24f), true));
                Kit.Radius(this, 12);
                Kit.Border(this, 1.5f, Tokens.Ink);
                generateVisualContent += mgc =>
                {
                    var p = mgc.painter2D;
                    var ink = new Color(0.12f, 0.08f, 0.03f);
                    p.lineCap = LineCap.Round;
                    p.strokeColor = ink;
                    p.lineWidth = 2.6f;
                    p.BeginPath(); p.MoveTo(new Vector2(8.5f, 15.5f)); p.LineTo(new Vector2(15.5f, 8.5f)); p.Stroke();
                    p.fillColor = ink;
                    p.BeginPath(); p.MoveTo(new Vector2(6.2f, 17.8f)); p.LineTo(new Vector2(7.2f, 14.2f)); p.LineTo(new Vector2(9.8f, 16.8f)); p.ClosePath(); p.Fill();
                };
            }
        }

        void WireRename(DesignView v)
        {
            Label name = v.Text("Toğrul");
            if (name == null || name.ClassListContains("wired")) return;
            name.AddToClassList("wired");
            name.pickingMode = PickingMode.Position;
            name.RegisterCallback<PointerUpEvent>(_ =>
            {
                if (name.parent.Q<TextField>("rename") != null) return;
                var field = new TextField { name = "rename", value = "", maxLength = 16 };
                field.textEdition.placeholder = Me.Name;   // typing starts fresh; the old name shows faintly
                field.style.position = Position.Absolute;
                // the design leaves ~165pt before the "Vitrini düzəlt" button; a little taller than the label so the glyphs aren't cut
                float h = name.resolvedStyle.height;
                field.style.left = name.style.left; field.style.top = name.style.top.value.value - 6f;
                field.style.width = 165; field.style.height = h + 12f;
                field.style.marginLeft = 0; field.style.marginTop = 0; field.style.marginRight = 0; field.style.marginBottom = 0;
                VisualElement box = field.Q(className: TextField.inputUssClassName);
                if (box != null)
                {
                    box.style.backgroundColor = new Color(1f, 1f, 1f, 0.06f);
                    box.style.borderTopWidth = 0; box.style.borderRightWidth = 0; box.style.borderLeftWidth = 0;
                    box.style.borderBottomWidth = 1; box.style.borderBottomColor = Tokens.GoldText;
                    box.style.color = name.resolvedStyle.color;
                    box.style.paddingLeft = 4; box.style.paddingRight = 4; box.style.paddingTop = 0; box.style.paddingBottom = 0;
                    box.style.unityTextAlign = TextAnchor.MiddleLeft;
                    box.style.unityFontDefinition = name.style.unityFontDefinition;
                    box.style.fontSize = name.resolvedStyle.fontSize * 0.8f;
                    box.style.borderTopLeftRadius = 6; box.style.borderTopRightRadius = 6;
                }
                field.style.unityFontDefinition = name.style.unityFontDefinition;
                field.style.fontSize = name.resolvedStyle.fontSize * 0.8f;
                name.style.visibility = Visibility.Hidden;
                name.parent.Add(field);
                bool done = false;
                void Finish()
                {
                    if (done) return;
                    done = true;
                    string typed = field.value.Trim();
                    field.RemoveFromHierarchy();
                    name.style.visibility = Visibility.Visible;
                    if (typed.Length == 0 || typed == Me.Name) return;
                    if (!Online()) return;
                    name.text = typed;
                    _net.Send(new Msg { t = "rename", name = typed });
                }
                field.RegisterCallback<KeyDownEvent>(ev => { if (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter) Finish(); });
                field.RegisterCallback<FocusOutEvent>(_ => Finish());
                field.schedule.Execute(() => field.Focus());
            });
        }

        void WireFriends(DesignView v)
        {
            TextField field = v.Input();
            if (field == null || field.ClassListContains("wired")) return;
            field.AddToClassList("wired");
            field.maxLength = 5;
            field.RegisterCallback<KeyDownEvent>(ev =>
            {
                if (ev.keyCode != KeyCode.Return && ev.keyCode != KeyCode.KeypadEnter) return;
                JoinFriend(field.value);
            });
            field.RegisterValueChangedCallback(ev =>
            {
                string code = ev.newValue.Trim().ToUpperInvariant();
                if (code.Length == 5) JoinFriend(code);
            });
            // copy puts the code on the clipboard; share (the right one of the pair) opens the phone's share sheet
            var ibs = new List<KeyValuePair<VisualElement, DNode>>();
            foreach (VisualElement ib in v.ByClass("ib"))
            {
                // the back button is a design link; copy and share are the two icon buttons without one
                int id;
                DNode d = ib.name.Length > 1 && int.TryParse(ib.name.Substring(1), out id) ? v.Data(id) : null;
                if (ib.ClassListContains("wired") || d == null || !string.IsNullOrEmpty(d.href)) continue;
                ibs.Add(new KeyValuePair<VisualElement, DNode>(ib, d));
            }
            foreach (var p in ibs)
            {
                VisualElement ib = p.Key;
                bool share = ibs.Exists(o => o.Value.parent == p.Value.parent && o.Value.x < p.Value.x);
                ib.AddToClassList("wired");
                ib.pickingMode = PickingMode.Position;
                ib.RegisterCallback<ClickEvent>(ev =>
                {
                    if (_friendCode == null || _friendCode.text.Contains("·  ·")) return;
                    string code = _friendCode.text.Replace(" ", "").Replace("KIY·", "");
                    if (share) { ShareInvite(code); return; }   // the link opens the game at this code (MatchGame.Social)
                    if (!share) GUIUtility.systemCopyBuffer = code;
                    _ui.Toast("Kod köçürüldü: dostuna göndər");
                });
            }
        }

        void JoinFriend(string code)
        {
            code = code.Trim().ToUpperInvariant();
            if (code.Length != 5) { _ui.Toast("Kod 5 simvoldur"); return; }
            if (Online()) _net.Send(new Msg { t = "friend_join", code = code });
        }

        // ---------------------------------------------------------------- shop

        void OpenShop(string shelf)
        {
            if (!Online()) return;
            _shelf = shelf;
            _net.Send(new Msg { t = "profile" });
            DesignView v = _ui.Show("Magaza");
            _shopTargets = Screens.Shop(v, System.DateTime.UtcNow.DayOfYear);
            foreach (var kv in _shopTargets)
            {
                VisualElement card = kv.Key;
                if (card.ClassListContains("wired")) continue;
                card.AddToClassList("wired");
                card.pickingMode = PickingMode.Position;
                card.RegisterCallback<ClickEvent>(ev =>
                {
                    string id = _shopTargets.ContainsKey(card) ? _shopTargets[card] : null;
                    if (id == null) return;
                    if (id.StartsWith("shelf:")) StorePages.Shelf(id.Substring(6));
                    else if (id.StartsWith("bundle:")) StorePages.Bundle(id.Substring(7));
                    else OpenItem(id);
                });
            }
        }

        void OpenItem(string id)
        {
            if (id == null) return;
            _itemOpen = id;
            _buyArmed = -10f;
            _beforeItem = _ui.Current != null && _ui.Current.Screen != "KiyDetal" ? _ui.Current.Screen : _beforeItem;
            if (_ui.PageOpen) _ui.HidePages();
            _ui.Show("KiyDetal");
            WireBuy(_ui.Current);
            FillItem();   // Show doesn't refill a screen that is already up
        }

        void FillItem()
        {
            CatalogEntry item = Catalog.Get(_itemOpen);
            if (item == null) return;
            int serial;
            Me.Owned.TryGetValue(item.id, out serial);
            Screens.Item(_ui.View("KiyDetal"), item, OwnsAll(item), Me.Wears(item), serial, Time.unscaledTime - _buyArmed < 3f);
        }

        /// <summary>Owned: the item itself, or for the emote pack every emote in it.</summary>
        static bool OwnsAll(CatalogEntry item)
        {
            if (item.type != "emote_pack") return Me.Owns(item.id);
            foreach (CatalogEntry e in Catalog.Items) if (e.pack == item.id && !Me.Owns(e.id)) return false;
            return true;
        }

        /// <summary>Buying takes a second tap to confirm (HANDOFF §6 Əşya: a confirmation before the purchase).</summary>
        void WireBuy(DesignView v)
        {
            Label act = v.Text("· Al");
            if (act == null) return;
            VisualElement button = act.parent;
            if (button.ClassListContains("wired")) { FillItem(); return; }
            button.AddToClassList("wired");
            button.pickingMode = PickingMode.Position;
            button.RegisterCallback<ClickEvent>(ev =>
            {
                CatalogEntry item = Catalog.Get(_itemOpen);
                if (item == null || !Online()) return;
                if (OwnsAll(item))
                {
                    if (item.type == "emote_pack" || item.type == "collection_aura") return;
                    if (item.type == "emote") { if (Me.EmoteSlot(item.id) == null) StorePages.EmoteSlots(item); return; }
                    if (Me.Wears(item)) { if (Screens.Optional(item)) _net.Send(new Msg { t = "equip", code = "", slot = item.slot }); return; }
                    _net.Send(new Msg { t = "equip", code = item.id, slot = item.slot });
                    return;
                }
                if (!item.ForSale) { _ui.Toast(StorePages.HowToGet(item)); return; }
                int have = item.gold > 0 ? Me.Gold : Me.Chalk, price = item.Price;
                if (have < price) { _ui.Toast(item.gold > 0 ? "Qızıl çatmır" : "Təbaşir çatmır: matç oyna"); if (item.gold > 0) StorePages.GoldShop(); return; }
                // the confirmation panel: the item, its price, what is left after
                Texture2D tex = item.type == "cue" ? Catalog.Art(item.id) : Catalog.Card(item.id);
                VisualElement art = Kit.Picture(tex, item.type == "cue" ? 280 : 200, item.type == "cue" ? 40 : 110);
                if (item.type == "cue") StorePages.Fit(art); else StorePages.Cover(art);
                Kit.Radius(art, 12);
                CatalogEntry buying = item;
                StorePages.Confirm(art, item.Name, Catalog.RarityName(item.rarity) + " · " + Catalog.SlotName(item.type), item.chalk, item.gold, null,
                    () => { if (Online()) _net.Send(new Msg { t = "buy", code = buying.id, key = System.Guid.NewGuid().ToString("N") }); });
            });
            FillItem();
        }

        /// <summary>
        /// Real builds go through the phone's store. Development builds (no store set up) send a made-up
        /// receipt that only a server started with Store:AllowFake=true accepts.
        /// </summary>
        void BuyGold(string product)
        {
            if (_iap != null)
            {
                if (!_iap.Buy(product)) _ui.Toast("Mağaza hələ hazır deyil");
                return;
            }
            _net.Send(new Msg { t = "iap", store = "fake", product = product, receipt = "fake:" + System.Guid.NewGuid().ToString("N") });
        }

        /// <summary>The table shows what this player owns and wears.</summary>
        void ApplyMyLooks()
        {
            _looks.Table(Me.Equipped("table"));
            GameBalls(Me.Equipped("balls"));
            _looks.Cue(Me.Equipped("cue"));
        }

        /// <summary>The view button's label.</summary>
        void ApplyView()
        {
            _hud.SetViewButton(CameraRig.Name(_rig.Mode), () =>
            {
                CameraRig.View v = _rig.Next();
                TutorialViewChanged();
                ApplyView();
                _hud.Toast(CameraRig.Name(v));
            });
        }

        void SetSeatLooks(Dictionary<string, string> seat0, Dictionary<string, string> seat1)
        {
            _seatLook[0] = seat0 ?? new Dictionary<string, string>();
            _seatLook[1] = seat1 ?? new Dictionary<string, string>();
        }

        /// <summary>What a seat wears in a slot (the default when the server sent nothing for it); null for an empty optional slot.</summary>
        string Look(int seat, string slot)
        {
            string v;
            if (seat >= 0 && seat < 2 && _seatLook[seat].TryGetValue(slot, out v) && !string.IsNullOrEmpty(v)) return v;
            return Catalog.DefaultFor(slot);
        }

        /// <summary>Table, balls, cue and guide. Also called by the editor to render preview shots.</summary>
        public void BuildWorld()
        {
            if (_built) return;
            _built = true;
            _builtGame = _game;
            _spec = Games.Table(_game);
            _p = Games.Physics(_game);
            _radius = _p.BallRadius.ToFloat();
            _world = new GameObject("World").transform;
            _world.gameObject.hideFlags = HideFlags.DontSave;
            TableBuilder.Build(_spec, Art, _world);

            var sphere = new MeshKit();
            sphere.Sphere(_radius);
            Mesh ballMesh = sphere.Bake("Ball");
            var blob = new MeshKit { Tint = new Color32(0, 0, 0, 165) };
            blob.FlatQuad(Vector3.zero, _radius * 1.6f, _radius * 1.6f);
            Mesh blobMesh = blob.Bake("BallShadow");

            _balls = Games.Rack(_game, _spec, _p);
            int n = _balls.Length;
            _ballT = new Transform[n]; _shadowT = new Transform[n]; _spinRot = new Quaternion[n];
            _drop = new float[n]; _dropFrom = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                _ballT[i] = MeshKit.Object("Ball" + i, _world, ballMesh, Art.Balls[i]).transform;
                _shadowT[i] = MeshKit.Object("BallShadow" + i, _world, blobMesh, Art.BlobShadow, false).transform;
            }
            if (_game == GameMode.Snooker) SnookerMarkings();
            _markers = BallMarkers.Build(_world, _game, n, _radius, Art.Overlay);
            _cue = new CueView(Art, _world);
            _guide = new AimGuide(Art, _world);
            _fx = new CosmeticFx(Art, _world, _radius);
            if (_rig == null) _rig = new CameraRig(Cam);
            _looks.UseCue(_cue.Root);
            _looks.ClothHalf = new Vector2(_spec.HalfWidth.ToFloat() + TableBuilder.CushionDepth, _spec.HalfLength.ToFloat() + TableBuilder.CushionDepth);
            _rules = Games.NewRules(_game);
            ResetBalls();
            _phase = Phase.Aiming;     // preview shots show the cue lined up for the break
            RefreshAim();
            FitCamera();
        }

        // ---------------------------------------------------------------- screens

        // ---------------------------------------------------------------- game types

        /// <summary>The nearest point inside the D (a hair within its edge).</summary>
        FxVec2 IntoD(FxVec2 p)
        {
            Fx baulk = SnookerRules.BaulkY(_spec), r = SnookerRules.DRadius(_spec) - Fx.FromMicro(1500);
            if (p.Y > baulk - Fx.FromMicro(1500)) p.Y = baulk - Fx.FromMicro(1500);
            FxVec2 c = new FxVec2(Fx.Zero, baulk);
            FxVec2 d = p - c;
            if (d.LengthSq > r * r) p = c + d.Normalized() * r;
            Fx floor = -_spec.HalfLength + _p.BallRadius;
            if (p.Y < floor) p.Y = floor;
            return p;
        }

        /// <summary>
        /// The chalk marks of a snooker cloth: the baulk line, the D and the six spots, thin and a little faded, drawn
        /// on the cloth under the balls.
        /// </summary>
        void SnookerMarkings()
        {
            var kit = new MeshKit { Tint = new Color32(255, 255, 255, 120) };
            const float y = 0.0006f, w = 0.0011f;
            float baulk = SnookerRules.BaulkY(_spec).ToFloat(), d = SnookerRules.DRadius(_spec).ToFloat(), hx = _spec.HalfWidth.ToFloat();
            kit.FlatQuad(new Vector3(0f, y, baulk), hx, w);
            // the D: the half circle behind the baulk line (towards -Z, the baulk end)
            kit.Arc(new Vector3(0f, y, baulk), d - w, d + w, Mathf.PI, Mathf.PI * 2f, 48);
            kit.Tint = new Color32(255, 255, 255, 150);
            for (int c = SnookerRules.Yellow; c <= SnookerRules.Black; c++)
            {
                FxVec2 spot = SnookerRules.Spot(_spec, _p, c);
                kit.Ring(new Vector3(spot.X.ToFloat(), y, spot.Y.ToFloat()), 0f, 0.0042f, 16);
            }
            var mat = new Material(Art.ClothShade) { name = "SnookerMarks" };
            mat.SetTexture("_MainTex", Texture2D.whiteTexture);
            mat.SetColor("_Color", Color.white);
            MeshKit.Object("SnookerMarks", _world, kit.Bake("SnookerMarks"), mat, false);
        }

        /// <summary>The table, balls and physics of a game type: the 3D world is built again when the type changes.</summary>
        void UseGame(GameMode mode)
        {
            _game = mode;
            if (_hud != null) _hud.SetGame(mode);
            if (_built && _builtGame == mode) return;
            if (_world != null) { DestroyImmediate(_world.gameObject); _world = null; }
            _built = false;
            BuildWorld();
        }

        /// <summary>The ball set on the table: the worn (or the host's) set, except pyramid's own.</summary>
        void GameBalls(string id) { _looks.Balls(_game == GameMode.Pyramid ? Looks.PyramidSet : _game == GameMode.Snooker ? Looks.SnookerSet : id); }

        /// <summary>The ball to strike at the start of a turn: the cue ball, or in pyramid the last one struck while it is still there.</summary>
        int PickStriker()
        {
            if (_rules.CanStrike(_balls, _striker)) return _striker;
            for (int i = 0; i < _balls.Length; i++) if (_rules.CanStrike(_balls, i)) return i;
            return Rack.CueBall;
        }

        /// <summary>Pyramid: a tap on a ball makes it the one to strike.</summary>
        void SelectStriker(Vector2 screen)
        {
            Vector3 hit;
            if (!TablePoint(screen, out hit)) return;
            int best = -1;
            float bestD = _radius * 1.7f;
            for (int i = 0; i < _balls.Length; i++)
            {
                if (!_rules.CanStrike(_balls, i)) continue;
                float d = (BallWorld(i) - hit).magnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best < 0 || best == _striker) return;
            _striker = best;
            AimAtNearestTarget();
            Haptics.Play(Haptics.Kind.Light);
            RefreshAim();
        }

        static string GameCaps(GameMode mode)
        {
            return mode == GameMode.NineBall ? "9-TOP" : mode == GameMode.Pyramid ? "PİRAMİDA" : mode == GameMode.Snooker ? "SNUKER" : "8-TOP";
        }

        /// <summary>A game's name in a sentence.</summary>
        static string GameTitle(GameMode mode)
        {
            return mode == GameMode.NineBall ? "9-top" : mode == GameMode.Pyramid ? "Rus bilyardı" : mode == GameMode.Snooker ? "Snuker" : "8-top";
        }

        /// <summary>Why the game ended, for the result screen.</summary>
        string WinWhy(bool won)
        {
            switch (_game)
            {
                case GameMode.NineBall: return won ? "9 nömrəli top luzada" : "Rəqib 9-u saldı";
                case GameMode.Pyramid: return won ? "8 xal toplandı" : "Rəqib 8 xal topladı";
                case GameMode.Snooker: return won ? "Freym sənindir" : "Freym rəqibindir";
                default: return won ? "8 nömrəli top luzada" : "Rəqib 8-i saldı";
            }
        }

        /// <summary>Ranked queue for a game type.</summary>
        void Queue(GameMode mode)
        {
            if (!Online()) return;
            _net.Send(new Msg { t = "queue", game = Games.Name(mode) });
            _searching = true;
            _searchStarted = GameClient.Now;
            Screens.Searching(_ui.Current, true);
        }

        // ---------------------------------------------------------------- try on (KiyDetal's eye button)

        static readonly string[] TableSlots = { "cue", "table", "balls", "pocket", "trail", "aim", "victory" };
        string _tryOn, _tryOnBack;
        VisualElement _tryOnBar;

        /// <summary>
        /// "Stolda baxış": a practice frame against the bot with the item on, owned or not. Cues, tables and balls show at
        /// once; pocket, break-trail and aim-line styles show as you play; a victory effect when you win. Nothing is bought
        /// or worn: leaving goes back to the item.
        /// </summary>
        void TryOn(string id)
        {
            CatalogEntry item = Catalog.Get(id);
            if (item == null) return;
            if (item.slot == "avatar" || item.slot == "frame") { StorePages.Studio(item.id); return; }
            if (System.Array.IndexOf(TableSlots, item.slot) < 0) { _ui.Toast(Loc.T("Bu əşya stolda yox, profildə görünür"), Notice.Kind.Info); return; }
            string back = _beforeItem;
            StartPractice();
            _tryOn = item.id;
            _tryOnBack = back;
            var look = new Dictionary<string, string>(Me.Loadout);
            look[item.slot] = item.id;
            SetSeatLooks(look, new Dictionary<string, string>());
            if (item.slot == "table") _looks.Table(item.id);
            if (item.slot == "balls") _looks.Balls(item.id);
            if (item.slot == "cue") { _myCue = item.id; _looks.Cue(item.id); }
            if (item.slot == "aim") _guide.Style(item.id);
            ShowTryOnBar(item);
        }

        /// <summary>The bar on top while trying on: what is on the table, and the way back.</summary>
        void ShowTryOnBar(CatalogEntry item)
        {
            if (_tryOnBar != null) _tryOnBar.RemoveFromHierarchy();
            var bar = Kit.Row();
            bar.style.position = Position.Absolute;
            bar.style.left = 16; bar.style.right = 16; bar.style.top = 178;   // under the player cards and the view button
            bar.style.height = 52;
            bar.style.paddingLeft = 16; bar.style.paddingRight = 6;
            bar.style.justifyContent = Justify.SpaceBetween;
            bar.style.backgroundColor = new Color(0.067f, 0.063f, 0.067f, 0.92f);
            Kit.Radius(bar, 18);
            Kit.Border(bar, 1, new Color(Tokens.Gold.r, Tokens.Gold.g, Tokens.Gold.b, 0.35f));
            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.style.flexShrink = 1;
            words.Add(Kit.Caps("◆  " + Loc.T("Sınaq"), Tokens.GoldText, 10f));
            Label name = Kit.Text(item.Name, 15, Tokens.Ivory, Kit.Inter(700));
            name.style.overflow = Overflow.Hidden; name.style.textOverflow = TextOverflow.Ellipsis;
            words.Add(name);
            bar.Add(words);
            VisualElement close = Kit.Button(Loc.T("Bağla"), "gold", EndTryOn, 40);
            close.style.width = 96;
            bar.Add(close);
            _ui.Layer.Add(bar);
            Tween.FadeIn(bar, 260, 0, -10);
            _tryOnBar = bar;
        }

        /// <summary>Back from trying on to the item's page (and the page that led to it).</summary>
        void EndTryOn()
        {
            string id = _tryOn, back = _tryOnBack;
            GoHome();
            if (id == null) return;
            OpenItem(id);
            _beforeItem = back;
        }

        void GoHome()
        {
            _tryOn = null;
            if (_tryOnBar != null) { _tryOnBar.RemoveFromHierarchy(); _tryOnBar = null; }
            _puzzle = null;
            GhostReset();
            _tour = null;
            HideCoach();
            _phase = Phase.Home;
            _mode = Mode.Practice;
            _deadlineAt = -1;
            _versusEnds = -1;
            _awaitingEcho = false;
            _searching = false;
            _inbox.Clear();
            _cue.SetVisible(false);
            _guide.SetVisible(false);
            Cam.enabled = false;   // menus cover the whole screen: no need to draw the table
            ApplyMyLooks();
            _ui.Show("Lobbi");
        }

        void EnterMatch(string opponent, string left = null)
        {
            _strikerHinted = false;
            _ui.Show(MatchHud.Screen);
            ShowTable();
            _hud.ClearTimers();
            _hud.SetNames(left ?? _myName, opponent);
            _hud.SetAvatars(Look(_spectating ? 0 : _you, "avatar"), Look(_spectating ? 1 : 1 - _you, "avatar"));
            // the camera: the whole table to start with, in the view the player chose last time
            if (_rig != null) { _rig.Reset(); _rig.Snap(); ApplyView(); }
            // the four worn emotes, under a button on the player's card (spectators only watch)
            var emotes = new List<string>();
            for (int i = 1; i <= 4; i++) { string id = _spectating ? null : Me.Equipped("emote" + i); if (!string.IsNullOrEmpty(id)) emotes.Add(id); }
            _hud.SetEmotes(emotes.ToArray(), id =>
            {
                if (_mode == Mode.Online) _net.Send(new Msg { t = "emote", code = id });
                else _hud.ShowEmote(0, id);   // practice: the bot doesn't read, but you see it
            });
            BeginChat();   // quick phrases and mute (MatchGame.Social)
            _opponentName = opponent;
            _groupsAnnounced = false;
            _mismatches = 0;
            _searching = false;
            _myShots = 0; _myPots = 0; _run = 0; _bestRun = 0;
            _matchStarted = GameClient.Now;
            _hud.SetShotCount(1);
        }

        /// <summary>The 3D table is drawn into a texture the size of the table area of the match screen.</summary>
        void ShowTable()
        {
            VisualElement area = _hud.Table;
            // the stage fills the screen (design 05b); its layout may not be measured yet on the first frame, and a
            // picture of another shape would be stretched (the table looked narrower than the design)
            int w = Mathf.Max(64, Screen.width), h = Mathf.Max(64, Screen.height);
            if (_tableRt == null || _tableRt.width != w || _tableRt.height != h)
            {
                if (_tableRt != null) _tableRt.Release();
                _tableRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2, name = "Table" };   // full screen: 2× is enough
            }
            Cam.targetTexture = _tableRt;
            // the club room (design 05b) is drawn round the table: its floor fills the picture
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = new Color(0.078f, 0.078f, 0.075f, 1f);   // the room floor's own colour past its picture
            Transform floor = _world.Find("Table/Floor");
            if (floor != null) floor.gameObject.SetActive(true);
            Cam.enabled = true;
            area.style.backgroundImage = Background.FromRenderTexture(_tableRt);
            _lastAspect = -1f;
            FitCamera();
        }

        void StartPractice(GameMode game = GameMode.EightBall)
        {
            UseGame(game);
            _mode = Mode.Practice;
            _lastWasPractice = true;
            _tour = null;
            _you = 0;
            _rules = Games.NewRules(_game);
            _rng = new Rng((ulong)System.DateTime.UtcNow.Ticks);
            ResetBalls(Games.NewRackSeed(ref _rng));   // racked loose like the server's games (8-ball, 9-ball)
            ApplyMyLooks();
            _myCue = Me.Equipped("cue");
            _oppCue = Catalog.DefaultFor("cue");
            SetSeatLooks(new Dictionary<string, string>(Me.Loadout), new Dictionary<string, string>());
            EnterMatch("Bot");
            BeginTurn();
        }

        // ---------------------------------------------------------------- Günün zərbəsi

        double _dshotAsked = -100;

        /// <summary>Asks the server for the picked table's puzzle: when the screen opens, or right away (<paramref name="now"/>) on a pick.</summary>
        void AskPuzzle(bool now)
        {
            if (_net.Status != GameClient.Link.Online) return;
            // a "dshot" answer fills the screen again: ask once a few seconds, not on every refill
            if (!now && Prog.DShot != null && Prog.DShot.game == Prog.DShotGame && GameClient.Now - _dshotAsked < 5) return;
            _dshotAsked = GameClient.Now;
            _net.Send(new Msg { t = "dshot", game = Prog.DShotGame });
        }

        /// <summary>A tap on another table in the screen's row: its puzzle, kept as the pick for next time.</summary>
        void PickPuzzleTable(string game)
        {
            Prog.DShotGame = game;
            Haptics.Play(Haptics.Kind.Light);
            AskPuzzle(true);
        }

        /// <summary>Today's puzzle of the picked table on the 3D table: its layout, one shot, the goal as the status line.</summary>
        void StartPuzzle()
        {
            DailyShotInfo d = Prog.DShot;
            if (d == null || d.px.Length == 0) { AskPuzzle(true); return; }
            if (d.solved) { _ui.Toast(Loc.T("Bugünkü tapmaca həll olunub · sabah yenisi")); return; }
            if (d.attempts >= d.maxAttempts) { _ui.Toast(Loc.T("Cəhdlər bitdi · sabah yenisi")); return; }
            if (!Online()) return;   // the server counts and checks every try
            PlayPuzzle(d);
        }

        /// <summary>A puzzle's layout on the 3D table, one shot (the daily one, or the week's: Weekly.AsPuzzle).</summary>
        void PlayPuzzle(DailyShotInfo d)
        {
            _mode = Mode.Practice;
            _lastWasPractice = false;
            _you = 0;
            UseGame(d.Game);   // each table's puzzle on its own table, balls and physics
            _rules = Games.NewRules(_game);
            // a puzzle is one stroke in the middle of a frame: no break, no ball in hand, snooker on a red (or the colour in order)
            _rules.BreakShot = false;
            _rules.BallInHand = false;
            _rules.Phase = 0;
            _rng = new Rng((ulong)System.DateTime.UtcNow.Ticks);
            ResetBalls();
            Restore(d);
            ApplyMyLooks();
            _myCue = Me.Equipped("cue");
            _oppCue = Catalog.DefaultFor("cue");
            var looks = new Dictionary<string, string>(Me.Loadout);
            // an event's puzzle is played on the event's table and balls (when it names them and the phone knows them)
            if (!d.weekly && d.theme != null && !string.IsNullOrEmpty(d.theme.ev))
            {
                if (!string.IsNullOrEmpty(d.theme.table) && Catalog.Get(d.theme.table) != null) { _looks.Table(d.theme.table); looks["table"] = d.theme.table; }
                if (!string.IsNullOrEmpty(d.theme.balls) && Catalog.Get(d.theme.balls) != null) { GameBalls(d.theme.balls); looks["balls"] = d.theme.balls; }
            }
            SetSeatLooks(looks, new Dictionary<string, string>());
            _puzzle = d;
            _striker = Rack.CueBall;
            EnterMatch(Loc.T("Tapmaca"));
            BeginTurn();
            _rules.BreakShot = false;
            _rules.BallInHand = false;
            // the cue points at the ball the puzzle is about (escape: at the colour in the way) to start with
            int look = d.Kind == PuzzleKind.Escape ? d.via : d.Kind == PuzzleKind.Svoyak ? -1 : d.Kind == PuzzleKind.Combination || d.Kind == PuzzleKind.Carom ? d.via : d.target;
            if (look > 0 && look < _balls.Length && _balls[look].OnTable)
            {
                Vector3 toTarget = BallWorld(look) - BallWorld(_striker);
                _aim = Mathf.Atan2(toTarget.z, toTarget.x);
            }
            _hud.SetStatus(d.weekly ? Loc.F("Cəhd {0}", d.attempts + 1) : Loc.F("Cəhd {0}/{1}", d.attempts + 1, d.maxAttempts));
            _hud.Toast(Screens.DailyGoal(d, false));
        }

        void Restore(DailyShotInfo d)
        {
            for (int i = 0; i < _balls.Length && i < d.px.Length; i++)
            {
                _balls[i] = new Ball { Pos = new FxVec2(new Fx(d.px[i]), new Fx(d.py[i])), OnTable = d.on[i], Pocket = -1 };
            }
            SyncAfterRestore();
        }

        /// <summary>The balls stopped: the server plays the same shot and says whether it counts (and pays).</summary>
        void PuzzleShotDone()
        {
            DailyShotInfo d = _puzzle;
            // the same verdict the server gives (Kiy.Core.DailyPuzzle.Judge: the game's own rules); only the server's counts
            bool ok = _sim != null && DailyPuzzle.Judge(_game, d.Kind, d.target, d.pocket, _spec, _p, _balls, _sim.Events, _shot);
            _sim = null;
            _phase = Phase.Over;
            _hud.SetControlsVisible(false);
            _hud.SetStatus(Loc.T(ok ? "Yoxlanılır…" : "Alınmadı"));
            if (_net.Status == GameClient.Link.Online)
                _net.Send(new Msg { t = d.weekly ? "wshot_try" : "dshot_try", game = d.game, angle = _shot.Angle, power = _shot.Power, spinX = _shot.SpinX, spinY = _shot.SpinY, ball = _shot.Ball });
            else LeavePuzzle(1.5f);
        }

        void PuzzleResult(DailyShotInfo d)
        {
            if (_puzzle != null && _puzzle.weekly) { WeeklyResult(); return; }
            switch (d.result)
            {
                case "solved":
                    Haptics.Play(Haptics.Kind.Success);
                    _hud.SetStatus(Loc.T("Tapmaca həll olundu!"));
                    _hud.Toast(d.sweepReward > 0
                        ? Loc.F("Dörd stolun hamısı! +{0} Təbaşir · seriya {1} gün", d.reward, d.streak)
                        : Loc.F("+{0} Təbaşir · seriya {1} gün", d.reward, d.streak));
                    break;
                case "missed":
                    int left = d.maxAttempts - d.attempts;
                    _hud.SetStatus(Loc.T("Alınmadı"));
                    _hud.Toast(left > 0 ? Loc.F("Daha {0} cəhd qalıb", left) : Loc.T("Cəhdlər bitdi · sabah yenisi"));
                    break;
                default:
                    _hud.Toast(Loc.T("Bugünkü tapmaca bağlıdır"));
                    break;
            }
            LeavePuzzle(2.2f);
        }

        /// <summary>Back to the puzzle's screen after a moment (to see the result on the table).</summary>
        void LeavePuzzle(float seconds)
        {
            DailyShotInfo was = _puzzle;
            _hud.Table.schedule.Execute(() =>
            {
                if (_puzzle != was) return;
                GoHome();
                if (was != null && was.weekly) { OpenWeekly(); return; }
                _ui.Show("GununZerbesi");
            }).StartingIn((long)(seconds * 1000));
        }

        /// <summary>Watching a live match: the table as the server has it, both players' names, no controls.</summary>
        void StartSpectate(Msg m)
        {
            _ui.Pop(true);
            _mode = Mode.Online;
            _spectating = true;
            _lastWasPractice = false;
            _lastWasCup = false;
            _you = 0;
            _seatNames = new[] { m.name ?? "", m.opponentName ?? "" };
            UseGame(m.Game);
            _rules = Games.NewRules(_game);
            ResetBalls();
            m.Restore(_balls, _rules);
            _lastState = m;
            SyncAfterRestore();
            _looks.Table(m.table);
            GameBalls(m.balls);
            _myCue = m.cue; _oppCue = m.oppCue;
            _seatCueLevel[0] = m.cueLevels != null && m.cueLevels.Length > 1 ? m.cueLevels[0] : 0;   // watching: seat order
            _seatCueLevel[1] = m.cueLevels != null && m.cueLevels.Length > 1 ? m.cueLevels[1] : 0;
            SetSeatLooks(Me.Parse(m.loadout), Me.Parse(m.oppLoadout));
            _awaitingEcho = false;
            _versusEnds = -1;
            SetDeadline(m);
            EnterMatch(_seatNames[1], _seatNames[0]);
            _hud.SetControlsVisible(false);
            _ui.Toast(Loc.T("İzləyirsən · çıxmaq üçün hesaba toxun"), 3f);
            BeginTurn();
        }

        void StopSpectating()
        {
            if (!_spectating) return;
            _spectating = false;
            if (_net.Status == GameClient.Link.Online) _net.Send(new Msg { t = "spectate_leave" });
            GoHome();
            _ui.Show("Turnirler");
        }

        void StartOnline(Msg m)
        {
            _vsBot = m.bot;
            _spectating = false;
            _mode = Mode.Online;
            if (!m.resume || string.IsNullOrEmpty(_lastRoomId)) _lastRoomId = m.code;   // the match "Paylaş" shares
            _lastWasPractice = false;
            _lastWasCup = m.cup > 0;
            _ui.Pop(true);
            _you = m.you;
            UseGame(m.Game);
            _rules = Games.NewRules(_game);
            ResetBalls();
            m.Restore(_balls, _rules);
            _lastState = m;
            SyncAfterRestore();
            _looks.Table(m.table);
            // the host's balls are in play; a player may ask to see a rival's set as the standard one (design §3.3)
            GameBalls(m.you != 0 && StorePages.PlainRivalBalls ? Catalog.DefaultFor("balls") : m.balls);
            _myCue = m.cue; _oppCue = m.oppCue;
            if (m.cueLevels != null && m.cueLevels.Length > 1 && m.you >= 0 && m.you <= 1)
            {
                _seatCueLevel[m.you] = m.cueLevels[0];      // playing: mine first, then the opponent's
                _seatCueLevel[1 - m.you] = m.cueLevels[1];
            }
            Dictionary<string, string> mine = m.loadout != null && m.loadout.Length > 0 ? Me.Parse(m.loadout) : new Dictionary<string, string>(Me.Loadout), theirs = Me.Parse(m.oppLoadout);
            if (m.you == 0) SetSeatLooks(mine, theirs); else SetSeatLooks(theirs, mine);
            LeagueEntry oppNext, oppLeague = Catalog.League(m.opponentRating, out oppNext);
            string oppLeagueName = oppLeague != null ? Loc.T(oppLeague.name) + " " + oppLeague.roman : "";
            string sub = m.cup > 0 ? Loc.T(Prog.CupDaily ? "Günün kuboku" : "Sürətli kubok") + " · " + Pages.RoundName(m.cup, Prog.CupSize)
                : m.bot ? oppLeagueName + " · " + Loc.T("Məşq") : (m.ranked ? oppLeagueName + " · " + Screens.Num(m.opponentRating) : Loc.T("Dost oyunu"));
            _awaitingEcho = false;
            SetDeadline(m);
            if (!m.resume)
            {
                // versus first, then the table (HANDOFF §6 VS: a 3-2-1 count)
                CatalogEntry table = Catalog.Get(m.table);
                DesignView vs = _ui.Show("VS");
                _versusCount = Screens.Versus(vs, _myName, _myRating, _myCue, m.myBalls ?? Me.Equipped("balls"), m.opponentName, sub, m.opponentRating, _oppCue, m.oppBalls, table != null ? table.Name : "", m.you == 0);
                // both players' frames and nameplates, as the other one sees them
                Screens.FrameAvatar(vs, "T", Look(_you, "frame"), Look(_you, "avatar"));
                Screens.FrameAvatar(vs, "N", Look(1 - _you, "frame"), Look(1 - _you, "avatar"));
                Screens.PlateName(vs, "Toğrul", Look(_you, "nameplate"), null, Look(_you, "vip") != null);
                Screens.PlateName(vs, "Nigar.k", Look(1 - _you, "nameplate"), null, Look(1 - _you, "vip") != null);
                _versusEnds = GameClient.Now + VersusSeconds;
                _opponentName = m.opponentName;
                _phase = Phase.Home;   // no input until the table is up
                return;
            }
            EnterMatch(m.opponentName);
            _ui.Toast("Matç bərpa olundu");
            BeginTurn();
        }

        /// <summary>A fresh rack: perfect with seed 0 (online, puzzles and replays put their own balls on it next).</summary>
        void ResetBalls(ulong rackSeed = 0)
        {
            _balls = Games.Rack(_game, _spec, _p, rackSeed);
            _sim = null;
            for (int i = 0; i < _balls.Length; i++)
            {
                // show every number at a different, fixed angle
                _spinRot[i] = i == 0 ? Quaternion.identity : Quaternion.Euler(-62f + (i * 37) % 50, i * 77f, (i * 53) % 360);
                ShowBall(i);
            }
            _aim = Mathf.PI / 2;
            _power = 0f;
            _spin = Vector2.zero;
            SyncViews(0f);
        }

        void ShowBall(int i)
        {
            _drop[i] = -1f;
            _ballT[i].gameObject.SetActive(true);
            _ballT[i].localScale = Vector3.one;
            _shadowT[i].gameObject.SetActive(true);
        }

        /// <summary>After the table was overwritten: hide potted balls, bring back re-spotted ones.</summary>
        void SyncAfterRestore()
        {
            for (int i = 0; i < _balls.Length; i++)
            {
                if (_balls[i].OnTable) { if (_drop[i] >= 0f || !_ballT[i].gameObject.activeSelf) ShowBall(i); }
                else if (_drop[i] < 0f) { _drop[i] = DropTime; _ballT[i].gameObject.SetActive(false); _shadowT[i].gameObject.SetActive(false); }
            }
            SyncViews(0f);
        }

        bool MyTurn { get { return !_spectating && _rules.Turn == _you; } }

        // 8-ball at the 8: the pocket called for it (-1 none yet) and whether the player tapped it (else it follows the aim)
        int _called = -1;
        bool _calledByHand;
        readonly int[] _seatCueLevel = new int[2];   // cue mastery level of each seat's cue (seat order)

        /// <summary>
        /// Ball in hand behind the head string: the 8- and 9-ball break, the free pyramid break (from the house), and 8-ball
        /// after a foul on the break. The cue ball stops at the line, which is drawn with the kitchen shaded.
        /// </summary>
        bool KitchenHand { get { return _rules.Zone == HandZone.Kitchen; } }

        void BeginTurn()
        {
            _phase = Phase.Aiming;
            _power = 0f;
            _spin = Vector2.zero;
            _aimTarget = float.NaN;
            _hud.SetPower(0, false);
            _hud.SetSpin(_spin);
            _hud.Refresh(_rules, _balls, _you);
            _hud.SetControlsVisible(MyTurn);
            bool firstSeatCue = _spectating ? _rules.Turn == 0 : MyTurn;
            _looks.Cue(Look(_rules.Turn, "cue") ?? (firstSeatCue ? _myCue : _oppCue));
            // the shooter's cue wears its mastery rings (online and watching: as the server sent; practice: mine, the bot none)
            _cue.SetMastery(_mode == Mode.Online || _spectating ? _seatCueLevel[_rules.Turn] : MyTurn ? Prog.MasteryLevel(Me.Cue) : 0);
            _guide.Style(Look(_rules.Turn, "aim"));
            _botReady = false;
            _botClock = 0f;
            _striker = PickStriker();
            _called = -1;
            _calledByHand = false;
            _scoreSeen[0] = _rules.Score[0]; _scoreSeen[1] = _rules.Score[1];
            if (MyTurn)
            {
                AimAtNearestTarget();
                string status = _rules.BallInHand ? "Top əldədir: ağ topu sürüşdür" : (_rules.BreakShot ? "Qırış sənindir" : "Sənin növbən");
                if (!_rules.BallInHand && !_rules.BreakShot && _game == GameMode.Pyramid && !_strikerHinted)
                {
                    // once a match: any ball may be the one to strike
                    _strikerHinted = true;
                    _hud.Toast(Loc.T("İstənilən daşa toxun: onunla vuracaqsan"));
                }
                else if (!_rules.BallInHand && !_rules.BreakShot && _game == GameMode.NineBall) status = Loc.F("Hədəf: {0}", NineBallRules.Lowest(_balls));
                else if (_game == GameMode.Snooker)
                    status = _rules.BallInHand ? Loc.T("Top əldə: D-də sürüşdür") : Loc.F("Hədəf: {0}", Loc.T(SnookerOn()));
                if (KitchenHand)
                    status = !_rules.BreakShot ? Loc.T("Top əldə: ağ topu baş xəttin arxasına qoy")
                        : _game == GameMode.Pyramid ? Loc.T("Qırış · rəngli daşı xəttin arxasında sürüşdür") : Loc.T("Qırış · ağ topu sürüşdür");
                else if (_rules.NeedsCall(_balls)) status = Loc.T("8 · luzaya toxun, seç");
                _hud.SetStatus(status);
            }
            else _hud.SetStatus(_mode == Mode.Practice ? Loc.T("Rəqib düşünür…") : Loc.F("{0} oynayır…", _spectating ? _seatNames[_rules.Turn] : _opponentName));
        }

        void AimAtNearestTarget()
        {
            // the nearest legal ball the cue ball can reach in a straight line; the nearest of all if none is clear
            Vector3 cue = BallWorld(_striker);
            float best = float.MaxValue, bestClear = float.MaxValue;
            for (int i = 0; i < _balls.Length; i++)
            {
                if (i == _striker || !_rules.IsLegalTarget(_balls, i)) continue;
                Vector3 d = BallWorld(i) - cue;
                float dist = d.sqrMagnitude;
                bool clear = PathClear(cue, BallWorld(i), i);
                if (clear && dist < bestClear) { bestClear = dist; _aim = Mathf.Atan2(d.z, d.x); }
                else if (bestClear == float.MaxValue && dist < best) { best = dist; _aim = Mathf.Atan2(d.z, d.x); }
            }
        }

        /// <summary>No illegal ball within a ball's width of the straight line from the striker to the target.</summary>
        bool PathClear(Vector3 from, Vector3 to, int target)
        {
            Vector3 ab = to - from;
            float len = ab.sqrMagnitude, limit = (2f * _radius) * (2f * _radius);
            if (len < 1e-8f) return true;
            for (int i = 0; i < _balls.Length; i++)
            {
                // a legal ball in the way is fine: the cue ball meets a ball it may hit first
                if (i == _striker || i == target || !_balls[i].OnTable || _rules.IsLegalTarget(_balls, i)) continue;
                Vector3 ap = BallWorld(i) - from;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / len);
                if ((ap - ab * t).sqrMagnitude < limit) return false;
            }
            return true;
        }

        void SetDeadline(Msg m) { _deadlineAt = GameClient.Now + m.deadlineMs / 1000.0; }

        // ---------------------------------------------------------------- frame

        void Update()
        {
            if (Cam.enabled && Mathf.Abs(Cam.aspect - _lastAspect) > 0.0005f) FitCamera();
            PumpNetwork();
            CrashReporter.Flush(_net);
            TickWatch();
            TickReferral();
            if (_ui.IsOn(MatchHud.Screen)) HandleInput();
            if (_coach != Coach.None && _phase == Phase.Aiming) TickTutorial();
            _ui.Tick(Time.deltaTime);
            if (_fx != null && Cam.enabled) _fx.Tick(Time.deltaTime);
            if (_rig != null && Cam.enabled && _ui.IsOn(MatchHud.Screen))
            {
                int sb = _phase == Phase.Rolling ? _shot.Ball : _striker;
                if (sb < 0 || sb >= _ballT.Length) sb = Rack.CueBall;
                Vector3 cueBall = _ballT[sb].gameObject.activeSelf ? _ballT[sb].position : BallWorld(sb);
                _rig.Tick(Time.deltaTime, cueBall, _aim, _phase == Phase.Rolling);
            }
            if (_searching && _ui.IsOn("Rejimler"))
            {
                float waited = (float)(GameClient.Now - _searchStarted);
                Screens.Searching(_ui.Current, true, waited, 100 + (int)(40 * waited));
            }
            if (_versusEnds > 0)
            {
                double left = _versusEnds - GameClient.Now;
                if (_versusCount != null) _versusCount.text = Mathf.Max(1, Mathf.CeilToInt((float)left)).ToString();
                if (left <= 0)
                {
                    _versusEnds = -1;
                    EnterMatch(_opponentName);
                    BeginTurn();
                }
            }

            if (_phase == Phase.Aiming)
            {
                if (_mode == Mode.Practice && !MyTurn) PracticeBotTurn(Time.deltaTime);
                if (_mode == Mode.Online)
                {
                    if (MyTurn) SendAim(Time.deltaTime);
                    else if (!float.IsNaN(_aimTarget)) _aim = Mathf.LerpAngle(_aim * Mathf.Rad2Deg, _aimTarget * Mathf.Rad2Deg, 1f - Mathf.Exp(-Time.deltaTime * 14f)) * Mathf.Deg2Rad;
                }
            }
            if (_phase == Phase.Striking)
            {
                _strikeClock += Time.deltaTime;
                if (_strikeClock >= StrikeTime) Fire();
            }
            else if (_phase == Phase.Rolling) Roll(Time.deltaTime);

            if (_mode == Mode.Online && _phase != Phase.Home && _phase != Phase.Over && _deadlineAt > 0)
            {
                if (_phase == Phase.Aiming) UpdateClock();   // MatchGame.ShotClock.cs
            }

            SyncViews(Time.deltaTime);
            ApplyLongAim();
            if (_phase != Phase.Rolling && _phase != Phase.Home) RefreshAim();
        }

        // ---------------------------------------------------------------- network

        /// <summary>
        /// Messages are handled in order. Anything that changes the table waits while a stroke is
        /// being animated, so the player always sees one stroke finish before the next thing happens.
        /// </summary>
        void PumpNetwork()
        {
            GameClient.Incoming m;
            while (_net.TryRead(out m)) _inbox.Add(m);
            if (_net.Status != _shownLink)
            {
                _shownLink = _net.Status;
                if (_shownLink == GameClient.Link.Offline && _mode == Mode.Online && _phase != Phase.Over && _phase != Phase.Home)
                    _hud.Toast("Bağlantı kəsildi, bərpa olunur…");
            }

            while (_inbox.Count > 0)
            {
                GameClient.Incoming next = _inbox[0];
                bool changesTable = next.Msg.t == "shot" || next.Msg.t == "timeout" || next.Msg.t == "match_end" || next.Msg.t == "match_start";
                if (changesTable && (_phase == Phase.Striking || _phase == Phase.Rolling)) break;
                _inbox.RemoveAt(0);
                Handle(next.Msg, next.ReceivedAt);
            }
        }

        void Handle(Msg m, double receivedAt)
        {
            if (GhostHandle(m)) return;   // Ruh dueli (MatchGame.Ghost)
            switch (m.t)
            {
                case "hello":
                    _net.Send(new Msg { t = "catalog", code = Catalog.Hash });   // the text comes only if ours differs
                    _net.Send(new Msg { t = "shot_week" });
                    if (_pendingWatch != null) { _net.Send(new Msg { t = "watch", code = _pendingWatch }); _pendingWatch = null; }
                    GhostOnline();
                    FlushInvite();   // an invite link that came before the connection did
                    AskReferralStatus();   // a new account without one may be offered "Dəvət kodun var?"
                    _net.Send(new Msg { t = "progress" });
                    _net.Send(new Msg { t = "vip" });
                    _net.Send(new Msg { t = "dshot", game = Prog.DShotGame });
                    TourHello();
                    if (!_pushAsked)
                    {
                        _pushAsked = true;
                        StartCoroutine(PushClient.Register((store, token) => { if (_net.Status == GameClient.Link.Online) _net.Send(new Msg { t = "push_token", store = store, code = token }); }));
                    }
                    _myName = m.name;
                    _myRating = m.rating;
                    Me.Name = m.name; Me.Id = m.id; Me.Rating = m.rating; Me.Wins = m.wins; Me.Losses = m.losses;
                    Me.SetRatings(m.ratings);
                    break;
                case "profile":
                    _myName = m.name;
                    _myRating = m.rating;
                    Me.From(m);
                    ArtLoader.PrefetchOwned();   // what the player owns and wears: on the phone before a match needs it
                    if (_phase == Phase.Home) ApplyMyLooks();
                    // refresh whatever menu is up with the new numbers
                    if (_ui.Current != null && _ui.Current.Screen != MatchHud.Screen && _ui.Current.Screen != "VS" && _ui.Current.Screen != "Netice")
                    {
                        if (_ui.IsOn("Magaza")) Screens.Shop(_ui.Current, System.DateTime.UtcNow.DayOfYear);
                        else Fill(_ui.Current);
                    }
                    break;
                case "purchased":
                    if (!string.IsNullOrEmpty(m.product))
                    {
                        BundleEntry sold = null;
                        foreach (BundleEntry b in Catalog.Bundles) if (b.product == m.product) sold = b;
                        _ui.Toast(sold != null ? Loc.F("{0} paketi sənindir", sold.Name) : "+" + m.gold + " " + Loc.T("qızıl"));
                        if (_iap != null) _iap.Finish(m.receipt);
                    }
                    else if (Catalog.Bundle(m.code) != null)
                    {
                        _ui.Toast(Loc.F("{0} paketi sənindir", Catalog.Bundle(m.code).Name));
                        Haptics.Play(Haptics.Kind.Success);
                    }
                    else
                    {
                        CatalogEntry item = Catalog.Get(m.code);
                        Haptics.Play(Haptics.Kind.Success);
                        // wear what you just bought (emotes go into a slot the player picks; a pack is many emotes)
                        if (item != null && item.type != "emote" && item.type != "emote_pack" && !string.IsNullOrEmpty(item.slot))
                        {
                            _ui.Toast(Loc.F("{0} sənindir və taxıldı", item.Name));
                            _net.Send(new Msg { t = "equip", code = m.code, slot = item.slot });
                        }
                        else _ui.Toast(Loc.F("{0} sənindir", item != null ? item.Name : Loc.T("Əşya")));
                    }
                    break;
                case "vip":
                case "vip_claimed":
                    StorePages.VipReceived(m);
                    if (_iap != null && !string.IsNullOrEmpty(m.receipt)) _iap.Finish(m.receipt);   // the server granted the subscription
                    break;
                case "tutorial_reward":
                    _ui.Toast(Loc.F("+{0} Təbaşir · təlim mükafatı", m.reward), 3f);
                    break;
                case "share": OnShared(m); break;
                case "watch":
                    if (!string.IsNullOrEmpty(m.data)) StartWatch(JsonUtility.FromJson<WatchInfo>(m.data));
                    break;
                case "shot_week":
                    Prog.ShotWeek = string.IsNullOrEmpty(m.data) ? null : JsonUtility.FromJson<WatchInfo>(m.data);
                    Prog.SetBoard(Prog.Board);   // the Turnirlər card redraws
                    break;
                case "catalog":
                    if (!string.IsNullOrEmpty(m.data)) Catalog.UseServerCatalog(m.data);   // the server has items this app does not
                    break;
                case "prices":
                    if (!string.IsNullOrEmpty(m.data)) Catalog.ApplyPrices(m.data, true);   // server prices win over the built-in copy
                    break;
                case "events": LiveEvents.Set(m.data); break;   // LiveOps events open for me: their shop and quests
                case "visit":
                    if (!string.IsNullOrEmpty(m.data)) StorePages.ShowVisit(JsonUtility.FromJson<VisitInfo>(m.data));
                    break;
                case "wshot":
                case "wshot_lb":
                    OnWeekly(m);
                    break;
                case "dshot":
                    if (string.IsNullOrEmpty(m.data)) break;
                    Prog.DShot = JsonUtility.FromJson<DailyShotInfo>(m.data);
                    // a reminder for tomorrow's puzzles (local: works without a push service)
                    PushClient.RemindTomorrow(Loc.T("Günün zərbəsi"), Loc.T("Dörd stolda yeni tapmacalar hazırdır"), 19);
                    if (_puzzle != null && !string.IsNullOrEmpty(Prog.DShot.result)) PuzzleResult(Prog.DShot);
                    else if (_ui.IsOn("GununZerbesi") || _ui.IsOn("Lobbi")) Fill(_ui.Current);
                    break;
                case "tour": TourMessage(m); break;
                case "friend_code":
                    if (_friendCode != null) _friendCode.text = "KIY · " + m.code;
                    break;
                case "deleted":
                    PlayerPrefs.DeleteAll();
                    _ui.Toast("Hesab silindi");
                    _net.Dispose();
                    _net = GameClient.ForThisDevice();
                    _net.Start();
                    _ui.Show("Splash");
                    break;
                case "queued": break;
                case "progress":
                    if (!string.IsNullOrEmpty(m.data)) Prog.Set(JsonUtility.FromJson<ProgressInfo>(m.data), GameClient.Now);
                    break;
                case "leaderboard":
                    // an answer for the game shown now (a quick switch can leave an older answer on its way)
                    if (!string.IsNullOrEmpty(m.data) && (string.IsNullOrEmpty(m.game) ? "8ball" : m.game) == Prog.BoardGame)
                        Prog.SetBoard(JsonUtility.FromJson<Leaderboard>(m.data));
                    break;
                case "cup":
                    if (Prog.CupNames == null || Prog.CupNames.Length == 0) Prog.CupJoinedAt = GameClient.Now;
                    Prog.CupNames = m.items ?? new string[0];
                    if (m.faces != null) for (int i = 0; i < Prog.CupNames.Length && i < m.faces.Length; i++) Faces.Set(Prog.CupNames[i], m.faces[i]);
                    Prog.CupPlaces = m.serials ?? new int[0];
                    Prog.CupRound = m.turn;
                    Prog.CupSize = m.winner > 0 ? m.winner : 8;
                    Prog.CupGame = string.IsNullOrEmpty(m.game) ? "8ball" : m.game;
                    Prog.SetBoard(Prog.Board);   // tells open pages to redraw
                    break;
                case "cup_end":
                    // the place shows on the cup page; the result screen's button leads there
                    Prog.CupPlace = m.rating;
                    // dim our own slot at once; the server's next bracket update confirms it
                    if (Prog.CupNames != null && Prog.CupPlaces != null && Prog.CupPlaces.Length == Prog.CupNames.Length)
                        for (int i = 0; i < Prog.CupNames.Length; i++) if (Prog.CupNames[i] == Me.Name && Prog.CupPlaces[i] == 0) Prog.CupPlaces[i] = m.rating;
                    Prog.SetBoard(Prog.Board);
                    break;
                case "match_start": StartOnline(m); ReadClock(m, receivedAt); break;
                case "emote":
                    if (_ui.IsOn(MatchHud.Screen)) _hud.ShowEmote(m.by == (_spectating ? 0 : _you) ? 0 : 1, m.code);
                    break;
                case "phrase": case "invite": case "referral": case "referral_status": case "club_feed": HandleSocial(m); break;
                case "aim":
                    if (_mode != Mode.Online || _phase != Phase.Aiming || MyTurn) break;
                    OpponentAimed();
                    _aimTarget = m.angle * (2 * Mathf.PI / FxTrig.FullTurn);
                    _power = m.power / 1000f;
                    _spin = new Vector2(m.spinX, m.spinY) / 1000f;
                    if (_rules.CanStrike(_balls, m.ball)) _striker = m.ball;
                    if (m.hasCue && _rules.BallInHand) _balls[Rack.CueBall].Pos = new FxVec2(new Fx(m.cueX), new Fx(m.cueY));
                    break;
                case "shot":
                    if (_mode != Mode.Online) break;
                    if (_awaitingEcho && m.by == _you)
                    {
                        // our own stroke, already animated: settle on the server's table
                        _awaitingEcho = false;
                        if (_phase == Phase.Waiting) Settle(m);
                        else _verdict = m;   // (cannot happen while animating; kept for safety)
                        ReadClock(m, receivedAt);   // the server's clock already counts the roll
                    }
                    else
                    {
                        // the opponent's stroke: act it out, then settle
                        _verdict = m;
                        _shot = m.ToShot();
                        if (_shot.Ball >= 0 && _shot.Ball < _balls.Length) _striker = _shot.Ball;
                        _shotPlacesCue = m.hasCue;
                        _shotCue = new FxVec2(new Fx(m.cueX), new Fx(m.cueY));
                        if (_shotPlacesCue) _balls[Rack.CueBall].Pos = _shotCue;
                        _aim = _shot.Angle * (2 * Mathf.PI / FxTrig.FullTurn);
                        _aimTarget = float.NaN;
                        _power = _shot.Power / 1000f;
                        _spin = new Vector2(_shot.SpinX, _shot.SpinY) / 1000f;
                        _phase = Phase.Striking;
                        _strikeClock = 0f;
                        ReadClock(m, receivedAt);
                    }
                    break;
                case "timeout":
                    if (_mode != Mode.Online) break;
                    m.Restore(_balls, _rules);
                    _lastState = m;
                    SyncAfterRestore();
                    _hud.Toast(m.by == _you ? "Vaxtın bitdi: rəqibin əlində top" : "Rəqibin vaxtı bitdi: top əlindədir");
                    ReadClock(m, receivedAt);
                    BeginTurn();
                    break;
                case "opponent_status":
                    _hud.Toast(m.connected ? "Rəqib qayıtdı" : "Rəqib bağlantını itirdi");
                    break;
                case "match_end":
                    if (_spectating)
                    {
                        // the watched match is over: say who won, then back to the tournaments
                        _phase = Phase.Over;
                        _deadlineAt = -1;
                        _hud.ClearTimers();
                        string winner = m.winner >= 0 && m.winner < 2 ? _seatNames[m.winner] : "";
                        _hud.SetStatus(Loc.F("{0} qalib gəldi", winner));
                        Celebrate.ConfettiBurst(50);
                        Tween.Run(2800, _ => { }, Tween.Linear, 0f, StopSpectating);
                        break;
                    }
                    EndOnline(m);
                    break;
                case "spectate_start": StartSpectate(m); ReadClock(m, receivedAt); break;
                case "live":
                    if (!string.IsNullOrEmpty(m.data)) Prog.SetLive(JsonUtility.FromJson<LiveList>(m.data));
                    break;
                case "club":
                    Prog.SetClub(string.IsNullOrEmpty(m.data) ? null : JsonUtility.FromJson<ClubInfo>(m.data));
                    if (_net.Status == GameClient.Link.Online) _net.Send(new Msg { t = "progress" });   // the club's name lives there too
                    break;
                case "daily":
                    if (_net.Status == GameClient.Link.Online) _net.Send(new Msg { t = "progress" });
                    break;
                case "error":
                    if (StoreError(m.error) || SocialError(m.error)) break;
                    if (m.error == "code_not_found") _ui.Toast("Belə kod tapılmadı");
                    else if (m.error == "bad_name") _ui.Toast("Ad yalnız hərf, rəqəm və boşluqdan ibarət ola bilər");
                    else if (m.error == "no_live") { _ui.Toast("İndi canlı matç yoxdur"); if (_spectating) StopSpectating(); }
                    else if (m.error == "no_place") SocialPages.Place();
                    else if (m.error == "no_club") SocialPages.Club();
                    else if (m.error == "club_name_taken") _ui.Toast("Bu adda klub artıq var");
                    else if (m.error == "club_full") _ui.Toast("Klub doludur");
                    else if (m.error == "club_not_found") _ui.Toast("Belə klub tapılmadı");
                    else if (m.error == "in_club") _ui.Toast("Sən artıq klubdasan");
                    else if (m.error == "in_cup") _ui.Toast("Kubokdasan: növbəti matçını gözlə");
                    else if (m.error == "bad_place") _ui.Toast("Ölkə və ya şəhər qəbul edilmədi");
                    else if (m.error == "replaced") _hud.Toast("Hesab başqa cihazda açıldı");
                    else if (m.error == "rate_limited" && !_awaitingEcho) _ui.Toast("Bir az yavaş: çox sürətli toxunursan");
                    else if (RetryShare(m.error)) { }
                    else if (m.error == "nothing_to_share") _ui.Toast("Bu matçda top salmadın: paylaşmağa zərbə yoxdur");
                    else if (m.error == "no_share") _ui.Toast("Bu zərbə artıq yoxdur");
                    else if (m.error == "call_pocket" && _awaitingEcho)
                    {
                        _awaitingEcho = false;
                        if (_lastState != null) { _lastState.Restore(_balls, _rules); SyncAfterRestore(); }
                        _hud.Toast("Əvvəl 8 üçün luzanı seç");
                    }
                    else if (_awaitingEcho)
                    {
                        // the server refused our stroke: back to the last table it confirmed
                        _awaitingEcho = false;
                        if (_lastState != null) { _lastState.Restore(_balls, _rules); SyncAfterRestore(); }
                        _hud.Toast("Zərbə qəbul edilmədi");
                        BeginTurn();
                    }
                    Debug.Log("[KIY] server error: " + m.error);
                    break;
            }
        }

        /// <summary>Store errors, said in words. A refused receipt also lets the phone's store close the transaction.</summary>
        bool StoreError(string error)
        {
            string text;
            switch (error)
            {
                case "not_enough": text = "Balans çatmır"; break;
                case "owned": text = "Bu artıq sənindir"; break;
                case "sold_out": text = "Bütün nüsxələr satılıb"; break;
                case "not_for_sale": text = "Bu əşya satılmır"; break;
                case "receipt_used": text = "Bu ödəniş artıq istifadə olunub"; break;
                case "not_owned": text = "Bu əşya səndə yoxdur"; break;
                case "bad_slot": text = "Bu əşya bu yerə taxılmır"; break;
                case "once": text = "Bu paket hesaba bir dəfə verilir"; break;
                case "not_available": text = "Bu paket indi satışda deyil"; break;
                case "bundle_only": text = "Bu əşya yalnız paketdə gəlir"; break;
                case "pack_only": text = "Bu emosiya emosiya paketindədir"; break;
                case "iap_only": text = "Bu paket mağaza ödənişi ilədir"; break;
                case "no_match": text = "Emosiya yalnız matçda göndərilir"; break;
                case "emote_wait": text = "Bir az gözlə"; break;
                case "store_unreachable": text = "Mağaza cavab vermir, sonra yenə yoxlanacaq"; break;
                case "vip_inactive": text = "VIP abunəsi aktiv deyil"; break;
                case "vip_claimed": text = "Bu günün VIP qızılı artıq götürülüb"; break;
                case "vip_only": text = "Əlavə vitrin yalnız VIP üçündür"; break;
                default:
                    if (error == null || !error.StartsWith("iap_")) return false;
                    text = "Ödəniş təsdiqlənmədi";
                    break;
            }
            _ui.Toast(text);
            return true;
        }

        void SendAim(float dt)
        {
            _aimSendClock += dt;
            if (_aimSendClock < AimSendEvery) return;
            _aimSendClock = 0f;
            var m = new Msg
            {
                t = "aim", angle = AngleUnits(_aim), power = Mathf.RoundToInt(_power * 1000f),
                spinX = Mathf.RoundToInt(_spin.x * 1000f), spinY = Mathf.RoundToInt(_spin.y * 1000f),
                hasCue = _rules.BallInHand, cueX = _balls[Rack.CueBall].Pos.X.Raw, cueY = _balls[Rack.CueBall].Pos.Y.Raw,
                ball = _striker, call = _rules.NeedsCall(_balls) ? _called + 1 : 0,
            };
            _net.Send(m);
        }

        /// <summary>The stroke has played out: take the server's table and check we agree with it.</summary>
        void Settle(Msg verdict)
        {
            if (_localHash != null && _localHash != verdict.hash)
            {
                _mismatches++;
                Debug.LogWarning("[KIY] table fingerprint differs from the server: " + _localHash + " vs " + verdict.hash);
            }
            int shooter = verdict.by;
            verdict.Restore(_balls, _rules);
            _lastState = verdict;
            _verdict = null;
            _localHash = null;
            SyncAfterRestore();
            if (_rules.Winner >= 0) { _phase = Phase.Waiting; _hud.Refresh(_rules, _balls, _you); return; }
            Announce(shooter);
            BeginTurn();
        }

        void EndOnline(Msg m)
        {
            _phase = Phase.Over;
            _deadlineAt = -1;
            _hud.ClearTimers();
            _hud.Refresh(_rules, _balls, _you);
            // m.rating is the rating of the game just played; the league (and its celebrations) follow 8-ball only
            bool eight = m.Game == GameMode.EightBall;
            LeagueEntry nextBefore, before = Catalog.League(eight ? Me.Rating : 0, out nextBefore);
            LeagueEntry nextAfter, after = Catalog.League(eight ? m.rating : 0, out nextAfter);
            if (eight) { _myRating = m.rating; Me.Rating = m.rating; }
            Me.SetRatings(m.ratings);
            Me.Wins = m.wins; Me.Losses = m.losses;
            bool won = m.winner == _you;
            if (won || (before != null && after != null && before != after && m.delta > 0)) Haptics.Play(Haptics.Kind.Success);
            string why = m.reason == "left" ? (won ? "Rəqib oyunu tərk etdi" : "Bağlantı vaxtında bərpa olunmadı")
                : m.reason == "resign" ? (won ? "Rəqib təslim oldu" : "Təslim oldun")
                : m.reason == "eight_foul" ? "8 nömrəli top qaydaya zidd düşdü"
                : m.reason == "eight_pocket" ? "8 nömrəli top seçilməyən luzaya düşdü"
                : WinWhy(won);
            ShowResult(won, Loc.T(why) + " · " + _opponentName, m.delta, m.rating, m.reward);
        }

        void ShowResult(bool won, string why, int delta, int rating, int reward)
        {
            Cam.enabled = false;   // _tableRt keeps the last table view: the share picture's background (ShareCard)
            RemoteArt.MatchPlayed();   // from now on store art may come down in the background (on Wi-Fi)
            _resultCard = new ShareCard.Info
            {
                Won = won, Me = Me.Name, Opponent = _opponentName, Game = Games.Name(_game),
                Shots = _myShots, Potted = _myPots, BestRun = _bestRun, Seconds = (float)(GameClient.Now - _matchStarted),
            };
            DesignView v = _ui.Show("Netice");
            PrepareResult(v);
            ShareButton(v);
            Screens.Result(v, won, why, delta, rating, reward, new Screens.Stats
            {
                Shots = _myShots, Potted = _myPots, BestRun = _bestRun, Seconds = (float)(GameClient.Now - _matchStarted),
            });
            // a cup match leads back to the bracket instead of a rematch
            v.SetText("Revanş", AgainLabel());
            if (won) Celebrate.Win(v);
            // the winner's victory effect: yours in full, the rival's briefly when you lost (never in practice)
            int winnerSeat = _spectating ? -1 : (won ? (_mode == Mode.Online ? _you : 0) : (_mode == Mode.Online ? 1 - _you : -1));
            if (winnerSeat >= 0) Celebrate.Victory(v, won ? (_tryOn != null ? Look(_you, "victory") : Me.Equipped("victory")) : Look(winnerSeat, "victory"), !won);
            if (_pendingReport != null) { ReportInfo r = _pendingReport; _pendingReport = null; if (!PlayMoment(v, r)) Celebrate.Result(v, r); }
        }

        // ---------------------------------------------------------------- strokes

        void PracticeBotTurn(float dt)
        {
            _botClock += dt;
            if (!_botReady)
            {
                if (_botClock < 0.9f) return;
                _botDecision = _tour != null ? TourDecide() : Bot.Choose(_spec, _p, _balls, _rules, _practiceLevel, ref _rng);
                if (_botDecision.PlaceCue) _balls[Rack.CueBall].Pos = _botDecision.CuePos;
                _striker = _botDecision.Shot.Ball;
                _botAimFrom = _aim;
                _botAimTo = _botDecision.Shot.Angle * (2 * Mathf.PI / FxTrig.FullTurn);
                _botPower = _botDecision.Shot.Power / 1000f;
                _botReady = true;
                _botClock = 0f;
                return;
            }
            // swing the cue round, then draw it back
            float turn = Mathf.SmoothStep(0, 1, Mathf.Clamp01(_botClock / 0.7f));
            _aim = Mathf.LerpAngle(_botAimFrom * Mathf.Rad2Deg, _botAimTo * Mathf.Rad2Deg, turn) * Mathf.Deg2Rad;
            _power = _botPower * Mathf.SmoothStep(0, 1, Mathf.Clamp01((_botClock - 0.8f) / 0.5f));
            if (_botClock >= 1.45f)
            {
                _aim = _botAimTo;
                _power = _botPower;
                _shot = _botDecision.Shot;
                _shotPlacesCue = false;
                _phase = Phase.Striking;
                _strikeClock = 0f;
            }
        }

        static int AngleUnits(float radians) { return Mathf.RoundToInt(radians * (FxTrig.FullTurn / (2 * Mathf.PI))); }

        /// <summary>A tap on a pocket (within a ball and a half of its mouth) calls it for the 8.</summary>
        bool TapPocket(Vector2 screen)
        {
            Vector3 table;
            if (!TablePoint(screen, out table)) return false;
            Vector2 at = new Vector2(table.x, table.z);
            int best = -1;
            float bestD = _radius * 3.2f;
            for (int k = 0; k < _spec.Pockets.Length; k++)
            {
                float d = (new Vector2(_spec.Pockets[k].Center.X.ToFloat(), _spec.Pockets[k].Center.Y.ToFloat()) - at).magnitude;
                if (d < bestD) { bestD = d; best = k; }
            }
            if (best < 0) return false;
            _called = best;
            _calledByHand = true;
            Haptics.Play(Haptics.Kind.Light);
            return true;
        }

        /// <summary>The player let go of the power strip.</summary>
        void PlayerShoots()
        {
            bool needsCall = _rules.NeedsCall(_balls);
            if (needsCall && _called < 0)
            {
                // nothing aimed at a pocket and nothing tapped: ask for the call instead of shooting
                _power = 0f;
                _hud.SetPower(0, false);
                _hud.Toast(Loc.T("Əvvəl 8 üçün luzanı seç"));
                return;
            }
            _shot = new Shot(AngleUnits(_aim), Mathf.Clamp(Mathf.RoundToInt(_power * 1000f), 1, 1000),
                Mathf.RoundToInt(_spin.x * 1000f), Mathf.RoundToInt(_spin.y * 1000f), _striker, needsCall ? _called + 1 : 0);
            _shotPlacesCue = _rules.BallInHand;
            _shotCue = _balls[Rack.CueBall].Pos;
            _myShots++;
            if (_mode == Mode.Online)
            {
                var m = new Msg { t = "shot", hasCue = _shotPlacesCue, cueX = _shotCue.X.Raw, cueY = _shotCue.Y.Raw };
                m.SetShot(_shot);
                _net.Send(m);
                _awaitingEcho = true;
                _verdict = null;
            }
            _phase = Phase.Striking;
            _strikeClock = 0f;
        }

        void Fire()
        {
            if (_shotPlacesCue) _balls[Rack.CueBall].Pos = _shotCue;
            _rules.BallInHand = false;
            _sim = new ShotSim(_spec, _p, _balls);
            _sim.Strike(_shot);
            _sfx.CueHit(_shot.Power / 1000f);
            if (MyTurn) Haptics.Stroke(_shot.Power / 1000f);
            if (_fx != null) _fx.Trail(_ballT[_shot.Ball], Look(_rules.Turn, "trail"), _shot.Power / 1000f);
            if (_rig != null) _rig.Stroke();
            _eventsSeen = 0;
            _simClock = 0;
            _phase = Phase.Rolling;
            _cue.SetVisible(false);
            _guide.SetVisible(false);
            _hud.SetControlsVisible(false);
            _hud.SetStatus("");
            _power = 0f;
            _hud.SetPower(0, false);
        }

        void Roll(float dt)
        {
            _simClock += dt;
            int target = (int)(_simClock * _p.StepsPerSecond), steps = 0;
            bool moving = true;
            while (_sim.StepCount < target && steps++ < MaxStepsPerFrame && moving) moving = _sim.Step();
            if (steps >= MaxStepsPerFrame) _simClock = _sim.StepCount / (double)_p.StepsPerSecond; // slow frame: do not try to catch up

            for (; _eventsSeen < _sim.Events.Count; _eventsSeen++)
            {
                SimEvent e = _sim.Events[_eventsSeen];
                float speed = e.Speed.ToFloat();
                if (e.Type == SimEventType.BallBall) _sfx.BallHit(speed);
                else if (e.Type == SimEventType.Cushion) _sfx.Cushion(speed);
                else
                {
                    _sfx.Pocket(speed);
                    if (_fx != null) _fx.Pocket(_ballT[e.A].position, Look(_rules.Turn, "pocket"));
                    bool scores = e.A != Rack.CueBall || _game == GameMode.Pyramid;   // in pyramid the striker is a point too
                    if (MyTurn && scores) Haptics.Play(Haptics.Kind.Success);
                    if (MyTurn && scores) _myPots++;
                    _drop[e.A] = 0f;
                    _dropFrom[e.A] = _ballT[e.A].position;
                }
            }
            if (!moving) EndShot();
        }

        void EndShot()
        {
            if (_watch != null) { WatchShotDone(); return; }
            if (_coach != Coach.None) { TutorialShotDone(); return; }
            if (_puzzle != null) { PuzzleShotDone(); return; }
            if (GhostEndShot()) return;
            if (_mode == Mode.Online)
            {
                _localHash = _sim.Hash().ToString("x16");
                _sim = null;
                _phase = Phase.Waiting;
                _hud.SetStatus("");
                if (_verdict != null && !_awaitingEcho) Settle(_verdict);   // the opponent's stroke: we already have the verdict
                return;
            }

            int shooter = _rules.Turn;
            TourStroke(shooter);
            _rules.Resolve(_spec, _p, _balls, _sim.Events, _shot);
            _sim = null;
            SyncAfterRestore();
            if (_rules.Winner >= 0)
            {
                _phase = Phase.Over;
                _hud.Refresh(_rules, _balls, _you);
                string why = _game == GameMode.EightBall
                    ? (shooter == _rules.Winner ? "8 nömrəli top luzada"
                        : _rules.LastFoul == Foul.WrongPocket ? "8 nömrəli top seçilməyən luzaya düşdü" : "8 nömrəli top vaxtından əvvəl düşdü")
                    : WinWhy(_rules.Winner == _you);
                if (_tour != null) { TourOver(_rules.Winner == _you, Loc.T(why)); return; }
                ShowResult(_rules.Winner == _you, Loc.T(why) + " · " + Loc.T("məşq"), 0, Me.Rating, 0);
                return;
            }
            Announce(shooter);
            BeginTurn();
        }

        readonly int[] _scoreSeen = new int[2];

        /// <summary>Snooker: what the player to shoot is on, as a word ("qırmızı", "rəngli", or the colour).</summary>
        string SnookerOn()
        {
            var r = _rules as SnookerRules;
            if (r == null) return "";
            return SnookerBallName(r.BallOn(_balls));
        }

        /// <summary>1 = a red, 0 = any colour, 16..21 the colours.</summary>
        static string SnookerBallName(int on)
        {
            switch (on)
            {
                case 1: return "qırmızı";
                case 0: return "rəngli";
                case SnookerRules.Yellow: return "sarı";
                case SnookerRules.Green: return "yaşıl";
                case SnookerRules.Brown: return "qəhvəyi";
                case SnookerRules.Blue: return "göy";
                case SnookerRules.Pink: return "çəhrayı";
                default: return "qara";
            }
        }

        /// <summary>Snooker fouls name what went wrong and the points the opponent got for it.</summary>
        bool AnnounceSnookerFoul(int shooter)
        {
            if (_game != GameMode.Snooker || _rules.LastFoul == Foul.None || _rules.LastFoul == Foul.TimeOut) return false;
            int given = _rules.Score[1 - shooter] - _scoreSeen[1 - shooter];
            string what;
            switch (_rules.LastFoul)
            {
                case Foul.Scratch: what = "Faul: ağ top luzaya düşdü"; break;
                case Foul.NoHit: what = "Faul: hədəf topa dəymədi"; break;
                case Foul.WrongBall: what = "Faul: əvvəl başqa topa dəydi"; break;
                default: what = "Faul: hədəf olmayan top düşdü"; break;
            }
            _hud.Toast(Loc.T(what) + (given > 0 ? " · " + Loc.F("rəqibə +{0}", given) : ""));
            return true;
        }

        void Announce(int shooter)
        {
            if (shooter == _you) { _run = _rules.LastShotKeptTurn ? _run + 1 : 0; _bestRun = Mathf.Max(_bestRun, _run); _hud.SetShotCount(_myShots + 1); }
            if (AnnounceSnookerFoul(shooter)) return;
            switch (_rules.LastFoul)
            {
                case Foul.Scratch: _hud.Toast("Faul: ağ top luzaya düşdü"); break;
                case Foul.NoHit: _hud.Toast(_game == GameMode.Pyramid ? "Faul: heç bir daşa dəymədi · 1 xal cəza" : "Faul: heç bir topa dəymədi"); break;
                case Foul.WrongBall: _hud.Toast(_game == GameMode.NineBall ? "Faul: əvvəl ən kiçik nömrəyə dəymədi" : "Faul: yanlış topa dəydi"); break;
                case Foul.NoRail: _hud.Toast(_game == GameMode.Pyramid ? "Faul: daş borta çatmadı · 1 xal cəza" : "Faul: top borta çatmadı"); break;
                case Foul.BadBreak: _hud.Toast("Faul: zəif qırış · 4 top borta çatmadı"); break;
                case Foul.Kitchen: _hud.Toast("Faul: xəttin arxasındakı topa birbaşa vurdu"); break;
                default:
                    if (_spectating)
                    {
                        if (_rules.LastShotKeptTurn) _hud.Toast(Loc.F("{0} davam edir", _seatNames[shooter]));
                        break;
                    }
                    if (_rules.Groups[_you] != BallGroup.None && !_groupsAnnounced)
                    {
                        _groupsAnnounced = true;
                        _hud.Toast(_rules.Groups[_you] == BallGroup.Solids ? "Sən bütövləri vurursan" : "Sən zolaqlıları vurursan");
                    }
                    else if (_rules.LastShotKeptTurn) _hud.Toast(shooter == _you ? "Davam et!" : _opponentName + " davam edir");
                    break;
            }
        }

        // ---------------------------------------------------------------- input

        void HandleInput()
        {
            if (_phase == Phase.Home) return;
            if (_hud.SpinEditorOpen) { _drag = Drag.None; return; }   // the spin editor takes its own touches
            if (Gestures()) return;
            Pointer pointer = Pointer.current;
            if (pointer == null) return;
            Vector2 pos = pointer.position.ReadValue();
            bool down = pointer.press.wasPressedThisFrame, held = pointer.press.isPressed, up = pointer.press.wasReleasedThisFrame;
            bool canPlay = _phase == Phase.Aiming && MyTurn;

            if (down)
            {
                _pressPos = _lastPos = pos;
                HudZone zone = _hud.ZoneAt(pos);
                if (Debug.isDebugBuild) Debug.Log("[KIY] press " + pos + " screen " + Screen.width + "x" + Screen.height + " panel " + _ui.ToPanel(pos) + " zone " + zone + " " + _hud.DebugBounds());
                if (zone == HudZone.Menu)
                {
                    _drag = Drag.None;
                    MenuPressed();
                    return;
                }
                if (zone == HudZone.View) { _drag = Drag.None; return; }   // the button handles its own tap
                if (OverLongAimPill(pos)) { _drag = Drag.None; return; }   // the long line switch too
                if (zone == HudZone.Emote) { _drag = Drag.None; _hud.EmotePressed(pos); return; }
                // a double tap on the table: back to the whole table
                if (_hud.OverTable(pos))
                {
                    if (Time.unscaledTime - _lastTapAt < 0.45f && (pos - _lastTapPos).sqrMagnitude < 40f * 40f)
                    {
                        if (_rig != null) _rig.Reset();
                        _lastTapAt = -10f;
                        _drag = Drag.None;
                        return;
                    }
                    _lastTapAt = Time.unscaledTime;
                    _lastTapPos = pos;
                }
                if (!canPlay) { _drag = Drag.None; return; }
                if (zone != HudZone.Power && zone != HudZone.Spin && zone != HudZone.Wheel && _rules.NeedsCall(_balls) && TapPocket(pos)) { _drag = Drag.None; return; }
                _drag = zone == HudZone.Power ? Drag.Power : zone == HudZone.Wheel ? Drag.Wheel : zone == HudZone.Spin ? Drag.Spin
                    : _hud.OverTable(pos) ? Drag.Aim : Drag.None;
                if (_drag == Drag.Aim)
                {
                    Vector3 table;
                    // a finger on the floor round the table turns the cue finely (the design has no wheel)
                    if (TablePoint(pos, out table) && (Mathf.Abs(table.x) > _looks.ClothHalf.x + TableBuilder.RailWidth * 0.5f || Mathf.Abs(table.z) > _looks.ClothHalf.y + TableBuilder.RailWidth * 0.5f)
                        && (_rig == null || _rig.Mode != CameraRig.View.Cue))
                        _drag = Drag.Wheel;
                    else if (_rules.BallInHand && TablePoint(pos, out table) && (table - BallWorld(Rack.CueBall)).magnitude < _radius * 2.6f) _drag = Drag.Place;
                    else
                    {
                        float touch;
                        _aimGrabOffset = TouchAngle(pos, out touch) ? Mathf.DeltaAngle(touch * Mathf.Rad2Deg, _aim * Mathf.Rad2Deg) * Mathf.Deg2Rad : 0f;
                    }
                }
            }

            if (held && canPlay)
            {
                switch (_drag)
                {
                    case Drag.Aim:
                        // behind the cue, the finger turns the view: a full sideways swipe is about 70 degrees
                        if (_rig != null && _rig.Mode == CameraRig.View.Cue)
                        {
                            if ((pos - _pressPos).sqrMagnitude > 16f) _aim -= (pos.x - _lastPos.x) / Screen.width * 1.2f;
                            break;
                        }
                        float touch;
                        if ((pos - _pressPos).sqrMagnitude > 16f && TouchAngle(pos, out touch)) _aim = touch + _aimGrabOffset;
                        break;
                    case Drag.Place:
                        Vector3 table;
                        if (TablePoint(pos, out table))
                        {
                            var spot = new FxVec2(Fx.FromMicro((long)(table.x * 1e6f)), Fx.FromMicro((long)(table.z * 1e6f)));
                            if (_game == GameMode.Snooker) spot = IntoD(spot);   // the cue ball slides along the D's edge
                            else if (KitchenHand)
                            {
                                // the cue ball stops at the head string
                                Fx line = Rules.HeadString(_spec);
                                if (spot.Y > line) spot.Y = line;
                            }
                            if (_rules.CanPlace(_spec, _p, _balls, spot)) _balls[Rack.CueBall].Pos = spot;
                        }
                        break;
                    case Drag.Wheel:
                        float dy = (pos.y - _lastPos.y - A11y.HandSign * (pos.x - _lastPos.x)) / Screen.height;   // mirrored for the left hand
                        _aim += dy * 0.22f;      // a full-screen swipe turns the cue about 12 degrees
                        _wheelTurns += dy * 22f;
                        _hud.ScrollWheel(_wheelTurns);
                        break;
                    case Drag.Power:
                        // pull the strip down, like drawing the cue back (HANDOFF §6 Matç)
                        _power = Mathf.Clamp01((_pressPos.y - pos.y) / _hud.PowerTravelPixels);
                        _hud.SetPower(_power, true);
                        break;
                    case Drag.Spin:
                        _spin = _hud.SpinFromScreen(pos);
                        _hud.SetSpin(_spin);
                        break;
                }
            }
            _lastPos = pos;

            if (up)
            {
                if (_drag == Drag.Power && canPlay)
                {
                    if (_power > 0.03f) PlayerShoots();
                    else { _power = 0f; _hud.SetPower(0, false); }
                }
                // pyramid: a tap (not a drag) on a ball makes it the one to strike
                if (_drag == Drag.Aim && canPlay && _game == GameMode.Pyramid && (pos - _pressPos).magnitude < 14f) SelectStriker(pos);
                // a tap (not a drag) on the small spin ball opens the big spin editor
                if (_drag == Drag.Spin && canPlay && (pos - _pressPos).magnitude < 14f)
                    _hud.OpenSpinEditor(_spin, s2 => _spin = s2);
                _drag = Drag.None;
            }
        }

        /// <summary>
        /// Two fingers on the table: pinch to zoom, move to pan (any time, also while the balls roll). A gesture
        /// cancels a drag that had started and nothing aims until every finger is up. In the Editor the mouse wheel zooms.
        /// </summary>
        bool Gestures()
        {
            if (_rig == null) return false;
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f && _hud.OverTable(mouse.position.ReadValue())) _rig.ZoomBy(wheel > 0 ? 1.12f : 1f / 1.12f);
            }
            Touchscreen ts = Touchscreen.current;
            if (ts == null) return false;
            Vector2 a = Vector2.zero, b = Vector2.zero;
            int down = 0;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                if (down == 0) a = t.position.ReadValue(); else if (down == 1) b = t.position.ReadValue();
                down++;
            }
            if (down >= 2)
            {
                float dist = (a - b).magnitude;
                Vector2 mid = (a + b) * 0.5f;
                if (!_gesture || _pinchStart <= 0f)
                {
                    _gesture = true;
                    _pinchStart = dist;
                    _pinchMid = mid;
                    // a drag that had begun (aim, power) stops where it was
                    if (_drag == Drag.Power) { _power = 0f; _hud.SetPower(0, false); }
                    _drag = Drag.None;
                    return true;
                }
                if (dist > 1f && _pinchStart > 1f)
                {
                    Vector3 under;
                    if (TablePoint(mid, out under)) _rig.ZoomAt(dist / _pinchStart, new Vector2(under.x, under.z));
                    else _rig.ZoomBy(dist / _pinchStart);
                }
                _rig.PanBy(mid - _pinchMid, _hud.TablePixels);
                _pinchStart = dist;
                _pinchMid = mid;
                return true;
            }
            if (_gesture)
            {
                // the gesture is over only when every finger is up
                if (down == 0) { _gesture = false; _pinchStart = -1f; }
                return true;
            }
            return false;
        }

        /// <summary>The bottom-right button. Practice: back to the lobby. Online: resigns, after a second tap to confirm.</summary>
        void MenuPressed()
        {
            if (_watch != null) { EndWatch(); return; }
            if (_spectating) { StopSpectating(); return; }
            if (_tryOn != null) { if (_phase != Phase.Rolling && _phase != Phase.Striking) EndTryOn(); return; }
            if (GhostMenuPressed()) return;
            if (_mode == Mode.Practice || _phase == Phase.Over) { if (_phase != Phase.Rolling && _phase != Phase.Striking) GoHome(); return; }
            StorePages.Ask(Loc.T("Təslim olursan?"), Loc.T("Matç rəqibin qələbəsi ilə bitəcək və reytinq xalı itiriləcək."),
                Loc.T("Təslim ol"), true, () => { if (_phase != Phase.Over) _net.Send(new Msg { t = "leave" }); });
        }

        /// <summary>The point of the table (at ball-centre height) under the finger, through the table picture on the match screen.</summary>
        bool TablePoint(Vector2 screen, out Vector3 point)
        {
            point = Vector3.zero;
            Vector2 uv = _hud.TableViewport(screen);
            Ray ray = Cam.ViewportPointToRay(new Vector3(uv.x, uv.y, 0f));
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            point = ray.origin + ray.direction * ((_radius - ray.origin.y) / ray.direction.y);
            return true;
        }

        /// <summary>Angle from the cue ball to the point of the table under the finger.</summary>
        bool TouchAngle(Vector2 screen, out float angle)
        {
            angle = 0f;
            Vector3 hit;
            if (!TablePoint(screen, out hit)) return false;
            Vector3 ball = BallWorld(_striker);
            Vector2 d = new Vector2(hit.x - ball.x, hit.z - ball.z);
            if (d.sqrMagnitude < _radius * _radius) return false;
            angle = Mathf.Atan2(d.y, d.x);
            return true;
        }

        // ---------------------------------------------------------------- views

        Vector3 BallWorld(int i) { return TableBuilder.ToWorld(_balls[i].Pos, _radius); }

        void SyncViews(float dt)
        {
            for (int i = 0; i < _balls.Length; i++)
            {
                if (_drop[i] >= 0f)
                {
                    // rolling over the lip and down the hole
                    if (!_ballT[i].gameObject.activeSelf) continue;
                    _drop[i] += dt;
                    float k = Mathf.Clamp01(_drop[i] / DropTime);
                    Vector3 hole = TableBuilder.ToWorld(_spec.Pockets[_balls[i].Pocket < 0 ? 0 : _balls[i].Pocket].Center, _radius);
                    Vector3 p = Vector3.Lerp(_dropFrom[i], hole, Mathf.SmoothStep(0, 1, k));
                    p.y = _radius - k * k * 0.085f;
                    _ballT[i].position = p;
                    _ballT[i].localScale = Vector3.one * Mathf.Lerp(1f, 0.72f, k);
                    _shadowT[i].gameObject.SetActive(false);
                    if (k >= 1f) _ballT[i].gameObject.SetActive(false);
                    continue;
                }
                Vector3 pos = BallWorld(i);
                if (dt > 0f && _phase == Phase.Rolling)
                {
                    // Core axes (x, y, z-up) map to world (x, z, y); the swap flips the turning sense
                    Vector3 w = -new Vector3(_balls[i].Wx.ToFloat(), _balls[i].Wz.ToFloat(), _balls[i].Wy.ToFloat());
                    float speed = w.magnitude;
                    if (speed > 1e-4f) _spinRot[i] = Quaternion.AngleAxis(speed * dt * Mathf.Rad2Deg, w / speed) * _spinRot[i];
                }
                _ballT[i].SetPositionAndRotation(pos, _spinRot[i]);
                _shadowT[i].position = new Vector3(pos.x + 0.011f, 0.0012f, pos.z - 0.012f);   // the club lamp is up and to the left (design 05b)
            }
            if (_markers != null) _markers.Sync(_ballT, Cam);
        }

        void RefreshAim()
        {
            if (_striker < 0 || _striker >= _balls.Length) _striker = Rack.CueBall;
            bool show = (_phase == Phase.Aiming || _phase == Phase.Striking) && _balls[_striker].OnTable;
            _cue.SetVisible(show);
            // the guide is the shooter's own aid: the opponent's line is not shown (it would give away nothing new
            // in practice, but online the player should judge the opponent's shot from the cue alone)
            bool guide = _phase == Phase.Aiming && show && (MyTurn || (_mode == Mode.Practice && _botReady));
            _guide.SetVisible(guide);
            if (!show) return;

            Vector3 dir = new Vector3(Mathf.Cos(_aim), 0, Mathf.Sin(_aim));
            float gap = CueView.RestGap + _power * CueView.MaxPull;
            if (_phase == Phase.Striking) gap = Mathf.Lerp(gap, 0.001f, Mathf.Clamp01(_strikeClock / StrikeTime));
            float reach = _radius * _p.MaxTipOffset.ToFloat();
            _cue.Place(BallWorld(_striker), dir, _radius, gap, _spin * reach);
            if (guide)
            {
                _guide.CallMode = MyTurn && _rules.NeedsCall(_balls);
                _guide.Called = _calledByHand ? _called : -1;
                _guide.KitchenLine = KitchenHand ? Rules.HeadString(_spec).ToFloat() : float.NaN;
                _guide.Long = LongAimHere && LongAim.Enabled;   // offline practice only: checked on every rebuild (LongAim)
                _guide.Rebuild(_balls, _spec, _radius, _aim, _striker);
                if (_guide.CallMode && !_calledByHand) _called = _guide.Predicted;
            }
        }

        /// <summary>Straight-down camera that keeps the whole table between the side controls.</summary>
        public void FitCamera()
        {
            _lastAspect = Cam.aspect;
            float tableWidth = 2 * (_spec.HalfWidth.ToFloat() + TableBuilder.CushionDepth + TableBuilder.RailWidth);
            float tableLength = 2 * (_spec.HalfLength.ToFloat() + TableBuilder.CushionDepth + TableBuilder.RailWidth);
            // the camera's picture is the table area of the match screen: fit the whole table into it
            float visibleHeight = Mathf.Max(tableLength, tableWidth / Mathf.Max(0.1f, Cam.aspect)) * 1.01f;
            Cam.fieldOfView = CameraFov;
            float height = visibleHeight / (2f * Mathf.Tan(CameraFov * 0.5f * Mathf.Deg2Rad));
            Cam.transform.SetPositionAndRotation(new Vector3(0, height, 0f), Quaternion.Euler(90, 0, 0));
            // a thin slab around the table keeps the shadow map sharp
            Cam.nearClipPlane = height - 0.7f;
            Cam.farClipPlane = height + 0.5f;
            if (_rig != null) _rig.Fit(new Vector2(tableWidth, tableLength) * 0.5f, Cam.aspect);
        }

        // ---------------------------------------------------------------- determinism check

        /// <summary>Replays a few golden shots on this device and logs whether the hashes match the server's.</summary>
        void SelfCheck()
        {
            if (Art.GoldenShots == null) return;
            int ok = 0, total = 0;
            foreach (string raw in Art.GoldenShots.text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (total >= 6) break;
                var g = Golden.Parse(line);
                total++;
                if (Golden.Run(g.shot) == g.hash) ok++;
            }
            string result = "golden shots on this device: " + ok + "/" + total + (ok == total ? " OK" : " MISMATCH");
            Debug.Log("[KIY] " + result);
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "selfcheck.txt"), result); }
            catch (System.Exception) { }
        }
    }
}
