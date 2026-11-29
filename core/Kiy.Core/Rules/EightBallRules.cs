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
    }

    /// <summary>
    /// 8-ball as played in the game: the table is open after the break; the first legally potted
    /// ball decides the groups; a foul gives the opponent ball in hand; potting the 8 wins once
    /// your group is cleared and loses otherwise (on the break it is put back on its spot).
    /// The server owns one of these per match; clients mirror it only to show the state.
    /// </summary>
    public sealed class EightBallRules : Rules
    {
        public const int EightBall = 8;

        public override GameMode Mode { get { return GameMode.EightBall; } }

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
                else if (e.A == EightBall) eightPotted = true;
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
            LastFoul = foul;

            if (cuePotted) Respot(table, p, balls, Rack.CueBall, new FxVec2(Fx.Zero, -new Fx(table.HalfLength.Raw / 2)), false);

            if (eightPotted)
            {
                if (!BreakShot)
                {
                    Winner = foul == Foul.None && wasOnEight ? shooter : 1 - shooter;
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
