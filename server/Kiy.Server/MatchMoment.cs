using Kiy.Core;
using Npgsql;

namespace Kiy.Server;

// ---------------------------------------------------------------- the post-match progress moment
// The result screen plays everything a match moved in one sequence: the career XP bar (with level-ups), the Club
// Pass tier, each daily quest ticking, the equipped cue's mastery, the rating and league, the streak multiplier and
// the currency counting up. The phone never works out a reward: the server sends every number before and after.

/// <summary>One daily quest before and after the match.</summary>
public sealed class MomentQuestDto
{
    public int idx, target, from, to, chalk, xp;
    public string kind, text;    // text: the quest's template, "{0}" = target (the phone translates it)
    public bool done, claimed;   // done: finished by this match (it was not before)
}

/// <summary>Everything a finished match moved, before → after (ReportDto.moment).</summary>
public sealed class MomentDto
{
    // career road: all-time XP, the level and the XP inside it
    public long xpFrom, xpTo;
    public int levelFrom, levelTo, intoFrom, needFrom, intoTo, needTo;
    // Club Pass of the running season: the tier (level) and the XP inside it
    public int passFrom, passTo, passIntoFrom, passIntoTo, passPer, passLevels, passSeason;
    public MomentQuestDto[] quests = Array.Empty<MomentQuestDto>();
    // the equipped cue's mastery (cue = null when no cue is equipped); nextAt: wins the next level needs (0 at the top)
    public string cue;
    public int cueWinsFrom, cueWinsTo, cueLevelFrom, cueLevelTo, cueNextAt, cueChalk;
    // rating of the game played; rated = it could move (ranked, or a quit match from the ranked queue)
    public bool rated;
    public string game = "8ball";
    public int ratingFrom, ratingTo;
    public string leagueFrom, leagueTo;
    // win streak and its multiplier
    public int streakFrom, streakTo;
    public float multFrom = 1f, multTo = 1f;
    public bool streakCounts;   // false in friend games: the streak neither grows nor breaks
    // currency the match paid in all (match, first win, mastery, streak tier, levels)
    public int chalk, gold;
}

public sealed partial class Progress
{
    /// <summary>The numbers before the match touches anything (called right after the progress row is locked).</summary>
    private async Task<MomentDto> MomentBefore(NpgsqlConnection c, NpgsqlTransaction tx, Player p, Row row, MatchResult r, int ratingDelta, CancellationToken ct)
    {
        var m = new MomentDto { game = Games.Name(r.Game), streakCounts = Progression.CountsForStreak(r.Kind) };
        m.xpFrom = row.Xp;
        (m.levelFrom, m.intoFrom, m.needFrom) = _rules.LevelOf(row.Xp);

        int season = _rules.Season(Now).season;
        var (passXp, _, _, _) = await LockPass(c, tx, p.Id, season, ct);
        (m.passFrom, m.passIntoFrom) = PassPoint(passXp);
        m.passPer = _rules.Pass.xpPerLevel; m.passLevels = _rules.Pass.levels; m.passSeason = season;

        string day = _rules.Day(Now);
        List<QuestDef> quests = _rules.QuestsFor(p.Id, day);
        var qs = new MomentQuestDto[quests.Count];
        for (int i = 0; i < quests.Count; i++)
        {
            QuestDef q = quests[i];
            int value = await QuestValue(c, tx, p.Id, day, i, q, ct);
            qs[i] = new MomentQuestDto { idx = i, kind = q.kind, text = q.text, target = q.target, from = value, chalk = q.chalk, xp = q.xp };
        }
        m.quests = qs;

        m.cue = string.IsNullOrEmpty(p.Cue) ? null : p.Cue;
        if (m.cue != null)
        {
            m.cueWinsFrom = (int)(await Scalar(c, tx, "SELECT wins FROM cue_mastery WHERE player_id = $1 AND item_id = $2", ct, p.Id, m.cue) ?? 0);
            m.cueLevelFrom = _rules.MasteryLevel(m.cueWinsFrom);
        }

        // the room has already moved the rating (Room.End); the delta takes it back
        m.ratingTo = p.RatingFor(r.Game);
        m.ratingFrom = m.ratingTo - ratingDelta;
        m.rated = r.Kind == MatchKind.Ranked || ratingDelta != 0;
        m.leagueFrom = _econ.LeagueOf(m.ratingFrom)?.id;
        m.leagueTo = _econ.LeagueOf(m.ratingTo)?.id;

        m.streakFrom = row.Streak;
        m.multFrom = (float)_rules.Multiplier(row.Streak);
        return m;
    }

    /// <summary>The numbers after the match was applied (called before the commit, so they are what was stored).</summary>
    private async Task<MomentDto> MomentAfter(NpgsqlConnection c, NpgsqlTransaction tx, Player p, Row row, MatchResult r, MomentDto m, ReportDto report, CancellationToken ct)
    {
        m.xpTo = row.Xp;
        (m.levelTo, m.intoTo, m.needTo) = _rules.LevelOf(row.Xp);

        var (passXp, _, _, _) = await LockPass(c, tx, p.Id, m.passSeason, ct);
        (m.passTo, m.passIntoTo) = PassPoint(passXp);

        string day = _rules.Day(Now);
        foreach (MomentQuestDto q in m.quests)
        {
            q.to = (int)(await Scalar(c, tx, "SELECT progress FROM quests WHERE player_id = $1 AND day = $2 AND idx = $3", ct, p.Id, day, q.idx) ?? q.from);
            q.claimed = (bool)(await Scalar(c, tx, "SELECT claimed FROM quests WHERE player_id = $1 AND day = $2 AND idx = $3", ct, p.Id, day, q.idx) ?? false);
            q.done = q.from < q.target && q.to >= q.target;
        }

        if (m.cue != null)
        {
            m.cueWinsTo = (int)(await Scalar(c, tx, "SELECT wins FROM cue_mastery WHERE player_id = $1 AND item_id = $2", ct, p.Id, m.cue) ?? 0);
            m.cueLevelTo = _rules.MasteryLevel(m.cueWinsTo);
            m.cueNextAt = _rules.CueMastery.levels.FirstOrDefault(need => need > m.cueWinsTo);
            m.cueChalk = report.masteryItem == m.cue && report.masteryLevel > 0 && report.masteryLevel - 1 < _rules.CueMastery.chalk.Count
                ? _rules.CueMastery.chalk[report.masteryLevel - 1] : 0;
        }

        m.streakTo = row.Streak;
        m.multTo = (float)_rules.Multiplier(row.Streak);   // what the next win will be multiplied by (report.mult: this match's)
        m.chalk = report.chalk;
        m.gold = report.gold;
        return m;
    }

    /// <summary>A pass tier and the XP inside it, as the Club Pass screen shows them (full bar at the top tier).</summary>
    private (int level, int into) PassPoint(int xp)
    {
        int level = _rules.PassLevel(xp);
        return (level, level >= _rules.Pass.levels ? _rules.Pass.xpPerLevel : xp % Math.Max(1, _rules.Pass.xpPerLevel));
    }
}
