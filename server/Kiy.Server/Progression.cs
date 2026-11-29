using Kiy.Core;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Kiy.Server;

// ---------------------------------------------------------------- shared/config/progression.json

public sealed class Reward
{
    public int chalk { get; set; }
    public int gold { get; set; }
    public string item { get; set; }
    public bool trophy { get; set; }
    public bool IsEmpty => chalk <= 0 && gold <= 0 && item == null && !trophy;
}

public sealed class XpTable
{
    public int rankedWin { get; set; }
    public int rankedLoss { get; set; }
    public int practiceWin { get; set; }
    public int practiceLoss { get; set; }
    public int friendGame { get; set; }
    public int cupWin { get; set; }
    public int cupLoss { get; set; }
    public int perPot { get; set; }
}

public sealed class StreakTier
{
    public int at { get; set; }
    public double mult { get; set; }
    public int gold { get; set; }
    public string name { get; set; }
}

public sealed class StreakRules { public List<StreakTier> tiers { get; set; } = new(); }

public sealed class LoginDay { public int day { get; set; } public int chalk { get; set; } public int gold { get; set; } }

public sealed class LoginRules { public List<LoginDay> days { get; set; } = new(); }

public sealed class Stage
{
    public int from { get; set; }
    public string id { get; set; }
    public string name { get; set; }
}

public sealed class Milestone
{
    public int level { get; set; }
    public int gold { get; set; }
    public int chalk { get; set; }
    public string item { get; set; }
}

public sealed class RoadRules
{
    public int maxLevel { get; set; }
    public int @base { get; set; }
    public int step { get; set; }
    public int chalkBase { get; set; }
    public int chalkPerLevel { get; set; }
    public List<Stage> stages { get; set; } = new();
    public List<Milestone> milestones { get; set; } = new();
}

public sealed class QuestDef
{
    public string kind { get; set; }
    public int tier { get; set; }
    public int target { get; set; }
    public int chalk { get; set; }
    public int xp { get; set; }
    public string text { get; set; }
    /// <summary>The LiveOps event that added this quest for the day (null for the pool's own).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string ev { get; set; }
}

public sealed class QuestRules { public List<QuestDef> pool { get; set; } = new(); }

public sealed class AchievementTier
{
    public int at { get; set; }
    public int chalk { get; set; }
    public int gold { get; set; }
}

public sealed class AchievementDef
{
    public string id { get; set; }
    public string stat { get; set; }
    public string name { get; set; }
    public string text { get; set; }
    public List<AchievementTier> tiers { get; set; } = new();
}

public sealed class PassLevelReward
{
    public int level { get; set; }
    public int chalk { get; set; }
    public int gold { get; set; }
    public string item { get; set; }
}

public sealed class PassRules
{
    public string firstSeason { get; set; }
    public List<string> names { get; set; } = new();
    public int levels { get; set; }
    public int xpPerLevel { get; set; }
    public int premiumGold { get; set; }
    public int premiumPlusGold { get; set; }
    public int plusLevels { get; set; }
    public List<PassLevelReward> free { get; set; } = new();
    public List<PassLevelReward> premium { get; set; } = new();
}

public sealed class PlacePrize
{
    public int place { get; set; }      // this prize applies from this place down to the next entry's place
    public int chalk { get; set; }
    public int gold { get; set; }
    public string item { get; set; }
    public bool trophy { get; set; }
}

public sealed class QuickCupRules
{
    public int size { get; set; }
    public int fillSeconds { get; set; }
    public List<PlacePrize> prizes { get; set; } = new();
}

public sealed class GrandPrixRules
{
    public int countBest { get; set; }
    public int win { get; set; }
    public int loss { get; set; }
    public int perPot { get; set; }
    public int perStreak { get; set; }
    public int finalSize { get; set; }            // the best this many play the live final (0 = no final)
    public int finalDelayMinutes { get; set; } = 30;
    public List<string> games { get; set; } = new();   // the weekend's game in turn by ISO week (empty: 8-ball)
    public List<PlacePrize> prizes { get; set; } = new();
}

public sealed class DailyCupRules
{
    public int size { get; set; }
    public int hour { get; set; }
    public int minute { get; set; }
    public List<string> games { get; set; } = new();   // by weekday, Monday first (empty: 8-ball)
    public List<PlacePrize> prizes { get; set; } = new();
}

public sealed class TournamentRules
{
    public QuickCupRules quickCup { get; set; }
    public DailyCupRules dailyCup { get; set; }
    public GrandPrixRules grandPrix { get; set; }
}

public sealed class ClubRules
{
    public int maxMembers { get; set; } = 30;
    public int feedKeep { get; set; } = 200;   // the club feed keeps this many newest events per club (Community.cs)
    public int feedPage { get; set; } = 20;    // events per "club_feed" page
}

/// <summary>
/// The end of a monthly season (progression.json "seasonEnd"): who played at least minMatches ranked 8-ball matches
/// gets the reward of the league their 8-ball rating is in, and a trophy; then every rating moves softReset of the way
/// back to 1000 (0.5: a 1600 starts the next season at 1300).
/// </summary>
public sealed class SeasonEndRules
{
    public int minMatches { get; set; } = 5;
    public double softReset { get; set; } = 0.5;
    public Dictionary<string, Reward> rewards { get; set; } = new();   // by league id
}

/// <summary>Cue mastery (progression.json "cueMastery"): wins with a cue raise its level; each level pays once and shows on the cue.</summary>
public sealed class CueMasteryRules
{
    public List<int> levels { get; set; } = new();          // wins needed for level 1, 2, ...
    public List<int> chalk { get; set; } = new();           // what reaching each level pays
}

/// <summary>What one player did in one match, counted by the room.</summary>
public sealed class MatchStats
{
    public int Pots;          // object balls this player potted (the 8 included)
    public int BestStroke;    // most balls in one stroke
    public int BestRun;       // most balls in one visit to the table
    public int BreakPots;     // balls potted on this player's break
    public int Fouls;
    public int Shots;         // strokes this player played
    public int PotShots;      // strokes that potted at least one object ball
    public long DecideMs;     // time from "your turn" to the stroke, all strokes added up (anti-cheat: aim tools are fast and exact)
}

/// <summary>
/// The rules of progression (shared/config/progression.json) and the arithmetic on them. Everything here is
/// pure: the database side is <see cref="Progress"/>. Days and seasons are counted in Baku time.
/// </summary>
public sealed class DailyShotRules
{
    public int chalk { get; set; } = 150;
    public double streakStep { get; set; } = 0.1;
    public double maxMult { get; set; } = 2.0;
    public string firstDay { get; set; } = "2026-04-28";
    /// <summary>Per table ("8ball", "9ball", "pyramid", "snooker"): tries a day and the chalk of a solve.</summary>
    public Dictionary<string, DailyShotGame> games { get; set; } = new();
    /// <summary>Chalk multiplier by difficulty: easy, medium, hard.</summary>
    public List<double> difficultyMult { get; set; } = new() { 1.0, 1.0, 1.0 };
    /// <summary>Paid once a day for solving every table's puzzle.</summary>
    public int sweepChalk { get; set; }

    public DailyShotGame Game(string game) =>
        games != null && games.TryGetValue(game, out DailyShotGame g) ? g : new DailyShotGame { attempts = DailyShot.MaxAttempts, chalk = chalk };

    public double DifficultyMult(int difficulty) =>
        difficultyMult != null && difficulty >= 1 && difficulty <= difficultyMult.Count ? difficultyMult[difficulty - 1] : 1.0;
}

public sealed class DailyShotGame
{
    public int attempts { get; set; } = 3;
    public int chalk { get; set; } = 150;
}

public sealed class Progression
{
    public int UtcOffsetHours { get; private set; }
    public XpTable Xp { get; private set; }
    public StreakRules Streak { get; private set; }
    public LoginRules Login { get; private set; }
    public RoadRules Road { get; private set; }
    public QuestRules Quests { get; private set; }
    public List<AchievementDef> Achievements { get; private set; }
    public PassRules Pass { get; private set; }
    public TournamentRules Tournaments { get; private set; }
    public ClubRules Clubs { get; private set; }
    public DailyShotRules DailyShot { get; private set; }
    public SeasonEndRules SeasonEnd { get; private set; }
    public CueMasteryRules CueMastery { get; private set; }
    public NewPlayerRules NewPlayers { get; private set; }
    public ReferralRules Referral { get; private set; }
    public WeeklyShotRules WeeklyShot { get; private set; } = new();
    public ClubWeekRules ClubWeek { get; private set; } = new();
    public string Json { get; private set; }
    public string Dir { get; private set; }

    public Progression(IConfiguration config) : this(config["Economy:Dir"] ?? Economy.FindConfigDir(), true) { }

    private Progression(string dir, bool _) { Load(dir); }

    /// <summary>Reads (and checks) progression.json from a folder without touching the running rules: throws when it is broken.</summary>
    public static Progression FromDir(string dir) => new(dir, true);

    /// <summary>The admin panel saved progression.json: the running server switches to it.</summary>
    public void Reload()
    {
        Progression f = FromDir(Dir);
        UtcOffsetHours = f.UtcOffsetHours; Xp = f.Xp; Streak = f.Streak; Login = f.Login; Road = f.Road; Quests = f.Quests;
        Achievements = f.Achievements; Pass = f.Pass; Tournaments = f.Tournaments; Clubs = f.Clubs; DailyShot = f.DailyShot; Json = f.Json;
        SeasonEnd = f.SeasonEnd; CueMastery = f.CueMastery; NewPlayers = f.NewPlayers; Referral = f.Referral; WeeklyShot = f.WeeklyShot; ClubWeek = f.ClubWeek;
    }

    private void Load(string dir)
    {
        Dir = dir;
        Json = File.ReadAllText(Path.Combine(dir, "progression.json"));
        using var doc = JsonDocument.Parse(Json);
        JsonElement r = doc.RootElement;
        UtcOffsetHours = r.GetProperty("utcOffsetHours").GetInt32();
        Xp = r.GetProperty("xp").Deserialize<XpTable>();
        Streak = r.GetProperty("streak").Deserialize<StreakRules>();
        Login = r.GetProperty("login").Deserialize<LoginRules>();
        Road = r.GetProperty("road").Deserialize<RoadRules>();
        Quests = r.GetProperty("quests").Deserialize<QuestRules>();
        Achievements = r.GetProperty("achievements").Deserialize<List<AchievementDef>>();
        Pass = r.GetProperty("pass").Deserialize<PassRules>();
        Tournaments = r.GetProperty("tournaments").Deserialize<TournamentRules>();
        Clubs = r.TryGetProperty("clubs", out JsonElement clubs) ? clubs.Deserialize<ClubRules>() : new ClubRules();
        DailyShot = r.TryGetProperty("dailyShot", out JsonElement ds) ? ds.Deserialize<DailyShotRules>() : new DailyShotRules();
        SeasonEnd = r.TryGetProperty("seasonEnd", out JsonElement se) ? se.Deserialize<SeasonEndRules>() : new SeasonEndRules();
        CueMastery = r.TryGetProperty("cueMastery", out JsonElement cm) ? cm.Deserialize<CueMasteryRules>() : new CueMasteryRules();
        NewPlayers = r.TryGetProperty("newPlayers", out JsonElement np) ? np.Deserialize<NewPlayerRules>() : new NewPlayerRules();
        Referral = r.TryGetProperty("referral", out JsonElement rf) ? rf.Deserialize<ReferralRules>() : new ReferralRules();
        WeeklyShot = r.TryGetProperty("weeklyShot", out JsonElement ws) ? ws.Deserialize<WeeklyShotRules>() : new WeeklyShotRules();
        ClubWeek = r.TryGetProperty("clubWeek", out JsonElement cw) ? cw.Deserialize<ClubWeekRules>() : new ClubWeekRules();
        Streak.tiers.Sort((a, b) => a.at.CompareTo(b.at));
        Road.stages.Sort((a, b) => a.from.CompareTo(b.from));
    }

    // ---------------------------------------------------------------- time

    public DateTime Local(DateTimeOffset now) => now.UtcDateTime.AddHours(UtcOffsetHours);

    /// <summary>The quest day, "2026-11-28" in Baku time.</summary>
    public string Day(DateTimeOffset now) => Local(now).ToString("yyyy-MM-dd");

    public int SecondsToMidnight(DateTimeOffset now)
    {
        DateTime l = Local(now);
        return (int)(l.Date.AddDays(1) - l).TotalSeconds;
    }

    /// <summary>Season number (1 = the month in firstSeason) and the seconds left in it.</summary>
    public (int season, string name, int secondsLeft) Season(DateTimeOffset now)
    {
        DateTime l = Local(now);
        var first = DateTime.ParseExact(Pass.firstSeason, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        int season = (l.Year - first.Year) * 12 + l.Month - first.Month + 1;
        if (season < 1) season = 1;
        var end = new DateTime(l.Year, l.Month, 1).AddMonths(1);
        string name = Pass.names.Count > 0 ? Pass.names[(season - 1) % Pass.names.Count] : "";
        return (season, name, (int)(end - l).TotalSeconds);
    }

    /// <summary>The Grand Prix weekend a moment belongs to ("2026-11-27", its Friday), and whether qualifying is open.</summary>
    public (string weekend, bool open, int secondsLeft) GrandPrixWindow(DateTimeOffset now)
    {
        DateTime l = Local(now);
        int sinceFriday = ((int)l.DayOfWeek - (int)DayOfWeek.Friday + 7) % 7;
        DateTime friday = l.Date.AddDays(-sinceFriday);
        DateTime closes = friday.AddDays(2).AddHours(20);   // Sunday 20:00
        bool open = l >= friday && l < closes;
        DateTime nextOpen = friday.AddDays(7);
        int left = (int)((open ? closes : (l < friday ? friday : nextOpen)) - l).TotalSeconds;
        return (friday.ToString("yyyy-MM-dd"), open, left);
    }

    /// <summary>When a weekend's qualifier closes (Sunday 20:00 Baku time).</summary>
    public DateTimeOffset GrandPrixCloses(string weekend)
    {
        DateTime friday = DateTime.ParseExact(weekend, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return new DateTimeOffset(friday.AddDays(2).AddHours(20), TimeSpan.FromHours(UtcOffsetHours));
    }

    /// <summary>The next start of the daily cup: today's at hour:minute Baku time, or tomorrow's once today's has started.</summary>
    /// <summary>The game of the daily cup that starts at <paramref name="start"/> (Baku weekday, Monday = games[0]).</summary>
    public GameMode DailyCupGame(DateTimeOffset start)
    {
        var list = Tournaments.dailyCup.games;
        if (list == null || list.Count == 0) return GameMode.EightBall;
        int monday0 = ((int)Local(start).DayOfWeek + 6) % 7;
        return Games.Parse(list[monday0 % list.Count]);
    }

    /// <summary>The game of a Grand Prix weekend ("yyyy-MM-dd" of its Friday), in turn by ISO week number.</summary>
    public GameMode GrandPrixGame(string weekend)
    {
        var list = Tournaments.grandPrix.games;
        if (list == null || list.Count == 0 || !DateTime.TryParse(weekend, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime friday))
            return GameMode.EightBall;
        int week = System.Globalization.ISOWeek.GetWeekOfYear(friday) + 53 * System.Globalization.ISOWeek.GetYear(friday);
        return Games.Parse(list[week % list.Count]);
    }

    /// <summary>When a season starts (the first of its month, 00:00 Baku time).</summary>
    public DateTimeOffset SeasonStart(int season)
    {
        var first = DateTime.ParseExact(Pass.firstSeason, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        DateTime local = first.AddMonths(season - 1);
        return new DateTimeOffset(DateTime.SpecifyKind(local.AddHours(-UtcOffsetHours), DateTimeKind.Utc));
    }

    /// <summary>A rating after the season's soft reset.</summary>
    public int SoftReset(int rating) => 1000 + (int)Math.Round((rating - 1000) * SeasonEnd.softReset, MidpointRounding.AwayFromZero);

    /// <summary>The mastery level of a cue with this many wins (0 = none yet).</summary>
    public int MasteryLevel(int wins)
    {
        int level = 0;
        foreach (int need in CueMastery.levels) if (wins >= need) level++;
        return level;
    }

    public DateTimeOffset DailyCupStart(DateTimeOffset now)
    {
        DateTime l = Local(now);
        DateTime start = l.Date.AddHours(Tournaments.dailyCup.hour).AddMinutes(Tournaments.dailyCup.minute);
        if (l >= start) start = start.AddDays(1);
        return new DateTimeOffset(DateTime.SpecifyKind(start.AddHours(-UtcOffsetHours), DateTimeKind.Utc));
    }

    // ---------------------------------------------------------------- road

    public int XpToNext(int level) => Road.@base + Road.step * (level - 1);

    /// <summary>Level and the XP already earned inside it, from all-time XP.</summary>
    public (int level, int into, int need) LevelOf(long xp)
    {
        int level = 1;
        while (level < Road.maxLevel && xp >= XpToNext(level)) { xp -= XpToNext(level); level++; }
        int need = level < Road.maxLevel ? XpToNext(level) : 0;
        return (level, (int)Math.Min(xp, int.MaxValue), need);
    }

    public Stage StageOf(int level)
    {
        Stage s = Road.stages[0];
        foreach (Stage st in Road.stages) if (level >= st.from) s = st;
        return s;
    }

    /// <summary>What reaching <paramref name="level"/> pays.</summary>
    public Reward LevelReward(int level)
    {
        Milestone m = Road.milestones.FirstOrDefault(x => x.level == level);
        if (m != null) return new Reward { chalk = m.chalk, gold = m.gold, item = m.item };
        return new Reward { chalk = Road.chalkBase + Road.chalkPerLevel * level };
    }

    // ---------------------------------------------------------------- streaks and match XP

    public StreakTier TierFor(int streak)
    {
        StreakTier t = null;
        foreach (StreakTier x in Streak.tiers) if (streak >= x.at) t = x;
        return t;
    }

    public double Multiplier(int streak) => TierFor(streak)?.mult ?? 1.0;

    public int MatchXp(MatchKind kind, bool won, int pots)
    {
        int b = kind switch
        {
            MatchKind.Ranked => won ? Xp.rankedWin : Xp.rankedLoss,
            MatchKind.Practice => won ? Xp.practiceWin : Xp.practiceLoss,
            MatchKind.Cup => won ? Xp.cupWin : Xp.cupLoss,
            _ => Xp.friendGame,
        };
        return b + Xp.perPot * pots;
    }

    public static bool CountsForStreak(MatchKind kind) => kind != MatchKind.Friend;

    // ---------------------------------------------------------------- quests

    /// <summary>
    /// The day's three quests for a player: one of each tier, chosen by a hash of player and day,
    /// so they are fixed for the day, different between players and need no storage until touched.
    /// </summary>
    public List<QuestDef> QuestsFor(string playerId, string day)
    {
        byte[] h = SHA256.HashData(Encoding.UTF8.GetBytes(playerId + "|" + day));
        var list = new List<QuestDef>();
        for (int tier = 0; tier < 3; tier++)
        {
            var options = Quests.pool.Where(q => q.tier == tier).ToList();
            if (options.Count == 0) continue;
            int pick = BitConverter.ToUInt16(h, tier * 2) % options.Count;
            QuestDef q = options[pick];
            // never two quests of the same kind on one day
            for (int k = 0; k < options.Count && list.Any(x => x.kind == q.kind); k++) q = options[(pick + k + 1) % options.Count];
            list.Add(q);
        }
        return list;
    }

    /// <summary>How much a match moves a quest of this kind.</summary>
    public static int QuestProgress(string kind, MatchKind matchKind, bool won, MatchStats s, int streakAfter) => kind switch
    {
        "play" => 1,
        "win" => won ? 1 : 0,
        "ranked_win" => won && matchKind == MatchKind.Ranked ? 1 : 0,
        "pots" => s.Pots,
        "break_pot" => s.BreakPots > 0 ? 1 : 0,
        "two_in_one" => s.BestStroke >= 2 ? 1 : 0,
        "run" => s.BestRun,               // compared against the target, not added up
        "clean_win" => won && s.Fouls == 0 ? 1 : 0,
        "streak" => streakAfter,          // likewise a level, not a count
        _ => 0,
    };

    /// <summary>Kinds whose progress is the best single value, not a running total.</summary>
    public static bool IsLevelQuest(string kind) => kind == "run" || kind == "streak";

    // ---------------------------------------------------------------- pass

    public PassLevelReward PassReward(bool premium, int level) => (premium ? Pass.premium : Pass.free).FirstOrDefault(r => r.level == level);

    public int PassLevel(int xp) => Math.Min(Pass.levels, xp / Math.Max(1, Pass.xpPerLevel));

    // ---------------------------------------------------------------- tournaments

    public static PlacePrize PrizeFor(IEnumerable<PlacePrize> prizes, int place)
    {
        PlacePrize best = null;
        foreach (PlacePrize p in prizes.OrderBy(p => p.place)) if (place >= p.place) best = p;
        return best;
    }

    public int GrandPrixPoints(bool won, int pots, int streakAfter)
    {
        GrandPrixRules g = Tournaments.grandPrix;
        return (won ? g.win : g.loss) + g.perPot * pots + (won ? g.perStreak * Math.Min(streakAfter, 20) : 0);
    }

    // ---------------------------------------------------------------- admin save check

    public static readonly string[] QuestKinds = { "play", "win", "ranked_win", "pots", "break_pot", "two_in_one", "run", "clean_win", "streak" };
    public static readonly string[] AchievementStats = { "wins", "matches", "pots", "bestStreak", "bestRun", "bestStroke", "cleanWins", "maxRating", "level", "cupWins", "items" };
    private static readonly string[] GameNames = { "8ball", "9ball", "pyramid", "snooker" };

    /// <summary>
    /// What loading alone lets through but play would get wrong, checked when the admin panel saves a config (not at start,
    /// so an old file never stops the server): a reward naming an item the catalog lacks silently pays 500 chalk instead,
    /// an unknown game name silently becomes 8-ball, a quest kind nobody counts can never be finished, a cup that is not a
    /// power of two cannot be drawn. Throws <see cref="InvalidOperationException"/> with the first problem.
    /// </summary>
    public void CheckAgainst(Economy econ)
    {
        void Fail(string what) => throw new InvalidOperationException("progression: " + what);
        void Item(string item, string where)
        {
            if (item != null && !econ.Items.ContainsKey(item)) Fail(where + " gives unknown item " + item);
        }
        static bool Pow2(int n) => n >= 2 && (n & (n - 1)) == 0;

        if (Login.days.Count == 0) Fail("login needs at least one day");
        if (Login.days.Any(d => d.chalk < 0 || d.gold < 0)) Fail("login reward below 0");
        if (Streak.tiers.Any(t => t.at < 1 || t.mult < 1 || t.gold < 0)) Fail("streak tier needs at >= 1, mult >= 1, gold >= 0");
        if (Streak.tiers.Select(t => t.at).Distinct().Count() != Streak.tiers.Count) Fail("two streak tiers at the same win");

        if (Road.maxLevel < 2 || Road.@base < 1 || Road.step < 0) Fail("road needs maxLevel >= 2, base >= 1, step >= 0");
        if (Road.stages.Count == 0 || Road.stages[0].from != 1) Fail("road stages must start at level 1");
        foreach (Milestone m in Road.milestones)
        {
            if (m.level < 1 || m.level > Road.maxLevel) Fail("road milestone at level " + m.level + " is off the road");
            Item(m.item, "road level " + m.level);
        }
        if (Road.milestones.Select(m => m.level).Distinct().Count() != Road.milestones.Count) Fail("two road milestones at one level");

        for (int tier = 0; tier < 3; tier++)
            if (!Quests.pool.Any(q => q.tier == tier)) Fail("quest pool needs a quest of tier " + tier);
        foreach (QuestDef q in Quests.pool)
        {
            if (!QuestKinds.Contains(q.kind)) Fail("unknown quest kind " + q.kind);
            if (q.tier is < 0 or > 2 || q.target < 1 || q.chalk < 0 || q.xp < 0) Fail("quest " + q.kind + " needs tier 0-2, target >= 1");
        }

        foreach (AchievementDef a in Achievements)
            if (!AchievementStats.Contains(a.stat)) Fail("achievement " + a.id + " counts unknown stat " + a.stat);

        if (Pass.levels < 1 || Pass.xpPerLevel < 1) Fail("pass needs levels >= 1 and xpPerLevel >= 1");
        if (Pass.premiumGold < 1 || Pass.premiumPlusGold < Pass.premiumGold) Fail("pass premium costs gold, premium+ at least as much");
        if (Pass.plusLevels < 0 || Pass.plusLevels > Pass.levels) Fail("pass plusLevels must be 0.." + Pass.levels);
        foreach (var (track, list) in new[] { ("free", Pass.free), ("premium", Pass.premium) })
        {
            foreach (PassLevelReward r in list)
            {
                if (r.level < 1 || r.level > Pass.levels) Fail("pass " + track + " level " + r.level + " is past the last level");
                Item(r.item, "pass " + track + " level " + r.level);
            }
            if (list.Select(r => r.level).Distinct().Count() != list.Count) Fail("pass " + track + " has two rewards for one level");
        }

        void Prizes(string cup, List<PlacePrize> prizes)
        {
            foreach (PlacePrize p in prizes)
            {
                if (p.place < 1) Fail(cup + " prize place below 1");
                Item(p.item, cup + " place " + p.place);
            }
            if (prizes.Select(p => p.place).Distinct().Count() != prizes.Count) Fail(cup + " has two prizes for one place");
        }
        if (Tournaments.quickCup is { } qc)
        {
            if (!Pow2(qc.size)) Fail("quickCup size must be a power of two");
            Prizes("quickCup", qc.prizes);
        }
        if (Tournaments.dailyCup is { } dc)
        {
            if (!Pow2(dc.size)) Fail("dailyCup size must be a power of two");
            if (dc.hour is < 0 or > 23 || dc.minute is < 0 or > 59) Fail("dailyCup time");
            foreach (string g in dc.games) if (!GameNames.Contains(g)) Fail("dailyCup unknown game " + g);
            Prizes("dailyCup", dc.prizes);
        }
        if (Tournaments.grandPrix is { } gp)
        {
            if (gp.finalSize != 0 && !Pow2(gp.finalSize)) Fail("grandPrix finalSize must be 0 or a power of two");
            if (gp.countBest < 1) Fail("grandPrix countBest must be >= 1");
            foreach (string g in gp.games) if (!GameNames.Contains(g)) Fail("grandPrix unknown game " + g);
            Prizes("grandPrix", gp.prizes);
        }

        if (SeasonEnd.softReset is < 0 or > 1) Fail("seasonEnd softReset must be 0..1");
        foreach (var (league, rw) in SeasonEnd.rewards)
        {
            if (!econ.Leagues.Any(l => l.id == league)) Fail("seasonEnd reward for unknown league " + league);
            Item(rw.item, "seasonEnd " + league);
        }
        if (CueMastery.levels.Count != CueMastery.chalk.Count) Fail("cueMastery needs one chalk reward per level");
        for (int i = 1; i < CueMastery.levels.Count; i++)
            if (CueMastery.levels[i] <= CueMastery.levels[i - 1]) Fail("cueMastery levels must grow");
        if (DailyShot.maxMult < 1 || DailyShot.streakStep < 0) Fail("dailyShot needs maxMult >= 1, streakStep >= 0");
        // a table name the server does not play is never asked for (its puzzle would silently use the fallback)
        foreach (var (game, g) in DailyShot.games ?? new())
        {
            if (!GameNames.Contains(game)) Fail("dailyShot unknown game " + game);
            if (g == null || g.attempts is < 1 or > 10 || g.chalk < 0) Fail("dailyShot " + game + " needs attempts 1-10 and chalk >= 0");
        }
        if (DailyShot.difficultyMult == null || DailyShot.difficultyMult.Count != 3 || DailyShot.difficultyMult.Any(m => m <= 0))
            Fail("dailyShot difficultyMult needs three multipliers above 0 (easy, medium, hard)");
        if (DailyShot.sweepChalk < 0) Fail("dailyShot sweepChalk below 0");
        foreach (string g in WeeklyShot.games ?? new()) if (!GameNames.Contains(g)) Fail("weeklyShot unknown game " + g);
        if (WeeklyShot.solverChalk < 0 || WeeklyShot.boardSize is < 1 or > 200) Fail("weeklyShot needs solverChalk >= 0 and boardSize 1-200");
        Prizes("weeklyShot", WeeklyShot.prizes ?? new());
        if (string.IsNullOrWhiteSpace(WeeklyShot.pushTitle) || string.IsNullOrWhiteSpace(WeeklyShot.pushBody)) Fail("weeklyShot needs pushTitle and pushBody");
        // the club week pays cosmetics and chalk only: no gold, no trophies
        if ((ClubWeek.winPoints ?? new()).Any(kv => !Enum.TryParse<MatchKind>(kv.Key, true, out _) || kv.Value < 0)) Fail("clubWeek winPoints needs match kinds (ranked, cup, friend, practice) and points >= 0");
        if (ClubWeek.minPoints < 1 || ClubWeek.boardSize is < 1 or > 100) Fail("clubWeek needs minPoints >= 1 and boardSize 1-100");
        Prizes("clubWeek", ClubWeek.prizes ?? new());
        if ((ClubWeek.prizes ?? new()).Any(p => p.gold != 0 || p.trophy)) Fail("clubWeek prizes are chalk and cosmetic items only");
    }
}
