using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

public class DailyCupTests
{
    private static DailyDto Daily(Msg m) => JsonSerializer.Deserialize<DailyDto>(m.data, Progress.Json);
    private static ProgressDto State(Msg m) => JsonSerializer.Deserialize<ProgressDto>(m.data, Progress.Json);

    /// <summary>The test clock starts on 28.11.2026 12:00 UTC = 16:00 in Baku; the cup is at 20:00 Baku.</summary>
    private static TimeSpan ToStart(TestHost host)
    {
        var rules = host.Get<Progression>();
        return rules.DailyCupStart(host.Time.GetUtcNow()) - host.Time.GetUtcNow();
    }

    [Fact]
    public void The_daily_cup_is_at_its_hour_in_Baku_and_after_that_tomorrow()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        Assert.Equal(new DateTimeOffset(2026, 11, 28, 16, 0, 0, TimeSpan.Zero), rules.DailyCupStart(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTimeOffset(2026, 11, 29, 16, 0, 0, TimeSpan.Zero), rules.DailyCupStart(new DateTimeOffset(2026, 11, 28, 16, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTimeOffset(2026, 11, 28, 16, 0, 0, TimeSpan.Zero), rules.DailyCupStart(new DateTimeOffset(2026, 11, 27, 21, 0, 0, TimeSpan.Zero)));   // 01:00 Baku
        Assert.Equal(64, rules.Tournaments.dailyCup.size);
    }

    [Fact]
    public async Task Registered_players_online_at_the_hour_play_a_64_seat_cup_and_are_paid_from_the_daily_table()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-day", "Cupper");
        var (gone, _) = await host.Ready("dev-gone", "Gone");
        var (other, _) = await host.Ready("dev-other", "Other");
        await using var _c = c; await using var _o = other;

        await c.Send(new Msg { t = "daily_join" });
        DailyDto d = Daily(await c.Expect("daily"));
        Assert.True(d.registered);
        Assert.Equal(1, d.players);
        Assert.Equal(4 * 3600, d.secondsToStart);
        Assert.False(d.running);

        // others registering are counted; leaving takes the seat back
        await gone.Send(new Msg { t = "daily_join" });
        Assert.Equal(2, Daily(await c.Expect("daily")).players);
        await other.Send(new Msg { t = "daily_join" });
        Assert.Equal(3, Daily(await other.Expect("daily")).players);
        await other.Send(new Msg { t = "daily_leave" });
        DailyDto left = Daily(await other.Expect("daily"));
        Assert.False(left.registered);
        Assert.Equal(2, left.players);

        // the same state is in the progress message
        await c.Send(new Msg { t = "progress" });
        ProgressDto s = State(await c.Expect("progress"));
        Assert.True(s.daily.registered);
        Assert.Equal(2, s.daily.players);

        // one registered player is offline at the hour: no seat for them
        await gone.DisposeAsync();
        await Task.Delay(100);
        host.Time.Advance(ToStart(host));
        Msg bracket = await c.Expect("cup");                              // the bracket first, then the first match
        Msg start = await c.Expect("match_start");
        Assert.Equal(1, start.cup);
        Assert.True(start.bot);
        Assert.False(start.ranked);

        Assert.Equal(64, bracket.winner);
        Assert.Equal(64, bracket.items.Length);
        Assert.Equal(64, bracket.items.Distinct().Count());              // practice opponents all have different names
        Assert.Contains("Cupper", bracket.items);
        Assert.DoesNotContain("Gone", bracket.items);
        Assert.DoesNotContain("Other", bracket.items);

        await c.Send(new Msg { t = "daily_leave" });                      // nothing to leave now: the state comes back
        DailyDto during = Daily(await c.Expect("daily"));
        Assert.True(during.running);
        Assert.True(during.playing);
        Assert.False(during.registered);
        Assert.Equal(24 * 3600, during.secondsToStart);                   // the next one is tomorrow

        // in the cup, other games wait
        await c.Send(new Msg { t = "cup_join" });
        Assert.Equal("in_match", (await c.Expect("error")).error);

        await c.Send(new Msg { t = "leave" });                            // out in the first round
        Msg end = await c.Expect("cup_end");
        Assert.Equal(33, end.rating);
        Assert.Equal(64, end.winner);
        ProgressDto paid = State(await c.Expect("progress"));
        while (paid.report?.kind != "cup") paid = State(await c.Expect("progress"));
        Assert.Equal("Günün kuboku", paid.report.label);
        Assert.Equal(50, paid.report.chalk);
        Assert.Equal(33, paid.report.place);
        Assert.False(paid.daily.playing);
    }

    [Fact]
    public async Task A_player_still_in_a_match_at_the_hour_plays_the_cup_when_it_ends()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-busy", "Busy");
        await using var _c = c;
        await c.Send(new Msg { t = "daily_join" });
        await c.Expect("daily");
        await c.Send(new Msg { t = "queue" });
        await c.Expect("queued");
        host.Time.Advance(TimeSpan.FromSeconds(9));
        Msg practice = await c.Expect("match_start");
        Assert.Equal(0, practice.cup);

        host.Time.Advance(ToStart(host));
        DailyDto d = Daily(await c.Expect("daily"));
        Assert.True(d.playing);
        await c.Send(new Msg { t = "leave" });
        Msg next = await c.Expect("match_start");
        Assert.Equal(1, next.cup);

        // between rounds and in the cup: no other queue
        await c.Send(new Msg { t = "leave" });
        await c.Expect("cup_end");
        await c.Send(new Msg { t = "queue" });
        Assert.Equal("queued", (await c.Expect("queued", "error")).t);    // out of the cup: free again
    }

    [Fact]
    public async Task The_development_delay_starts_the_cup_soon_after_the_first_registration()
    {
        using var host = new TestHost();
        host.Options.DailyCupDelaySeconds = 30;
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        await a.Send(new Msg { t = "daily_join" });
        Assert.Equal(30, Daily(await a.Expect("daily")).secondsToStart);
        host.Time.Advance(TimeSpan.FromSeconds(10));
        await b.Send(new Msg { t = "daily_join" });
        Assert.Equal(20, Daily(await b.Expect("daily")).secondsToStart);

        Assert.True(await a.Quiet(TimeSpan.FromMilliseconds(200), "match_start"));
        host.Time.Advance(TimeSpan.FromSeconds(21));
        Msg bracket = await a.Expect("cup");
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");
        Assert.Equal(1, sa.cup);
        Assert.Equal(1, sb.cup);
        Assert.Equal(64, bracket.items.Length);
        Assert.Contains("Ali", bracket.items);
        Assert.Contains("Banu", bracket.items);
    }

    [Fact]
    public async Task Daily_prizes_follow_the_daily_table_and_the_winner_gets_its_trophy()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-win", "Winner");
        await using var _c = c;
        var progress = host.Get<Progress>();
        Player p = await host.Get<Accounts>().Login("dev-win", "s3cret", null);

        ReportDto first = await progress.ApplyCup(p, "D1", 1, default, daily: true);
        Assert.Equal(150, first.gold);
        Assert.Equal("Günün kuboku", first.label);
        Assert.Null(await progress.ApplyCup(p, "D1", 1, default, daily: true));   // paid once
        Assert.Equal(300, (await progress.ApplyCup(p, "D2", 12, default, daily: true)).chalk);
        Assert.Equal(30, (await progress.ApplyCup(p, "D3", 4, default, daily: true)).gold);
        Assert.Equal(100, (await progress.ApplyCup(p, "Q1", 6)).chalk);       // the quick cup keeps its own table

        ProgressDto s = await progress.State(p);
        Assert.Equal(1, s.trophies);
        Assert.Equal(0, s.cupWins);                                            // "Kubok qalibi" counts quick cups
    }
}
