using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

public class ProgressionTests
{
    private static ProgressDto State(Msg m) => JsonSerializer.Deserialize<ProgressDto>(m.data, Progress.Json);

    private static MatchResult Win(Player p, string room, MatchStats stats = null, MatchKind kind = MatchKind.Practice) =>
        new(p, true, 15, room, kind, stats ?? new MatchStats(), "eight", 0);

    private static MatchResult Loss(Player p, string room) => new(p, false, 5, room, MatchKind.Practice, new MatchStats(), "eight", 0);

    // ---------------------------------------------------------------- pure rules

    [Fact]
    public void The_road_gets_longer_level_by_level_and_stages_follow_the_config()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        Assert.Equal((1, 0, 200), rules.LevelOf(0));
        Assert.Equal((2, 0, 240), rules.LevelOf(200));
        Assert.Equal((2, 239, 240), rules.LevelOf(439));
        Assert.Equal("Həvəskar", rules.StageOf(9).name);
        Assert.Equal("Elit", rules.StageOf(40).name);
        Assert.Equal("frame_defne", rules.LevelReward(40).item);
        Assert.Equal(50 + 10 * 7, rules.LevelReward(7).chalk);
        Assert.Equal(rules.Road.maxLevel, rules.LevelOf(long.MaxValue / 2).level);
    }

    [Fact]
    public void Streak_multipliers_step_up_at_their_thresholds()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        Assert.Equal(1.0, rules.Multiplier(2));
        Assert.Equal(1.25, rules.Multiplier(3));
        Assert.Equal(1.5, rules.Multiplier(7));
        Assert.Equal(2.0, rules.Multiplier(10));
        Assert.Equal(3.0, rules.Multiplier(40));
    }

    [Fact]
    public void Daily_quests_are_fixed_per_player_and_day_and_never_repeat_a_kind()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        var a = rules.QuestsFor("p1", "2026-11-28");
        Assert.Equal(3, a.Count);
        Assert.Equal(a.Select(q => q.kind), rules.QuestsFor("p1", "2026-11-28").Select(q => q.kind));
        Assert.Equal(3, a.Select(q => q.kind).Distinct().Count());
        Assert.Equal(new[] { 0, 1, 2 }, a.Select(q => q.tier));
        // across many players and days every quest of the pool turns up
        var seen = new HashSet<string>();
        for (int i = 0; i < 300; i++) foreach (QuestDef q in rules.QuestsFor("p" + i, "2026-11-" + (i % 28 + 1))) seen.Add(q.kind + q.target);
        Assert.Equal(rules.Quests.pool.Count, seen.Count);
    }

    [Fact]
    public void Seasons_are_months_counted_from_the_first_and_the_grand_prix_is_open_friday_to_sunday_evening()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        var (season, name, _) = rules.Season(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
        Assert.Equal(3, season);
        Assert.Equal("Xəzər gecəsi", name);
        Assert.True(rules.GrandPrixWindow(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero)).open);    // Saturday
        Assert.False(rules.GrandPrixWindow(new DateTimeOffset(2026, 11, 29, 17, 0, 0, TimeSpan.Zero)).open);   // Sunday 21:00 Baku
        Assert.False(rules.GrandPrixWindow(new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero)).open);   // Wednesday
        Assert.Equal("2026-11-27", rules.GrandPrixWindow(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero)).weekend);
    }

    [Fact]
    public void Club_week_prizes_are_small_chalk_below_the_tournament_places_and_a_small_share_of_a_free_week()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        var econ = host.Get<Economy>();
        List<PlacePrize> club = rules.ClubWeek.prizes.OrderBy(p => p.place).ToList();
        Assert.NotEmpty(club);
        Assert.Equal(1, club[0].place);
        // chalk only, falling by place, and a bounded table (the last entry pays nothing)
        Assert.All(club, p => Assert.True(p.gold == 0 && !p.trophy && p.item == null && p.chalk >= 0));
        for (int i = 1; i < club.Count; i++) Assert.True(club[i].chalk <= club[i - 1].chalk, "club prizes must not grow with the place");
        Assert.Equal(0, club[^1].chalk);
        int top = club[0].chalk;
        Assert.True(top > 0);

        // never above the smallest chalk place of the Grand Prix (17-100) or the daily cup's quarter-finalists (5-8);
        // every Grand Prix place above that pays gold, so it stays ahead too
        var gp = rules.Tournaments.grandPrix.prizes;
        Assert.True(top <= gp.Where(p => p.chalk > 0).Min(p => p.chalk));
        Assert.True(Progression.PrizeFor(gp, 16).gold > 0);
        Assert.True(top <= Progression.PrizeFor(rules.Tournaments.dailyCup.prizes, 5).chalk);

        // an active free player's week (login week, 3 average quests a day, a quarter of the free Pass, 8 matches a day
        // at half wins with the first win's bonus, one daily shot a day at the medium multiplier): the best club place
        // is at most 8% of it
        double quests = Enumerable.Range(0, 3).Sum(t => rules.Quests.pool.Where(q => q.tier == t).Average(q => q.chalk));
        double matches = 4 * econ.Rewards.rankedWin + 4 * econ.Rewards.rankedLoss + econ.Rewards.firstWinOfDay;
        double shot = rules.DailyShot.games["8ball"].chalk * rules.DailyShot.difficultyMult[1];
        double week = rules.Login.days.Sum(d => d.chalk) + 7 * (quests + matches + shot) + rules.Pass.free.Sum(r => r.chalk) / 4.0;
        Assert.InRange(week, 8000, 14000);   // the estimate itself: if this moves, re-read docs/PROGRESSION.md "Klub həftəlik liqası"
        Assert.True(top <= 0.08 * week, $"club 1st {top} vs a free week {week:0}");
    }

    // ---------------------------------------------------------------- through the server

    [Fact]
    public async Task Wins_in_a_row_multiply_the_reward_and_a_loss_resets_the_streak()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-a");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("dev-a", "s3cret", null);
        var queue = host.Get<ResultQueue>().Channel.Writer;

        ReportDto last = null;
        for (int i = 1; i <= 5; i++)
        {
            await queue.WriteAsync(Win(p, "w" + i));
            last = State(await c.Expect("progress")).report;
            Assert.Equal(i, last.streak);
        }
        Assert.Equal(1.5f, last.mult);
        Assert.Equal("Alovlu seriya", last.tier);
        Assert.Equal(10, last.streakGold);                         // reaching 5 pays gold once
        Assert.Equal((int)Math.Round(15 * 1.5), last.chalkBase == 15 ? (int)Math.Round(last.chalkBase * last.mult) : -1);

        await queue.WriteAsync(Loss(p, "l1"));
        ProgressDto after = State(await c.Expect("progress"));
        Assert.Equal(0, after.streak);
        Assert.Equal(5, after.bestStreak);
        Assert.Contains(after.achievements, a => a.id == "streak" && a.tier == 2);   // 3 and 5 in a row

        // the same match delivered twice changes nothing
        await queue.WriteAsync(Loss(p, "l1"));
        await queue.WriteAsync(Win(p, "w6"));
        ProgressDto again = State(await c.Expect("progress"));
        if (again.report == null) again = State(await c.Expect("progress"));
        Assert.Equal(1, again.streak);
    }

    [Fact]
    public async Task Levels_pay_their_rewards_and_quests_can_be_claimed_once()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-q");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("dev-q", "s3cret", null);
        var queue = host.Get<ResultQueue>().Channel.Writer;
        var rules = host.Get<Progression>();

        // a big match: many pots, two in one stroke, a run of five, a ball on the break
        var stats = new MatchStats { Pots = 80, BestStroke = 2, BestRun = 5, BreakPots = 1 };
        await queue.WriteAsync(Win(p, "big", stats, MatchKind.Ranked));
        ProgressDto s = State(await c.Expect("progress"));
        ReportDto r = s.report;
        Assert.Equal(rules.Xp.rankedWin + rules.Xp.perPot * 80, r.xp);
        Assert.Equal(1, r.levelFrom);
        Assert.True(r.levelTo >= 2);
        Assert.Equal(r.levelTo - r.levelFrom, r.levelRewards.Length);
        Assert.Contains(r.unlocked, u => u.id == "stroke");
        Assert.Contains(r.unlocked, u => u.id == "run");

        QuestDto doneQuest = s.quests.FirstOrDefault(q => q.progress >= q.target);
        if (doneQuest != null)
        {
            await c.Send(new Msg { t = "quest_claim", code = doneQuest.idx.ToString() });
            ProgressDto claimed = State(await c.Expect("progress"));
            Assert.Equal("quest", claimed.report.kind);
            Assert.True(claimed.quests[doneQuest.idx].claimed);
            await c.Send(new Msg { t = "quest_claim", code = doneQuest.idx.ToString() });
            Assert.Equal("quest_alreadyclaimed", (await c.Expect("error")).error);
        }
        QuestDto open = s.quests.FirstOrDefault(q => q.progress < q.target);
        if (open != null)
        {
            await c.Send(new Msg { t = "quest_claim", code = open.idx.ToString() });
            Assert.Equal("quest_notready", (await c.Expect("error")).error);
        }
    }

    [Fact]
    public async Task The_pass_opens_with_gold_and_each_level_pays_once_per_track()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-p");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("dev-p", "s3cret", null);
        var rules = host.Get<Progression>();

        await c.Send(new Msg { t = "pass_buy", code = "premium" });
        Assert.Equal("not_enough", (await c.Expect("error")).error);
        await c.Expect("progress");                                          // every pass request answers with the state
        await host.Get<Wallet>().Credit("dev-p", "gold", 2000, "test", "gold-for-pass");

        await c.Send(new Msg { t = "pass_claim", code = "free:1" });
        Assert.Equal("pass_notready", (await c.Expect("error")).error);
        await c.Expect("progress");

        await c.Send(new Msg { t = "pass_buy", code = "plus" });              // premium + ten levels
        ProgressDto s = State(await c.Expect("progress"));
        Assert.Equal(2, s.pass.premium);
        Assert.Equal(rules.Pass.plusLevels, s.pass.level);
        Msg profile = await c.Expect("profile");
        Assert.Equal(20 + 2000 - rules.Pass.premiumPlusGold, profile.gold);

        await c.Send(new Msg { t = "pass_claim", code = "premium:5" });       // balls_xezer
        ProgressDto claimed = State(await c.Expect("progress"));
        Assert.Contains(5, claimed.pass.claimedPremium);
        Assert.Contains("balls_xezer", (await c.Expect("profile")).items);
        await c.Send(new Msg { t = "pass_claim", code = "premium:5" });
        Assert.Equal("pass_alreadyclaimed", (await c.Expect("error")).error);
        await c.Send(new Msg { t = "pass_claim", code = "free:11" });
        Assert.Equal("pass_notready", (await c.Expect("error")).error);
    }

    [Fact]
    public async Task The_leaderboard_ranks_by_rating_and_shows_my_place()
    {
        using var host = new TestHost();
        var clients = new List<TestClient>();
        for (int i = 0; i < 3; i++) clients.Add((await host.Ready("dev-" + i, "P" + i)).c);
        var accounts = host.Get<Accounts>();
        Player top = await accounts.Login("dev-2", "s3cret", null);
        top.Rating = 1400;
        await accounts.SaveResult(top);
        await clients[0].Send(new Msg { t = "leaderboard" });
        var board = JsonSerializer.Deserialize<LeaderboardDto>((await clients[0].Expect("leaderboard")).data, Progress.Json);
        Assert.Equal("P2", board.top[0].name);
        Assert.Equal(1400, board.top[0].rating);
        Assert.Equal(2, board.myRank);     // ties are ordered by who joined first, like the list (dev-0 joined first)
        Assert.Equal(3, board.players);
        foreach (TestClient t in clients) await t.DisposeAsync();
    }

    [Fact]
    public async Task A_quick_cup_fills_with_practice_opponents_and_pays_the_place_reached()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-cup", "Cupper");
        await using var _c = c;
        await c.Send(new Msg { t = "cup_join" });
        Msg waiting = await c.Expect("cup");
        Assert.Single(waiting.items);
        Assert.Equal(0, waiting.turn);

        host.Time.Advance(TimeSpan.FromSeconds(host.Get<Progression>().Tournaments.quickCup.fillSeconds + 1));
        Msg start = await c.Expect("match_start");
        Assert.Equal(1, start.cup);
        Assert.True(start.bot);
        Assert.False(start.ranked);

        await c.Send(new Msg { t = "leave" });                                 // out in the quarter-final
        Msg end = await c.Expect("cup_end");
        Assert.Equal(5, end.rating);
        ProgressDto s = State(await c.Expect("progress"));
        while (s.report?.kind != "cup") s = State(await c.Expect("progress"));
        Assert.Equal(100, s.report.chalk);
        Assert.Equal(5, s.report.place);
    }
}

public class LoginBonusTests
{
    [Fact]
    public async Task The_first_connection_of_a_day_pays_and_days_in_a_row_climb_the_week()
    {
        using var host = new TestHost();
        host.Options.LoginBonus = true;
        var rules = host.Get<Progression>();
        int Day1 = rules.Login.days[0].chalk, Day2 = rules.Login.days[1].chalk;

        var (c, first) = await host.Ready("dev-login");
        ProgressDto s = JsonSerializer.Deserialize<ProgressDto>((await c.Expect("progress")).data, Progress.Json);
        Assert.Equal("login", s.report.kind);
        Assert.Equal(1, s.report.day);
        Assert.Equal(300 + Day1, (await c.Expect("profile")).chalk);
        await c.DisposeAsync();

        // the same day again: nothing more
        var (again, p2) = await host.Ready("dev-login");
        Assert.True(await again.Quiet(TimeSpan.FromMilliseconds(400), "progress"));
        await again.DisposeAsync();

        // the next day: day 2
        host.Time.Advance(TimeSpan.FromDays(1));
        var (next, _) = await host.Ready("dev-login");
        ProgressDto s2 = JsonSerializer.Deserialize<ProgressDto>((await next.Expect("progress")).data, Progress.Json);
        Assert.Equal(2, s2.report.day);
        Assert.Equal(2, s2.login.streak);
        Assert.Equal(300 + Day1 + Day2, (await next.Expect("profile")).chalk);
        await next.DisposeAsync();

        // a missed day starts the week again
        host.Time.Advance(TimeSpan.FromDays(2));
        var (late, _) = await host.Ready("dev-login");
        Assert.Equal(1, JsonSerializer.Deserialize<ProgressDto>((await late.Expect("progress")).data, Progress.Json).report.day);
        await late.DisposeAsync();
    }
}

public class GrandPrixTests
{
    [Fact]
    public async Task Only_the_weekends_game_scores_and_the_daily_cup_game_follows_the_weekday()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        rules.Tournaments.grandPrix.games = new() { "snooker" };
        rules.Tournaments.dailyCup.games = new() { "8ball", "9ball", "8ball", "pyramid", "8ball", "snooker", "9ball" };
        var progress = host.Get<Progress>();
        host.Time.Advance(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero) - host.Time.GetUtcNow());   // Saturday in Baku
        string weekend = rules.GrandPrixWindow(host.Time.GetUtcNow()).weekend;
        Assert.Equal(GameMode.Snooker, rules.GrandPrixGame(weekend));
        Assert.Equal(GameMode.Snooker, rules.DailyCupGame(host.Time.GetUtcNow()));   // Saturday: the sixth entry

        var (c, _) = await host.Ready("gp-s", "Sam");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("gp-s", "s3cret", null);
        await progress.ApplyMatch(new MatchResult(p, true, 15, "g8", MatchKind.Practice, new MatchStats { Pots = 5 }, "eight", 0), 0);
        Assert.Equal(0, (await progress.State(p)).gp.played);   // an 8-ball match does not count this weekend
        await progress.ApplyMatch(new MatchResult(p, true, 15, "gs", MatchKind.Practice, new MatchStats { Pots = 5 }, "frame", 0, null, GameMode.Snooker), 0);
        var gp = (await progress.State(p)).gp;
        Assert.Equal(1, gp.played);
        Assert.Equal("snooker", gp.game);
    }

    [Fact]
    public async Task A_quick_cup_gathers_per_game()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("qc-a", "Ali"); var (b, _) = await host.Ready("qc-b", "Banu");
        await using var _a = a; await using var _b = b;
        await a.Send(new Msg { t = "cup_join", game = "9ball" });
        Msg ca = await a.Expect("cup");
        Assert.Equal("9ball", ca.game);
        await b.Send(new Msg { t = "cup_join" });   // 8-ball: another cup
        Msg cb = await b.Expect("cup");
        Assert.Equal("8ball", cb.game);
        Assert.NotEqual(ca.code, cb.code);
        Assert.Single(cb.items);

        // when it fills with practice opponents, its matches are 9-ball
        host.Time.Advance(TimeSpan.FromSeconds(host.Get<Progression>().Tournaments.quickCup.fillSeconds + 1));
        Msg start = await a.Expect("match_start");
        Assert.Equal("9ball", start.game);
    }

    [Fact]
    public async Task A_closed_weekend_pays_places_once_and_the_winner_gets_the_numbered_cue()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        rules.Tournaments.grandPrix.finalSize = 0;   // no live final: the qualifier pays every place
        rules.Tournaments.grandPrix.games = new() { "8ball" };
        var progress = host.Get<Progress>();
        var accounts = host.Get<Accounts>();
        // Saturday noon in Baku: qualifying is open
        host.Time.Advance(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero) - host.Time.GetUtcNow());
        Assert.True(rules.GrandPrixWindow(host.Time.GetUtcNow()).open);
        var (a, _) = await host.Ready("gp-a", "Ace"); var (b, _) = await host.Ready("gp-b", "Bee");
        Player pa = await accounts.Login("gp-a", "s3cret", null), pb = await accounts.Login("gp-b", "s3cret", null);
        for (int i = 0; i < 3; i++) await progress.ApplyMatch(new MatchResult(pa, true, 15, "gpa" + i, MatchKind.Practice, new MatchStats { Pots = 5 }, "eight", 0), 0);
        await progress.ApplyMatch(new MatchResult(pb, false, 5, "gpb0", MatchKind.Practice, new MatchStats(), "eight", 0), 0);

        string weekend = rules.GrandPrixWindow(host.Time.GetUtcNow()).weekend;
        // Sunday 21:00 Baku: closed, pay once
        host.Time.Advance(TimeSpan.FromHours(33));
        Assert.False(rules.GrandPrixWindow(host.Time.GetUtcNow()).open);
        Assert.Equal(2, await progress.PayGrandPrix(weekend));
        Assert.Equal(-1, await progress.PayGrandPrix(weekend));

        Profile profileA = await host.Get<Wallet>().Profile(pa), profileB = await host.Get<Wallet>().Profile(pb);
        Assert.Contains(profileA.Owned, o => o.item == "cue_qizil_dovr" && o.serial == 1);   // the first numbered copy of 100
        Assert.Contains(profileB.Owned, o => o.item == "table_qizil_dovr");               // second of two also places in the top three
        Assert.DoesNotContain(profileB.Owned, o => o.item == "cue_qizil_dovr");
        Assert.True(profileA.Gold > profileB.Gold);
        ProgressDto s = await progress.State(pa);
        Assert.Equal(1, s.trophies);
        await a.DisposeAsync(); await b.DisposeAsync();
    }

    [Fact]
    public async Task The_best_of_the_qualifier_play_a_live_final_and_its_places_pay()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        rules.Tournaments.grandPrix.finalSize = 2;
        rules.Tournaments.grandPrix.games = new() { "8ball" };
        var progress = host.Get<Progress>();
        var accounts = host.Get<Accounts>();
        host.Time.Advance(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero) - host.Time.GetUtcNow());
        var (a, _) = await host.Ready("gf-a", "Ace"); var (b, _) = await host.Ready("gf-b", "Bee"); var (c, _) = await host.Ready("gf-c", "Cee");
        await using var _a = a; await using var _b = b; await using var _c = c;
        Player pa = await accounts.Login("gf-a", "s3cret", null), pb = await accounts.Login("gf-b", "s3cret", null), pc = await accounts.Login("gf-c", "s3cret", null);
        for (int i = 0; i < 3; i++) await progress.ApplyMatch(new MatchResult(pa, true, 15, "gfa" + i, MatchKind.Practice, new MatchStats { Pots = 5 }, "eight", 0), 0);
        for (int i = 0; i < 2; i++) await progress.ApplyMatch(new MatchResult(pb, true, 15, "gfb" + i, MatchKind.Practice, new MatchStats(), "eight", 0), 0);
        await progress.ApplyMatch(new MatchResult(pc, false, 5, "gfc0", MatchKind.Practice, new MatchStats(), "eight", 0), 0);
        string weekend = rules.GrandPrixWindow(host.Time.GetUtcNow()).weekend;

        // Sunday 20:10 Baku: closed; the third is paid by the qualifier, the first two wait for the final at 20:30
        host.Time.Advance(TimeSpan.FromHours(32) + TimeSpan.FromMinutes(10));
        Assert.Equal(1, await progress.PayGrandPrix(weekend));
        var finalists = await progress.GrandPrixFinalists(weekend);
        Assert.Equal(new[] { "gf-a", "gf-b" }, finalists);
        host.Get<Lobby>().ScheduleGrandPrixFinal(weekend, finalists, rules.GrandPrixCloses(weekend) + TimeSpan.FromMinutes(30));
        Assert.InRange(host.Get<Lobby>().GrandPrixFinalIn("gf-a"), 1100, 1300);
        Assert.Equal(-1, host.Get<Lobby>().GrandPrixFinalIn("gf-c"));

        host.Time.Advance(TimeSpan.FromMinutes(21));
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");
        Assert.Equal("Bee", sa.opponentName);
        await a.Send(new Msg { t = "live" });
        Assert.Contains("gp_final", (await a.Expect("live")).data);

        await a.Send(new Msg { t = "leave" });                              // Ace concedes the final
        Assert.Equal(2, (await a.Expect("cup_end")).rating);
        Assert.Equal(1, (await b.Expect("cup_end")).rating);
        // the final's places pay (in the background): the champion's numbered cue, the runner-up's table
        for (int i = 0; i < 50 && !(await host.Get<Wallet>().Profile(pb)).Owned.Any(o => o.item == "cue_qizil_dovr"); i++) await Task.Delay(100);
        Assert.Contains((await host.Get<Wallet>().Profile(pb)).Owned, o => o.item == "cue_qizil_dovr");
        for (int i = 0; i < 50 && !(await host.Get<Wallet>().Profile(pa)).Owned.Any(o => o.item == "table_qizil_dovr"); i++) await Task.Delay(100);
        Assert.Contains((await host.Get<Wallet>().Profile(pa)).Owned, o => o.item == "table_qizil_dovr");
        Assert.Contains((await host.Get<Wallet>().Profile(pc)).Owned, o => o.item == "table_qizil_dovr");   // third, from the qualifier
    }
}
