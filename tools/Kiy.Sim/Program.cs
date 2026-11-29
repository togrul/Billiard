// Kiy.Sim: physics bench and golden-shot writer.
//   dotnet run --project tools/Kiy.Sim                      speed and break statistics
//   dotnet run --project tools/Kiy.Sim -- --golden <file>   REWRITE the golden shots (deliberate rule change only)
using System.Diagnostics;
using Kiy.Core;

const int Quarter = FxTrig.FullTurn / 4;

if (args.Length == 2 && args[0] == "--golden")
{
    var rng = new Random(20261127);
    var lines = new List<string>
    {
        "# Golden break shots. Rewritten only by `make golden` after a deliberate physics change.",
        "# angle power spinX spinY hash",
    };
    for (int i = 0; i < 24; i++)
    {
        var shot = new Shot(Quarter + rng.Next(-60000, 60001), rng.Next(500, 1001), rng.Next(-600, 601), rng.Next(-600, 601));
        lines.Add(Golden.Format(shot, Golden.Run(shot)));
    }
    File.WriteAllLines(args[1], lines);
    Console.WriteLine($"wrote {lines.Count - 2} golden shots to {args[1]}");
    return 0;
}

TableSpec table = TableSpec.Game();
PhysicsParams p = PhysicsParams.Pool();
long steps = 0;
double longest = 0;
var sw = Stopwatch.StartNew();
int runs = 300;
// full breaks from the head spot, then from the kitchen 30 cm towards a side rail (a ball in hand break)
foreach (int side in new[] { 0, 300000 })
{
    var random = new Random(1);
    int pottedTotal = 0, cuePotted = 0, dry = 0;
    for (int i = 0; i < runs; i++)
    {
        var balls = Rack.EightBall(table, p);
        balls[0].Pos = new FxVec2(Fx.FromMicro(side), balls[0].Pos.Y);
        FxVec2 toApex = balls[1].Pos - balls[0].Pos;
        var sim = new ShotSim(table, p, balls);
        sim.Strike(new Shot(FxTrig.Atan2(toApex.Y, toApex.X) + random.Next(-40000, 40001), random.Next(850, 1001), 0, random.Next(-200, 201)));
        int n = sim.RunToRest();
        if (side == 0) { steps += n; longest = Math.Max(longest, n / (double)p.StepsPerSecond); }
        int potted = 0;
        for (int b = 1; b < 16; b++) if (!sim.Balls[b].OnTable) potted++;
        pottedTotal += potted;
        if (potted == 0) dry++;
        if (!sim.Balls[0].OnTable) cuePotted++;
    }
    if (side == 0) sw.Stop();
    Console.WriteLine($"breaks from {(side == 0 ? "the head spot" : "30 cm off centre")}: {runs}, balls potted per break {pottedTotal / (double)runs:0.00}, dry {100.0 * dry / runs:0}%, cue ball scratched {100.0 * cuePotted / runs:0}%");
}
Console.WriteLine($"average shot length: {steps / (double)runs / p.StepsPerSecond:0.0} s, longest {longest:0.0} s");
Console.WriteLine($"server cost: {sw.Elapsed.TotalMilliseconds / runs:0.00} ms per break, {steps / sw.Elapsed.TotalSeconds / 1e6:0.00} M steps/s");
foreach (var (a, b) in new[] { (0, 0), (1, 1), (2, 2), (2, 0), (2, 1) })
{
    int games = 40, winsA = 0, shotSum = 0, foulSum = 0, unfinished = 0;
    for (int g = 0; g < games; g++)
    {
        var r = BotMatch.Play(a, b, (ulong)(1000 + g));
        if (r.winner < 0) unfinished++;
        if (r.winner == 0) winsA++;
        shotSum += r.shots; foulSum += r.fouls;
    }
    Console.WriteLine($"bot L{a} vs L{b}: first player wins {100.0 * winsA / games:0}%, {shotSum / (double)games:0.0} shots per game, {foulSum / (double)games:0.0} fouls, unfinished {unfinished}");
}
return 0;
