using System.Collections.Generic;

namespace Kiy.Core
{
    public enum BallGroup { None, Solids, Stripes }

    public enum Foul
    {
        None,
        Scratch,     // cue ball potted
        NoHit,       // cue ball touched nothing
        WrongBall,   // first ball touched was not one of the shooter's
        NoRail,      // nothing potted and no ball reached a cushion after contact
        TimeOut,     // the shot clock ran out
        WrongPot,    // snooker: a ball that was not on dropped
        BadBreak,    // 8-ball: the break potted nothing and fewer than four object balls reached a cushion
        WrongPocket, // 8-ball: the 8 dropped, but not in the called pocket (the game is lost)
    }

    /// <summary>
    /// 8-ball as played in the game: the break is played with the cue ball anywhere behind the head
    /// string and must pot a ball or drive at least four object balls to a cushion (otherwise the
    /// opponent gets ball in hand); the table is open after the break; the first legally potted
    /// ball decides the groups; a foul gives the opponent ball in hand; the 8 must be called: potting
    /// it in the called pocket wins once your group is cleared, anything else loses (on the break it
    /// is put back on its spot).
    /// The server owns one of these per match; clients mirror it only to show the state.
    /// </summary>
    public sealed class EightBallRules : Rules
    {
        public const int EightBall = 8;

        public override GameMode Mode { get { return GameMode.EightBall; } }

        /// <summary>Balls that must reach a cushion on a break that pots nothing.</summary>
        public const int BreakRailBalls = 4;

        public EightBallRules() { BallInHand = true; }   // the break: the cue ball anywhere behind the head string

        public override bool CanPlace(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos)
        {
            return BreakShot ? InKitchen(table, p, balls, pos) : CanPlaceCue(table, p, balls, pos);
        }

        public override FxVec2[] HandSpots(TableSpec table, PhysicsParams p) { return BreakShot ? KitchenSpots(table) : null; }

        /// <summary>The shooter's group is cleared: the next shot is at the 8 and needs a called pocket.</summary>
        public override bool NeedsCall(Ball[] balls)
        {
            if (BreakShot || Winner >= 0) return false;
            BallGroup g = Groups[Turn];
            return g != BallGroup.None && Remaining(balls, g) == 0 && balls[EightBall].OnTable;
        }

        public static BallGroup GroupOf(int ball)
        {
            if (ball <= 0 || ball == EightBall) return BallGroup.None;
            return ball < EightBall ? BallGroup.Solids : BallGroup.Stripes;
        }

        public static int Remaining(Ball[] balls, BallGroup group)
        {
            int n = 0;
            for (int i = 1; i < balls.Length; i++) if (balls[i].OnTable && GroupOf(i) == group) n++;
            return n;
        }

        /// <summary>May the player to shoot hit this ball first?</summary>
        public override bool IsLegalTarget(Ball[] balls, int ball)
        {
            if (ball <= 0 || !balls[ball].OnTable) return false;
            if (BreakShot) return true;
            BallGroup g = Groups[Turn];
            if (g == BallGroup.None) return ball != EightBall;
            if (Remaining(balls, g) == 0) return ball == EightBall;
            return GroupOf(ball) == g;
        }

        /// <summary>Applies the result of a finished stroke. <paramref name="events"/> are that stroke's events only.</summary>
        public override void Resolve(TableSpec table, PhysicsParams p, Ball[] balls, IList<SimEvent> events, int striker = 0)
        {
            if (Winner >= 0) return;
            int first = -1, pottedOwnOrAny = 0, firstPotted = -1;
            bool railAfter = false, cuePotted = false, eightPotted = false;
            int eightPocket = -1;
            int shooter = Turn;
            BallGroup g = Groups[shooter];
            int pottedInGroup = 0;

            for (int i = 0; i < events.Count; i++)
            {
                SimEvent e = events[i];
                if (e.Type == SimEventType.BallBall)
                {
                    if (first < 0 && (e.A == Rack.CueBall || e.B == Rack.CueBall)) first = e.A == Rack.CueBall ? e.B : e.A;
                }
                else if (e.Type == SimEventType.Cushion) { if (first >= 0) railAfter = true; }
                else if (e.A == Rack.CueBall) cuePotted = true;
                else if (e.A == EightBall) { eightPotted = true; eightPocket = e.B; }
                else
                {
                    pottedOwnOrAny++;
                    if (firstPotted < 0) firstPotted = e.A;
                    if (g != BallGroup.None && GroupOf(e.A) == g) pottedInGroup++;
                }
            }

            bool wasOnEight = g != BallGroup.None && Remaining(balls, g) + pottedInGroup == 0;

            Foul foul = Foul.None;
            if (cuePotted) foul = Foul.Scratch;
            else if (first < 0) foul = Foul.NoHit;
            else if (!BreakShot)
            {
                if (g == BallGroup.None) { if (first == EightBall) foul = Foul.WrongBall; }
                else if (wasOnEight) { if (first != EightBall) foul = Foul.WrongBall; }
                else if (GroupOf(first) != g) foul = Foul.WrongBall;
                if (foul == Foul.None && !railAfter && pottedOwnOrAny == 0 && !eightPotted) foul = Foul.NoRail;
            }
            else if (pottedOwnOrAny == 0 && !eightPotted && BallsToRail(events) < BreakRailBalls) foul = Foul.BadBreak;
            LastFoul = foul;

            if (cuePotted) Respot(table, p, balls, Rack.CueBall, new FxVec2(Fx.Zero, -new Fx(table.HalfLength.Raw / 2)), false);

            if (eightPotted)
            {
                if (!BreakShot)
                {
                    // no call (older replays, the client before calls) accepts any pocket
                    bool rightPocket = Called < 0 || Called == eightPocket;
                    if (foul == Foul.None && wasOnEight && !rightPocket) LastFoul = Foul.WrongPocket;
                    Winner = foul == Foul.None && wasOnEight && rightPocket ? shooter : 1 - shooter;
                    LastShotKeptTurn = false;
                    BallInHand = false;
                    return;
                }
                Respot(table, p, balls, EightBall, new FxVec2(Fx.Zero, new Fx(table.HalfLength.Raw / 2)), true);
            }

            bool keep = false;
            if (foul == Foul.None)
            {
                if (BreakShot) keep = pottedOwnOrAny > 0;
                else if (g == BallGroup.None)
                {
                    if (firstPotted >= 0)
                    {
                        Groups[shooter] = GroupOf(firstPotted);
                        Groups[1 - shooter] = Groups[shooter] == BallGroup.Solids ? BallGroup.Stripes : BallGroup.Solids;
                        keep = true;
                    }
                }
                else keep = pottedInGroup > 0;
            }

            BreakShot = false;
            BallInHand = foul != Foul.None;
            LastShotKeptTurn = keep;
            if (!keep) Turn = 1 - Turn;
        }
    }
}
