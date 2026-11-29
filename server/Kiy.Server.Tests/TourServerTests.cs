using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

/// <summary>"Bakı turu" claims: an offline match is paid only when the server's replay from the seed agrees, and once.</summary>
public class TourServerTests
{
    private static TourDto Read(Msg m) => JsonSerializer.Deserialize<TourDto>(m.data, Progress.Json);

    /// <summary>A whole tour match as the phone plays it; the hard bot stands in for the player.</summary>
    private static TourMatch Play(string masterId, ulong seed)
    {
        var m = new TourMatch(TourCatalog.Master(masterId), seed);
        var hand = new Rng(seed * 7919 + 1);
        while (!m.Over)
        {
            if (m.MasterToPlay) { m.PlayMaster(m.DecideMaster()); continue; }
            BotDecision d = Bot.Choose(m.Table, m.Physics, m.Balls, m.Rules, 2, ref hand);
            Assert.True(m.PlayPlayer(new TourShot(d.Shot, m.Rules.BallInHand, d.PlaceCue ? d.CuePos : m.Balls[Rack.CueBall].Pos)));
        }
        return m;
    }

    /// <summary>The first seed from <paramref name="from"/> on that the player wins.</summary>
    private static (TourMatch m, ulong seed) Win(string masterId, ulong from = 1)
    {
        for (ulong s = from; s < from + 40; s++)
        {
            TourMatch m = Play(masterId, s);
            if (m.Rules.Winner == TourMatch.PlayerSeat) return (m, s);
        }
        throw new InvalidOperationException("no win against " + masterId);
    }

    private static Msg Claim(string master, ulong seed, TourMatch m, int? stars = null, int? winner = null) => new()
    {
        t = "tour_claim", code = master, key = seed.ToString("x16"), data = TourMatch.WriteShots(m.PlayerShots),
        winner = winner ?? m.Rules.Winner, s0 = stars ?? m.Stars,
    };

    /// <summary>Makes this the player's open seed for the master (as if the server had issued it).</summary>
    private static async Task SetSeed(TestHost host, string player, string master, ulong seed)
    {
        await using var c = await host.Get<Kiy.Server.Data.Db>().Open(default);
        await using var del = new Npgsql.NpgsqlCommand("DELETE FROM tour_seeds WHERE player_id = $1 AND master = $2 AND used_at IS NULL", c);
        del.Parameters.AddWithValue(player); del.Parameters.AddWithValue(master);
        await del.ExecuteNonQueryAsync();
        await using var ins = new Npgsql.NpgsqlCommand("INSERT INTO tour_seeds (player_id, master, seed) VALUES ($1, $2, $3)", c);
        ins.Parameters.AddWithValue(player); ins.Parameters.AddWithValue(master); ins.Parameters.AddWithValue(unchecked((long)seed));
        await ins.ExecuteNonQueryAsync();
    }

    [Fact]
    public void Every_venue_has_rules_and_an_earned_only_prize_in_the_catalog()
    {
        using var host = new TestHost();
        TourRules rules = host.Get<Tour>().Rules;
        Economy econ = host.Get<Economy>();
        int last = -1;
        foreach (TourVenue v in TourCatalog.Venues)
        {
            TourVenueRules r = rules.venues.Single(x => x.id == v.Id);
            Assert.True(r.unlockStars > last || v.Index == 0);
            Assert.True(r.unlockStars <= TourCatalog.Venues.Take(v.Index).Sum(x => x.Masters.Length * 3), v.Id + " needs more stars than exist before it");
            last = r.unlockStars;
            Assert.True(r.chalk > 0);
            Assert.True(econ.Items.TryGetValue(r.item, out CatalogItem item), r.item);
            Assert.True(item.earnOnly);
            Assert.Contains(item.slot, new[] { "table", "cue" });
        }
        Assert.Equal(0, rules.venues[0].unlockStars);
    }

    [Fact]
    public async Task A_replayed_win_pays_once_and_a_second_claim_of_the_same_match_pays_nothing()
    {
        using var host = new TestHost();
        var (c, p0) = await host.Ready("dev-tour");
        await using var _c = c;
        var (m, seed) = Win("baku-1");
        var (m2, seed2) = Win("baku-1", seed + 1);
        Tour tourSvc = host.Get<Tour>();
        tourSvc.NewSeed = () => seed;
        await c.Send(new Msg { t = "tour_seed", code = "baku-1" });
        TourDto start = Read(await c.Expect("tour"));
        Assert.Equal(0, start.stars);
        Assert.Equal(new[] { "baku" }, start.open);
        Assert.Equal(seed.ToString("x16"), start.seeds.Single(x => x.master == "baku-1").key);
        // asking again (a reroll) gives the same seed
        tourSvc.NewSeed = () => seed2;
        Assert.Equal(seed.ToString("x16"), (await tourSvc.State("dev-tour", default)).seeds.Single(x => x.master == "baku-1").key);

        await c.Send(Claim("baku-1", seed, m));
        TourDto ok = Read(await c.Expect("tour"));
        Assert.Equal("ok", ok.result);
        Assert.Equal(m.Stars, ok.claimStars);
        TourVenueRules venue = host.Get<Tour>().Rules.Venue("baku");
        int pay = venue.chalk + (m.Stars == 3 ? venue.threeStarChalk : 0);
        Assert.Equal(pay, ok.reward);
        Assert.Equal(m.Stars, ok.stars);
        Assert.Equal(m.Stars, ok.masters.Single(x => x.id == "baku-1").stars);
        Assert.Equal(seed2.ToString("x16"), ok.seeds.Single(x => x.master == "baku-1").key);   // the win used it up: a new one
        tourSvc.NewSeed = () => seed2 + 0x9e3779b9;   // the seed after the next win
        Assert.Equal(p0.chalk + pay, (await c.Expect("profile")).chalk);

        // the same match again (a resend after a lost answer): answered, nothing paid
        await c.Send(Claim("baku-1", seed, m));
        TourDto dup = Read(await c.Expect("tour"));
        Assert.Equal("dup", dup.result);
        Assert.Equal(0, dup.reward);
        Assert.Equal(m.Stars, dup.stars);
        Assert.True(await c.Quiet(TimeSpan.FromMilliseconds(300), "profile"));

        // another win against the same master: no first-clear chalk again
        TourDto again = await host.Get<Tour>().Claim("dev-tour", "baku-1", seed2.ToString("x"), TourMatch.WriteShots(m2.PlayerShots), m2.Rules.Winner, m2.Stars, default);
        Assert.Equal("ok", again.result);
        Assert.Equal(m.Stars < 3 && m2.Stars == 3 ? venue.threeStarChalk : 0, again.reward);
        // a seed the server never issued pays nothing
        var (m3, seed3) = Win("baku-1", seed2 + 1);
        Assert.Equal("unknown", (await tourSvc.Claim("dev-tour", "baku-1", seed3.ToString("x"), TourMatch.WriteShots(m3.PlayerShots), m3.Rules.Winner, m3.Stars, default)).result);
    }

    [Fact]
    public async Task A_claim_the_replay_does_not_bear_out_gets_nothing()
    {
        using var host = new TestHost();
        var (c, p0) = await host.Ready("dev-tour-cheat");
        await using var _c = c;
        var (m, seed) = Win("baku-2");
        Tour tour = host.Get<Tour>();
        tour.NewSeed = () => seed;
        await tour.State("dev-tour-cheat", default);
        string shots = TourMatch.WriteShots(m.PlayerShots);

        // more stars than the match earned
        if (m.Stars < 3)
            Assert.Equal("invalid", (await tour.Claim("dev-tour-cheat", "baku-2", seed.ToString("x"), shots, 0, 3, default)).result);
        // a seed of the phone's own choosing
        TourDto wrongSeed = await tour.Claim("dev-tour-cheat", "baku-2", (seed + 1000).ToString("x"), shots, 0, m.Stars, default);
        Assert.Equal("unknown", wrongSeed.result);
        // a stroke changed
        var nudged = m.PlayerShots.ToList();
        TourShot s0 = nudged[0];
        s0.Shot.Power = s0.Shot.Power > 500 ? s0.Shot.Power - 300 : s0.Shot.Power + 300;
        nudged[0] = s0;
        TourDto changed = await tour.Claim("dev-tour-cheat", "baku-2", seed.ToString("x"), TourMatch.WriteShots(nudged), 0, m.Stars, default);
        Assert.Equal("invalid", changed.result);
        // a refused claim does not use the seed up (no new rack for a bad claim): it stays the open one
        tour.NewSeed = () => seed + 77;
        Assert.Equal(seed.ToString("x16"), (await tour.State("dev-tour-cheat", default)).seeds.Single(x => x.master == "baku-2").key);
        // garbage
        Assert.Equal("bad", (await tour.Claim("dev-tour-cheat", "nowhere-1", "1", shots, 0, 1, default)).result);
        Assert.Equal("bad", (await tour.Claim("dev-tour-cheat", "baku-2", "not-hex", shots, 0, 1, default)).result);
        Assert.Equal("invalid", (await tour.Claim("dev-tour-cheat", "baku-2", seed.ToString("x"), "x,y", 0, 1, default)).result);

        TourDto state = await tour.State("dev-tour-cheat", default);
        Assert.Equal(0, state.stars);
        await c.Send(new Msg { t = "profile" });
        Assert.Equal(p0.chalk, (await c.Expect("profile")).chalk);
    }

    [Fact]
    public async Task A_venue_not_open_yet_pays_nothing_and_beating_a_whole_venue_gives_its_prize_once()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-tour-venue");
        await using var _c = c;
        Tour tour = host.Get<Tour>();

        // Ganja needs stars first (a seed of a closed venue is not issued: one is put in by hand)
        var (g, gs) = Win("gence-2");
        await SetSeed(host, "dev-tour-venue", "gence-2", gs);
        TourDto locked = await tour.Claim("dev-tour-venue", "gence-2", gs.ToString("x"), TourMatch.WriteShots(g.PlayerShots), 0, g.Stars, default);
        Assert.Equal("locked", locked.result);
        Assert.Equal(0, locked.reward);

        string prize = tour.Rules.Venue("baku").item;
        string got = null;
        foreach (TourMaster master in TourCatalog.Venue("baku").Masters)
        {
            var (m, seed) = Win(master.Id, 50);
            await SetSeed(host, "dev-tour-venue", master.Id, seed);
            TourDto r = await tour.Claim("dev-tour-venue", master.Id, seed.ToString("x"), TourMatch.WriteShots(m.PlayerShots), 0, m.Stars, default);
            Assert.Equal("ok", r.result);
            if (r.item != null) { Assert.Null(got); got = r.item; }
            if (master.Index < 2) Assert.Null(r.item);
        }
        Assert.Equal(prize, got);
        await c.Send(new Msg { t = "profile" });
        Assert.Contains(prize, (await c.Expect("profile")).items);

        // a later win in the venue does not give it again
        var (m4, s4) = Win("baku-1", 90);
        await SetSeed(host, "dev-tour-venue", "baku-1", s4);
        Assert.Null((await tour.Claim("dev-tour-venue", "baku-1", s4.ToString("x"), TourMatch.WriteShots(m4.PlayerShots), 0, m4.Stars, default)).item);
    }
}
