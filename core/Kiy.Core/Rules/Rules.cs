using System.Collections.Generic;

namespace Kiy.Core
{
    public enum GameMode { EightBall = 0, NineBall = 1, Pyramid = 2, Snooker = 3 }

    /// <summary>What a game type is played with: its table, physics, rack and rules.</summary>
    public static class Games
    {
        public static readonly GameMode[] All = { GameMode.EightBall, GameMode.NineBall, GameMode.Pyramid, GameMode.Snooker };

        /// <summary>The name used in messages, replays and the database ("8ball", "9ball", "pyramid", "snooker").</summary>
        public static string Name(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.NineBall: return "9ball";
                case GameMode.Pyramid: return "pyramid";
                case GameMode.Snooker: return "snooker";
                default: return "8ball";
            }
        }

        public static GameMode Parse(string name)
        {
            switch (name)
            {
                case "9ball": return GameMode.NineBall;
                case "pyramid": return GameMode.Pyramid;
                case "snooker": return GameMode.Snooker;
                default: return GameMode.EightBall;
            }
        }

        public static TableSpec Table(GameMode mode)
        {
            return mode == GameMode.Pyramid ? TableSpec.Pyramid() : mode == GameMode.Snooker ? TableSpec.Snooker() : TableSpec.Game();
        }

        public static PhysicsParams Physics(GameMode mode)
        {
            return mode == GameMode.Pyramid ? PhysicsParams.Pyramid() : mode == GameMode.Snooker ? PhysicsParams.Snooker() : PhysicsParams.Pool();
        }

        public static Ball[] Rack(GameMode mode, TableSpec table, PhysicsParams p)
        {
            switch (mode)
            {
                case GameMode.NineBall: return Kiy.Core.Rack.NineBall(table, p);
                case GameMode.Pyramid: return Kiy.Core.Rack.Pyramid(table, p);
                case GameMode.Snooker: return Kiy.Core.Rack.Snooker(table, p);
                default: return Kiy.Core.Rack.EightBall(table, p);
            }
        }

        public static Rules NewRules(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.NineBall: return new NineBallRules();
                case GameMode.Pyramid: return new PyramidRules();
                case GameMode.Snooker: return new SnookerRules();
                default: return new EightBallRules();
            }
        }
    }

    /// <summary>
    /// The rules of one game, whatever the type: whose turn it is, fouls, ball in hand, the winner. The server owns
    /// one per match; clients mirror it only to show the state.
    /// </summary>
    public abstract class Rules
    {
        public abstract GameMode Mode { get; }

        public int Turn;                                   // 0 or 1
        public readonly BallGroup[] Groups = new BallGroup[2];   // 8-ball only
        public readonly int[] Score = new int[2];                // pyramid and snooker: each player's points
        public int Phase;                                        // snooker: 1 while on a colour after a red
        public bool BreakShot = true;
        public bool BallInHand;
        public int Winner = -1;
        public Foul LastFoul;
        public bool LastShotKeptTurn;
        /// <summary>The pocket called for this stroke (8-ball, on the 8), -1 none. Set by <see cref="Resolve(TableSpec, PhysicsParams, Ball[], IList{SimEvent}, Shot)"/>.</summary>
        public int Called = -1;

        /// <summary>Must the player to shoot call a pocket (8-ball: shooting at the 8)?</summary>
        public virtual bool NeedsCall(Ball[] balls) { return false; }

        /// <summary>Applies a finished stroke together with what the shot called (the pocket for the 8).</summary>
        public void Resolve(TableSpec table, PhysicsParams p, Ball[] balls, IList<SimEvent> events, Shot shot)
        {
            Called = shot.Call > 0 ? shot.Call - 1 : -1;
            try { Resolve(table, p, balls, events, shot.Ball); }
            finally { Called = -1; }
        }

        /// <summary>May the player to shoot hit this ball first?</summary>
        public abstract bool IsLegalTarget(Ball[] balls, int ball);

        /// <summary>May the cue strike this ball? Only the cue ball, except in free pyramid (any ball after the break).</summary>
        public virtual bool CanStrike(Ball[] balls, int ball) { return ball == Rack.CueBall && balls[ball].OnTable; }

        /// <summary>With ball in hand: may the cue ball be put here?</summary>
        public virtual bool CanPlace(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos) { return CanPlaceCue(table, p, balls, pos); }

        /// <summary>Applies a finished stroke. <paramref name="events"/> are that stroke's only; <paramref name="striker"/> the ball the cue hit.</summary>
        public abstract void Resolve(TableSpec table, PhysicsParams p, Ball[] balls, IList<SimEvent> events, int striker = 0);

        /// <summary>Where the bot may try putting the cue ball with ball in hand, besides behind each ball (snooker: the D).</summary>
        public virtual FxVec2[] HandSpots(TableSpec table, PhysicsParams p) { return null; }

        /// <summary>The player to shoot ran out of time: the turn passes with ball in hand.</summary>
        public virtual void Timeout()
        {
            if (Winner >= 0) return;
            LastFoul = Foul.TimeOut;
            LastShotKeptTurn = false;
            BallInHand = true;
            BreakShot = false;
            Turn = 1 - Turn;
        }

        /// <summary>Anywhere on the bed, not touching another ball.</summary>
        public static bool CanPlaceCue(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos)
        {
            Fx r = p.BallRadius;
            if (Fx.Abs(pos.X) > table.HalfWidth - r || Fx.Abs(pos.Y) > table.HalfLength - r) return false;
            return IsFree(p, balls, pos, Rack.CueBall);
        }

        /// <summary>The first ball the striker touched in these events, -1 for none.</summary>
        protected static int FirstContact(IList<SimEvent> events, int striker)
        {
            for (int i = 0; i < events.Count; i++)
            {
                SimEvent e = events[i];
                if (e.Type == SimEventType.BallBall && (e.A == striker || e.B == striker)) return e.A == striker ? e.B : e.A;
            }
            return -1;
        }

        /// <summary>Puts a ball back on a spot, moving along the long axis until it is free.</summary>
        protected static void Respot(TableSpec table, PhysicsParams p, Ball[] balls, int ball, FxVec2 spot, bool towardsTop)
        {
            Fx step = towardsTop ? p.BallRadius : -p.BallRadius;
            balls[ball].OnTable = false;
            for (int tries = 0; tries < 60 && !IsFree(p, balls, spot, ball); tries++) spot.Y = spot.Y + step;
            balls[ball].Pos = spot;
            balls[ball].Vel = FxVec2.Zero;
            balls[ball].Wx = balls[ball].Wy = balls[ball].Wz = Fx.Zero;
            balls[ball].OnTable = true;
            balls[ball].Pocket = -1;
        }

        protected static FxVec2 FootSpot(TableSpec table) { return new FxVec2(Fx.Zero, new Fx(table.HalfLength.Raw / 2)); }

        protected static FxVec2 HeadSpot(TableSpec table) { return new FxVec2(Fx.Zero, -new Fx(table.HalfLength.Raw / 2)); }

        /// <summary>The head string: the break is played with the cue ball anywhere behind it (towards the head rail).</summary>
        public static Fx HeadString(TableSpec table) { return -new Fx(table.HalfLength.Raw / 2); }

        /// <summary>Behind the head string ("the kitchen"), on the bed, not touching a ball.</summary>
        public static bool InKitchen(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos)
        {
            return pos.Y <= HeadString(table) && CanPlaceCue(table, p, balls, pos);
        }

        /// <summary>Where the bot may break from: the head spot and two spots towards the side rails.</summary>
        protected static FxVec2[] KitchenSpots(TableSpec table)
        {
            Fx y = HeadString(table), x = new Fx(table.HalfWidth.Raw / 2);
            return new[] { new FxVec2(Fx.Zero, y), new FxVec2(x, y), new FxVec2(-x, y) };
        }

        /// <summary>How many different object balls touched a cushion during the stroke.</summary>
        protected static int BallsToRail(IList<SimEvent> events)
        {
            var seen = new HashSet<int>();
            for (int i = 0; i < events.Count; i++)
                if (events[i].Type == SimEventType.Cushion && events[i].A != Rack.CueBall) seen.Add(events[i].A);
            return seen.Count;
        }

        protected static bool IsFree(PhysicsParams p, Ball[] balls, FxVec2 pos, int ignore)
        {
            Fx d = p.BallRadius + p.BallRadius + Fx.FromMicro(200);
            Fx min = d * d;
            for (int i = 0; i < balls.Length; i++)
                if (i != ignore && balls[i].OnTable && (balls[i].Pos - pos).LengthSq < min) return false;
            return true;
        }
    }

    /// <summary>
    /// 9-ball: the break is played from behind the head string; the cue ball must first touch the lowest-numbered ball on the table; any ball potted after a legal hit
    /// keeps the turn; the 9 potted on a legal shot (the break and combinations too) wins. A foul gives the
    /// opponent ball in hand anywhere; a 9 potted on a foul comes back to the foot spot.
    /// </summary>
    public sealed class NineBallRules : Rules
    {
        public const int NineBall = 9;

        public override GameMode Mode { get { return GameMode.NineBall; } }

        public NineBallRules() { BallInHand = true; }   // the break: the cue ball anywhere behind the head string

        public override bool CanPlace(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos)
        {
            return BreakShot ? InKitchen(table, p, balls, pos) : CanPlaceCue(table, p, balls, pos);
        }

        public override FxVec2[] HandSpots(TableSpec table, PhysicsParams p) { return BreakShot ? KitchenSpots(table) : null; }

        /// <summary>The lowest-numbered object ball still on the table (-1 when none).</summary>
        public static int Lowest(Ball[] balls)
        {
            for (int i = 1; i < balls.Length; i++) if (balls[i].OnTable) return i;
            return -1;
        }

        public override bool IsLegalTarget(Ball[] balls, int ball)
        {
            return ball > 0 && ball < balls.Length && balls[ball].OnTable && ball == Lowest(balls);
        }

        public override void Resolve(TableSpec table, PhysicsParams p, Ball[] balls, IList<SimEvent> events, int striker = 0)
        {
            if (Winner >= 0) return;
            int shooter = Turn;
            // the lowest ball before the shot: on the table now, or dropped during it
            int lowest = int.MaxValue;
            for (int i = 1; i < balls.Length; i++) if (balls[i].OnTable) { lowest = i; break; }
            bool cuePotted = false, ninePotted = false, railAfter = false;
            int potted = 0;
            int first = FirstContact(events, Rack.CueBall);
            bool touched = false;
            for (int i = 0; i < events.Count; i++)
            {
                SimEvent e = events[i];
                if (e.Type == SimEventType.BallBall) { if (e.A == Rack.CueBall || e.B == Rack.CueBall) touched = true; }
                else if (e.Type == SimEventType.Cushion) { if (touched) railAfter = true; }
                else if (e.A == Rack.CueBall) cuePotted = true;
                else
                {
                    potted++;
                    if (e.A < lowest) lowest = e.A;
                    if (e.A == NineBall) ninePotted = true;
                }
            }

            Foul foul = Foul.None;
            if (cuePotted) foul = Foul.Scratch;
            else if (first < 0) foul = Foul.NoHit;
            else if (first != lowest) foul = Foul.WrongBall;
            else if (!BreakShot && potted == 0 && !railAfter) foul = Foul.NoRail;
            LastFoul = foul;

            if (cuePotted) Respot(table, p, balls, Rack.CueBall, HeadSpot(table), false);

            if (ninePotted)
            {
                if (foul == Foul.None)
                {
                    Winner = shooter;
                    LastShotKeptTurn = false;
                    BallInHand = false;
                    BreakShot = false;
                    return;
                }
                Respot(table, p, balls, NineBall, FootSpot(table), true);
            }

            bool keep = foul == Foul.None && potted > 0;
            BreakShot = false;
            BallInHand = foul != Foul.None;
            LastShotKeptTurn = keep;
            if (!keep) Turn = 1 - Turn;
        }
    }

    /// <summary>
    /// Free pyramid (Russian billiards), 15 numbered balls and a coloured striker on narrow pockets. The break is
    /// played with the striker; after it the player may strike any ball. Every ball that drops on a legal shot is a
    /// point for the shooter (the struck ball too, after it touched another) and keeps the turn; 8 points win.
    /// A foul (no contact, or nothing potted and no ball reaching a cushion after the contact) puts that shot's
    /// balls back, costs the shooter one point (a ball comes back to the foot spot) and passes the turn.
    /// There is no ball in hand: the next player plays the balls where they lie.
    /// </summary>
    public sealed class PyramidRules : Rules
    {
        public const int ToWin = 8;

        public override GameMode Mode { get { return GameMode.Pyramid; } }

        public override bool CanStrike(Ball[] balls, int ball)
        {
            if (ball < 0 || ball >= balls.Length || !balls[ball].OnTable) return false;
            return !BreakShot || ball == Rack.CueBall;
        }

        public override bool IsLegalTarget(Ball[] balls, int ball) { return ball >= 0 && ball < balls.Length && balls[ball].OnTable; }

        public override bool CanPlace(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos) { return false; }

        public override void Resolve(TableSpec table, PhysicsParams p, Ball[] balls, IList<SimEvent> events, int striker = 0)
        {
            if (Winner >= 0) return;
            int shooter = Turn;
            int first = FirstContact(events, striker);
            bool railAfter = false, touched = false;
            var dropped = new List<int>();
            for (int i = 0; i < events.Count; i++)
            {
                SimEvent e = events[i];
                if (e.Type == SimEventType.BallBall) { if (e.A == striker || e.B == striker) touched = true; }
                else if (e.Type == SimEventType.Cushion) { if (touched) railAfter = true; }
                else if (e.Type == SimEventType.Pocket) dropped.Add(e.A);
            }

            Foul foul = Foul.None;
            if (first < 0) foul = Foul.NoHit;
            else if (dropped.Count == 0 && !railAfter) foul = Foul.NoRail;
            LastFoul = foul;
            BreakShot = false;
            BallInHand = false;

            if (foul != Foul.None)
            {
                // the shot's balls come back, and the shooter pays one of theirs
                foreach (int b in dropped) Respot(table, p, balls, b, FootSpot(table), true);
                if (Score[shooter] > 0)
                {
                    Score[shooter]--;
                    for (int b = 1; b < balls.Length; b++)
                        if (!balls[b].OnTable) { Respot(table, p, balls, b, FootSpot(table), true); break; }
                }
                LastShotKeptTurn = false;
                Turn = 1 - Turn;
                return;
            }

            Score[shooter] += dropped.Count;
            if (Score[shooter] >= ToWin)
            {
                Winner = shooter;
                LastShotKeptTurn = false;
                return;
            }
            bool keep = dropped.Count > 0;
            LastShotKeptTurn = keep;
            if (!keep) Turn = 1 - Turn;
        }

        /// <summary>Out of time: the turn passes, the balls stay where they are.</summary>
        public override void Timeout()
        {
            if (Winner >= 0) return;
            LastFoul = Foul.TimeOut;
            LastShotKeptTurn = false;
            BallInHand = false;
            BreakShot = false;
            Turn = 1 - Turn;
        }
    }
}
