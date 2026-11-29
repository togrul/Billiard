using System.Collections.Generic;

namespace Kiy.Core
{
    public struct BotDecision
    {
        public Shot Shot;
        public bool PlaceCue;     // with ball in hand: put the cue ball at CuePos first
        public FxVec2 CuePos;
    }

    /// <summary>
    /// Computer opponent. It looks for a ball that can be cut into a pocket along a clear path
    /// (ghost-ball aiming), better levels try their best ideas in a private simulation first,
    /// and every level adds an aiming error so it misses like a person of that strength.
    /// Level 0 easy, 1 medium, 2 hard.
    /// </summary>
    public static class Bot
    {
        private const int Degree = FxTrig.FullTurn / 360;
        private static readonly int[] AimError = { Degree * 11 / 10, Degree * 4 / 10, Degree / 9 };
        private static readonly int[] Verified = { 0, 5, 12 };

        private struct Candidate { public int Striker, Target, Pocket, Angle, Power; public Fx Score; public FxVec2 Cue; public bool Place; }

        public static BotDecision Choose(TableSpec table, PhysicsParams p, Ball[] balls, Rules rules, int level, ref Rng rng)
        {
            return Choose(table, p, balls, rules, BotStyle.ForLevel(level), ref rng);
        }

        /// <summary>The aiming error, simulated tries, break and safety of one of the three levels (see <see cref="BotStyle"/>).</summary>
        internal static BotStyle LevelStyle(int level)
        {
            level = level < 0 ? 0 : (level > 2 ? 2 : level);
            return new BotStyle { AimError = AimError[level], Verified = Verified[level], BreakPower = 900, BreakSpread = 100, Safety = 0, SafetyPower = 420 };
        }

        /// <summary>A move by a bot of this style. The level styles play exactly as the levels always did.</summary>
        public static BotDecision Choose(TableSpec table, PhysicsParams p, Ball[] balls, Rules rules, BotStyle style, ref Rng rng)
        {
            var decision = new BotDecision();
            int noise = rng.Range(-style.AimError, style.AimError);

            if (rules.BreakShot && rules.Mode == GameMode.Snooker)
            {
                // the snooker break: a thin contact on the side of the pack, to bring the cue ball back to baulk
                FxVec2 apex = balls[1].Pos + new FxVec2(p.BallRadius * Fx.FromMicro(1700000), p.BallRadius * Fx.FromMicro(2600000));
                FxVec2 to = apex - balls[Rack.CueBall].Pos;
                decision.Shot = new Shot(FxTrig.Atan2(to.Y, to.X) + noise / 6, 640 + rng.Range(0, 60), 0, 0);
                return decision;
            }
            if (rules.BreakShot)
            {
                FxVec2 toRack = balls[1].Pos - balls[Rack.CueBall].Pos;
                decision.Shot = new Shot(FxTrig.Atan2(toRack.Y, toRack.X) + noise / 4, Clamp(style.BreakPower + rng.Range(0, style.BreakSpread)), 0, 0);
                return decision;
            }

            var list = new List<Candidate>();
            // the balls the cue may strike: the cue ball, or in free pyramid any ball on the table
            for (int s = 0; s < balls.Length; s++)
                if (rules.CanStrike(balls, s)) Collect(table, p, balls, rules, s, balls[s].Pos, false, list);
            if (rules.BallInHand)
            {
                // try standing straight behind each ball, on its line to each pocket
                Fx back = p.BallRadius * Fx.FromInt(2) + Fx.FromMicro(260000);
                for (int t = 1; t < balls.Length; t++)
                {
                    if (!rules.IsLegalTarget(balls, t)) continue;
                    for (int k = 0; k < table.Pockets.Length; k++)
                    {
                        FxVec2 line = (table.Pockets[k].Center - balls[t].Pos).Normalized();
                        FxVec2 spot = balls[t].Pos - line * back;
                        if (rules.CanPlace(table, p, balls, spot)) Collect(table, p, balls, rules, Rack.CueBall, spot, true, list);
                    }
                }
            }
            FxVec2[] hand = rules.BallInHand ? rules.HandSpots(table, p) : null;
            if (hand != null)
                foreach (FxVec2 spot in hand)
                    if (rules.CanPlace(table, p, balls, spot)) Collect(table, p, balls, rules, Rack.CueBall, spot, true, list);
            list.Sort((a, b) => b.Score.CompareTo(a.Score));

            Candidate pick = default(Candidate);
            bool found = false;
            int tries = style.Verified < list.Count ? style.Verified : list.Count;
            for (int i = 0; i < tries && !found; i++)
                if (Pots(table, p, balls, list[i])) { pick = list[i]; found = true; }
            // no tried idea works: a careful player plays safe instead of hoping (only styles with a safety
            // habit draw a number here, so the levels use the generator as they always did)
            bool safe = !found && list.Count > 0 && style.Safety > 0 && rng.Range(0, 99) < style.Safety;
            if (!found && list.Count > 0 && !safe) { pick = list[0]; found = true; }

            if (!found)
            {
                // nothing to pot: just reach the nearest legal ball
                int nearest = -1, from = -1;
                Fx bestD = Fx.FromInt(1000);
                for (int s = 0; s < balls.Length; s++)
                {
                    if (!rules.CanStrike(balls, s)) continue;
                    for (int t = 1; t < balls.Length; t++)
                    {
                        if (t == s || !rules.IsLegalTarget(balls, t)) continue;
                        Fx d = (balls[t].Pos - balls[s].Pos).LengthSq;
                        if (d < bestD) { bestD = d; nearest = t; from = s; }
                    }
                }
                if (from < 0) from = Rack.CueBall;
                FxVec2 to = nearest >= 0 ? balls[nearest].Pos - balls[from].Pos : new FxVec2(Fx.Zero, Fx.One);
                // 8-ball on the 8: even a safety needs a called pocket; call the one nearest the ball reached
                int safetyCall = 0;
                if (rules.NeedsCall(balls) && nearest >= 0)
                {
                    Fx bestP = Fx.FromInt(1000);
                    for (int k = 0; k < table.Pockets.Length; k++)
                    {
                        Fx dk = (table.Pockets[k].Center - balls[nearest].Pos).LengthSq;
                        if (dk < bestP) { bestP = dk; safetyCall = k + 1; }
                    }
                }
                decision.Shot = new Shot(FxTrig.Atan2(to.Y, to.X) + noise, safe ? Clamp(style.SafetyPower) : 420, 0, 0, from, safetyCall);
                return decision;
            }

            decision.PlaceCue = pick.Place;
            decision.CuePos = pick.Cue;
            // 8-ball on the 8: call the pocket the plan aims at
            int call = rules.NeedsCall(balls) ? pick.Pocket + 1 : 0;
            decision.Shot = new Shot(pick.Angle + noise, pick.Power, 0, 0, pick.Striker, call);
            return decision;
        }

        private static int Clamp(int power) { return power < 1 ? 1 : (power > 1000 ? 1000 : power); }

        private static void Collect(TableSpec table, PhysicsParams p, Ball[] balls, Rules rules, int striker, FxVec2 cue, bool place, List<Candidate> list)
        {
            Fx two = Fx.FromInt(2), diam = p.BallRadius * two, minCut = Fx.FromMicro(300000);
            for (int t = 0; t < balls.Length; t++)
            {
                if (t == striker || !rules.IsLegalTarget(balls, t)) continue;
                for (int k = 0; k < table.Pockets.Length; k++)
                {
                    FxVec2 toPocket = table.Pockets[k].Center - balls[t].Pos;
                    Fx d2 = toPocket.Length;
                    FxVec2 line = new FxVec2(toPocket.X / d2, toPocket.Y / d2);
                    FxVec2 ghost = balls[t].Pos - line * diam;
                    FxVec2 toGhost = ghost - cue;
                    Fx d1 = toGhost.Length;
                    if (d1 < Fx.FromMicro(2000)) continue;
                    FxVec2 aim = new FxVec2(toGhost.X / d1, toGhost.Y / d1);
                    Fx cut = FxVec2.Dot(aim, line);
                    if (cut < minCut) continue;
                    if (!Clear(balls, cue, ghost, diam, striker, t) || !Clear(balls, balls[t].Pos, table.Pockets[k].Center, diam, t, striker)) continue;

                    Fx travel = d1 + d2;
                    int power = 230 + (int)((travel * Fx.FromInt(260) / cut).Raw >> Fx.FracBits);
                    list.Add(new Candidate
                    {
                        Striker = striker, Target = t, Pocket = k, Angle = FxTrig.Atan2(aim.Y, aim.X), Power = power > 780 ? 780 : power,
                        Score = cut * cut / (Fx.One + travel), Cue = cue, Place = place,
                    });
                }
            }
        }

        /// <summary>No other ball closer than one diameter to the segment a-b.</summary>
        private static bool Clear(Ball[] balls, FxVec2 a, FxVec2 b, Fx diam, int ignoreA, int ignoreB)
        {
            FxVec2 ab = b - a;
            Fx lenSq = ab.LengthSq;
            if (lenSq.Raw == 0) return true;
            Fx limit = diam * diam;
            for (int i = 0; i < balls.Length; i++)
            {
                if (i == ignoreA || i == ignoreB || !balls[i].OnTable) continue;
                FxVec2 ap = balls[i].Pos - a;
                Fx t = FxVec2.Dot(ap, ab) / lenSq;
                if (t.Raw < 0) t = Fx.Zero; else if (t > Fx.One) t = Fx.One;
                if ((ap - ab * t).LengthSq < limit) return false;
            }
            return true;
        }

        /// <summary>Plays the idea on a copy of the table: does the ball drop without a foul?</summary>
        private static bool Pots(TableSpec table, PhysicsParams p, Ball[] balls, Candidate c)
        {
            var copy = (Ball[])balls.Clone();
            if (c.Place) copy[Rack.CueBall].Pos = c.Cue;
            var sim = new ShotSim(table, p, copy);
            sim.Strike(new Shot(c.Angle, c.Power, 0, 0, c.Striker));
            sim.RunToRest();
            // the struck ball may drop too only in pyramid (a point there); elsewhere that is a scratch
            bool strikerMayDrop = c.Striker != Rack.CueBall;
            if ((!strikerMayDrop && !copy[c.Striker].OnTable) || copy[c.Target].OnTable || copy[c.Target].Pocket != c.Pocket) return false;
            for (int i = 0; i < sim.Events.Count; i++)
            {
                SimEvent e = sim.Events[i];
                if (e.Type == SimEventType.BallBall && (e.A == c.Striker || e.B == c.Striker))
                    return (e.A == c.Striker ? e.B : e.A) == c.Target;
            }
            return false;
        }
    }
}
