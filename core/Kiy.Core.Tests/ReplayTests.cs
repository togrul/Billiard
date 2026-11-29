using System.IO;
using System.Linq;
using Kiy.Core;
using Xunit;

public class ReplayTests
{
    private static readonly TableSpec Table = TableSpec.Game();
    private static readonly PhysicsParams P = PhysicsParams.Pool();

    /// <summary>A bot-vs-bot game recorded the way the server records one.</summary>
    private static (Replay replay, int winner) Record(ulong seed)
    {
        Ball[] balls = Rack.EightBall(Table, P);
        var rules = new EightBallRules();
        var rng = new Rng(seed);
        var replay = new Replay();
        for (int n = 0; rules.Winner < 0 && n < 400; n++)
        {
            if (n == 3) { replay.AddTimeout(rules.Turn); rules.Timeout(); continue; }
            BotDecision d = Bot.Choose(Table, P, balls, rules, rules.Turn == 0 ? 2 : 1, ref rng);
            int by = rules.Turn;
            if (d.PlaceCue) balls[Rack.CueBall].Pos = d.CuePos;
            var sim = new ShotSim(Table, P, balls);
            sim.Strike(d.Shot);
            sim.RunToRest();
            replay.AddShot(by, d.Shot, d.PlaceCue, d.CuePos, sim.Hash());
            rules.Resolve(Table, P, balls, sim.Events, d.Shot);
        }
        return (replay, rules.Winner);
    }

    [Fact]
    public void A_written_replay_reads_back_and_plays_to_the_same_winner()
    {
        var (replay, winner) = Record(7);
        string text = replay.Write();
        Replay back = Replay.Read(text);
        Assert.Equal(replay.Entries.Count, back.Entries.Count);
        Assert.Equal(text, back.Write());
        var (w, mismatch) = back.Play();
        Assert.Equal(-1, mismatch);
        Assert.Equal(winner, w);
        Assert.True(text.Length < 64 * replay.Entries.Count, "a replay should stay small");
    }

    [Fact]
    public void An_old_8_ball_replay_without_calls_still_plays()
    {
        var (replay, winner) = Record(7);
        // the "kiy-replay 1" format: no struck ball, no call
        var sb = new System.Text.StringBuilder(Replay.Header).Append('\n');
        foreach (string line in replay.Write().Split('\n')[1..])
        {
            if (line.Length == 0) continue;
            string[] f = line.Split(' ');
            sb.Append(f[0] == "s" ? string.Join(" ", new[] { f[0], f[1] }.Concat(f[4..])) : line).Append('\n');
        }
        var (w, mismatch) = Replay.Read(sb.ToString()).Play();
        Assert.Equal(-1, mismatch);
        Assert.Equal(winner, w);
    }

    [Fact]
    public void A_changed_stroke_is_detected()
    {
        var (replay, _) = Record(11);
        int i = replay.Entries.FindIndex(e => e.Kind == ReplayStep.Shot);
        ReplayEntry e = replay.Entries[i];
        e.Shot.Power = e.Shot.Power > 500 ? e.Shot.Power - 300 : e.Shot.Power + 300;
        replay.Entries[i] = e;
        var (_, mismatch) = replay.Play();
        Assert.Equal(i, mismatch);
    }

    [Fact]
    public void A_resign_ends_the_replay_for_the_other_seat()
    {
        var r = new Replay();
        r.AddResign(0);
        Assert.Equal((1, -1), Replay.Read(r.Write()).Play());
    }

    [Fact]
    public void Garbage_is_rejected()
    {
        Assert.Throws<System.FormatException>(() => Replay.Read("hello"));
        Assert.Throws<System.FormatException>(() => Replay.Read(Replay.Header + "\ns 3 1 2 3 4 abc"));
    }

    [Fact]
    public void The_compiled_pool_constants_match_shared_physics_json()
    {
        string dir = Directory.GetCurrentDirectory(), file = null;
        for (int i = 0; i < 10 && dir != null && file == null; i++)
        {
            string c = Path.Combine(dir, "shared", "config", "physics.json");
            if (File.Exists(c)) file = c;
            dir = Path.GetDirectoryName(dir);
        }
        Assert.NotNull(file);
        Assert.True(PhysicsParams.FromJson(File.ReadAllText(file), "pool").SameAs(PhysicsParams.Pool()),
            "shared/config/physics.json and PhysicsParams.Pool() differ: update both, then make golden");
    }
}
