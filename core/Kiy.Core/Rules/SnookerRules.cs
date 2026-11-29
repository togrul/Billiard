using System.Collections.Generic;

namespace Kiy.Core
{
    /// <summary>
    /// Snooker, 15 reds and six colours. Balls: 0 the cue ball, 1..15 the reds, 16 yellow (2), 17 green (3),
    /// 18 brown (4), 19 blue (5), 20 pink (6), 21 black (7).
    ///
    /// While reds remain the player is on a red; each red potted is a point and puts the player on a colour
    /// (any one: the colour the cue ball touches first is the one nominated), which scores its value and comes back
    /// to its spot. With the reds gone the colours are taken in order, yellow to black, and stay down.
    /// A foul (missing the ball on, touching another first, potting a ball that was not on, the cue ball in a
    /// pocket) gives the opponent its value: the larger of 4 and the values involved. Colours potted on a foul come
    /// back, reds stay down; a cue ball in a pocket gives the next player ball in hand in the D.
    /// The frame ends with the black, or sooner when the player behind can no longer catch up with what is left on
    /// the table (on a phone nobody plays on for snookers). A tie on the black re-spots it.
    /// </summary>
    public sealed class SnookerRules : Rules
    {
        public const int Reds = 15, Yellow = 16, Green = 17, Brown = 18, Blue = 19, Pink = 20, Black = 21;
        public const int BallCount = 22;
        public const int MinPenalty = 4;

        public override GameMode Mode { get { return GameMode.Snooker; } }

        public SnookerRules() { BallInHand = true; }   // the break is played from the D

        public static bool IsRed(int ball) { return ball >= 1 && ball <= Reds; }

        public static bool IsColour(int ball) { return ball >= Yellow && ball <= Black; }

        /// <summary>Points a ball is worth: 1 for a red, 2..7 for yellow..black.</summary>
        public static int Value(int ball) { return IsRed(ball) ? 1 : (IsColour(ball) ? ball - Yellow + 2 : 0); }

        public bool OnColour { get { return Phase == 1; } }

        public static int RedsLeft(Ball[] balls)
        {
            int n = 0;
            for (int i = 1; i <= Reds && i < balls.Length; i++) if (balls[i].OnTable) n++;
            return n;
        }

        /// <summary>With the reds gone and no colour owed: the lowest colour still on the table (-1 for none).</summary>
        public static int LowestColour(Ball[] balls)
        {
            for (int i = Yellow; i <= Black && i < balls.Length; i++) if (balls[i].OnTable) return i;
            return -1;
        }

        /// <summary>What the player to shoot is on: 1 = a red, 0 = any colour, else the one colour (16..21).</summary>
        public int BallOn(Ball[] balls)
        {
            if (OnColour) return 0;
            if (RedsLeft(balls) > 0) return 1;
            return LowestColour(balls);
        }

        /// <summary>The most points the table still holds.</summary>
        public int PointsLeft(Ball[] balls)
        {
            int reds = RedsLeft(balls);
            if (reds > 0 || OnColour) return reds * 8 + 27 + (OnColour ? 7 : 0);
            int n = 0;
            for (int i = Yellow; i <= Black; i++) if (balls[i].OnTable) n += Value(i);
            return n;
        }

        public override bool IsLegalTarget(Ball[] balls, int ball)
        {
            if (ball <= 0 || ball >= balls.Length || !balls[ball].OnTable) return false;
            int on = BallOn(balls);
            if (on == 1) return IsRed(ball);
            if (on == 0) return IsColour(ball);
            return ball == on;
        }

        // ---------------------------------------------------------------- the spots and the D

        /// <summary>The baulk line: 737 mm from the bottom cushion of a 3569 mm bed, to scale.</summary>
        public static Fx BaulkY(TableSpec t) { return -t.HalfLength + new Fx(t.HalfLength.Raw * 2 * 2065 / 10000); }

        /// <summary>Radius of the D: 292 mm of a 3569 mm bed, to scale.</summary>
        public static Fx DRadius(TableSpec t) { return new Fx(t.HalfLength.Raw * 2 * 818 / 10000); }

        /// <summary>The spot of a colour. Seen from the baulk end (-Y): yellow on the right of the D, green on the left.</summary>
        public static FxVec2 Spot(TableSpec t, PhysicsParams p, int ball)
        {
            Fx baulk = BaulkY(t), d = DRadius(t);
            switch (ball)
            {
                case Yellow: return new FxVec2(d, baulk);
                case Green: return new FxVec2(-d, baulk);
                case Brown: return new FxVec2(Fx.Zero, baulk);
                case Blue: return FxVec2.Zero;
                case Pink: return new FxVec2(Fx.Zero, new Fx(t.HalfLength.Raw / 2));
                default: return new FxVec2(Fx.Zero, t.HalfLength - new Fx(t.HalfLength.Raw * 2 * 908 / 10000));
            }
        }

        /// <summary>In the D: behind the baulk line, within its radius of the brown spot, on the bed.</summary>
        public static bool InD(TableSpec t, PhysicsParams p, FxVec2 pos)
        {
            Fx baulk = BaulkY(t), r = DRadius(t);
            if (pos.Y > baulk || pos.Y < -t.HalfLength + p.BallRadius) return false;
            FxVec2 d = pos - new FxVec2(Fx.Zero, baulk);
            return d.LengthSq <= r * r;
        }

        /// <summary>In hand only on or within the D: the break, and after the cue ball went in-off or off the table (Section 3 rule 14).</summary>
        public override HandZone Zone { get { return BallInHand ? HandZone.D : HandZone.None; } }

        public override bool CanPlace(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos)
        {
            return InD(table, p, pos) && IsFree(p, balls, pos, Rack.CueBall);
        }

        public override FxVec2[] HandSpots(TableSpec t, PhysicsParams p)
        {
            Fx baulk = BaulkY(t), r = DRadius(t);
            var spots = new List<FxVec2>();
            for (int i = -3; i <= 3; i++)
                for (int j = 0; j <= 2; j++)
                    spots.Add(new FxVec2(new Fx(r.Raw * i / 4), baulk - new Fx(r.Raw * j / 3) - Fx.FromMicro(5000)));
            return spots.ToArray();
        }

        /// <summary>
        /// A colour back on its own spot; if that is covered, on the highest-value free spot; if every spot is
        /// covered, as near its own spot as it fits towards the top cushion.
        /// </summary>
        public static void RespotColour(TableSpec t, PhysicsParams p, Ball[] balls, int ball)
        {
            balls[ball].OnTable = false;
            FxVec2 own = Spot(t, p, ball);
            FxVec2 at = own;
            if (!IsFree(p, balls, own, ball))
            {
                bool found = false;
                for (int c = Black; c >= Yellow && !found; c--)
                {
                    FxVec2 s = Spot(t, p, c);
                    if (IsFree(p, balls, s, ball)) { at = s; found = true; }
                }
                if (!found)
                {
                    Respot(t, p, balls, ball, own, true);
                    return;
                }
            }
            balls[ball].Pos = at;
            balls[ball].Vel = FxVec2.Zero;
            balls[ball].Wx = balls[ball].Wy = balls[ball].Wz = Fx.Zero;
            balls[ball].OnTable = true;
            balls[ball].Pocket = -1;
        }

        // ---------------------------------------------------------------- a stroke

        public override void Resolve(TableSpec table, PhysicsParams p, Ball[] balls, IList<SimEvent> events, int striker = 0)
        {
            if (Winner >= 0) return;
            int shooter = Turn;
            var potted = new List<int>();
            bool cuePotted = false;
            for (int i = 0; i < events.Count; i++)
            {
                SimEvent e = events[i];
                if (e.Type != SimEventType.Pocket) continue;
                if (e.A == Rack.CueBall) cuePotted = true; else potted.Add(e.A);
            }
            // what the player was on before the shot: the balls potted in it count as still there
            int redsBefore = RedsLeft(balls);
            foreach (int b in potted) if (IsRed(b)) redsBefore++;
            int on;
            if (OnColour) on = 0;
            else if (redsBefore > 0) on = 1;
            else
            {
                on = -1;
                for (int c = Yellow; c <= Black && on < 0; c++)
                    if (balls[c].OnTable || potted.Contains(c)) on = c;
            }

            int first = FirstContact(events, Rack.CueBall);
            Foul foul = Foul.None;
            int penalty = MinPenalty;
            if (on >= Yellow) penalty = Max(penalty, Value(on));
            if (first < 0) foul = Foul.NoHit;
            else
            {
                bool rightFirst = on == 1 ? IsRed(first) : on == 0 ? IsColour(first) : first == on;
                if (!rightFirst) { foul = Foul.WrongBall; penalty = Max(penalty, Value(first)); }
            }
            // the ball the player was on: a red, the colour touched first, or the one colour in order
            foreach (int b in potted)
            {
                bool legal = on == 1 ? IsRed(b) : on == 0 ? (b == first && IsColour(b)) : b == on;
                if (!legal)
                {
                    if (foul == Foul.None) foul = Foul.WrongPot;
                    penalty = Max(penalty, Value(b));
                }
            }
            if (cuePotted && foul == Foul.None) foul = Foul.Scratch;
            if (foul != Foul.None && on == 0 && first > 0 && IsColour(first)) penalty = Max(penalty, Value(first));
            LastFoul = foul;
            BreakShot = false;

            if (foul != Foul.None)
            {
                Score[1 - shooter] += penalty;
                foreach (int b in potted) if (IsColour(b)) RespotColour(table, p, balls, b);
                if (cuePotted) Respot(table, p, balls, Rack.CueBall, new FxVec2(new Fx(DRadius(table).Raw / 2), BaulkY(table)), false);
                BallInHand = cuePotted;
                Phase = 0;
                LastShotKeptTurn = false;
                Turn = 1 - Turn;
                CheckFrame(balls);
                return;
            }

            BallInHand = false;
            int scored = 0;
            foreach (int b in potted) scored += Value(b);
            Score[shooter] += scored;
            if (on == 0)
            {
                foreach (int b in potted) RespotColour(table, p, balls, b);   // colours come back while reds are owed
                Phase = 0;
            }
            else if (on == 1) Phase = potted.Count > 0 ? 1 : 0;

            if (on == Black && potted.Count > 0)
            {
                // the last ball: the frame is over, or a tie brings the black back
                if (Score[0] != Score[1]) { Winner = Score[0] > Score[1] ? 0 : 1; LastShotKeptTurn = false; return; }
                RespotColour(table, p, balls, Black);
                Turn = 1 - shooter;
                BallInHand = true;
                LastShotKeptTurn = false;
                return;
            }

            bool keep = potted.Count > 0;
            LastShotKeptTurn = keep;
            if (!keep) Turn = 1 - Turn;
            CheckFrame(balls);
        }

        /// <summary>Ends the frame once the player behind can no longer catch up with what is on the table.</summary>
        private void CheckFrame(Ball[] balls)
        {
            int left = PointsLeft(balls);
            if (left == 0) { Winner = Score[0] >= Score[1] ? 0 : 1; return; }
            int gap = Score[0] - Score[1];
            if (gap > left) Winner = 0;
            else if (-gap > left) Winner = 1;
        }

        /// <summary>Out of time: the turn passes and the balls stay; the next player is on a red (or the colour in order).</summary>
        public override void Timeout()
        {
            if (Winner >= 0) return;
            LastFoul = Foul.TimeOut;
            LastShotKeptTurn = false;
            BallInHand = false;
            BreakShot = false;
            Phase = 0;
            Turn = 1 - Turn;
        }

        private static int Max(int a, int b) { return a > b ? a : b; }
    }
}
