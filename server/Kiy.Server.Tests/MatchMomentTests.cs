using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Npgsql;
using Xunit;

/// <summary>The post-match progress moment: the match report carries every bar and number before and after.</summary>
public class MatchMomentTests
{
    private static ReportDto Report(Msg m) => JsonSerializer.Deserialize<ProgressDto>(m.data, Progress.Json).report;

    private static async Task Exec(TestHost host, string sql, params object[] args)
    {
        await using var c = new NpgsqlConnection(host.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task A_win_sends_xp_pass_quests_streak_and_currency_before_and_after()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("mm-a");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("mm-a", "s3cret", null);
        var rules = host.Get<Progression>();

        await host.Get<ResultQueue>().Channel.Writer.WriteAsync(new MatchResult(p, true, 15, "mm1", MatchKind.Practice, new MatchStats { Pots = 6, BestRun = 3 }, "eight", 0));
        ReportDto r = Report(await c.Expect("progress"));
        MomentDto m = r.moment;
        Assert.NotNull(m);

        // career XP and level: what the match added, nothing computed on the phone
        Assert.Equal(0, m.xpFrom);
        Assert.Equal(r.xp, m.xpTo - m.xpFrom);
        Assert.Equal((m.levelFrom, m.intoFrom, m.needFrom), rules.LevelOf(m.xpFrom));
        Assert.Equal((m.levelTo, m.intoTo, m.needTo), rules.LevelOf(m.xpTo));
        Assert.Equal(r.levelTo, m.levelTo);

        // the Club Pass moves by the same XP
        Assert.Equal(rules.Pass.xpPerLevel, m.passPer);
        Assert.Equal(rules.Pass.levels, m.passLevels);
        Assert.Equal(r.xp, (m.passTo * m.passPer + m.passIntoTo) - (m.passFrom * m.passPer + m.passIntoFrom));

        // every daily quest, before and after; the ones a win moves have moved
        Assert.Equal(rules.QuestsFor(p.Id, rules.Day(host.Time.GetUtcNow())).Count, m.quests.Length);
        Assert.All(m.quests, q => { Assert.Equal(0, q.from); Assert.InRange(q.to, 0, q.target); Assert.Equal(q.to >= q.target, q.done); Assert.False(string.IsNullOrEmpty(q.text)); });
        Assert.Contains(m.quests, q => q.to > q.from);
        Assert.Equal(r.questsDone.Length, m.quests.Count(q => q.done));

        // streak, multiplier, practice is not rated, currency matches the report
        Assert.Equal(0, m.streakFrom);
        Assert.Equal(1, m.streakTo);
        Assert.True(m.streakCounts);
        Assert.Equal(1f, m.multFrom);
        Assert.False(m.rated);
        Assert.Equal(m.ratingFrom, m.ratingTo);
        Assert.Equal(r.chalk, m.chalk);
        Assert.Equal(r.gold, m.gold);
        Assert.Equal("8ball", m.game);
        // the starter cue is equipped: its first win counts towards mastery
        Assert.Equal(p.Cue, m.cue);
        Assert.Equal(0, m.cueWinsFrom);
        Assert.Equal(1, m.cueWinsTo);
        Assert.Equal(host.Get<Progression>().CueMastery.levels[0], m.cueNextAt);

        // the second match starts where the first ended
        await host.Get<ResultQueue>().Channel.Writer.WriteAsync(new MatchResult(p, true, 15, "mm2", MatchKind.Practice, new MatchStats { Pots = 6 }, "eight", 0));
        MomentDto m2 = Report(await c.Expect("progress")).moment;
        Assert.Equal(m.xpTo, m2.xpFrom);
        Assert.Equal(m.passIntoTo + m.passTo * m.passPer, m2.passIntoFrom + m2.passFrom * m2.passPer);
        Assert.Equal(1, m2.streakFrom);
        Assert.Equal(2, m2.streakTo);
        for (int i = 0; i < m.quests.Length; i++) Assert.Equal(m.quests[i].to, m2.quests[i].from);
    }

    [Fact]
    public async Task A_level_up_and_a_new_cue_mastery_level_show_their_before_and_after()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("mm-l");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("mm-l", "s3cret", null);
        var rules = host.Get<Progression>();
        await host.Get<Progress>().State(p);   // creates the progress row
        await Exec(host, "UPDATE progress SET xp = $2 WHERE player_id = $1", p.Id, (long)(rules.XpToNext(1) - 1));
        await Exec(host, "INSERT INTO cue_mastery (player_id, item_id, wins) VALUES ($1, $2, $3)", p.Id, "cue_klassik_qoz", rules.CueMastery.levels[0] - 1);
        p.Cue = "cue_klassik_qoz";

        ReportDto r = await host.Get<Progress>().ApplyMatch(new MatchResult(p, true, 15, "mml", MatchKind.Practice, new MatchStats { Pots = 4 }, "eight", 0), 0);
        MomentDto m = r.moment;
        Assert.Equal(1, m.levelFrom);
        Assert.Equal(rules.XpToNext(1) - 1, m.intoFrom);
        Assert.Equal(2, m.levelTo);
        Assert.Equal(rules.LevelOf(m.xpTo).into, m.intoTo);

        Assert.Equal("cue_klassik_qoz", m.cue);
        Assert.Equal(rules.CueMastery.levels[0] - 1, m.cueWinsFrom);
        Assert.Equal(rules.CueMastery.levels[0], m.cueWinsTo);
        Assert.Equal(0, m.cueLevelFrom);
        Assert.Equal(1, m.cueLevelTo);
        Assert.Equal(rules.CueMastery.levels[1], m.cueNextAt);
        Assert.Equal(rules.CueMastery.chalk[0], m.cueChalk);
        Assert.Equal(r.chalk, m.chalk);   // level reward and mastery chalk are in the total

        // a loss leaves the cue's wins where they were
        ReportDto loss = await host.Get<Progress>().ApplyMatch(new MatchResult(p, false, 5, "mml2", MatchKind.Practice, new MatchStats(), "eight", 0), 0);
        Assert.Equal(loss.moment.cueWinsFrom, loss.moment.cueWinsTo);
        Assert.Equal(0, loss.moment.cueChalk);
        Assert.Equal(1, loss.moment.streakFrom);
        Assert.Equal(0, loss.moment.streakTo);
    }

    [Fact]
    public async Task A_ranked_match_carries_the_rating_and_league_change_and_a_friend_game_keeps_the_streak()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("mm-r");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("mm-r", "s3cret", null);
        var econ = host.Get<Economy>();
        var progress = host.Get<Progress>();

        // the room moves the rating before the result is applied (Room.End); a jump across a league line
        int line = econ.Leagues[1].from;
        p.Rating = line - 10;
        p.Rated(GameMode.EightBall, 25, true);
        ReportDto r = await progress.ApplyMatch(new MatchResult(p, true, 40, "mmr", MatchKind.Ranked, new MatchStats { Pots = 7 }, "eight", 25), 25);
        Assert.True(r.moment.rated);
        Assert.Equal(line - 10, r.moment.ratingFrom);
        Assert.Equal(line + 15, r.moment.ratingTo);
        Assert.Equal(econ.Leagues[0].id, r.moment.leagueFrom);
        Assert.Equal(econ.Leagues[1].id, r.moment.leagueTo);

        // another game's rating is its own
        p.Rated(GameMode.Snooker, -12, false);
        ReportDto s = await progress.ApplyMatch(new MatchResult(p, false, 10, "mms", MatchKind.Ranked, new MatchStats(), "frame", -12, null, GameMode.Snooker), -12);
        Assert.Equal("snooker", s.moment.game);
        Assert.Equal(1000, s.moment.ratingFrom);
        Assert.Equal(988, s.moment.ratingTo);
        Assert.Equal(0, s.moment.streakTo);

        // a friend game neither grows nor breaks the streak, pays nothing and is not rated
        await progress.ApplyMatch(new MatchResult(p, true, 15, "mmp", MatchKind.Practice, new MatchStats(), "eight", 0), 0);
        ReportDto f = await progress.ApplyMatch(new MatchResult(p, false, 0, "mmf", MatchKind.Friend, new MatchStats(), "eight", 0), 0);
        Assert.False(f.moment.streakCounts);
        Assert.False(f.moment.rated);
        Assert.Equal(1, f.moment.streakFrom);
        Assert.Equal(1, f.moment.streakTo);
        Assert.Equal(0, f.moment.chalk);
    }
}
