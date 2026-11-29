using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kiy
{
    // ---------------------------------------------------------------- what the server sends (Kiy.Server.Progress DTOs)

    [Serializable] public sealed class QuestInfo { public int idx; public string kind, text, ev; public int target, progress, chalk, xp; public bool claimed; public bool Done { get { return progress >= target; } } }
    [Serializable] public sealed class AchInfo { public string id, name, text; public int tier, tiers, value, next; }
    [Serializable]
    public sealed class PassInfo
    {
        public int season; public string name; public int secondsLeft, level, levels, into, per, premium, premiumGold, premiumPlusGold, plusLevels;
        public int[] claimedFree = new int[0], claimedPremium = new int[0];
    }
    [Serializable] public sealed class LoginInfo { public int day, streak; public bool today; }
    [Serializable] public sealed class DailyInfo { public bool registered, running; public int players, secondsToStart; public string game = "8ball"; }
    [Serializable] public sealed class LiveRoom { public string id, name0, name1, kind, face0, face1; public int rating0, rating1, round, spectators; }
    [Serializable] public sealed class LiveList { public LiveRoom[] rooms = new LiveRoom[0]; }
    [Serializable] public sealed class MemberInfo { public string name, avatar, frame, handle; public int rating; public bool online; }
    [Serializable] public sealed class ClubInfo { public string name, code; public bool owner; public MemberInfo[] members = new MemberInfo[0]; public ClubWeekInfo week; }
    /// <summary>The club weekly league (ClubWeekDto): this club's points and place now, and the top of the table.</summary>
    [Serializable] public sealed class ClubWeekInfo { public string week; public int secondsLeft, points, wins, place, clubs; public ClubWeekRow[] top = new ClubWeekRow[0]; }
    [Serializable] public sealed class ClubWeekRow { public int place, points; public string name; public bool mine; }
    [Serializable] public sealed class GpInfo { public bool open; public int secondsLeft, points, played, rank, players, countBest, finalIn = -1, finalSize; public string game = "8ball"; }
    [Serializable] public sealed class RewardInfo { public int level, chalk, gold; public string item; }
    [Serializable] public sealed class UnlockInfo { public string id, name, text; public int tier, at, chalk, gold; }
    [Serializable]
    public sealed class ReportInfo
    {
        public string kind; public bool won;
        public int chalk, chalkBase, gold, xp, streak, streakGold, levelFrom, levelTo, place, day;
        public float mult; public string tier;
        public RewardInfo[] levelRewards = new RewardInfo[0];
        public UnlockInfo[] unlocked = new UnlockInfo[0];
        public string[] questsDone = new string[0];
        public string label;                       // cup and season: what it was ("Mövsüm 3 · Platin")
        public string masteryItem; public int masteryLevel;   // match: a cue reached a new mastery level
        public MomentInfo moment;                  // match: every bar before and after, for the result screen (MatchMoment)
    }
    [Serializable]
    public sealed class ProgressInfo
    {
        public long xp;
        public int level = 1, into, need = 200, maxLevel = 60, nextStageAt;
        public string stage = "Həvəskar", stageId = "amateur", nextStage;
        public int streak, bestStreak, nextTierAt;
        public float mult = 1f, nextMult;
        public string tier, nextTier;
        public int matches, wins, pots, bestRun, bestStroke, cleanWins, cupWins, trophies, items, maxRating, weekDelta;
        public int questSeconds;
        public QuestInfo[] quests = new QuestInfo[0];
        public AchInfo[] achievements = new AchInfo[0];
        public PassInfo pass = new PassInfo();
        public GpInfo gp = new GpInfo();
        public LoginInfo login = new LoginInfo();
        public DailyInfo daily = new DailyInfo();
        public string country, city, clubName;
        public ReportInfo report;
    }
    /// <summary>Günün zərbəsi (server DailyShotDto): one table's puzzle today, the tries, the streak and what a solve pays,
    /// and every table in short (the picker on the screen).</summary>
    [Serializable]
    public sealed class DailyShotInfo
    {
        public int day, number, target, pocket, attempts, maxAttempts = 3, streak, chalk, secondsLeft, reward;
        public double mult = 1;
        public bool solved;
        public string result;
        public long[] px = new long[0], py = new long[0];
        public bool[] on = new bool[0];
        public string game = "8ball";   // the table: 8ball, 9ball, pyramid, snooker
        public string kind = "pot";     // pot, combination, carom, called_pocket, svoyak, red, colour, escape
        public int via = -1;            // combination/carom: the lowest ball (hit it first); escape: the colour in the way
        public int difficulty = 1;      // 1 easy .. 3 hard
        public int solvedToday, sweepChalk, sweepReward;
        public bool sweepPaid;
        public DailyShotTable[] tables = new DailyShotTable[0];
        public DailyShotTheme theme;   // an open event's dress (title, table, ball set); empty ev on an ordinary day
        [NonSerialized] public bool weekly;
        /// <summary>The event's title in the phone's language, or null when no event dresses the puzzle.</summary>
        public string ThemeTitle
        {
            get
            {
                if (theme == null || string.IsNullOrEmpty(theme.ev) || weekly) return null;
                string t = Loc.Lang == "en" ? theme.titleEn : Loc.Lang == "ru" ? theme.titleRu : Loc.Lang == "tr" ? theme.titleTr : theme.title;
                return string.IsNullOrEmpty(t) ? theme.title : t;
            }
        }   // the phone's own: this is Həftənin zərbəsi (Weekly.AsPuzzle), not a daily table
        public bool Open { get { return !solved && attempts < maxAttempts && px.Length > 0; } }
        public Kiy.Core.GameMode Game { get { return Kiy.Core.Games.Parse(game); } }

        public Kiy.Core.PuzzleKind Kind
        {
            get
            {
                switch (kind)
                {
                    case "combination": return Kiy.Core.PuzzleKind.Combination;
                    case "carom": return Kiy.Core.PuzzleKind.Carom;
                    case "called_pocket": return Kiy.Core.PuzzleKind.CalledPocket;
                    case "svoyak": return Kiy.Core.PuzzleKind.Svoyak;
                    case "red": return Kiy.Core.PuzzleKind.Red;
                    case "colour": return Kiy.Core.PuzzleKind.Colour;
                    case "escape": return Kiy.Core.PuzzleKind.Escape;
                    default: return Kiy.Core.PuzzleKind.Pot;
                }
            }
        }
    }
    /// <summary>The LiveOps event that dresses today's puzzles (server LiveOps.PuzzleThemeDto); table/balls: catalog ids or empty.</summary>
    [Serializable]
    public sealed class DailyShotTheme
    {
        public string ev, theme, title, titleEn, titleRu, titleTr, table, balls;
    }
    /// <summary>One table's puzzle of the day in the picker.</summary>
    [Serializable]
    public sealed class DailyShotTable
    {
        public string game, kind;
        public int attempts, maxAttempts, difficulty, chalk;
        public bool solved;
    }
    [Serializable] public sealed class LeaderRow { public int rank, rating; public string name, avatar, frame, handle; public bool me, vip; }
    /// <summary>Someone's profile room as a visitor sees it (server VisitDto).</summary>
    [Serializable]
    public sealed class VisitInfo
    {
        public string handle, name, country, city;
        public int rating, wins, losses, likes, level;
        public bool liked, me;
        public string[] loadout = new string[0];
    }
    [Serializable] public sealed class Leaderboard { public LeaderRow[] top = new LeaderRow[0]; public int myRank, myRating, weekDelta, players; public string scope, label; }

    // ---------------------------------------------------------------- shared/config/progression.json (to draw the road and the pass)

    [Serializable] public sealed class StageDef { public int from; public string id, name; }
    [Serializable] public sealed class MilestoneDef { public int level, gold, chalk; public string item; }
    [Serializable] public sealed class RoadDef { public int maxLevel, @base, step, chalkBase, chalkPerLevel; public StageDef[] stages; public MilestoneDef[] milestones; }
    [Serializable] public sealed class StreakTierDef { public int at, gold; public float mult; public string name; }
    [Serializable] public sealed class StreakDef { public StreakTierDef[] tiers; }
    [Serializable] public sealed class LoginDayDef { public int day, chalk, gold; }
    [Serializable] public sealed class LoginDef { public LoginDayDef[] days; }
    [Serializable] public sealed class PassRewardDef { public int level, chalk, gold; public string item; }
    [Serializable] public sealed class PassDef { public PassRewardDef[] free, premium; public int levels, xpPerLevel; }
    [Serializable] public sealed class PrizeDef { public int place, chalk, gold; public string item; public bool trophy; }
    [Serializable] public sealed class CupDef { public int size, fillSeconds; public PrizeDef[] prizes; }
    [Serializable] public sealed class GrandPrixDef { public int countBest; public PrizeDef[] prizes; }
    [Serializable] public sealed class DailyCupDef { public int size, hour, minute; public PrizeDef[] prizes; }
    [Serializable] public sealed class TournamentsDef { public CupDef quickCup; public DailyCupDef dailyCup; public GrandPrixDef grandPrix; }
    [Serializable] public sealed class CueMasteryDef { public int[] levels = { 10, 30, 75, 150, 300 }; public int[] chalk = new int[0]; }
    [Serializable] sealed class ProgressionFile { public RoadDef road; public LoginDef login; public StreakDef streak; public PassDef pass; public TournamentsDef tournaments; public CueMasteryDef cueMastery; }

    /// <summary>
    /// The player's progression as the server last sent it, the leaderboard, the quick cup they are in,
    /// and the rules from shared/config/progression.json (copied into Resources by the scene builder).
    /// </summary>
    public static class Prog
    {
        public static ProgressInfo State = new ProgressInfo();
        public static Leaderboard Board;
        public static double ReceivedAt;              // GameClient.Now when State arrived (for countdowns)
        public static event Action<ReportInfo> Reported;
        public static event Action Changed;

        // the quick cup: names in bracket order, the place of those who are out (0 = still in), the round (0 = gathering)
        public static LiveList Live = new LiveList();
        public static ClubInfo Club;
        public static string BoardScope = "global";
        /// <summary>Which game's table the league screen shows ("8ball", "9ball", "pyramid", "snooker").</summary>
        public static string BoardGame = "8ball";

        /// <summary>The game the player last picked on the Oyna screen (MatchGame.Modes, "kiy.game"): the quick cup is joined in it.</summary>
        public static Kiy.Core.GameMode PickedGame
        {
            get
            {
                int g = UnityEngine.PlayerPrefs.GetInt("kiy.game", 0);
                return g >= 0 && g <= 3 ? (Kiy.Core.GameMode)g : Kiy.Core.GameMode.EightBall;
            }
        }

        /// <summary>A game's name as the player reads it ("8-top", "9-top", "Piramida", "Snuker"), translated.</summary>
        public static string GameName(string game)
        {
            switch (game)
            {
                case "9ball": return Loc.T("9-top");
                case "pyramid": return Loc.T("Piramida");
                case "snooker": return Loc.T("Snuker");
                default: return Loc.T("8-top");
            }
        }

        public static void SetLive(LiveList l)
        {
            Live = l ?? new LiveList();
            foreach (LiveRoom r in Live.rooms ?? new LiveRoom[0]) { Faces.Set(r.name0, r.face0); Faces.Set(r.name1, r.face1); }
            if (Changed != null) Changed();
        }

        public static void SetClub(ClubInfo c)
        {
            Club = c;
            if (c != null) foreach (MemberInfo m in c.members ?? new MemberInfo[0]) Faces.Set(m.name, m.avatar, m.frame);
            if (Changed != null) Changed();
        }

        public static DailyShotInfo DShot;   // the puzzle of the table picked on the screen (DShotGame)
        /// <summary>The table picked on the Günün zərbəsi screen, remembered between launches ("8ball" at first).</summary>
        public static string DShotGame
        {
            get { string g = UnityEngine.PlayerPrefs.GetString("kiy.dshot", "8ball"); return string.IsNullOrEmpty(g) ? "8ball" : g; }
            set { UnityEngine.PlayerPrefs.SetString("kiy.dshot", value ?? "8ball"); }
        }
        public static string[] CupNames;
        public static int[] CupPlaces;
        public static int CupRound, CupSize = 8, CupPlace;
        public static string CupGame = "8ball";   // the game of the cup this player is in
        /// <summary>The shot of the week (server "shot_week"), null when nobody shared one this week.</summary>
        public static WatchInfo ShotWeek;
        public static bool CupDaily { get { return CupSize > 8; } }   // CupPlace: where this player finished (0 = still playing)
        public static double CupJoinedAt;
        public static bool InCup { get { return CupNames != null && CupPlace == 0; } }

        static RoadDef _road; static LoginDef _login; static StreakDef _streak; static PassDef _pass; static TournamentsDef _tour;

        public static void Set(ProgressInfo p, double now)
        {
            State = p ?? new ProgressInfo();
            ReceivedAt = now;
            if (Changed != null) Changed();
            if (p != null && p.report != null && Reported != null) Reported(p.report);
        }

        public static void SetBoard(Leaderboard b)
        {
            Board = b;
            if (b != null) foreach (LeaderRow r in b.top ?? new LeaderRow[0]) Faces.Set(r.name, r.avatar, r.frame);
            if (Changed != null) Changed();
        }

        public static void Load()
        {
            if (_road != null) return;
            var text = Resources.Load<TextAsset>("progression");
            ProgressionFile f = text != null ? JsonUtility.FromJson<ProgressionFile>(text.text) : new ProgressionFile();
            _road = f.road ?? new RoadDef { maxLevel = 60, @base = 200, step = 40, stages = new StageDef[0], milestones = new MilestoneDef[0] };
            _streak = f.streak ?? new StreakDef { tiers = new StreakTierDef[0] };
            _login = f.login ?? new LoginDef { days = new LoginDayDef[0] };
            _pass = f.pass ?? new PassDef { free = new PassRewardDef[0], premium = new PassRewardDef[0], levels = 20, xpPerLevel = 600 };
            _tour = f.tournaments ?? new TournamentsDef();
            _mastery = f.cueMastery ?? new CueMasteryDef();
        }

        static CueMasteryDef _mastery;

        /// <summary>The mastery level of a cue with this many wins, and the wins the next level needs (0 at the top).</summary>
        public static int MasteryLevel(int wins, out int nextAt)
        {
            Load();
            int level = 0;
            nextAt = 0;
            foreach (int need in _mastery.levels ?? new int[0])
            {
                if (wins >= need) level++;
                else { nextAt = need; break; }
            }
            return level;
        }

        public static int MasteryLevel(string cue)
        {
            int wins, next;
            return cue != null && Me.Mastery.TryGetValue(cue, out wins) ? MasteryLevel(wins, out next) : 0;
        }

        /// <summary>Wins each cue mastery level needs (progression.json cueMastery.levels).</summary>
        public static int[] MasteryLevels { get { Load(); return _mastery.levels ?? new int[0]; } }
        public static RoadDef Road { get { Load(); return _road; } }
        public static StreakTierDef[] StreakTiers { get { Load(); return _streak.tiers; } }
        public static LoginDayDef[] LoginDays { get { Load(); return _login.days ?? new LoginDayDef[0]; } }
        public static PassDef Pass { get { Load(); return _pass; } }
        public static TournamentsDef Tournaments { get { Load(); return _tour; } }

        public static StageDef StageAt(int level)
        {
            StageDef s = null;
            foreach (StageDef st in Road.stages) if (level >= st.from) s = st;
            return s;
        }

        public static MilestoneDef MilestoneAt(int level)
        {
            foreach (MilestoneDef m in Road.milestones) if (m.level == level) return m;
            return null;
        }

        public static int LevelChalk(int level) { return Road.chalkBase + Road.chalkPerLevel * level; }

        public static PassRewardDef PassReward(bool premium, int level)
        {
            foreach (PassRewardDef r in premium ? Pass.premium : Pass.free) if (r.level == level) return r;
            return null;
        }

        public static bool Claimed(bool premium, int level)
        {
            int[] list = premium ? State.pass.claimedPremium : State.pass.claimedFree;
            return list != null && Array.IndexOf(list, level) >= 0;
        }

        /// <summary>Seconds left on a countdown the server sent, counted down locally since it arrived.</summary>
        public static int Left(int seconds, double now) { return Mathf.Max(0, seconds - (int)(now - ReceivedAt)); }

        public static string Clock(int seconds)
        {
            int h = seconds / 3600, m = seconds / 60 % 60, s = seconds % 60;
            return h.ToString("00") + ":" + m.ToString("00") + ":" + s.ToString("00");
        }

        public static string Days(int seconds) { return Loc.F("{0} gün", Mathf.Max(1, Mathf.CeilToInt(seconds / 86400f))); }

        public static int UnlockedTiers()
        {
            int n = 0;
            foreach (AchInfo a in State.achievements) n += a.tier;
            return n;
        }

        public static int TotalTiers()
        {
            int n = 0;
            foreach (AchInfo a in State.achievements) n += a.tiers;
            return n;
        }

        public static int ClaimableQuests()
        {
            int n = 0;
            foreach (QuestInfo q in State.quests) if (q.Done && !q.claimed) n++;
            return n;
        }

        public static int ClaimablePass()
        {
            int n = 0;
            for (int lv = 1; lv <= State.pass.level; lv++)
            {
                if (PassReward(false, lv) != null && !Claimed(false, lv)) n++;
                if (State.pass.premium > 0 && PassReward(true, lv) != null && !Claimed(true, lv)) n++;
            }
            return n;
        }

        /// <summary>What a reward is, in words: "250 Təbaşir", "60 Qızıl", or the item's name.</summary>
        public static string RewardText(int chalk, int gold, string item)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(item)) { CatalogEntry e = Catalog.Get(item); parts.Add(e != null ? Loc.T(e.name) : item); }
            if (gold > 0) parts.Add(Loc.F("{0} Qızıl", Screens.Num(gold)));
            if (chalk > 0) parts.Add(Loc.F("{0} Təbaşir", Screens.Num(chalk)));
            return string.Join(" + ", parts);
        }
    }
}
