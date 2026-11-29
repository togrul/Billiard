// Kiy.Sim: physics bench and golden-shot writer.
//   dotnet run --project tools/Kiy.Sim                      speed and break statistics
//   dotnet run --project tools/Kiy.Sim -- --golden <file>   REWRITE the golden shots (deliberate rule change only)
// Break diagnostics (8-ball, full power):
//   -- --breaks <aimDeg> <spinY> <n> [loose] [9]   break stats for a technique: aim error uniform within +-aimDeg,
//                                                   tip height spinY +-50; "loose" = Rack.Loosen rack; "9" = 9-ball
//   -- --grid [n]                                  scratch % / balls potted / cue ball rest, by mm off square x spinY
//   -- --trace <mmOffSquare> <spinY> <power>       one break: every cue ball event
//   -- --game [n]                                  breaks as the game plays them (player assist, bots), tight vs loose rack
//   -- --impact [nofric]                           cue ball velocity right after the rack impact, by mm off square
//                                                   (compare with tools/hertz_rack.py, a compliant-contact reference)
//   -- --scratch breaks|pots|games|pocket ...      cue-ball scratch rates and where they happen (ScratchLab.cs)
using System.Diagnostics;
using System.Globalization;
using Kiy.Core;

const int Quarter = FxTrig.FullTurn / 4;
var inv = CultureInfo.InvariantCulture;

if (args.Length >= 1 && args[0] == "--scratch") return ScratchLab.Run(args);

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

// aim offset at the head ball (mm, beside its centre) as an angle from the cue ball's spot
int OffsetAngle(Ball[] balls, double mm)
{
    double dist = (balls[1].Pos - balls[0].Pos).Length.ToDouble();
    return (int)(Math.Asin(mm / 1000.0 / dist) / (2 * Math.PI) * FxTrig.FullTurn);
}

// one break statistic: n breaks with aim error uniform within +-aimDeg, from x = side (micrometres)
(double scratch, double potted, double dry) Breaks(double aimDeg, int spin, int n, int side, bool loose, bool nine, int seed = 1)
{
    var random = new Random(seed);
    var rackRng = new Rng((ulong)(seed * 7919 + 1));
    int noiseMax = (int)(aimDeg / 360 * FxTrig.FullTurn);
    int scr = 0, pot = 0, dry = 0;
    for (int i = 0; i < n; i++)
    {
        var balls = nine ? Rack.NineBall(table, p) : Rack.EightBall(table, p);
        if (loose) { if (nine) Rack.LoosenNineBall(balls, table, p, ref rackRng); else Rack.Loosen(balls, table, p, ref rackRng); }
        balls[0].Pos = new FxVec2(Fx.FromMicro(side), balls[0].Pos.Y);
        FxVec2 toApex = balls[1].Pos - balls[0].Pos;
        var sim = new ShotSim(table, p, balls);
        sim.Strike(new Shot(FxTrig.Atan2(toApex.Y, toApex.X) + random.Next(-noiseMax, noiseMax + 1), random.Next(850, 1001), 0, spin + random.Next(-50, 51)));
        sim.RunToRest();
        int k = 0;
        for (int b = 1; b < balls.Length; b++) if (!sim.Balls[b].OnTable) k++;
        pot += k; if (k == 0) dry++;
        if (!sim.Balls[0].OnTable) scr++;
    }
    return (100.0 * scr / n, pot / (double)n, 100.0 * dry / n);
}

// breaks as the game plays them, on the perfect rack or on a seeded loose one (Games.Rack, as the server racks):
// "player": the break assist aims at the head ball's centre (AimAtNearestTarget), power 850..1000, no spin;
// "player 30 cm side": the same from the kitchen 30 cm towards a side rail; "bot Lx": Bot.Choose itself
(double scratch, double potted, double dry) GameBreaks(GameMode mode, bool loose, string who, int n)
{
    TableSpec t = Games.Table(mode);
    PhysicsParams pp = Games.Physics(mode);
    var random = new Random(5);
    var seeds = new Rng(20261129);
    int scr = 0, pot = 0, dry = 0;
    for (int i = 0; i < n; i++)
    {
        Ball[] balls = Games.Rack(mode, t, pp, loose ? Games.NewRackSeed(ref seeds) : 0);
        Rules rules = Games.NewRules(mode);
        Shot shot;
        if (who.StartsWith("bot"))
        {
            var rng = new Rng((ulong)(i + 1));
            BotDecision d = Bot.Choose(t, pp, balls, rules, who[who.Length - 1] - '0', ref rng);
            if (d.PlaceCue) balls[Rack.CueBall].Pos = d.CuePos;
            shot = d.Shot;
        }
        else
        {
            if (who.Contains("side")) balls[0].Pos = new FxVec2(Fx.FromMicro(300000), balls[0].Pos.Y);
            FxVec2 to = balls[1].Pos - balls[0].Pos;
            shot = new Shot(FxTrig.Atan2(to.Y, to.X), random.Next(850, 1001), 0, 0);
        }
        var sim = new ShotSim(t, pp, balls);
        sim.Strike(shot);
        sim.RunToRest();
        int k = 0;
        for (int b = 1; b < balls.Length; b++) if (!sim.Balls[b].OnTable) k++;
        pot += k; if (k == 0) dry++;
        if (!sim.Balls[0].OnTable) scr++;
    }
    return (100.0 * scr / n, pot / (double)n, 100.0 * dry / n);
}

if (args.Length >= 4 && args[0] == "--breaks")
{
    double aim = double.Parse(args[1], inv);
    int spin = int.Parse(args[2]), n = int.Parse(args[3]);
    bool loose = args.Contains("loose"), nine = args.Contains("9");
    foreach (int side in new[] { 0, 300000 })
    {
        var r = Breaks(aim, spin, n, side, loose, nine);
        Console.WriteLine($"{(nine ? "9-ball" : "8-ball")} {(loose ? "loose" : "tight")} rack, aim +-{aim} deg, spinY {spin}, {(side == 0 ? "head spot " : "30 cm side")}, n {n}: scratch {r.scratch:0.0}%, potted {r.potted:0.00}, dry {r.dry:0}%");
    }
    return 0;
}

// --tune <8|9> <gapMicro> <jitterMicro> <aimDeg> <n>: loose-rack breaks with that spacing, a player's aim error
// uniform within +-aimDeg, power 850..1000, tip height +-50, from the head spot and 30 cm to the side; also counts
// the money ball (8 or 9) on the break
if (args.Length >= 6 && args[0] == "--tune")
{
    bool nine = args[1] == "9";
    int gap = int.Parse(args[2]), jit = int.Parse(args[3]), n = int.Parse(args[5]);
    double aim = double.Parse(args[4], inv);
    int noiseMax = (int)(aim / 360 * FxTrig.FullTurn);
    int money = nine ? 9 : 8;
    foreach (int side in new[] { 0, 300000 })
    {
        var random = new Random(3);
        var seeds = new Rng(20261129);
        int scr = 0, pot = 0, dry = 0, mb = 0;
        for (int i = 0; i < n; i++)
        {
            var balls = nine ? Rack.NineBall(table, p) : Rack.EightBall(table, p);
            var rng = new Rng(Games.NewRackSeed(ref seeds));
            Rack.Loosen(balls, table, p, ref rng, gap, jit);
            balls[0].Pos = new FxVec2(Fx.FromMicro(side), balls[0].Pos.Y);
            FxVec2 to = balls[1].Pos - balls[0].Pos;
            var sim = new ShotSim(table, p, balls);
            sim.Strike(new Shot(FxTrig.Atan2(to.Y, to.X) + random.Next(-noiseMax, noiseMax + 1), random.Next(850, 1001), 0, random.Next(-50, 51)));
            sim.RunToRest();
            int k = 0;
            for (int b = 1; b < balls.Length; b++) if (!sim.Balls[b].OnTable) k++;
            pot += k; if (k == 0) dry++;
            if (!sim.Balls[0].OnTable) scr++;
            if (!sim.Balls[money].OnTable) mb++;
        }
        Console.WriteLine($"{(nine ? 9 : 8)}-ball gap {gap} jitter {jit} aim +-{aim} {(side == 0 ? "centre" : "side  ")} n {n}: potted {pot / (double)n:0.00}, dry {100.0 * dry / n:0}%, scratch {100.0 * scr / n:0.0}%, {money} on the break {100.0 * mb / n:0.0}%");
    }
    return 0;
}

if (args.Length >= 1 && args[0] == "--game")
{
    int n = args.Length > 1 ? int.Parse(args[1]) : 1000;
    foreach (GameMode mode in new[] { GameMode.EightBall, GameMode.NineBall })
        foreach (bool loose in new[] { false, true })
            foreach (string who in new[] { "player", "player 30 cm side", "bot L0", "bot L1", "bot L2" })
            {
                var r = GameBreaks(mode, loose, who, n);
                Console.WriteLine($"{(mode == GameMode.NineBall ? "9-ball" : "8-ball")} {(loose ? "loose" : "tight")} rack, {who,-17}, n {n}: scratch {r.scratch:0.0}%, potted {r.potted:0.00}, dry {r.dry:0}%");
            }
    return 0;
}

if (args.Length >= 1 && args[0] == "--grid")
{
    int per = args.Length > 1 ? int.Parse(args[1]) : 150;
    int[] spins = { -400, -200, 0, 100, 200, 300, 400 };
    Console.WriteLine("mm off square / spinY " + string.Join(" ", spins.Select(x => $"{x,15}")));
    foreach (double off in new[] { 0.0, 2, 4, 7, 10, 14 })
    {
        var row = new List<string>();
        foreach (int sy in spins)
        {
            var random = new Random(11);
            int scr = 0; double pot = 0, restY = 0;
            for (int i = 0; i < per; i++)
            {
                var balls = Rack.EightBall(table, p);
                FxVec2 toApex = balls[1].Pos - balls[0].Pos;
                int noise = OffsetAngle(balls, off) * (i % 2 == 0 ? 1 : -1) + random.Next(-1000, 1001);
                var sim = new ShotSim(table, p, balls);
                sim.Strike(new Shot(FxTrig.Atan2(toApex.Y, toApex.X) + noise, random.Next(850, 1001), 0, sy + random.Next(-20, 21)));
                sim.RunToRest();
                if (!sim.Balls[0].OnTable) scr++; else restY += sim.Balls[0].Pos.Y.ToDouble();
                for (int k = 1; k < 16; k++) if (!sim.Balls[k].OnTable) pot++;
            }
            row.Add($"{100.0 * scr / per,3:0}%/{pot / per:0.00}/{restY / Math.Max(1, per - scr),5:0.00}");
        }
        Console.WriteLine($"{off,4} mm: " + string.Join(" ", row));
    }
    Console.WriteLine("cell = scratch % / balls potted / mean rest Y of the cue ball (0 = centre, -0.46 head spot, +0.46 foot spot)");
    return 0;
}

if (args.Length >= 4 && args[0] == "--trace")
{
    double off = double.Parse(args[1], inv);
    int sy = int.Parse(args[2]), power = int.Parse(args[3]);
    var balls = Rack.EightBall(table, p);
    FxVec2 toApex = balls[1].Pos - balls[0].Pos;
    var sim = new ShotSim(table, p, balls);
    sim.Strike(new Shot(FxTrig.Atan2(toApex.Y, toApex.X) + OffsetAngle(balls, off), power, 0, sy));
    double r = p.BallRadius.ToDouble();
    int seen = 0;
    while (sim.Step())
    {
        var b = sim.Balls[0];
        for (; seen < sim.Events.Count; seen++)
        {
            var e = sim.Events[seen];
            bool cue = e.A == 0 || (e.Type == SimEventType.BallBall && e.B == 0);
            if (!cue) continue;
            Console.WriteLine($"t {e.Step / (double)p.StepsPerSecond:0.000}s {e.Type} {e.A}-{e.B} speed {e.Speed.ToDouble():0.00}  cue pos ({b.Pos.X.ToDouble():0.000},{b.Pos.Y.ToDouble():0.000}) vel ({b.Vel.X.ToDouble():0.00},{b.Vel.Y.ToDouble():0.00}) R*w ({b.Wx.ToDouble() * r:0.00},{b.Wy.ToDouble() * r:0.00},{b.Wz.ToDouble() * r:0.00})");
        }
    }
    var c = sim.Balls[0];
    Console.WriteLine($"end: cue ball {(c.OnTable ? "on the table" : "in pocket " + c.Pocket)} at ({c.Pos.X.ToDouble():0.000},{c.Pos.Y.ToDouble():0.000})");
    return 0;
}

if (args.Length >= 1 && args[0] == "--impact")
{
    PhysicsParams pp = PhysicsParams.Pool();
    if (args.Contains("nofric")) pp.BallFriction = Fx.Zero;
    const double v0 = 9.6;
    foreach (double off in new[] { 0.0, 4, 7, 10, 14 })
    {
        var balls = Rack.EightBall(table, pp);
        double r2 = 2 * pp.BallRadius.ToDouble();
        double dy = Math.Sqrt(Math.Pow(r2 + 1e-5, 2) - Math.Pow(off / 1000, 2));
        balls[0].Pos = new FxVec2(Fx.FromMicro((long)(off * 1000)), balls[1].Pos.Y - Fx.FromMicro((long)(dy * 1e6)) - Fx.FromMicro(1000));
        var sim = new ShotSim(table, pp, balls);
        sim.Balls[0].Vel = new FxVec2(Fx.Zero, Fx.FromMicro((long)(v0 * 1e6)));
        for (int s = 0; s < 5; s++) sim.Step(); // 10 ms: the impact is over, the cloth has barely acted
        var b = sim.Balls[0];
        double ke = 0;
        for (int i = 0; i < balls.Length; i++) ke += sim.Balls[i].Vel.LengthSq.ToDouble();
        Console.WriteLine($"offset {off,4} mm: cue ball vx {b.Vel.X.ToDouble():+0.000;-0.000} vy {b.Vel.Y.ToDouble():+0.000;-0.000} (vy/v0 {b.Vel.Y.ToDouble() / v0:+0.000;-0.000}), head ball vy {sim.Balls[1].Vel.Y.ToDouble():+0.00;-0.00}, energy kept {100 * ke / (v0 * v0):0.0}%");
    }
    return 0;
}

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
// the breaks the game plays (the player's break assist, the weakest bot) on the seeded loose rack the server deals
foreach (string who in new[] { "player", "player 30 cm side", "bot L0" })
{
    var r = GameBreaks(GameMode.EightBall, true, who, runs);
    Console.WriteLine($"game breaks, loose rack, {who}: {runs}, balls potted per break {r.potted:0.00}, dry {r.dry:0}%, cue ball scratched {r.scratch:0.0}%");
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
