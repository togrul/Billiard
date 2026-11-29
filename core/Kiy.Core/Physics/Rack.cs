namespace Kiy.Core
{
    public static class Rack
    {
        public const int CueBall = 0;

        // Row by row from the apex. 8 in the middle, one solid and one stripe in the back corners.
        private static readonly int[] EightBallOrder = { 1, 9, 2, 3, 8, 10, 11, 4, 5, 12, 6, 13, 14, 7, 15 };

        private static readonly Fx Sqrt3Half = Fx.FromMicro(866025);
        private static readonly Fx Gap = Fx.FromMicro(20); // balls in a rack never touch perfectly

        // 9-ball diamond, row by row from the apex: the 1 in front, the 9 in the middle
        private static readonly int[][] NineBallRows = { new[] { 1 }, new[] { 2, 3 }, new[] { 4, 9, 5 }, new[] { 6, 7 }, new[] { 8 } };

        /// <summary>16 balls: cue ball on the head spot, triangle with its apex on the foot spot.</summary>
        public static Ball[] EightBall(TableSpec table, PhysicsParams p) { return Triangle(table, p, EightBallOrder); }

        /// <summary>Free pyramid: the striker (0) on the head spot and 1..15 in a triangle, the 1 on the foot spot.</summary>
        public static Ball[] Pyramid(TableSpec table, PhysicsParams p)
        {
            var order = new int[15];
            for (int i = 0; i < 15; i++) order[i] = i + 1;
            return Triangle(table, p, order);
        }

        /// <summary>10 balls: cue ball on the head spot, a diamond of 1..9 with the 1 on the foot spot and the 9 in its middle.</summary>
        public static Ball[] NineBall(TableSpec table, PhysicsParams p)
        {
            var balls = New(10, table);
            Fx quarter = new Fx(table.HalfLength.Raw / 2);
            Fx pitch = p.BallRadius + p.BallRadius + Gap;
            Fx rowStep = pitch * Sqrt3Half;
            for (int row = 0; row < NineBallRows.Length; row++)
            {
                int[] r = NineBallRows[row];
                for (int i = 0; i < r.Length; i++)
                {
                    Fx x = new Fx(pitch.Raw * (2 * i - (r.Length - 1)) / 2);
                    Fx y = quarter + new Fx(rowStep.Raw * row);
                    balls[r[i]].Pos = new FxVec2(x, y);
                }
            }
            return balls;
        }

        /// <summary>
        /// Snooker: the six colours on their spots, the 15 reds in a triangle whose apex (red 1) sits just behind the
        /// pink, and the cue ball in the D between the brown and the yellow.
        /// </summary>
        public static Ball[] Snooker(TableSpec table, PhysicsParams p)
        {
            var balls = New(SnookerRules.BallCount, table);
            for (int c = SnookerRules.Yellow; c <= SnookerRules.Black; c++) balls[c].Pos = SnookerRules.Spot(table, p, c);
            Fx pitch = p.BallRadius + p.BallRadius + Gap;
            Fx rowStep = pitch * Sqrt3Half;
            Fx apex = balls[SnookerRules.Pink].Pos.Y + pitch + Fx.FromMicro(1000);
            int n = 1;
            for (int row = 0; row < 5; row++)
                for (int i = 0; i <= row; i++)
                    balls[n++].Pos = new FxVec2(new Fx(pitch.Raw * (2 * i - row) / 2), apex + new Fx(rowStep.Raw * row));
            balls[CueBall].Pos = new FxVec2(new Fx(SnookerRules.DRadius(table).Raw / 2), SnookerRules.BaulkY(table));
            return balls;
        }

        /// <summary>
        /// A rack as a triangle really leaves it: the object balls (1 and up) are spread so neighbours stand
        /// 0.1 mm apart instead of 0.02 mm, and each ball is moved at random by up to 30 micrometres on each axis
        /// (so no two ever touch: 0.1 mm minus 2 x 30 x sqrt 2 leaves 15 micrometres). A perfect rack breaks
        /// the same way every time, so a square hit always gives the same spread; measured with
        /// tools/Kiy.Sim --loose, this rack with a square break pots as many balls as the perfect rack does with
        /// a sloppy one, and the cue ball scratches about 5-7% of the time instead of 15%.
        /// Pool racks only (triangle and diamond with the apex on the foot spot), not snooker; the 9-ball diamond uses
        /// <see cref="LoosenNineBall"/>.
        /// Deterministic: the same seed gives the same rack on the phone and the server.
        /// </summary>
        public static void Loosen(Ball[] balls, TableSpec table, PhysicsParams p, ref Rng rng)
        {
            Loosen(balls, table, p, ref rng, LooseGapMicro, LooseJitterMicro);
        }

        /// <summary><see cref="Loosen(Ball[], TableSpec, PhysicsParams, ref Rng)"/> with its own spacing: neighbours
        /// <paramref name="gapMicro"/> micrometres apart, each ball moved by up to <paramref name="jitterMicro"/> per axis
        /// (keep gapMicro above 2 x jitterMicro x sqrt 2 so no two balls touch).</summary>
        public static void Loosen(Ball[] balls, TableSpec table, PhysicsParams p, ref Rng rng, int gapMicro, int jitterMicro)
        {
            var foot = new FxVec2(Fx.Zero, new Fx(table.HalfLength.Raw / 2));
            Fx tight = p.BallRadius + p.BallRadius + Gap;
            Fx scale = (p.BallRadius + p.BallRadius + Fx.FromMicro(gapMicro)) / tight;
            for (int i = 1; i < balls.Length; i++)
            {
                if (!balls[i].OnTable) continue;
                FxVec2 d = balls[i].Pos - foot;
                Fx jx = Fx.FromMicro(rng.Range(-jitterMicro, jitterMicro));
                Fx jy = Fx.FromMicro(rng.Range(-jitterMicro, jitterMicro));
                balls[i].Pos = new FxVec2(foot.X + d.X * scale + jx, foot.Y + d.Y * scale + jy);
            }
        }

        /// <summary>
        /// The 9-ball diamond loosened less: neighbours 65 micrometres apart, each ball moved by up to 20. Nine balls
        /// in a diamond take the break more cleanly than fifteen in a triangle (the wing balls run free to the corners),
        /// so the 8-ball spacing potted 1.8 balls per break with a dry break only 14% of the time. Measured with
        /// tools/Kiy.Sim --tune 9 and --game: ~1.1 balls from the head spot (dry ~34%), ~1.4-1.5 from the side
        /// (dry ~20%), cue ball ~3% / ~6%, the 9 on the break ~3-6%; pro events with template racks average 1.0-1.2.
        /// Below ~60 micrometres the break falls off a cliff (0.6-0.8 balls, half the breaks dry).
        /// </summary>
        public static void LoosenNineBall(Ball[] balls, TableSpec table, PhysicsParams p, ref Rng rng)
        {
            Loosen(balls, table, p, ref rng, NineBallLooseGapMicro, NineBallLooseJitterMicro);
        }

        private const int LooseGapMicro = 100;
        private const int LooseJitterMicro = 30;
        private const int NineBallLooseGapMicro = 65;   // 65 > 2 x 20 x sqrt 2 = 57: no two balls touch
        private const int NineBallLooseJitterMicro = 20;

        private static Ball[] Triangle(TableSpec table, PhysicsParams p, int[] order)
        {
            var balls = New(16, table);
            Fx quarter = new Fx(table.HalfLength.Raw / 2);
            Fx pitch = p.BallRadius + p.BallRadius + Gap;
            Fx rowStep = pitch * Sqrt3Half;
            int n = 0;
            for (int row = 0; row < 5; row++)
            {
                for (int i = 0; i <= row; i++)
                {
                    Fx x = new Fx(pitch.Raw * (2 * i - row) / 2);
                    Fx y = quarter + new Fx(rowStep.Raw * row);
                    balls[order[n++]].Pos = new FxVec2(x, y);
                }
            }
            return balls;
        }

        private static Ball[] New(int n, TableSpec table)
        {
            var balls = new Ball[n];
            for (int i = 0; i < n; i++) { balls[i].OnTable = true; balls[i].Pocket = -1; }
            balls[CueBall].Pos = new FxVec2(Fx.Zero, -new Fx(table.HalfLength.Raw / 2));
            return balls;
        }
    }
}
