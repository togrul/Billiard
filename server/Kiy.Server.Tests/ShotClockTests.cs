using Kiy.Core;
using Kiy.Server;
using Xunit;

/// <summary>
/// The shot clock with a time bank (shared/config/shotclock.json, ranked: 15 s a shot, +5 on the break, +3 with ball in
/// hand, 60 s of bank per match). TestHost keeps the old fixed 30 s clock for the other tests; these switch it off.
/// </summary>
public class ShotClockTests
{
    private static async Task<(TestClient breaker, TestClient other, Msg start)> Ranked(TestHost host)
    {
        host.Options.TurnSeconds = 0;   // use shotclock.json
        TestClient a = await host.Connect("dev-a", "Ali"), b = await host.Connect("dev-b", "Banu");
        await a.Expect("hello"); await b.Expect("hello");
        await a.Send(new Msg { t = "queue" }); await b.Send(new Msg { t = "queue" });
        Msg sa = await a.Expect("match_start"), sb = await b.Expect("match_start");
        return sa.you == 0 ? (a, b, sa) : (b, a, sb);
    }

    [Fact]
    public async Task The_break_gets_its_shot_time_and_the_whole_bank_is_shown()
    {
        using var host = new TestHost();
        var (breaker, other, start) = await Ranked(host);
        await using var _a = breaker; await using var _b = other;
        Assert.Equal(20000, start.shotMs);              // 15 s + 5 s for the break
        Assert.Equal(80000, start.deadlineMs);          // + the 60 s bank
        Assert.Equal(new[] { 60000, 60000 }, start.banks);
    }

    [Fact]
    public async Task Time_past_the_shot_clock_comes_off_the_bank()
    {
        using var host = new TestHost();
        var (breaker, other, _) = await Ranked(host);
        await using var _a = breaker; await using var _b = other;

        // the shot's own 20 s run out: no foul yet, the bank is running
        host.Time.Advance(TimeSpan.FromSeconds(30));
        Assert.True(await breaker.Quiet(TimeSpan.FromMilliseconds(300), "timeout"));

        await breaker.Send(new Msg { t = "shot", angle = FxTrig.FullTurn / 4, power = 900 });
        Msg shot = await other.Expect("shot");
        Assert.Equal(0, shot.by);
        Assert.Equal(50000, shot.banks[0]);              // 10 s of bank used
        Assert.Equal(60000, shot.banks[1]);
        // the next shot's clock is a whole shot time again (the bank only runs once that is over)
        Assert.True(shot.shotMs >= 15000);
        Assert.Equal(shot.shotMs + shot.banks[shot.turn], shot.deadlineMs);
    }

    [Fact]
    public async Task Running_out_of_shot_time_and_bank_is_a_time_foul_and_an_empty_bank_leaves_only_the_shot_time()
    {
        using var host = new TestHost();
        var (breaker, other, _) = await Ranked(host);
        await using var _a = breaker; await using var _b = other;

        // 20 s of shot time + 60 s of bank = 80 s
        host.Time.Advance(TimeSpan.FromSeconds(79));
        Assert.True(await breaker.Quiet(TimeSpan.FromMilliseconds(300), "timeout"));
        host.Time.Advance(TimeSpan.FromSeconds(2));
        Msg t = await other.Expect("timeout");
        await breaker.Expect("timeout");                  // both are told
        Assert.Equal(0, t.by);
        Assert.Equal((int)Foul.TimeOut, t.foul);
        Assert.Equal(1, t.turn);
        Assert.True(t.ballInHand);
        Assert.Equal(new[] { 0, 60000 }, t.banks);       // the late player's bank is spent
        Assert.Equal(18000, t.shotMs);                    // the opponent: 15 s + 3 s to place the ball in hand
        Assert.Equal(78000, t.deadlineMs);

        // the opponent lets it run out too (18 s + 60 s)
        host.Time.Advance(TimeSpan.FromSeconds(79));
        Msg t2 = await breaker.Expect("timeout");
        await other.Expect("timeout");
        Assert.Equal(1, t2.by);
        Assert.Equal(0, t2.turn);
        Assert.Equal(new[] { 0, 0 }, t2.banks);
        // back to the first player, whose bank is empty: only the shot's own time is left
        Assert.Equal(18000, t2.shotMs);
        Assert.Equal(18000, t2.deadlineMs);
        host.Time.Advance(TimeSpan.FromSeconds(17));
        Assert.True(await breaker.Quiet(TimeSpan.FromMilliseconds(300), "timeout"));
        host.Time.Advance(TimeSpan.FromSeconds(2));
        Msg t3 = await other.Expect("timeout");
        Assert.Equal(0, t3.by);
        Assert.Equal((int)Foul.TimeOut, t3.foul);
        Assert.Equal(1, t3.turn);
    }

    [Fact]
    public async Task The_server_pings_and_a_pong_is_taken_as_the_round_trip()
    {
        using var host = new TestHost();
        var (breaker, other, _) = await Ranked(host);
        await using var _a = breaker; await using var _b = other;
        host.Time.Advance(TimeSpan.FromSeconds(2));
        Msg ping = await breaker.Expect("ping");
        Assert.True(ping.seq > 0);
        host.Time.Advance(TimeSpan.FromMilliseconds(400));
        await breaker.Send(new Msg { t = "pong", seq = ping.seq });
        // a pong is not an unknown message
        Assert.True(await breaker.Quiet(TimeSpan.FromMilliseconds(300), "error"));
    }

    [Fact]
    public void Network_delay_is_credited_to_the_shooter_up_to_the_cap()
    {
        var rule = new ShotClockRule { shotSeconds = 15, bankSeconds = 60, breakExtraSeconds = 5, handExtraSeconds = 3, lagGraceMaxMs = 1000 };
        var clock = new TurnClock(rule);
        var t0 = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

        // a 400 ms round trip, then 600 ms: smoothed (3 x 400 + 600) / 4 = 450
        int seq = clock.Ping(1, t0);
        clock.Pong(1, seq, t0.AddMilliseconds(400));
        Assert.Equal(400, clock.RttMs[1]);
        clock.Pong(1, seq, t0.AddMilliseconds(900));          // the same ping answered twice: ignored
        Assert.Equal(400, clock.RttMs[1]);
        seq = clock.Ping(1, t0.AddSeconds(2));
        clock.Pong(1, seq - 1, t0.AddSeconds(2).AddMilliseconds(10));   // an old ping: ignored
        clock.Pong(1, seq, t0.AddSeconds(2).AddMilliseconds(600));
        Assert.Equal(450, clock.RttMs[1]);

        clock.Arm(1, t0, breakShot: false, ballInHand: false);
        Assert.Equal(15450, clock.ShotMsLeft(t0));
        Assert.Equal(75450, clock.MsLeft(t0));
        // shooting 16 s in: 550 ms past the credited shot time comes off the bank
        clock.Charge(t0.AddSeconds(16));
        Assert.Equal(60000 - 550, clock.BankMs[1]);

        // a player answering pings late gains at most the cap
        seq = clock.Ping(0, t0);
        clock.Pong(0, seq, t0.AddSeconds(9));
        clock.Arm(0, t0, breakShot: false, ballInHand: true);
        Assert.Equal(15000 + 3000 + 1000, clock.ShotMsLeft(t0));
        // a new connection starts measuring again
        clock.Reset(0);
        clock.Arm(0, t0, breakShot: false, ballInHand: false);
        Assert.Equal(15000, clock.ShotMsLeft(t0));
    }

    [Fact]
    public void The_config_has_a_rule_for_each_kind_and_checks_its_values()
    {
        var clocks = new ShotClocks(Economy.FindConfigDir());
        Assert.Equal(15, clocks.For(MatchKind.Ranked).shotSeconds);
        Assert.Same(clocks.For(MatchKind.Ranked), clocks.For(MatchKind.Practice));
        Assert.Equal(20, clocks.For(MatchKind.Friend).shotSeconds);
        Assert.Equal(12, clocks.For(MatchKind.Cup).shotSeconds);
        Assert.Throws<FormatException>(() => new ShotClocks().Load("{\"ranked\":{\"shotSeconds\":1}}"));
    }
}
