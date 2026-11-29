using Kiy.Core;
using Kiy.Server;
using Npgsql;
using Xunit;

/// <summary>The end of a season pays by league once and resets ratings softly; wins with a cue raise its mastery.</summary>
public class SeasonTests
{
    private static async Task Sql(TestHost host, string sql, params object[] args)
    {
        await using var c = new NpgsqlConnection(host.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object> One(TestHost host, string sql, params object[] args)
    {
        await using var c = new NpgsqlConnection(host.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        return await cmd.ExecuteScalarAsync();
    }

    /// <summary>n ranked 8-ball matches for a player at a moment of the season.</summary>
    private static async Task Ranked(TestHost host, string player, int n, DateTimeOffset at, string game = "8ball")
    {
        for (int i = 0; i < n; i++)
        {
            string id = player + "-" + game + "-" + i;
            await Sql(host, "INSERT INTO matches (id, kind, player0, player1, winner, reason, replay, game) VALUES ($1, 'ranked', $2, $2, 0, 'eight', '', $3)", id, player, game);
            await Sql(host, "INSERT INTO match_stats (match_id, player_id, kind, won, shots, pot_shots, pots, decide_ms, at) VALUES ($1, $2, 'ranked', true, 10, 5, 5, 1000, $3)", id, player, at.UtcDateTime);
        }
    }

    [Fact]
    public async Task A_finished_season_pays_each_league_once_and_ratings_move_halfway_to_1000()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        var accounts = host.Get<Accounts>();
        DateTimeOffset now = host.Time.GetUtcNow();
        int season = rules.Season(now).season;
        DateTimeOffset during = rules.SeasonStart(season) + TimeSpan.FromDays(3);

        var (gm, _) = await host.Ready("s-gm", "Usta"); var (pl, _) = await host.Ready("s-pl", "Platin"); var (few, _) = await host.Ready("s-few", "Az");
        await using var _1 = gm; await using var _2 = pl; await using var _3 = few;
        Player pGm = await accounts.Login("s-gm", "s3cret", null), pPl = await accounts.Login("s-pl", "s3cret", null), pFew = await accounts.Login("s-few", "s3cret", null);
        pGm.Rating = 2200; pPl.Rating = 1600; pFew.Rating = 1800;
        pPl.Rated(GameMode.Snooker, 400, true);   // snooker 1400: reset too
        foreach (Player p in new[] { pGm, pPl, pFew }) await accounts.SaveResult(p, default, GameMode.Snooker);
        await Ranked(host, "s-gm", 6, during);
        await Ranked(host, "s-pl", 5, during);
        await Ranked(host, "s-few", 4, during);                  // too few to qualify
        await Ranked(host, "s-few", 9, during, "9ball");        // other games do not count for the league season

        // not over yet: nothing happens
        var closer = host.Get<SeasonCloser>();
        Assert.Null(await host.Get<Progress>().CloseSeason(season));

        host.Time.Advance(rules.SeasonStart(season + 1) - now + TimeSpan.FromMinutes(5));
        Assert.Equal(2, await closer.Run());
        Assert.Equal(-1, await closer.Run());                    // once

        Profile gmProfile = await host.Get<Wallet>().Profile(pGm), plProfile = await host.Get<Wallet>().Profile(pPl), fewProfile = await host.Get<Wallet>().Profile(pFew);
        Assert.Contains(gmProfile.Owned, o => o.item == "name_mevsum_ustasi");
        Assert.DoesNotContain(plProfile.Owned, o => o.item == "name_mevsum_ustasi");
        Reward platinum = rules.SeasonEnd.rewards["platinum"];
        Assert.Equal(platinum.gold, plProfile.Gold - fewProfile.Gold);
        Assert.Equal("Mövsüm " + season + " · Qrossmeyster", await One(host, "SELECT label FROM trophies WHERE player_id = 's-gm' AND kind = 'season'"));
        Assert.Equal(0L, await One(host, "SELECT count(*) FROM trophies WHERE player_id = 's-few'"));

        // halfway back to 1000, in memory and in the database, in every game
        Assert.Equal(1600, pGm.Rating);
        Assert.Equal(1300, pPl.Rating);
        Assert.Equal(1200, pPl.RatingFor(GameMode.Snooker));
        Assert.Equal(1400, await One(host, "SELECT rating FROM players WHERE id = 's-few'"));
        Assert.Equal(1200, await One(host, "SELECT rating FROM game_ratings WHERE player_id = 's-pl' AND game = 'snooker'"));
    }

    [Fact]
    public async Task Wins_with_a_cue_raise_its_mastery_and_a_new_level_pays_once()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        rules.CueMastery.levels = new() { 2, 4 };
        rules.CueMastery.chalk = new() { 100, 300 };
        var progress = host.Get<Progress>();
        var (c, _) = await host.Ready("m-a", "Ali");
        await using var _c = c;
        Player p = await host.Get<Accounts>().Login("m-a", "s3cret", null);
        string cue = p.Cue;
        Assert.False(string.IsNullOrEmpty(cue));

        ReportDto first = await progress.ApplyMatch(new MatchResult(p, true, 15, "m1", MatchKind.Practice, new MatchStats(), "eight", 0), 0);
        Assert.Null(first.masteryItem);
        await progress.ApplyMatch(new MatchResult(p, false, 5, "m2", MatchKind.Practice, new MatchStats(), "eight", 0), 0);   // a loss: no count
        await progress.ApplyMatch(new MatchResult(p, true, 15, "m3", MatchKind.Friend, new MatchStats(), "eight", 0), 0);    // friends: no count
        ReportDto second = await progress.ApplyMatch(new MatchResult(p, true, 15, "m4", MatchKind.Practice, new MatchStats(), "eight", 0), 0);
        Assert.Equal(cue, second.masteryItem);
        Assert.Equal(1, second.masteryLevel);
        Assert.Equal(2, p.Mastery[cue]);
        Assert.Equal(1L, await One(host, "SELECT count(*) FROM ledger WHERE player_id = 'm-a' AND reason = 'cue_mastery'"));

        // the profile lists it, and a match shows the level on the cue
        await c.Send(new Msg { t = "profile" });
        Msg profile = await c.Expect("profile");
        Assert.Contains(cue + "=2", profile.mastery);
        await c.Send(new Msg { t = "queue" });
        await c.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Msg start = await c.Expect("match_start");
        Assert.Equal(1, start.cueLevels[0]);
        Assert.Equal(0, start.cueLevels[1]);   // the practice opponent
    }
}
