using System.Collections.Generic;
using System.Linq;
using Kiy.Core;
using Xunit;

/// <summary>"Bakı turu": the masters, and the offline match the server replays from the seed and the player's strokes.</summary>
public class TourTests
{
    /// <summary>A tour match played to the end the way the phone plays it; a bot of <paramref name="level"/> stands in for the player.</summary>
    internal static TourMatch Play(TourMaster master, ulong seed, int level = 2, ulong playerSeed = 99)
    {
        var m = new TourMatch(master, seed);
        var hand = new Rng(playerSeed);   // the player's own choices: not from the match's generator
        while (!m.Over)
        {
            if (m.MasterToPlay) { m.PlayMaster(m.DecideMaster()); continue; }
            BotDecision d = Bot.Choose(m.Table, m.Physics, m.Balls, m.Rules, level, ref hand);
            bool place = m.Rules.BallInHand;
            FxVec2 cue = d.PlaceCue ? d.CuePos : m.Balls[Rack.CueBall].Pos;
            Assert.True(m.PlayPlayer(new TourShot(d.Shot, place, cue)));
        }
        return m;
    }

    [Fact]
    public void The_tour_has_six_venues_of_three_or_four_masters_ending_in_istanbul()
    {
        Assert.Equal(6, TourCatalog.Venues.Length);
        Assert.Equal("baku", TourCatalog.Venues[0].Id);
        Assert.Equal("İstanbul", TourCatalog.Venues[5].City);
        Assert.True(TourCatalog.Venues[5].Final);
        var ids = new HashSet<string>();
        for (int i = 0; i < TourCatalog.Venues.Length; i++)
        {
            TourVenue v = TourCatalog.Venues[i];
            Assert.Equal(i, v.Index);
            Assert.InRange(v.Masters.Length, 3, 4);
            foreach (TourMaster m in v.Masters)
            {
                Assert.True(ids.Add(m.Id));
                Assert.Same(m, TourCatalog.Master(m.Id));
                Assert.NotEqual(GameMode.Snooker, m.Game);
                Assert.False(string.IsNullOrEmpty(m.Name) || string.IsNullOrEmpty(m.Trait));
                Assert.InRange(m.ParVisits, 2, 12);
            }
        }
        // pyramid is played in Baku and Ganja
        Assert.Contains(TourCatalog.Venues[0].Masters, m => m.Game == GameMode.Pyramid);
        Assert.Contains(TourCatalog.Venues[1].Masters, m => m.Game == GameMode.Pyramid);
        Assert.Equal(TourCatalog.Venues.Sum(v => v.Masters.Length) * 3, TourCatalog.MaxStars);
    }

    [Fact]
    public void Masters_get_stronger_venue_by_venue()
    {
        int lastAim = int.MaxValue, lastTries = -1;
        foreach (TourVenue v in TourCatalog.Venues)
        {
            int worstAim = v.Masters.Max(m => m.Style.AimError), fewestTries = v.Masters.Min(m => m.Style.Verified);
            Assert.True(worstAim <= lastAim, v.Id + " aims worse than the venue before");
            Assert.True(fewestTries >= lastTries - 2, v.Id + " tries fewer ideas");
            lastAim = v.Masters.Min(m => m.Style.AimError);
            lastTries = v.Masters.Max(m => m.Style.Verified);
        }
        // the final master plays as well as the hard bot
        TourMaster last = TourCatalog.Venues[5].Masters.Last();
        Assert.True(last.Style.AimError <= BotStyle.ForLevel(2).AimError);
        Assert.Equal(BotStyle.ForLevel(2).Verified, last.Style.Verified);
    }

    [Fact]
    public void The_level_styles_play_as_the_levels_always_did()
    {
        // BotMatch with levels goes through BotStyle.ForLevel; these results were taken before the styles existed
        Assert.Equal(LevelResults, Enumerable.Range(0, 3).Select(i => BotMatch.Play(2, i, (ulong)(11 + i))).ToArray());
    }

    // (winner, shots, fouls) of BotMatch.Play(2, level, 11 + level); retaken when pockets got their fall time and back wall
    // (the physics changed, the styles did not)
    private static readonly (int, int, int)[] LevelResults = { (1, 22, 4), (0, 15, 3), (0, 23, 2) };

    [Theory]
    [InlineData("baku-1", 1UL)]
    [InlineData("baku-2", 2UL)]
    [InlineData("seki-2", 3UL)]
    [InlineData("istanbul-4", 4UL)]
    public void A_replayed_match_comes_to_what_the_phone_played(string id, ulong seed)
    {
        TourMaster master = TourCatalog.Master(id);
        TourMatch played = Play(master, seed);
        Assert.True(played.Rules.Winner >= 0, "the match ended");

        // the claim carries the player's strokes as text; the server plays them again with the master recomputed
        string text = TourMatch.WriteShots(played.PlayerShots);
        TourVerdict v = TourMatch.Verify(master, seed, text);
        Assert.True(v.Valid, v.Problem);
        Assert.Equal(played.Rules.Winner, v.Winner);
        Assert.Equal(played.Stars, v.Stars);
        Assert.Equal(played.Visits, v.Visits);
        Assert.Equal(played.Fouls, v.Fouls);
        Assert.Equal(played.Strokes, v.Strokes);

        // and the same seed gives the same match every time
        TourMatch again = Play(master, seed);
        Assert.Equal(text, TourMatch.WriteShots(again.PlayerShots));
        Assert.Equal(played.LastHash, again.LastHash);
    }

    [Fact]
    public void Strokes_survive_the_text_form()
    {
        var shots = new List<TourShot>
        {
            new TourShot(new Shot(16777215, 1000, -1000, 1000, 0, 6), true, new FxVec2(Fx.FromMicro(-635000), Fx.FromMicro(1270000))),
            new TourShot(new Shot(0, 1, 0, 0, 15, 0), false, FxVec2.Zero),
        };
        List<TourShot> back = TourMatch.ReadShots(TourMatch.WriteShots(shots));
        Assert.Equal(2, back.Count);
        Assert.Equal(shots[0].Shot.Angle, back[0].Shot.Angle);
        Assert.Equal(shots[0].Shot.SpinX, back[0].Shot.SpinX);
        Assert.Equal(shots[0].Shot.Call, back[0].Shot.Call);
        Assert.True(back[0].PlaceCue);
        Assert.Equal(shots[0].CueX, back[0].CueX);
        Assert.Equal(shots[0].CueY, back[0].CueY);
        Assert.False(back[1].PlaceCue);
        Assert.Equal(15, back[1].Shot.Ball);
        Assert.Throws<System.FormatException>(() => TourMatch.ReadShots("1,2,3"));
        Assert.Throws<System.FormatException>(() => TourMatch.ReadShots("1,2,3,4,5,!"));
        Assert.False(TourMatch.Verify(TourCatalog.Master("baku-1"), 1, "zz,zz").Valid);
    }

    [Fact]
    public void A_changed_or_padded_stroke_list_is_not_the_match_that_was_played()
    {
        TourMaster master = TourCatalog.Master("baku-2");
        // a seed on which the hard bot beats the second master (which seed that is moves with the physics)
        ulong seed = (ulong)Enumerable.Range(5, 30).First(s => Play(master, (ulong)s).Rules.Winner == TourMatch.PlayerSeat);
        TourMatch played = Play(master, seed);
        var shots = played.PlayerShots.ToList();

        // a stroke more after the end
        var padded = shots.ToList();
        padded.Add(shots[shots.Count - 1]);
        Assert.Equal("extra_strokes", TourMatch.Verify(master, seed, padded).Problem);

        // the last stroke dropped: the match does not end
        Assert.False(TourMatch.Verify(master, seed, shots.Take(shots.Count - 1).ToList()).Valid);

        // another seed: another rack and other master strokes, so the same strokes do not win the same way
        TourVerdict other = TourMatch.Verify(master, seed + 1, shots);
        Assert.False(other.Valid && other.Winner == played.Rules.Winner && other.Stars == played.Stars && other.Strokes == played.Strokes);

        // a stroke nudged: the table goes elsewhere
        var nudged = shots.ToList();
        TourShot first = nudged[0];
        first.Shot.Angle += FxTrig.FullTurn / 90;
        nudged[0] = first;
        TourVerdict n = TourMatch.Verify(master, seed, nudged);
        Assert.False(n.Valid && n.Strokes == played.Strokes && n.Stars == played.Stars);

        // the cue ball put where it may not go
        var cheat = shots.ToList();
        TourShot c0 = cheat[0];
        c0.PlaceCue = true; c0.CueX = 0; c0.CueY = 0;   // the middle of the table, not behind the head string
        cheat[0] = c0;
        Assert.StartsWith("illegal_stroke", TourMatch.Verify(master, seed, cheat).Problem);
    }

    [Fact]
    public void Stars_count_the_win_no_foul_and_par()
    {
        Assert.Equal(0, TourMatch.StarsFor(1, 0, 1, 5));
        Assert.Equal(3, TourMatch.StarsFor(0, 0, 5, 5));
        Assert.Equal(2, TourMatch.StarsFor(0, 1, 5, 5));
        Assert.Equal(2, TourMatch.StarsFor(0, 0, 6, 5));
        Assert.Equal(1, TourMatch.StarsFor(0, 2, 9, 5));
    }

    [Fact]
    public void A_style_with_a_safety_habit_plays_safe_when_nothing_verified_pots()
    {
        // same table, same generator: the careful style touches softly instead of the reckless best idea
        TableSpec t = Games.Table(GameMode.EightBall);
        PhysicsParams p = Games.Physics(GameMode.EightBall);
        int softer = 0;
        for (ulong s = 1; s <= 12; s++)
        {
            var rng = new Rng(s);
            Ball[] balls = Games.Rack(GameMode.EightBall, t, p, Games.NewRackSeed(ref rng));
            var rules = new EightBallRules();
            var a = new Rng(s); var b = new Rng(s);
            var sim = new ShotSim(t, p, balls);
            sim.Strike(Bot.Choose(t, p, balls, rules, 1, ref rng).Shot);
            sim.RunToRest();
            rules.Resolve(t, p, balls, sim.Events, new Shot());
            if (rules.Winner >= 0 || rules.BallInHand) continue;
            Shot reckless = Bot.Choose(t, p, balls, rules, BotStyle.Of(1000, 0, 900, 100, 0, 300), ref a).Shot;
            Shot careful = Bot.Choose(t, p, balls, rules, BotStyle.Of(1000, 0, 900, 100, 100, 300), ref b).Shot;
            if (careful.Power == 300 && reckless.Power != 300) softer++;
        }
        Assert.True(softer > 0);
    }
}
