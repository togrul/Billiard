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
var random = new Random(1);
int runs = 300, pottedTotal = 0, cuePotted = 0;
long steps = 0;
double longest = 0;
var sw = Stopwatch.StartNew();
for (int i = 0; i < runs; i++)
{
    var sim = new ShotSim(table, p, Rack.EightBall(table, p));
    sim.Strike(new Shot(Quarter + random.Next(-40000, 40001), random.Next(850, 1001), 0, random.Next(-200, 201)));
    int n = sim.RunToRest();
    steps += n;
    longest = Math.Max(longest, n / (double)p.StepsPerSecond);
    for (int b = 1; b < 16; b++) if (!sim.Balls[b].OnTable) pottedTotal++;
    if (!sim.Balls[0].OnTable) cuePotted++;
}
sw.Stop();
Console.WriteLine($"breaks: {runs}");
Console.WriteLine($"average shot length: {steps / (double)runs / p.StepsPerSecond:0.0} s, longest {longest:0.0} s");
Console.WriteLine($"balls potted per break: {pottedTotal / (double)runs:0.00}, cue ball scratched: {100.0 * cuePotted / runs:0}%");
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
