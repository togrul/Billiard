using Kiy.Core;
using Xunit;

/// <summary>The loose rack (Games.Rack with a seed) and the replay version 5 that keeps its seed.</summary>
public class LooseRackTests
{
    private static bool Same(Ball[] a, Ball[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i].Pos.X != b[i].Pos.X || a[i].Pos.Y != b[i].Pos.Y || a[i].OnTable != b[i].OnTable) return false;
        return true;
    }

    [Theory]
    [InlineData(GameMode.EightBall, true)]
    [InlineData(GameMode.NineBall, true)]
    [InlineData(GameMode.Pyramid, false)]
    [InlineData(GameMode.Snooker, false)]
    public void A_seed_loosens_the_pool_racks_only_and_seed_zero_is_the_perfect_rack(GameMode mode, bool loose)
    {
        TableSpec t = Games.Table(mode);
        PhysicsParams p = Games.Physics(mode);
        Ball[] perfect = Games.Rack(mode, t, p);
        Assert.True(Same(perfect, Games.Rack(mode, t, p, 0)));
        Assert.Equal(loose, Games.LooseRack(mode));
        Assert.Equal(!loose, Same(perfect, Games.Rack(mode, t, p, 12345)));
        Assert.True(Same(Games.Rack(mode, t, p, 12345), Games.Rack(mode, t, p, 12345)));
        if (loose) Assert.False(Same(Games.Rack(mode, t, p, 12345), Games.Rack(mode, t, p, 54321)));
    }

    [Fact]
    public void A_new_rack_seed_is_never_zero()
    {
        var rng = new Rng(7);
        for (int i = 0; i < 1000; i++) Assert.NotEqual(0UL, Games.NewRackSeed(ref rng));
    }

    [Theory]
    [InlineData(GameMode.EightBall)]
    [InlineData(GameMode.NineBall)]
    public void A_version_6_replay_plays_back_from_its_loose_rack_and_not_from_another(GameMode mode)
    {
        TableSpec t = Games.Table(mode);
        PhysicsParams p = Games.Physics(mode);
        const ulong seed = 0x9e3779b97f4a7c15UL;
        var replay = new Replay(mode, seed);
        Ball[] balls = replay.NewRack(t, p);
        Rules rules = Games.NewRules(mode);
        var rng = new Rng(3);
        for (int n = 0; n < 6 && rules.Winner < 0; n++)
        {
            int by = rules.Turn;
            BotDecision d = Bot.Choose(t, p, balls, rules, 2, ref rng);
            if (d.PlaceCue) balls[Rack.CueBall].Pos = d.CuePos;
            var sim = new ShotSim(t, p, balls);
            sim.Strike(d.Shot);
            sim.RunToRest();
            replay.AddShot(by, d.Shot, d.PlaceCue, d.CuePos, sim.Hash());
            rules.Resolve(t, p, balls, sim.Events, d.Shot);
        }

        string text = replay.Write();
        Assert.StartsWith(Replay.Header6 + " " + Games.Name(mode) + " 9e3779b97f4a7c15\n", text);
        Replay back = Replay.Read(text);
        Assert.Equal(6, back.Version);
        Assert.Equal(seed, back.RackSeed);
        Assert.Equal(text, back.Write());
        Assert.Equal(-1, back.Play().mismatch);

        // the same strokes on another rack (a different seed, or the perfect rack of a version 4 replay) do not match
        Assert.Equal(0, Replay.Read(text.Replace("9e3779b97f4a7c15", "0000000000000001")).Play().mismatch);
        string v4 = Replay.Header4 + " " + Games.Name(mode) + text.Substring(text.IndexOf('\n'));
        Replay old = Replay.Read(v4);
        Assert.Equal(4, old.Version);
        Assert.Equal(0UL, old.RackSeed);
        Assert.Equal(0, old.Play().mismatch);

        // version 5: the same seed; 8-ball racks the same, the 9-ball diamond as it was (8-ball spacing)
        Replay v5 = Replay.Read(Replay.Header5 + text.Substring(Replay.Header6.Length));
        Assert.Equal(5, v5.Version);
        Assert.Equal(seed, v5.RackSeed);
        Assert.Equal(mode == GameMode.NineBall ? 0 : -1, v5.Play().mismatch);
    }

    [Fact]
    public void A_version_5_nine_ball_replay_rebuilds_the_diamond_it_was_played_on()
    {
        TableSpec t = Games.Table(GameMode.NineBall);
        PhysicsParams p = Games.Physics(GameMode.NineBall);
        const ulong seed = 0x1234UL;
        Ball[] old = Games.Rack(GameMode.NineBall, t, p, 0);
        var rng = new Rng(seed);
        Rack.Loosen(old, t, p, ref rng);
        Ball[] fromV5 = Replay.Read(Replay.Header5 + " 9ball 0000000000001234\n").NewRack(t, p);
        Ball[] fromV6 = Replay.Read(Replay.Header6 + " 9ball 0000000000001234\n").NewRack(t, p);
        bool differs = false;
        for (int i = 0; i < old.Length; i++)
        {
            Assert.True(old[i].Pos.X == fromV5[i].Pos.X && old[i].Pos.Y == fromV5[i].Pos.Y, $"ball {i}");
            if (fromV6[i].Pos.X != old[i].Pos.X || fromV6[i].Pos.Y != old[i].Pos.Y) differs = true;
        }
        Assert.True(differs);
    }

    [Fact]
    public void A_version_5_header_without_a_seed_is_refused()
    {
        Assert.Throws<System.FormatException>(() => Replay.Read(Replay.Header5 + " 8ball\n"));
    }
}
