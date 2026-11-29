// Cue-ball scratch diagnostics (tools/Kiy.Sim --scratch ...). Measures how often the cue ball drops on the break and
// on ordinary pots, where it drops and what it did first, so a physics change can be judged against real play.
//   --scratch breaks [n] [aimDeg] [key=value...]   8- and 9-ball breaks on the seeded loose rack, head spot and 30 cm side
//   --scratch pots [n] [aimDeg] [key=value...]     ordinary pot attempts on a mid-game table (cue ball + target + 6 others)
//   --scratch games [n]                              bot-vs-bot 8-ball games: how often the cue ball drops after the break
//   --scratch pocket [key=value...]                  effective target size of a corner and a side pocket, slow and firm
// key=value overrides a physics constant for the run (SI units): e (ball restitution), mub (ball-ball friction),
// cr (cushion restitution), muc (cushion friction), mus (slide), mur (roll), fall (pocket fall time), back (pocket back
// wall restitution), sideback / cornerback (back wall: ball centre distance from the pocket centre, 0 = none). fall (pocket fall time), back (pocket back
// wall restitution), sideback / cornerback (back wall: ball centre distance from the pocket centre, 0 = none).
using System.Globalization;
using Kiy.Core;

static class ScratchLab
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static int BreakSpin;   // tip height on the break (spin=...), +-50 scatter around it

    public static int Run(string[] args)
    {
        string what = args.Length > 1 ? args[1] : "breaks";
        int n = args.Length > 2 && int.TryParse(args[2], out int nn) ? nn : 2000;
        double aim = args.Length > 3 && double.TryParse(args[3], NumberStyles.Float, Inv, out double a) ? a : 0.5;
        var mods = args.Where(x => x.Contains('=') && !x.StartsWith("spin=")).ToArray();
        string sp = args.FirstOrDefault(x => x.StartsWith("spin="));
        if (sp != null) BreakSpin = int.Parse(sp.Substring(5), Inv);
        if (what == "pots") Pots(n, aim, mods);
        else if (what == "pocket") PocketSize(mods);
        else if (what == "games") BotGames(n, mods);
        else Breaks(n, aim, mods);
        return 0;
    }

    static PhysicsParams Apply(PhysicsParams p, string[] mods)
    {
        foreach (string m in mods)
        {
            string[] kv = m.Split('=');
            Fx v = Fx.FromMicro((long)Math.Round(double.Parse(kv[1], Inv) * 1e6));
            switch (kv[0])
            {
                case "e": p.BallRestitution = v; break;
                case "mub": p.BallFriction = v; break;
                case "cr": p.CushionRestitution = v; break;
                case "muc": p.CushionFriction = v; break;
                case "mus": p.SlideFriction = v; break;
                case "mur": p.RollFriction = v; break;
                case "fall": p.PocketFallTime = v; break;
                case "back": p.PocketBackRestitution = v; break;
                case "sideback": p.SidePocketBack = v; break;
                case "cornerback": p.CornerPocketBack = v; break;
                default: throw new ArgumentException("unknown key " + kv[0]);
            }
        }
        return p;
    }

    static string Where(int pocket, FxVec2 from)
    {
        if (pocket >= 4) return "side";
        // corners 0,1 are at -Y (the breaker's end), 2,3 at +Y (the rack's end)
        return pocket < 2 ? "head corner" : "foot corner";
    }

    static void Breaks(int n, double aimDeg, string[] mods)
    {
        foreach (GameMode mode in new[] { GameMode.EightBall, GameMode.NineBall })
            foreach (int side in new[] { 0, 300000 })
            {
                TableSpec t = Games.Table(mode);
                PhysicsParams p = Apply(Games.Physics(mode), mods);
                var random = new Random(3);
                var seeds = new Rng(20261129);
                int noiseMax = (int)(aimDeg / 360 * FxTrig.FullTurn);
                int scr = 0, pot = 0, dry = 0;
                var byPocket = new Dictionary<string, int>();
                var byContacts = new int[4];
                double rebound = 0;
                for (int i = 0; i < n; i++)
                {
                    Ball[] balls = Games.Rack(mode, t, p, Games.NewRackSeed(ref seeds));
                    balls[0].Pos = new FxVec2(Fx.FromMicro(side), balls[0].Pos.Y);
                    FxVec2 to = balls[1].Pos - balls[0].Pos;
                    var sim = new ShotSim(t, p, balls);
                    sim.Strike(new Shot(FxTrig.Atan2(to.Y, to.X) + random.Next(-noiseMax, noiseMax + 1), random.Next(850, 1001), 0, BreakSpin + random.Next(-50, 51)));
                    // the cue ball's speed 20 ms after it first meets the rack
                    int firstHit = -1;
                    while (sim.Step())
                    {
                        if (firstHit < 0)
                            foreach (var e in sim.Events)
                                if (e.Type == SimEventType.BallBall && (e.A == 0 || e.B == 0)) { firstHit = sim.StepCount; break; }
                        if (firstHit >= 0 && sim.StepCount == firstHit + 10) rebound += sim.Balls[0].Vel.Length.ToDouble();
                        if (sim.StepCount > ShotSim.MaxSeconds * p.StepsPerSecond) break;
                    }
                    int k = 0;
                    for (int b = 1; b < balls.Length; b++) if (!sim.Balls[b].OnTable) k++;
                    pot += k; if (k == 0) dry++;
                    if (!sim.Balls[0].OnTable)
                    {
                        scr++;
                        string w = Where(sim.Balls[0].Pocket, balls[0].Pos);
                        byPocket[w] = byPocket.GetValueOrDefault(w) + 1;
                        // object balls the cue ball touched after the first rack contact, before it dropped
                        var touched = new HashSet<int>();
                        bool first = true;
                        foreach (var e in sim.Events)
                        {
                            if (e.Type != SimEventType.BallBall || (e.A != 0 && e.B != 0)) continue;
                            if (first) { first = false; continue; }
                            touched.Add(e.A == 0 ? e.B : e.A);
                        }
                        byContacts[Math.Min(3, touched.Count)]++;
                    }
                }
                string pockets = string.Join(", ", byPocket.OrderBy(x => x.Key).Select(x => $"{x.Key} {100.0 * x.Value / n:0.0}%"));
                Console.WriteLine($"{(mode == GameMode.NineBall ? "9" : "8")}-ball {(side == 0 ? "centre" : "side  ")} aim +-{aimDeg} n {n}: scratch {100.0 * scr / n:0.0}% ({pockets}), " +
                    $"potted {pot / (double)n:0.00}, dry {100.0 * dry / n:0}%, cue ball speed 20 ms after the rack {rebound / n:0.00} m/s, " +
                    $"scratches after touching 0/1/2/3+ more balls {byContacts[0]}/{byContacts[1]}/{byContacts[2]}/{byContacts[3]}");
            }
    }

    // An ordinary pot: a target ball somewhere on the table, a pocket it can go in, the cue ball behind it at a random
    // cut (0..60 degrees) and distance (0.25..1.0 m), six more balls scattered around; the player aims at the ghost
    // ball with the given error, power 15..45% (1.6..4.7 m/s: slow to firm; Alciatore's medium is ~3 m/s), tip height -0.4..+0.4.
    static void Pots(int n, double aimDeg, string[] mods)
    {
        TableSpec t = Games.Table(GameMode.EightBall);
        PhysicsParams p = Apply(Games.Physics(GameMode.EightBall), mods);
        double R = p.BallRadius.ToDouble(), hx = t.HalfWidth.ToDouble(), hy = t.HalfLength.ToDouble();
        var random = new Random(9);
        int noiseMax = (int)(aimDeg / 360 * FxTrig.FullTurn);
        int shots = 0, potted = 0, scr = 0, scrOnPot = 0;
        var byPocket = new Dictionary<string, int>();
        int[] byCut = new int[3], cutShots = new int[3];
        while (shots < n)
        {
            var balls = new Ball[8];
            for (int i = 0; i < balls.Length; i++) { balls[i].OnTable = true; balls[i].Pocket = -1; }
            double tx = (random.NextDouble() * 2 - 1) * (hx - 3 * R), ty = (random.NextDouble() * 2 - 1) * (hy - 3 * R);
            int pk = random.Next(6);
            double px = t.Pockets[pk].Center.X.ToDouble(), py = t.Pockets[pk].Center.Y.ToDouble();
            double lx = px - tx, ly = py - ty, ll = Math.Sqrt(lx * lx + ly * ly);
            lx /= ll; ly /= ll;
            // side pockets only take balls coming in at under ~60 degrees from square
            if (pk >= 4 && Math.Abs(lx) < 0.5) continue;
            double gx = tx - lx * 2 * R, gy = ty - ly * 2 * R;
            double cutDeg = random.NextDouble() * 60, cut = cutDeg * Math.PI / 180 * (random.Next(2) == 0 ? 1 : -1);
            double dist = 0.25 + random.NextDouble() * 0.75;
            double ax = lx * Math.Cos(cut) - ly * Math.Sin(cut), ay = lx * Math.Sin(cut) + ly * Math.Cos(cut);
            double cx = gx - ax * dist, cy = gy - ay * dist;
            if (Math.Abs(cx) > hx - 1.5 * R || Math.Abs(cy) > hy - 1.5 * R) continue;
            balls[0].Pos = new FxVec2(Fx.FromMicro((long)(cx * 1e6)), Fx.FromMicro((long)(cy * 1e6)));
            balls[1].Pos = new FxVec2(Fx.FromMicro((long)(tx * 1e6)), Fx.FromMicro((long)(ty * 1e6)));
            bool ok = true;
            for (int i = 2; i < balls.Length && ok; i++)
            {
                int guard = 0;
                while (true)
                {
                    double x = (random.NextDouble() * 2 - 1) * (hx - 1.5 * R), y = (random.NextDouble() * 2 - 1) * (hy - 1.5 * R);
                    var pos = new FxVec2(Fx.FromMicro((long)(x * 1e6)), Fx.FromMicro((long)(y * 1e6)));
                    bool clear = true;
                    for (int j = 0; j < i && clear; j++) if ((balls[j].Pos - pos).Length.ToDouble() < 2.2 * R) clear = false;
                    // keep the cue ball's path and the target's path to the pocket open, like a shot someone chooses
                    if (clear && (Seg(x, y, cx, cy, gx, gy) < 2.2 * R || Seg(x, y, tx, ty, px, py) < 2.2 * R)) clear = false;
                    if (clear) { balls[i].Pos = pos; break; }
                    if (++guard > 200) { ok = false; break; }
                }
            }
            if (!ok) continue;
            int angle = FxTrig.Atan2(Fx.FromMicro((long)(ay * 1e6)), Fx.FromMicro((long)(ax * 1e6)));
            var sim = new ShotSim(t, p, balls);
            sim.Strike(new Shot(angle + random.Next(-noiseMax, noiseMax + 1), random.Next(150, 451), 0, random.Next(-400, 401)));
            sim.RunToRest();
            shots++;
            int band = cutDeg < 20 ? 0 : (cutDeg < 40 ? 1 : 2);
            cutShots[band]++;
            bool made = !sim.Balls[1].OnTable;
            if (made) potted++;
            if (!sim.Balls[0].OnTable)
            {
                scr++; byCut[band]++;
                if (made) scrOnPot++;
                string w = sim.Balls[0].Pocket >= 4 ? "side" : "corner";
                byPocket[w] = byPocket.GetValueOrDefault(w) + 1;
            }
        }
        string pockets = string.Join(", ", byPocket.OrderBy(x => x.Key).Select(x => $"{x.Key} {100.0 * x.Value / n:0.0}%"));
        Console.WriteLine($"pots aim +-{aimDeg} n {n}: target potted {100.0 * potted / n:0}%, cue ball scratched {100.0 * scr / n:0.0}% of shots ({pockets}), " +
            $"{100.0 * scrOnPot / Math.Max(1, potted):0.0}% of made pots; by cut 0-20/20-40/40-60 deg: " +
            $"{100.0 * byCut[0] / cutShots[0]:0.0}% / {100.0 * byCut[1] / cutShots[1]:0.0}% / {100.0 * byCut[2] / cutShots[2]:0.0}%");
    }

    // A ball rolling at the pocket from 0.5 m away along a line at `entry` degrees to the pocket's own axis, moved
    // sideways 0.5 mm at a time: the width of the band of lines that drop is the pocket's effective target size
    // (Alciatore TP 3.5/3.6: a 4.5 in corner pocket takes ~3 in for a slow straight-in ball, less when faster or at an angle).
    static void PocketSize(string[] mods)
    {
        TableSpec t = Games.Table(GameMode.EightBall);
        PhysicsParams p = Apply(Games.Physics(GameMode.EightBall), mods);
        double R = p.BallRadius.ToDouble(), hx = t.HalfWidth.ToDouble(), hy = t.HalfLength.ToDouble();
        foreach (bool corner in new[] { true, false })
            foreach (double entry in corner ? new[] { 0.0, 20, 35 } : new[] { 0.0, 20, 40, 55 })
                foreach (double speed in new[] { 0.6, 1.5, 3.0 })
                {
                    // the mouth's centre and the pocket axis (into the pocket)
                    double mx = corner ? hx - 0.041 : hx, my = corner ? hy - 0.041 : 0;
                    double axd = corner ? 45 : 0;
                    double dir = (axd + entry) * Math.PI / 180;   // direction of travel: 0 = +X
                    double dx = Math.Cos(dir), dy = Math.Sin(dir);
                    int made = 0;
                    for (double off = -0.08; off <= 0.08; off += 0.0005)
                    {
                        double sx = mx - dx * 0.5 - dy * off, sy = my - dy * 0.5 + dx * off;
                        if (Math.Abs(sx) > hx - R || Math.Abs(sy) > hy - R) continue;
                        var balls = new Ball[1];
                        balls[0].OnTable = true; balls[0].Pocket = -1;
                        balls[0].Pos = new FxVec2(Fx.FromMicro((long)(sx * 1e6)), Fx.FromMicro((long)(sy * 1e6)));
                        // rolling at `speed` when it is still 0.5 m out (it slows a little on the way)
                        balls[0].Vel = new FxVec2(Fx.FromMicro((long)(dx * speed * 1e6)), Fx.FromMicro((long)(dy * speed * 1e6)));
                        balls[0].Wx = -(balls[0].Vel.Y / p.BallRadius); balls[0].Wy = balls[0].Vel.X / p.BallRadius;
                        var sim = new ShotSim(t, p, balls);
                        // only a drop on this visit counts: a ball the jaws throw back out that later rolls in from
                        // somewhere else is a miss (it used to count, which made fast balls look easier to pocket)
                        bool near = false;
                        while (sim.Step())
                        {
                            double bx = sim.Balls[0].Pos.X.ToDouble() - mx, by = sim.Balls[0].Pos.Y.ToDouble() - my;
                            double dist = Math.Sqrt(bx * bx + by * by);
                            if (dist < 0.1) near = true;
                            else if (near && dist > 0.15 && Math.Abs(sim.Balls[0].Pos.X.ToDouble()) < hx && Math.Abs(sim.Balls[0].Pos.Y.ToDouble()) < hy) break;
                        }
                        if (!sim.Balls[0].OnTable) made++;
                    }
                    Console.WriteLine($"{(corner ? "corner" : "side  ")} entry {entry,2} deg speed {speed:0.0} m/s: effective size {made * 0.5:0} mm ({made * 0.5 / 25.4:0.00} in)");
                }
        Console.WriteLine($"mouth: corner {Math.Sqrt(2) * 82:0} mm, side 124 mm; ball {2 * R * 1000:0.0} mm");
    }

    // whole 8-ball games between two bots of one level: cue-ball scratches per shot after the break
    static void BotGames(int games, string[] mods)
    {
        for (int level = 0; level < 3; level++)
        {
            TableSpec t = Games.Table(GameMode.EightBall);
            PhysicsParams p = Apply(Games.Physics(GameMode.EightBall), mods);
            int shots = 0, scr = 0, pots = 0;
            for (int g = 0; g < games; g++)
            {
                var rng = new Rng((ulong)(7000 + g));
                Ball[] balls = Games.Rack(GameMode.EightBall, t, p, Games.NewRackSeed(ref rng));
                Rules rules = Games.NewRules(GameMode.EightBall);
                for (int k = 0; k < 300 && rules.Winner < 0; k++)
                {
                    bool brk = rules.BreakShot;
                    BotDecision d = Bot.Choose(t, p, balls, rules, level, ref rng);
                    if (d.PlaceCue) balls[Rack.CueBall].Pos = d.CuePos;
                    int before = 0;
                    for (int b = 1; b < balls.Length; b++) if (balls[b].OnTable) before++;
                    var sim = new ShotSim(t, p, balls);
                    sim.Strike(d.Shot);
                    sim.RunToRest();
                    if (!brk)
                    {
                        shots++;
                        if (!sim.Balls[0].OnTable) scr++;
                        int after = 0;
                        for (int b = 1; b < balls.Length; b++) if (balls[b].OnTable) after++;
                        if (after < before) pots++;
                    }
                    rules.Resolve(t, p, balls, sim.Events, d.Shot);
                }
            }
            Console.WriteLine($"bot L{level} vs L{level}, {games} games: {shots} shots after the break, a ball potted on {100.0 * pots / shots:0}%, cue ball scratched on {100.0 * scr / shots:0.0}%");
        }
    }

    static double Seg(double x, double y, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay, l = dx * dx + dy * dy;
        double s = l <= 0 ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / l, 0, 1);
        double ex = ax + s * dx - x, ey = ay + s * dy - y;
        return Math.Sqrt(ex * ex + ey * ey);
    }
}
