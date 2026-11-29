using System.Collections.Generic;

namespace Kiy.Core
{
    /// <summary>
    /// "Günün zərbəsi": one puzzle a day, the same for everyone. A few balls lie on the table; one shot has to send the
    /// target ball into the named pocket without the cue ball dropping. The layout comes from the day's number alone
    /// (deterministic, like everything in the core), and it is only offered once the physics itself has found several
    /// shots that solve it: a puzzle that can be played, not guessed. The server checks a player's shot by playing it.
    /// </summary>
    public sealed class DailyShot
    {
        public const int MaxAttempts = 3;
        private const int Degree = FxTrig.FullTurn / 360;

        public readonly int Day;          // days since 1970-01-01 (UTC)
        public readonly int Target;       // the ball to pot
        public readonly int Pocket;       // where (TableSpec: 0-3 corners BL, BR, TL, TR; 4-5 sides L, R)
        public readonly Ball[] Balls;     // the layout (16 slots, those not in it off the table)
        public readonly Shot Solution;    // one shot that works (tests, and a hint some day)
        public readonly int Solutions;    // how many of the searched shots work: how forgiving the puzzle is

        private DailyShot(int day, int target, int pocket, Ball[] balls, Shot solution, int solutions)
        {
            Day = day; Target = target; Pocket = pocket; Balls = balls; Solution = solution; Solutions = solutions;
        }

        /// <summary>The puzzle of a day.</summary>
        public static DailyShot For(int day)
        {
            TableSpec table = TableSpec.Game();
            PhysicsParams p = PhysicsParams.Pool();
            var rng = new Rng(0xD411_5407UL ^ ((ulong)(uint)day * 0x9E3779B97F4A7C15UL));
            for (int tries = 0; tries < 2000; tries++)
            {
                DailyShot d = TryMake(day, table, p, ref rng);
                if (d != null) return d;
            }
            throw new System.InvalidOperationException("no daily shot for day " + day);
        }

        /// <summary>Does this shot solve the puzzle? <paramref name="after"/>: the table once everything stopped.</summary>
        public bool Solves(Shot shot, out Ball[] after)
        {
            after = (Ball[])Balls.Clone();
            var sim = new ShotSim(TableSpec.Game(), PhysicsParams.Pool(), after);
            sim.Strike(shot);
            sim.RunToRest();
            return Success(after);
        }

        public bool Solves(Shot shot) { return Solves(shot, out _); }

        /// <summary>The target is in its pocket and the cue ball is still on the table.</summary>
        public bool Success(Ball[] after)
        {
            return !after[Target].OnTable && after[Target].Pocket == Pocket && after[Rack.CueBall].OnTable;
        }

        // ---------------------------------------------------------------- making one

        private static DailyShot TryMake(int day, TableSpec table, PhysicsParams p, ref Rng rng)
        {
            Fx r = p.BallRadius, diam = r + r;
            int pocket = rng.Range(0, 5);
            int[] numbers = { 1, 2, 3, 4, 5, 6, 7, 9, 10, 11, 12, 13, 14, 15 };
            int target = numbers[rng.Range(0, numbers.Length - 1)];
            FxVec2 pc = table.Pockets[pocket].Center;

            // the target lies in front of its pocket, a little off the straight line into the table
            FxVec2 inward = pocket >= 4 ? new FxVec2(pc.X.Raw > 0 ? -Fx.One : Fx.One, Fx.Zero) : (-pc).Normalized();
            int spread = pocket >= 4 ? 35 : 22;
            int inAngle = FxTrig.Atan2(inward.Y, inward.X) + rng.Range(-spread * 10, spread * 10) * Degree / 10;
            Fx dT = Fx.FromMicro(rng.Range(220000, 820000));
            FxVec2 targetPos = pc + FxTrig.Direction(inAngle) * dT;
            if (!Inside(table, targetPos, diam)) return null;

            FxVec2 toPocket = pc - targetPos;
            FxVec2 line = toPocket.Normalized();
            FxVec2 ghost = targetPos - line * diam;
            // the cue ball: behind the ghost ball, at a cut of up to 32 degrees either way
            int cut = rng.Range(-320, 320) * Degree / 10;
            int aimAngle = FxTrig.Atan2(line.Y, line.X) + cut;
            Fx dC = Fx.FromMicro(rng.Range(260000, 760000));
            FxVec2 cue = ghost - FxTrig.Direction(aimAngle) * dC;
            if (!Inside(table, cue, diam)) return null;

            var balls = new Ball[16];
            for (int i = 0; i < balls.Length; i++) { balls[i].OnTable = false; balls[i].Pocket = -1; }
            balls[Rack.CueBall].OnTable = true; balls[Rack.CueBall].Pos = cue;
            balls[target].OnTable = true; balls[target].Pos = targetPos;

            // two or three other balls, the 8 among them now and then, none in the way of the idea
            int others = rng.Range(2, 3);
            var free = new List<int>();
            for (int n = 1; n < 16; n++) if (n != target) free.Add(n);
            for (int k = 0; k < others; k++)
            {
                int n = free[rng.Range(0, free.Count - 1)];
                free.Remove(n);
                bool placed = false;
                for (int t = 0; t < 40 && !placed; t++)
                {
                    var pos = new FxVec2(Fx.FromMicro(rng.Range(-400000, 400000)), Fx.FromMicro(rng.Range(-860000, 860000)));
                    if (!Inside(table, pos, diam)) continue;
                    bool ok = true;
                    for (int i = 0; i < balls.Length && ok; i++)
                        if (balls[i].OnTable && (balls[i].Pos - pos).LengthSq < (diam * Fx.FromInt(3)) * (diam * Fx.FromInt(3))) ok = false;
                    Fx keep = diam * Fx.FromMicro(1600000);
                    if (ok && (Near(cue, ghost, pos, keep) || Near(targetPos, pc, pos, keep))) ok = false;
                    if (!ok) continue;
                    balls[n].OnTable = true; balls[n].Pos = pos;
                    placed = true;
                }
                if (!placed) return null;
            }

            // the physics decides: shots around the ideal aim at a few strengths; enough of them must work
            int ideal = FxTrig.Atan2((ghost - cue).Y, (ghost - cue).X);
            // first the straight idea at a middle strength: most layouts that fail, fail here, after one play-out
            if (!Pots(table, p, balls, new Shot(ideal, 500, 0, 0), target, pocket)) return null;
            var good = new List<Shot>();
            int[] powers = { 380, 520, 680 };
            foreach (int power in powers)
                for (int off = -6; off <= 6; off++)
                {
                    var shot = new Shot(ideal + off * Degree / 20, power, 0, 0);
                    if (Pots(table, p, balls, shot, target, pocket)) good.Add(shot);
                }
            if (good.Count < 5) return null;
            return new DailyShot(day, target, pocket, balls, good[good.Count / 2], good.Count);
        }

        private static bool Pots(TableSpec table, PhysicsParams p, Ball[] balls, Shot shot, int target, int pocket)
        {
            var copy = (Ball[])balls.Clone();
            var sim = new ShotSim(table, p, copy);
            sim.Strike(shot);
            sim.RunToRest();
            return !copy[target].OnTable && copy[target].Pocket == pocket && copy[Rack.CueBall].OnTable;
        }

        private static bool Inside(TableSpec table, FxVec2 pos, Fx margin)
        {
            return Fx.Abs(pos.X) < table.HalfWidth - margin && Fx.Abs(pos.Y) < table.HalfLength - margin;
        }

        /// <summary>Is point c within <paramref name="dist"/> of the segment a-b?</summary>
        private static bool Near(FxVec2 a, FxVec2 b, FxVec2 c, Fx dist)
        {
            FxVec2 ab = b - a, ac = c - a;
            Fx lenSq = ab.LengthSq;
            Fx t = lenSq.Raw == 0 ? Fx.Zero : FxVec2.Dot(ac, ab) / lenSq;
            if (t.Raw < 0) t = Fx.Zero; else if (t > Fx.One) t = Fx.One;
            return (ac - ab * t).LengthSq < dist * dist;
        }
    }
}
