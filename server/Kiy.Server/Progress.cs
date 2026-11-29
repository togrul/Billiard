using Kiy.Core;
using System.Text.Json;
using Kiy.Server.Data;
using Npgsql;
using NpgsqlTypes;

namespace Kiy.Server;

// ---------------------------------------------------------------- what the phone receives ("progress" message, data = JSON)
// Field names are lower case so Unity's JsonUtility can read them as they are.

public sealed class QuestDto { public int idx; public string kind, text, ev; public int target, progress, chalk, xp; public bool claimed; }   // ev: the LiveOps event that added it
public sealed class AchDto { public string id, name, text; public int tier, tiers, value, next; }
public sealed class PassDto
{
    public int season; public string name; public int secondsLeft, level, levels, into, per, premium, premiumGold, premiumPlusGold, plusLevels;
    public int[] claimedFree = Array.Empty<int>(), claimedPremium = Array.Empty<int>();
}
public sealed class LoginDto { public int day, streak; public bool today; }
public sealed class GpDto { public bool open; public int secondsLeft, points, played, rank, players, countBest, finalIn = -1, finalSize; public string game = "8ball"; }   // finalIn: seconds to this player's live final (-1: none)
public sealed class RewardDto { public int level, chalk, gold; public string item; }
public sealed class UnlockDto { public string id, name, text; public int tier, at, chalk, gold; }
/// <summary>The daily cup ("Günün kuboku"): registration for the next one, and whether one is being played.</summary>
public sealed class DailyDto
{
    public bool registered, running, playing;   // playing: I am in the running cup and not out yet
    public int players, secondsToStart, size;   // players: registered for the next cup
    public string code;                         // id of the running cup (as in its "cup" messages)
    public string game = "8ball";               // the game of the running cup, or of the next one
}
public sealed class ReportDto
{
    public string kind;                 // "match", "quest", "pass", "cup" (quick or daily: see label), "login"
    public string label;                // cup: "Sürətli kubok" or "Günün kuboku"
    public bool won;
    public int chalk, chalkBase, gold, xp, streak, streakGold, levelFrom, levelTo, place, day;
    public float mult;
    public string tier;
    public RewardDto[] levelRewards = Array.Empty<RewardDto>();
    public UnlockDto[] unlocked = Array.Empty<UnlockDto>();
    public string[] questsDone = Array.Empty<string>();
    public string masteryItem;          // match: the cue that reached a new mastery level (null: none)
    public int masteryLevel;
    public MomentDto moment;            // match: every bar and number before and after, for the result screen (MatchMoment.cs)
}
public sealed class ProgressDto
{
    public long xp;
    public int level, into, need, maxLevel, nextStageAt;
    public string stage, stageId, nextStage;
    public int streak, bestStreak, nextTierAt;
    public float mult, nextMult;
    public string tier, nextTier;
    public int matches, wins, pots, bestRun, bestStroke, cleanWins, cupWins, trophies, items, maxRating, weekDelta;
    public int questSeconds;
    public QuestDto[] quests = Array.Empty<QuestDto>();
    public AchDto[] achievements = Array.Empty<AchDto>();
    public PassDto pass;
    public GpDto gp;
    public LoginDto login;
    public DailyDto daily;
    public string country, city, clubName;      // empty when not set / not in a club
    public ReportDto report;
}

public sealed class LeaderRow { public int rank, rating; public string name, avatar, frame, handle; public bool me; }
public sealed class LeaderboardDto
{
    public string scope, label;                 // label: the country code, city or club name of the scope
    public string game = "8ball";               // the game whose ratings these are
    public LeaderRow[] top = Array.Empty<LeaderRow>();
    public int myRank, myRating, weekDelta, players;   // rank and count within the scope
}

/// <summary>A friend or a club member as a list shows them (no ids or secrets).</summary>
public sealed class PersonDto { public string name, avatar, frame, handle; public int rating; public bool online, me; }

/// <summary>Someone else's profile room as a visitor sees it ("visit"): their looks, numbers and likes.</summary>
public sealed class VisitDto
{
    public string handle, name, country, city;
    public int rating, wins, losses, likes, level;
    public bool liked, me;
    public string[] loadout = Array.Empty<string>();
}
public sealed class FriendsDto { public PersonDto[] friends = Array.Empty<PersonDto>(); }
public sealed class ClubDto { public string name, code; public bool owner; public int maxMembers; public PersonDto[] members = Array.Empty<PersonDto>(); }
public sealed class LiveRoomDto { public string id, name0, name1, kind, face0, face1, game; public int rating0, rating1, round, spectators; }   // face: "avatar|frame"
public sealed class LiveDto { public LiveRoomDto[] rooms = Array.Empty<LiveRoomDto>(); }

/// <summary>
/// Progression in the database: everything a finished match moves (streak, chalk with the streak
/// multiplier, XP and the career road, quests, Club Pass, Grand Prix points, achievements) is applied in one
/// transaction keyed by the match, so a retry changes nothing. Rewards go through <see cref="Wallet.Post"/>.
/// </summary>
public sealed partial class Progress
{
    private readonly Db _db;
    private readonly Progression _rules;
    private readonly Economy _econ;
    private readonly TimeProvider _time;
    public static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    public Progress(Db db, Progression rules, Economy econ, TimeProvider time) { _db = db; _rules = rules; _econ = econ; _time = time; }

    private DateTimeOffset Now => _time.GetUtcNow();

    private sealed class Row
    {
        public long Xp; public int Streak, BestStreak, Matches, Pots, BestRun, BestStroke, BestBreak, CleanWins, CupWins, MaxRating, WeekRating;
        public string Week;
    }

    // ---------------------------------------------------------------- a finished match

    public async Task<ReportDto> ApplyMatch(MatchResult r, int ratingDelta, CancellationToken ct = default)
    {
        Player p = r.Player;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        Row row = await Lock(c, tx, p.Id, ct);
        MomentDto moment = await MomentBefore(c, tx, p, row, r, ratingDelta, ct);

        bool counts = Progression.CountsForStreak(r.Kind);
        int streak = row.Streak;
        if (counts) streak = r.Won ? streak + 1 : 0;
        double mult = r.Won && counts ? _rules.Multiplier(streak) : 1.0;
        int chalk = (int)Math.Round(r.Reward * mult);
        var report = new ReportDto { kind = "match", won = r.Won, chalkBase = r.Reward, mult = (float)mult, streak = streak, tier = r.Won ? _rules.TierFor(streak)?.name : null };

        // the match reward doubles as the idempotency marker for the whole match
        if (await Wallet.Post(c, tx, p.Id, "chalk", chalk, "match:" + r.Kind.ToString().ToLowerInvariant(), "match:" + r.RoomId + ":" + p.Id, false, ct) == null)
        {
            await tx.RollbackAsync(ct);
            return null;
        }
        report.chalk = chalk;
        if (r.Won && r.Kind != MatchKind.Friend)
        {
            int first = _econ.Rewards.firstWinOfDay;
            if (await Wallet.Post(c, tx, p.Id, "chalk", first, "first_win", "first_win:" + _rules.Day(Now) + ":" + p.Id, false, ct) != null) report.chalk += first;
        }
        // cue mastery: a win with a cue (not a friend game) counts for it; a new level pays once
        string cue = p.Cue;
        if (r.Won && r.Kind != MatchKind.Friend && !string.IsNullOrEmpty(cue))
        {
            int wins = (int)(await Scalar(c, tx, """
                INSERT INTO cue_mastery (player_id, item_id, wins) VALUES ($1, $2, 1)
                ON CONFLICT (player_id, item_id) DO UPDATE SET wins = cue_mastery.wins + 1 RETURNING wins
                """, ct, p.Id, cue))!;
            int before = _rules.MasteryLevel(wins - 1), after = _rules.MasteryLevel(wins);
            p.Mastery[cue] = wins;
            if (after > before)
            {
                int pay = after - 1 < _rules.CueMastery.chalk.Count ? _rules.CueMastery.chalk[after - 1] : 0;
                if (pay > 0 && await Wallet.Post(c, tx, p.Id, "chalk", pay, "cue_mastery", "mastery:" + cue + ":" + after + ":" + p.Id, false, ct) != null) report.chalk += pay;
                report.masteryItem = cue; report.masteryLevel = after;
                await ClubFeed.Add(c, tx, _rules, p.Id, "mastery", ct, cue, after.ToString());
            }
        }
        StreakTier reached = counts && r.Won ? _rules.Streak.tiers.FirstOrDefault(t => t.at == streak) : null;
        if (reached != null && reached.gold > 0)
        {
            await Wallet.Post(c, tx, p.Id, "gold", reached.gold, "streak", "streak:" + r.RoomId + ":" + p.Id, false, ct);
            report.streakGold = reached.gold;
            report.gold += reached.gold;
        }

        // records
        MatchStats s = r.Stats ?? new MatchStats();
        row.Streak = streak;
        row.BestStreak = Math.Max(row.BestStreak, streak);
        row.Matches++;
        row.Pots += s.Pots;
        row.BestRun = Math.Max(row.BestRun, s.BestRun);
        row.BestStroke = Math.Max(row.BestStroke, s.BestStroke);
        row.BestBreak = Math.Max(row.BestBreak, s.BreakPots);
        if (r.Won && s.Fouls == 0 && r.Reason != "left" && r.Reason != "resign") row.CleanWins++;
        row.MaxRating = Math.Max(row.MaxRating, p.Rating);
        string week = Week(Now);
        if (row.Week != week) { row.Week = week; row.WeekRating = p.Rating - ratingDelta; }

        // experience: the road and the pass
        int xp = (int)Math.Round(_rules.MatchXp(r.Kind, r.Won, s.Pots) * mult);
        report.xp = xp;
        await AddXp(c, tx, p, row, xp, report, "match:" + r.RoomId, ct);

        // quests
        var done = new List<string>();
        string day = _rules.Day(Now);
        List<QuestDef> quests = LiveOps.QuestsFor(_rules, _econ, p, day);
        for (int i = 0; i < quests.Count; i++)
        {
            QuestDef q = quests[i];
            int add = Progression.QuestProgress(q.kind, r.Kind, r.Won, s, streak);
            if (add <= 0) continue;
            int before = await QuestValue(c, tx, p.Id, day, i, q, ct);
            int after = Progression.IsLevelQuest(q.kind) ? Math.Max(before, add) : before + add;
            after = Math.Min(after, q.target);
            if (after == before) continue;
            await using var up = new NpgsqlCommand("UPDATE quests SET progress = $4 WHERE player_id = $1 AND day = $2 AND idx = $3", c, tx);
            up.Parameters.AddWithValue(p.Id); up.Parameters.AddWithValue(day); up.Parameters.AddWithValue(i); up.Parameters.AddWithValue(after);
            await up.ExecuteNonQueryAsync(ct);
            if (before < q.target && after >= q.target) done.Add(string.Format(q.text, q.target));
        }
        report.questsDone = done.ToArray();

        // Grand Prix qualifying
        var (weekend, open, _) = _rules.GrandPrixWindow(Now);
        // only the weekend's game scores (progression.json grandPrix.games)
        if (open && r.Kind != MatchKind.Friend && r.Game == _rules.GrandPrixGame(weekend))
        {
            await using var gp = new NpgsqlCommand("INSERT INTO gp_scores (weekend, player_id, match_id, points) VALUES ($1, $2, $3, $4) ON CONFLICT DO NOTHING", c, tx);
            gp.Parameters.AddWithValue(weekend); gp.Parameters.AddWithValue(p.Id); gp.Parameters.AddWithValue(r.RoomId);
            gp.Parameters.AddWithValue(_rules.GrandPrixPoints(r.Won, s.Pots, streak));
            await gp.ExecuteNonQueryAsync(ct);
        }

        await Save(c, tx, p.Id, row, ct);
        report.unlocked = (await Achievements(c, tx, p, row, report, ct)).ToArray();
        report.moment = await MomentAfter(c, tx, p, row, r, moment, report, ct);
        // the club feed hears of a league promotion (8-ball ranked: the leagues are its rating); a friend brought in counts online matches
        if (r.Kind == MatchKind.Ranked && r.Game == GameMode.EightBall && ratingDelta > 0
            && _econ.LeagueOf(p.Rating) is League promoted && promoted != _econ.LeagueOf(p.Rating - ratingDelta))
            await ClubFeed.Add(c, tx, _rules, p.Id, "promo", ct, promoted.id, promoted.name);
        if (r.Opponent != null && r.Kind != MatchKind.Practice) await Community.OnMatch(c, tx, _econ, _rules, p.Id, ct);
        await tx.CommitAsync(ct);
        return report;
    }

    /// <summary>
    /// A cup ended for this player: prize by place from the quick or the daily table, a trophy for the winner,
    /// the cup-win record (quick cups only, as the achievement says).
    /// </summary>
    public async Task<ReportDto> ApplyCup(Player p, string cupId, int place, CancellationToken ct = default, bool daily = false)
    {
        PlacePrize prize = Progression.PrizeFor(daily ? _rules.Tournaments.dailyCup.prizes : _rules.Tournaments.quickCup.prizes, place);
        string label = daily ? "Günün kuboku" : "Sürətli kubok";
        var report = new ReportDto { kind = "cup", label = label, place = place, won = place == 1 };
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        Row row = await Lock(c, tx, p.Id, ct);
        string key = "cup:" + cupId + ":" + p.Id;
        int chalk = prize?.chalk ?? 0, gold = prize?.gold ?? 0;
        if (await Wallet.Post(c, tx, p.Id, "chalk", chalk, "cup", key + ":chalk", false, ct) == null) { await tx.RollbackAsync(ct); return null; }
        if (gold > 0) await Wallet.Post(c, tx, p.Id, "gold", gold, "cup", key + ":gold", false, ct);
        report.chalk = chalk; report.gold = gold;
        if (prize?.trophy == true) await AddTrophy(c, tx, p.Id, daily ? "daily_cup" : "quick_cup", place, label, ct);
        if (place == 1 && !daily) row.CupWins++;
        if (place == 1) await ClubFeed.Add(c, tx, _rules, p.Id, "cup", ct, daily ? "daily" : "quick", "1");
        await Save(c, tx, p.Id, row, ct);
        report.unlocked = (await Achievements(c, tx, p, row, report, ct)).ToArray();
        await tx.CommitAsync(ct);
        return report;
    }

    // ---------------------------------------------------------------- daily login

    /// <summary>
    /// The first connection of a (Baku) day pays the login bonus: days in a row climb a seven-day week, a missed
    /// day starts it again. Returns null when today was already paid.
    /// </summary>
    public async Task<ReportDto> Login(Player p, CancellationToken ct = default)
    {
        string today = _rules.Day(Now), yesterday = _rules.Day(Now - TimeSpan.FromDays(1));
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Lock(c, tx, p.Id, ct);
        string last; int streak;
        await using (var sel = new NpgsqlCommand("SELECT login_day, login_streak FROM progress WHERE player_id = $1", c, tx))
        {
            sel.Parameters.AddWithValue(p.Id);
            await using var rd = await sel.ExecuteReaderAsync(ct);
            await rd.ReadAsync(ct);
            last = rd.GetString(0); streak = rd.GetInt32(1);
        }
        if (last == today) { await tx.RollbackAsync(ct); return null; }
        streak = last == yesterday ? streak + 1 : 1;
        int days = Math.Max(1, _rules.Login.days.Count);
        int day = (streak - 1) % days + 1;
        LoginDay reward = _rules.Login.days.FirstOrDefault(d => d.day == day) ?? new LoginDay();
        await using (var up = new NpgsqlCommand("UPDATE progress SET login_day = $2, login_streak = $3 WHERE player_id = $1", c, tx))
        {
            up.Parameters.AddWithValue(p.Id); up.Parameters.AddWithValue(today); up.Parameters.AddWithValue(streak);
            await up.ExecuteNonQueryAsync(ct);
        }
        var report = new ReportDto { kind = "login", day = day, streak = streak };
        await Pay(c, tx, p.Id, new Reward { chalk = reward.chalk, gold = reward.gold }, "login", "login:" + today + ":" + p.Id, report, ct);
        await tx.CommitAsync(ct);
        return report;
    }

    // ---------------------------------------------------------------- claims and purchases

    public enum ClaimOutcome { Ok, NotReady, AlreadyClaimed, NotOwned, NotEnough, Unknown }

    public async Task<(ClaimOutcome, ReportDto)> ClaimQuest(Player p, int idx, CancellationToken ct = default)
    {
        string day = _rules.Day(Now);
        List<QuestDef> quests = LiveOps.QuestsFor(_rules, _econ, p, day);
        if (idx < 0 || idx >= quests.Count) return (ClaimOutcome.Unknown, null);
        QuestDef q = quests[idx];
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        Row row = await Lock(c, tx, p.Id, ct);
        int value = await QuestValue(c, tx, p.Id, day, idx, q, ct);
        if (value < q.target) return (ClaimOutcome.NotReady, null);
        await using (var claim = new NpgsqlCommand("UPDATE quests SET claimed = true WHERE player_id = $1 AND day = $2 AND idx = $3 AND NOT claimed", c, tx))
        {
            claim.Parameters.AddWithValue(p.Id); claim.Parameters.AddWithValue(day); claim.Parameters.AddWithValue(idx);
            if (await claim.ExecuteNonQueryAsync(ct) == 0) return (ClaimOutcome.AlreadyClaimed, null);
        }
        var report = new ReportDto { kind = "quest", chalk = q.chalk, xp = q.xp };
        await Wallet.Post(c, tx, p.Id, "chalk", q.chalk, "quest", "quest:" + day + ":" + idx + ":" + p.Id, false, ct);
        await AddXp(c, tx, p, row, q.xp, report, "quest:" + day + ":" + idx, ct);
        await Save(c, tx, p.Id, row, ct);
        report.unlocked = (await Achievements(c, tx, p, row, report, ct)).ToArray();
        await tx.CommitAsync(ct);
        return (ClaimOutcome.Ok, report);
    }

    /// <summary>Claims one level of the pass: "free:5" or "premium:5".</summary>
    public async Task<(ClaimOutcome, ReportDto)> ClaimPass(Player p, string code, CancellationToken ct = default)
    {
        string[] parts = (code ?? "").Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out int level)) return (ClaimOutcome.Unknown, null);
        bool premium = parts[0] == "premium";
        if (!premium && parts[0] != "free") return (ClaimOutcome.Unknown, null);
        PassLevelReward reward = _rules.PassReward(premium, level);
        if (reward == null) return (ClaimOutcome.Unknown, null);
        int season = _rules.Season(Now).season;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        var (xp, prem, _, _) = await LockPass(c, tx, p.Id, season, ct);
        if (_rules.PassLevel(xp) < level) return (ClaimOutcome.NotReady, null);
        if (premium && prem == 0) return (ClaimOutcome.NotOwned, null);
        string column = premium ? "claimed_premium" : "claimed_free";
        await using (var claim = new NpgsqlCommand(
            $"UPDATE pass SET {column} = array_append({column}, $3) WHERE player_id = $1 AND season = $2 AND NOT ($3 = ANY({column}))", c, tx))
        {
            claim.Parameters.AddWithValue(p.Id); claim.Parameters.AddWithValue(season); claim.Parameters.AddWithValue(level);
            if (await claim.ExecuteNonQueryAsync(ct) == 0) return (ClaimOutcome.AlreadyClaimed, null);
        }
        var report = new ReportDto { kind = "pass" };
        string key = "pass:" + season + ":" + parts[0] + ":" + level + ":" + p.Id;
        await Pay(c, tx, p.Id, new Reward { chalk = reward.chalk, gold = reward.gold, item = reward.item }, "pass", key, report, ct);
        await tx.CommitAsync(ct);
        return (ClaimOutcome.Ok, report);
    }

    /// <summary>Opens the premium track ("premium") or premium plus ten levels ("plus") with gold. Upgrading pays the difference.</summary>
    public async Task<ClaimOutcome> BuyPass(Player p, string which, CancellationToken ct = default)
    {
        int want = which == "plus" ? 2 : which == "premium" ? 1 : 0;
        if (want == 0) return ClaimOutcome.Unknown;
        int season = _rules.Season(Now).season;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        var (_, prem, _, _) = await LockPass(c, tx, p.Id, season, ct);
        if (prem >= want) return ClaimOutcome.AlreadyClaimed;
        int price = (want == 2 ? _rules.Pass.premiumPlusGold : _rules.Pass.premiumGold) - (prem == 1 ? _rules.Pass.premiumGold : 0);
        try
        {
            if (await Wallet.Post(c, tx, p.Id, "gold", -price, "pass:" + which, "pass_buy:" + season + ":" + want + ":" + p.Id, false, ct) == null)
                return ClaimOutcome.AlreadyClaimed;
        }
        catch (Wallet.NotEnoughException) { return ClaimOutcome.NotEnough; }
        int bonusXp = want == 2 ? _rules.Pass.plusLevels * _rules.Pass.xpPerLevel : 0;
        await using (var up = new NpgsqlCommand("UPDATE pass SET premium = $3, xp = xp + $4 WHERE player_id = $1 AND season = $2", c, tx))
        {
            up.Parameters.AddWithValue(p.Id); up.Parameters.AddWithValue(season); up.Parameters.AddWithValue(want); up.Parameters.AddWithValue(bonusXp);
            await up.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return ClaimOutcome.Ok;
    }

    // ---------------------------------------------------------------- reading

    public async Task<ProgressDto> State(Player p, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        Row row = await Lock(c, tx, p.Id, ct);
        var (level, into, need) = _rules.LevelOf(row.Xp);
        Stage stage = _rules.StageOf(level);
        Stage next = _rules.Road.stages.FirstOrDefault(st => st.from > level);
        StreakTier tier = _rules.TierFor(row.Streak);
        StreakTier nextTier = _rules.Streak.tiers.FirstOrDefault(t => t.at > row.Streak);
        var dto = new ProgressDto
        {
            xp = row.Xp, level = level, into = into, need = need, maxLevel = _rules.Road.maxLevel,
            stage = stage.name, stageId = stage.id, nextStage = next?.name, nextStageAt = next?.from ?? 0,
            streak = row.Streak, bestStreak = row.BestStreak, mult = (float)_rules.Multiplier(row.Streak), tier = tier?.name,
            nextTier = nextTier?.name, nextTierAt = nextTier?.at ?? 0, nextMult = (float)(nextTier?.mult ?? 0),
            matches = row.Matches, wins = p.Wins, pots = row.Pots, bestRun = row.BestRun, bestStroke = row.BestStroke,
            cleanWins = row.CleanWins, cupWins = row.CupWins, maxRating = Math.Max(row.MaxRating, p.Rating),
            weekDelta = row.Week == Week(Now) ? p.Rating - row.WeekRating : 0,
            questSeconds = _rules.SecondsToMidnight(Now),
        };
        dto.trophies = (int)(long)(await Scalar(c, tx, "SELECT count(*) FROM trophies WHERE player_id = $1", ct, p.Id))!;
        dto.items = await ItemCount(c, tx, p.Id, ct);

        string day = _rules.Day(Now);
        List<QuestDef> quests = LiveOps.QuestsFor(_rules, _econ, p, day);
        var qs = new List<QuestDto>();
        for (int i = 0; i < quests.Count; i++)
        {
            QuestDef q = quests[i];
            int value = await QuestValue(c, tx, p.Id, day, i, q, ct);
            bool claimed = (bool)(await Scalar(c, tx, "SELECT claimed FROM quests WHERE player_id = $1 AND day = $2 AND idx = $3", ct, p.Id, day, i) ?? false);
            qs.Add(new QuestDto { idx = i, kind = q.kind, text = q.text, ev = q.ev, target = q.target, progress = value, chalk = q.chalk, xp = q.xp, claimed = claimed });
        }
        dto.quests = qs.ToArray();

        var unlocked = new HashSet<(string, int)>();
        await using (var cmd = new NpgsqlCommand("SELECT id, tier FROM achievements WHERE player_id = $1", c, tx))
        {
            cmd.Parameters.AddWithValue(p.Id);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) unlocked.Add((rd.GetString(0), rd.GetInt32(1)));
        }
        dto.achievements = _rules.Achievements.Select(a =>
        {
            int got = Enumerable.Range(0, a.tiers.Count).Count(t => unlocked.Contains((a.id, t)));
            return new AchDto
            {
                id = a.id, name = a.name, text = a.text, tier = got, tiers = a.tiers.Count, value = StatValue(a.stat, p, row, level, dto.items),
                next = got < a.tiers.Count ? a.tiers[got].at : a.tiers[^1].at,
            };
        }).ToArray();

        var (season, name, left) = _rules.Season(Now);
        var (pxp, prem, cf, cp) = await LockPass(c, tx, p.Id, season, ct);
        dto.pass = new PassDto
        {
            season = season, name = name, secondsLeft = left, level = _rules.PassLevel(pxp), levels = _rules.Pass.levels,
            into = _rules.PassLevel(pxp) >= _rules.Pass.levels ? _rules.Pass.xpPerLevel : pxp % _rules.Pass.xpPerLevel, per = _rules.Pass.xpPerLevel,
            premium = prem, premiumGold = _rules.Pass.premiumGold, premiumPlusGold = _rules.Pass.premiumPlusGold, plusLevels = _rules.Pass.plusLevels,
            claimedFree = cf, claimedPremium = cp,
        };
        dto.gp = await GrandPrix(c, tx, p.Id, ct);
        await using (var lg = new NpgsqlCommand("SELECT login_day, login_streak FROM progress WHERE player_id = $1", c, tx))
        {
            lg.Parameters.AddWithValue(p.Id);
            await using var rd = await lg.ExecuteReaderAsync(ct);
            if (await rd.ReadAsync(ct))
            {
                int streak = rd.GetInt32(1), days = Math.Max(1, _rules.Login.days.Count);
                dto.login = new LoginDto { streak = streak, day = streak > 0 ? (streak - 1) % days + 1 : 0, today = rd.GetString(0) == _rules.Day(Now) };
            }
        }
        dto.country = p.Country ?? ""; dto.city = p.City ?? "";
        dto.clubName = (string)await Scalar(c, tx, "SELECT cl.name FROM club_members m JOIN clubs cl ON cl.id = m.club_id WHERE m.player_id = $1", ct, p.Id) ?? "";
        await tx.CommitAsync(ct);
        return dto;
    }

    /// <summary>
    /// The rating table of one scope: "global" (default), "country", "city" (same country and city), "friends" (me and my
    /// friends) or "club" (my club). Returns an error code instead when the scope needs a place or a club the player lacks.
    /// </summary>
    public async Task<(LeaderboardDto board, string error)> Leaderboard(Player p, string scope, int top = 50, CancellationToken ct = default, GameMode game = GameMode.EightBall)
    {
        scope = string.IsNullOrEmpty(scope) ? "global" : scope.Trim().ToLowerInvariant();
        await using var c = await _db.Open(ct);
        var dto = new LeaderboardDto { scope = scope, myRating = p.RatingFor(game), game = Games.Name(game) };
        // 8-ball ranks everyone by players.rating; another game only those who played it ranked (game_ratings), as "o.rating"
        bool other = game != GameMode.EightBall;
        string from = other
            ? "(SELECT pl.id, pl.name, pl.country, pl.city, pl.created_at, gr.rating FROM players pl JOIN game_ratings gr ON gr.player_id = pl.id AND gr.game = '" + Games.Name(game) + "') o"
            : "players o";
        // players in the scope, as a condition on "o" ($1 = me)
        string where;
        switch (scope)
        {
            case "global": where = "true"; break;
            case "country":
                if (string.IsNullOrEmpty(p.Country)) return (null, "no_place");
                where = "o.country = (SELECT country FROM players WHERE id = $1)"; dto.label = p.Country; break;
            case "city":
                if (string.IsNullOrEmpty(p.City)) return (null, "no_place");
                where = "(o.country, lower(o.city)) = (SELECT country, lower(city) FROM players WHERE id = $1)"; dto.label = p.City; break;
            case "friends":
                where = "(o.id = $1 OR o.id IN (SELECT b FROM friendships WHERE a = $1 UNION SELECT a FROM friendships WHERE b = $1))"; break;
            case "club":
                dto.label = (string)await Scalar(c, null, "SELECT cl.name FROM club_members m JOIN clubs cl ON cl.id = m.club_id WHERE m.player_id = $1", ct, p.Id);
                if (dto.label == null) return (null, "no_club");
                where = "o.id IN (SELECT player_id FROM club_members WHERE club_id = (SELECT club_id FROM club_members WHERE player_id = $1))"; break;
            default: return (null, "bad_scope");
        }
        var rows = new List<LeaderRow>();
        var ids = new List<string>();
        await using (var cmd = new NpgsqlCommand($"SELECT o.id, o.name, o.rating FROM {from} WHERE {where} ORDER BY o.rating DESC, o.created_at LIMIT $2", c))
        {
            cmd.Parameters.AddWithValue(p.Id); cmd.Parameters.AddWithValue(top);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            int rank = 0;
            while (await rd.ReadAsync(ct))
            {
                ids.Add(rd.GetString(0));
                rows.Add(new LeaderRow { rank = ++rank, name = rd.GetString(1), rating = rd.GetInt32(2), me = rd.GetString(0) == p.Id });
            }
        }
        var faces = await Inventory.Faces(c, _econ, ids, ct);
        for (int i = 0; i < rows.Count; i++) { (rows[i].avatar, rows[i].frame) = faces[ids[i]]; rows[i].handle = Social.Handle(ids[i]); }
        dto.top = rows.ToArray();
        // the same order as the list: rating, then who came first
        if (!other)
            dto.myRank = 1 + (int)(long)(await Scalar(c, null,
                $"SELECT count(*) FROM players o, players me WHERE me.id = $1 AND {where} AND (o.rating > me.rating OR (o.rating = me.rating AND o.created_at < me.created_at))", ct, p.Id))!;
        else
        {
            // not on the table yet (no ranked match in this game): after everyone
            dto.myRank = 1 + (int)(long)(await Scalar(c, null,
                $"SELECT count(*) FROM {from} WHERE {where} AND (o.rating > $2 OR (o.rating = $2 AND o.created_at < (SELECT created_at FROM players WHERE id = $1)))", ct, p.Id, dto.myRating))!;
        }
        dto.players = (int)(long)(await Scalar(c, null, $"SELECT count(*) FROM {from} WHERE {where}", ct, p.Id))!;
        if (!other)
        {
            object wr = await Scalar(c, null, "SELECT week_rating FROM progress WHERE player_id = $1 AND week = $2", ct, p.Id, Week(Now));
            dto.weekDelta = wr == null ? 0 : p.Rating - (int)wr;
        }
        return (dto, null);
    }

    // ---------------------------------------------------------------- Grand Prix

    private async Task<GpDto> GrandPrix(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        var (weekend, open, left) = _rules.GrandPrixWindow(Now);
        int best = _rules.Tournaments.grandPrix.countBest;
        var dto = new GpDto { open = open, secondsLeft = left, countBest = best, finalSize = _rules.Tournaments.grandPrix.finalSize, game = Games.Name(_rules.GrandPrixGame(weekend)) };
        string standings = Standings();
        await using (var cmd = new NpgsqlCommand($"SELECT points, played, place, total FROM ({standings}) s WHERE player_id = $3", c, tx))
        {
            cmd.Parameters.AddWithValue(weekend); cmd.Parameters.AddWithValue(best); cmd.Parameters.AddWithValue(playerId);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            if (await rd.ReadAsync(ct)) { dto.points = rd.GetInt32(0); dto.played = rd.GetInt32(1); dto.rank = (int)rd.GetInt64(2); dto.players = (int)rd.GetInt64(3); }
        }
        if (dto.players == 0) dto.players = (int)(long)(await Scalar(c, tx, "SELECT count(DISTINCT player_id) FROM gp_scores WHERE weekend = $1", ct, weekend))!;
        return dto;
    }

    /// <summary>One weekend's table: each player's best N matches summed, ranked. Parameters: $1 weekend, $2 N.</summary>
    internal static string Standings() => """
        SELECT player_id, sum(points)::int AS points, count(*)::int AS played,
               rank() OVER (ORDER BY sum(points) DESC, min(player_id)) AS place, count(*) OVER () AS total
        FROM (SELECT player_id, points, row_number() OVER (PARTITION BY player_id ORDER BY points DESC) AS n
              FROM gp_scores WHERE weekend = $1) best
        WHERE n <= $2 GROUP BY player_id
        """;

    /// <summary>
    /// A Grand Prix finalist's place in the live final: the weekend's prize for that place (the same idempotency key as
    /// the qualifier's payment, so a place is only ever paid once), a trophy for the podium.
    /// Null when the finalist was paid before (another server, a takeover, or as absent): nothing more is paid, no second trophy.
    /// </summary>
    public async Task<ReportDto> ApplyGrandPrixFinal(Player p, string weekend, int place, CancellationToken ct = default)
    {
        PlacePrize prize = Progression.PrizeFor(_rules.Tournaments.grandPrix.prizes, place);
        var report = new ReportDto { kind = "cup", label = "Qran-pri finalı", place = place, won = place == 1 };
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        if (!await FinalOnce(c, tx, p.Id, weekend, ct)) { await tx.RollbackAsync(ct); return null; }
        if (prize != null)
        {
            await Pay(c, tx, p.Id, new Reward { chalk = prize.chalk, gold = prize.gold, item = prize.item }, "grand_prix", "gp:" + weekend + ":" + p.Id, report, ct);
            if (prize.trophy) await AddTrophy(c, tx, p.Id, "grand_prix", place, "Həftəsonu Qran-prisi", ct);
            report.chalk = prize.chalk; report.gold = prize.gold;
        }
        if (place <= 3) await ClubFeed.Add(c, tx, _rules, p.Id, "cup", ct, "gp", place.ToString());
        await tx.CommitAsync(ct);
        return report;
    }

    /// <summary>The players who made a weekend's final, best first (ids), at most the final's size.</summary>
    public async Task<List<string>> GrandPrixFinalists(string weekend, CancellationToken ct = default)
    {
        var ids = new List<string>();
        int size = _rules.Tournaments.grandPrix.finalSize;
        if (size <= 0) return ids;
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand($"SELECT player_id FROM ({Standings()}) s ORDER BY place LIMIT {size}", c);
        cmd.Parameters.AddWithValue(weekend); cmd.Parameters.AddWithValue(_rules.Tournaments.grandPrix.countBest);
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        while (await rd.ReadAsync(ct)) ids.Add(rd.GetString(0));
        return ids;
    }

    /// <summary>A finalist who was not there when the final started: the last place of the final.</summary>
    public async Task PayAbsentFinalist(string weekend, string playerId, CancellationToken ct = default)
    {
        int place = _rules.Tournaments.grandPrix.finalSize;
        PlacePrize prize = Progression.PrizeFor(_rules.Tournaments.grandPrix.prizes, place);
        if (prize == null) return;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        if (!await FinalOnce(c, tx, playerId, weekend, ct)) { await tx.RollbackAsync(ct); return; }
        await Pay(c, tx, playerId, new Reward { chalk = prize.chalk, gold = prize.gold, item = prize.item }, "grand_prix", "gp:" + weekend + ":" + playerId, new ReportDto(), ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// A finalist's place is paid once, whatever pays it first (their place in the final, or the last place as absent; with several
    /// servers two owners may race): a ledger mark under the wallet's row lock. The prize's item is granted before its chalk and gold,
    /// so the chalk key alone would not stop a second item or trophy.
    /// </summary>
    private static async Task<bool> FinalOnce(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, string weekend, CancellationToken ct) =>
        await Wallet.Post(c, tx, playerId, "chalk", 0, "grand_prix", "gp:" + weekend + ":" + playerId + ":final", false, ct) != null;

    /// <summary>Pays a closed Grand Prix weekend once. Returns how many players were paid, -1 if it was paid before.</summary>
    public async Task<int> PayGrandPrix(string weekend, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await using (var mark = new NpgsqlCommand("INSERT INTO gp_paid (weekend) VALUES ($1) ON CONFLICT DO NOTHING", c, tx))
        {
            mark.Parameters.AddWithValue(weekend);
            if (await mark.ExecuteNonQueryAsync(ct) == 0) return -1;
        }
        var places = new List<(string player, int place)>();
        await using (var cmd = new NpgsqlCommand($"SELECT player_id, place FROM ({Standings()}) s ORDER BY place", c, tx))
        {
            cmd.Parameters.AddWithValue(weekend); cmd.Parameters.AddWithValue(_rules.Tournaments.grandPrix.countBest);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) places.Add((rd.GetString(0), (int)rd.GetInt64(1)));
        }
        int paid = 0;
        int finalists = _rules.Tournaments.grandPrix.finalSize;
        foreach (var (player, place) in places)
        {
            if (place <= finalists) continue;   // the final pays them, by their place in it
            PlacePrize prize = Progression.PrizeFor(_rules.Tournaments.grandPrix.prizes, place);
            if (prize == null || (prize.chalk <= 0 && prize.gold <= 0 && prize.item == null && !prize.trophy)) continue;
            string key = "gp:" + weekend + ":" + player;
            await Pay(c, tx, player, new Reward { chalk = prize.chalk, gold = prize.gold, item = prize.item }, "grand_prix", key, new ReportDto(), ct);
            if (prize.trophy) await AddTrophy(c, tx, player, "grand_prix", place, "Həftəsonu Qran-prisi", ct);
            if (place <= 3) await ClubFeed.Add(c, tx, _rules, player, "cup", ct, "gp", place.ToString());
            paid++;
        }
        await tx.CommitAsync(ct);
        return paid;
    }

    // ---------------------------------------------------------------- inside a transaction

    private async Task<Row> Lock(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        await using (var ins = new NpgsqlCommand("INSERT INTO progress (player_id, max_rating, week_rating) SELECT id, rating, rating FROM players WHERE id = $1 ON CONFLICT DO NOTHING", c, tx))
        {
            ins.Parameters.AddWithValue(playerId);
            await ins.ExecuteNonQueryAsync(ct);
        }
        await using var sel = new NpgsqlCommand(
            "SELECT xp, streak, best_streak, matches, pots, best_run, best_stroke, best_break, clean_wins, cup_wins, max_rating, week, week_rating FROM progress WHERE player_id = $1 FOR UPDATE", c, tx);
        sel.Parameters.AddWithValue(playerId);
        await using var rd = await sel.ExecuteReaderAsync(ct);
        if (!await rd.ReadAsync(ct)) throw new InvalidOperationException("no player " + playerId);
        return new Row
        {
            Xp = rd.GetInt64(0), Streak = rd.GetInt32(1), BestStreak = rd.GetInt32(2), Matches = rd.GetInt32(3), Pots = rd.GetInt32(4),
            BestRun = rd.GetInt32(5), BestStroke = rd.GetInt32(6), BestBreak = rd.GetInt32(7), CleanWins = rd.GetInt32(8), CupWins = rd.GetInt32(9),
            MaxRating = rd.GetInt32(10), Week = rd.GetString(11), WeekRating = rd.GetInt32(12),
        };
    }

    private static async Task Save(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, Row r, CancellationToken ct)
    {
        await using var up = new NpgsqlCommand("""
            UPDATE progress SET xp = $2, streak = $3, best_streak = $4, matches = $5, pots = $6, best_run = $7, best_stroke = $8,
                best_break = $9, clean_wins = $10, cup_wins = $11, max_rating = $12, week = $13, week_rating = $14 WHERE player_id = $1
            """, c, tx);
        up.Parameters.AddWithValue(playerId); up.Parameters.AddWithValue(r.Xp); up.Parameters.AddWithValue(r.Streak); up.Parameters.AddWithValue(r.BestStreak);
        up.Parameters.AddWithValue(r.Matches); up.Parameters.AddWithValue(r.Pots); up.Parameters.AddWithValue(r.BestRun); up.Parameters.AddWithValue(r.BestStroke);
        up.Parameters.AddWithValue(r.BestBreak); up.Parameters.AddWithValue(r.CleanWins); up.Parameters.AddWithValue(r.CupWins); up.Parameters.AddWithValue(r.MaxRating);
        up.Parameters.AddWithValue(r.Week ?? ""); up.Parameters.AddWithValue(r.WeekRating);
        await up.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Adds road and pass XP; every level crossed on the road pays its reward.</summary>
    private async Task AddXp(NpgsqlConnection c, NpgsqlTransaction tx, Player p, Row row, int xp, ReportDto report, string source, CancellationToken ct)
    {
        int from = _rules.LevelOf(row.Xp).level;
        row.Xp += xp;
        int to = _rules.LevelOf(row.Xp).level;
        report.levelFrom = from; report.levelTo = to;
        var rewards = new List<RewardDto>(report.levelRewards);
        for (int lv = from + 1; lv <= to; lv++)
        {
            Reward rw = _rules.LevelReward(lv);
            var got = new ReportDto();
            await Pay(c, tx, p.Id, rw, "road", "road:" + lv + ":" + p.Id, got, ct);
            rewards.Add(new RewardDto { level = lv, chalk = got.chalk, gold = got.gold, item = rw.item });
            report.chalk += got.chalk; report.gold += got.gold;
        }
        report.levelRewards = rewards.ToArray();
        int season = _rules.Season(Now).season;
        await LockPass(c, tx, p.Id, season, ct);
        await using var up = new NpgsqlCommand("UPDATE pass SET xp = xp + $3 WHERE player_id = $1 AND season = $2", c, tx);
        up.Parameters.AddWithValue(p.Id); up.Parameters.AddWithValue(season); up.Parameters.AddWithValue(xp);
        await up.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Pays chalk, gold and an item. An item the player already owns (or one sold out) becomes chalk (its chalk price, or 500).</summary>
    private async Task Pay(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, Reward rw, string reason, string key, ReportDto into, CancellationToken ct)
    {
        int chalk = rw.chalk;
        if (rw.item != null)
        {
            // a numbered prize takes its serial like a purchase; when the stock is gone it becomes chalk like a duplicate
            _econ.Items.TryGetValue(rw.item, out CatalogItem it);
            Inventory.Grant g = it == null ? Inventory.Grant.Owned : await Inventory.GrantOne(c, tx, _econ, playerId, it, reason, ct);
            if (g == Inventory.Grant.Granted) await Inventory.CheckAuras(c, tx, _econ, playerId, ct);
            else chalk += it != null && it.chalk > 0 ? it.chalk : 500;
        }
        if (chalk > 0 && await Wallet.Post(c, tx, playerId, "chalk", chalk, reason, key + ":chalk", false, ct) != null) into.chalk += chalk;
        if (rw.gold > 0 && await Wallet.Post(c, tx, playerId, "gold", rw.gold, reason, key + ":gold", false, ct) != null) into.gold += rw.gold;
    }

    // ---------------------------------------------------------------- season end

    public sealed record SeasonPrize(string PlayerId, string League, string LeagueName, int Rating, ReportDto Report);

    /// <summary>
    /// Closes a finished season once (seasons_closed): every player with at least seasonEnd.minMatches ranked 8-ball
    /// matches in it gets their league's reward and a trophy, then every rating (8-ball and the other games) is
    /// softly reset. Returns null when the season was closed before (or is not over), else who got what.
    /// </summary>
    public async Task<List<SeasonPrize>> CloseSeason(int season, CancellationToken ct = default)
    {
        var paid = new List<SeasonPrize>();
        if (season < 1 || Now < _rules.SeasonStart(season + 1)) return null;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        if (await Scalar(c, tx, "INSERT INTO seasons_closed (season) VALUES ($1) ON CONFLICT DO NOTHING RETURNING season", ct, season) == null)
        {
            await tx.RollbackAsync(ct);
            return null;
        }
        var qualified = new List<(string id, int rating, int matches)>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT s.player_id, pl.rating, count(*)::int FROM match_stats s
            JOIN players pl ON pl.id = s.player_id LEFT JOIN matches m ON m.id = s.match_id
            WHERE s.kind = 'ranked' AND coalesce(m.game, '8ball') = '8ball' AND s.at >= $1 AND s.at < $2
            GROUP BY s.player_id, pl.rating HAVING count(*) >= $3
            """, c, tx))
        {
            cmd.Parameters.AddWithValue(_rules.SeasonStart(season).UtcDateTime); cmd.Parameters.AddWithValue(_rules.SeasonStart(season + 1).UtcDateTime);
            cmd.Parameters.AddWithValue(Math.Max(1, _rules.SeasonEnd.minMatches));
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) qualified.Add((rd.GetString(0), rd.GetInt32(1), rd.GetInt32(2)));
        }
        int leagueCount = _econ.Leagues.Count;
        foreach (var (id, rating, matches) in qualified)
        {
            League league = _econ.LeagueOf(rating);
            string leagueId = league?.id ?? "bronze", leagueName = league?.name ?? "";
            string label = "Mövsüm " + season + " · " + leagueName;
            var report = new ReportDto { kind = "season", label = label, won = true, place = season };
            if (_rules.SeasonEnd.rewards.TryGetValue(leagueId, out Reward rw))
            {
                await Pay(c, tx, id, rw, "season", "season:" + season + ":" + id, report, ct);
                if (rw.item != null) report.tier = rw.item;   // the item it gave (the Grandmaster nameplate)
            }
            int index = 0;
            for (int i = 0; i < leagueCount; i++) if (_econ.Leagues[i].id == leagueId) index = i;
            await AddTrophy(c, tx, id, "season", leagueCount - index, label, ct);   // place 1 = the top league
            await using (var ins = new NpgsqlCommand("INSERT INTO season_results (season, player_id, league, rating, matches) VALUES ($1, $2, $3, $4, $5)", c, tx))
            {
                ins.Parameters.AddWithValue(season); ins.Parameters.AddWithValue(id); ins.Parameters.AddWithValue(leagueId);
                ins.Parameters.AddWithValue(rating); ins.Parameters.AddWithValue(matches);
                await ins.ExecuteNonQueryAsync(ct);
            }
            paid.Add(new SeasonPrize(id, leagueId, leagueName, rating, report));
        }
        // the soft reset, every game
        double f = _rules.SeasonEnd.softReset;
        foreach (string table in new[] { "players", "game_ratings" })
        {
            await using var up = new NpgsqlCommand($"UPDATE {table} SET rating = 1000 + round((rating - 1000) * $1::float8)::int WHERE rating <> 1000", c, tx);
            up.Parameters.AddWithValue(f);
            await up.ExecuteNonQueryAsync(ct);
        }
        await using (var mark = new NpgsqlCommand("UPDATE seasons_closed SET players = $2 WHERE season = $1", c, tx))
        {
            mark.Parameters.AddWithValue(season); mark.Parameters.AddWithValue(paid.Count);
            await mark.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return paid;
    }

    private static async Task AddTrophy(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, string kind, int place, string label, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("INSERT INTO trophies (player_id, kind, place, label) VALUES ($1, $2, $3, $4)", c, tx);
        cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(kind); cmd.Parameters.AddWithValue(place); cmd.Parameters.AddWithValue(label);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Unlocks every achievement tier the player's numbers have reached, paying each once.</summary>
    private async Task<List<UnlockDto>> Achievements(NpgsqlConnection c, NpgsqlTransaction tx, Player p, Row row, ReportDto report, CancellationToken ct)
    {
        int level = _rules.LevelOf(row.Xp).level;
        int items = await ItemCount(c, tx, p.Id, ct);
        var list = new List<UnlockDto>();
        foreach (AchievementDef a in _rules.Achievements)
        {
            int value = StatValue(a.stat, p, row, level, items);
            for (int t = 0; t < a.tiers.Count; t++)
            {
                AchievementTier tier = a.tiers[t];
                if (value < tier.at) break;
                await using var ins = new NpgsqlCommand("INSERT INTO achievements (player_id, id, tier) VALUES ($1, $2, $3) ON CONFLICT DO NOTHING", c, tx);
                ins.Parameters.AddWithValue(p.Id); ins.Parameters.AddWithValue(a.id); ins.Parameters.AddWithValue(t);
                if (await ins.ExecuteNonQueryAsync(ct) == 0) continue;
                var got = new ReportDto();
                await Pay(c, tx, p.Id, new Reward { chalk = tier.chalk, gold = tier.gold }, "achievement", "ach:" + a.id + ":" + t + ":" + p.Id, got, ct);
                report.chalk += got.chalk; report.gold += got.gold;
                list.Add(new UnlockDto { id = a.id, name = a.name, text = a.text, tier = t, at = tier.at, chalk = tier.chalk, gold = tier.gold });
            }
        }
        return list;
    }

    private static int StatValue(string stat, Player p, Row r, int level, int items) => stat switch
    {
        "wins" => p.Wins,
        "matches" => Math.Max(r.Matches, p.Wins + p.Losses),
        "pots" => r.Pots,
        "bestStreak" => r.BestStreak,
        "bestRun" => r.BestRun,
        "bestStroke" => r.BestStroke,
        "cleanWins" => r.CleanWins,
        "maxRating" => Math.Max(r.MaxRating, p.Rating),
        "level" => level,
        "cupWins" => r.CupWins,
        "items" => items,
        _ => 0,
    };

    private async Task<int> ItemCount(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        // items acquired (bought, earned, granted); the free items everyone has do not count
        long owned = (long)(await Scalar(c, tx, "SELECT count(*) FROM inventory WHERE player_id = $1", ct, playerId))!;
        return (int)owned;
    }

    /// <summary>A quest's stored progress; the row is created the first time it is needed.</summary>
    private static async Task<int> QuestValue(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, string day, int idx, QuestDef q, CancellationToken ct)
    {
        await using (var ins = new NpgsqlCommand("INSERT INTO quests (player_id, day, idx, kind, target) VALUES ($1, $2, $3, $4, $5) ON CONFLICT DO NOTHING", c, tx))
        {
            ins.Parameters.AddWithValue(playerId); ins.Parameters.AddWithValue(day); ins.Parameters.AddWithValue(idx);
            ins.Parameters.AddWithValue(q.kind); ins.Parameters.AddWithValue(q.target);
            await ins.ExecuteNonQueryAsync(ct);
        }
        return (int)(await Scalar(c, tx, "SELECT progress FROM quests WHERE player_id = $1 AND day = $2 AND idx = $3", ct, playerId, day, idx))!;
    }

    private static async Task<(int xp, int premium, int[] free, int[] prem)> LockPass(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, int season, CancellationToken ct)
    {
        await using (var ins = new NpgsqlCommand("INSERT INTO pass (player_id, season) VALUES ($1, $2) ON CONFLICT DO NOTHING", c, tx))
        {
            ins.Parameters.AddWithValue(playerId); ins.Parameters.AddWithValue(season);
            await ins.ExecuteNonQueryAsync(ct);
        }
        await using var sel = new NpgsqlCommand("SELECT xp, premium, claimed_free, claimed_premium FROM pass WHERE player_id = $1 AND season = $2 FOR UPDATE", c, tx);
        sel.Parameters.AddWithValue(playerId); sel.Parameters.AddWithValue(season);
        await using var rd = await sel.ExecuteReaderAsync(ct);
        await rd.ReadAsync(ct);
        return (rd.GetInt32(0), rd.GetInt32(1), (int[])rd[2], (int[])rd[3]);
    }

    private static async Task<object> Scalar(NpgsqlConnection c, NpgsqlTransaction tx, string sql, CancellationToken ct, params object[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        object v = await cmd.ExecuteScalarAsync(ct);
        return v is DBNull ? null : v;
    }

    /// <summary>ISO week in Baku time, "2026-W48": weekly rating change on the leaderboard.</summary>
    private string Week(DateTimeOffset now)
    {
        DateTime l = _rules.Local(now);
        return System.Globalization.ISOWeek.GetYear(l) + "-W" + System.Globalization.ISOWeek.GetWeekOfYear(l).ToString("00");
    }
}

/// <summary>Pays each Grand Prix weekend once it has closed (checked every few minutes; paying twice is impossible).</summary>
public sealed class GrandPrixPayer : BackgroundService
{
    private readonly Progress _progress;
    private readonly Progression _rules;
    private readonly TimeProvider _time;
    private readonly ILogger<GrandPrixPayer> _log;
    private readonly Lobby _lobby;
    private readonly Push _push;

    private readonly Accounts _accounts;

    public GrandPrixPayer(Progress progress, Progression rules, TimeProvider time, Lobby lobby, Push push, Accounts accounts, ILogger<GrandPrixPayer> log)
    {
        _progress = progress; _rules = rules; _time = time; _lobby = lobby; _push = push; _accounts = accounts; _log = log;
    }

    /// <summary>One pass (also for tests): pay a closed weekend, set up its final, pay the finalists who missed it.</summary>
    public async Task Run(CancellationToken ct = default)
    {
        var (weekend, open, _) = _rules.GrandPrixWindow(_time.GetUtcNow());
        if (!open)
        {
            int paid = await _progress.PayGrandPrix(weekend, ct);
            if (paid >= 0)
            {
                _log.LogInformation("grand prix {Weekend}: paid {Count} players", weekend, paid);
                List<string> finalists = await _progress.GrandPrixFinalists(weekend, ct);
                if (finalists.Count > 0)
                {
                    // several servers: the one that paid the weekend owns its final; it seats finalists online elsewhere from their cards
                    List<Kiy.Server.Cluster.PlayerCard> cards = _lobby.Clustered ? await _accounts.Cards(finalists, ct) : null;
                    _lobby.ScheduleGrandPrixFinal(weekend, finalists, _rules.GrandPrixCloses(weekend) + TimeSpan.FromMinutes(_rules.Tournaments.grandPrix.finalDelayMinutes), cards);
                    // the finalists hear it on their phones: only those online when it starts play
                    await _push.Send(finalists, "Qran-pri finalı", $"Finala çıxdın! Final {_rules.Tournaments.grandPrix.finalDelayMinutes} dəqiqəyə başlayır, oyunda ol.", ct);
                }
            }
        }
        while (_lobby.GrandPrixAbsent.TryDequeue(out var absent)) await _progress.PayAbsentFinalist(absent.weekend, absent.player, ct);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { await Run(ct); }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "paying the grand prix failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
