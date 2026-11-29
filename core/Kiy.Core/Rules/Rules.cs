using System.Collections.Generic;

namespace Kiy.Core
{
    public enum GameMode { EightBall = 0, NineBall = 1, Pyramid = 2, Snooker = 3 }

    /// <summary>Where the cue ball may be put with ball in hand.</summary>
    public enum HandZone
    {
        None,       // no ball in hand: play the balls where they lie
        Anywhere,   // anywhere on the bed (WPA 1.6)
        Kitchen,    // behind the head string; free pyramid: in the house, behind the line through the front spot
        D,          // snooker: on or within the D
    }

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

        /// <summary>
        /// The balls at the start of a game. <paramref name="rackSeed"/> 0 is the perfect rack (old replays, golden shots,
        /// tests); any other seed racks the way a real triangle does (<see cref="Kiy.Core.Rack.Loosen"/>), in the games
        /// where that changes the break (<see cref="LooseRack"/>). The server picks the seed; the phone gets the positions
        /// in match_start and a replay keeps the seed. <paramref name="oldNineBallSpacing"/>: the 9-ball diamond loosened
        /// like the 8-ball triangle, as it was before replay version 6 (<see cref="Kiy.Core.Rack.LoosenNineBall"/>).
        /// </summary>
        public static Ball[] Rack(GameMode mode, TableSpec table, PhysicsParams p, ulong rackSeed = 0, bool oldNineBallSpacing = false)
        {
            Ball[] balls;
            switch (mode)
            {
                case GameMode.NineBall: balls = Kiy.Core.Rack.NineBall(table, p); break;
                case GameMode.Pyramid: return Kiy.Core.Rack.Pyramid(table, p);
                case GameMode.Snooker: return Kiy.Core.Rack.Snooker(table, p);
                default: balls = Kiy.Core.Rack.EightBall(table, p); break;
            }
            if (rackSeed != 0 && LooseRack(mode))
            {
                var rng = new Rng(rackSeed);
                if (mode == GameMode.NineBall && !oldNineBallSpacing) Kiy.Core.Rack.LoosenNineBall(balls, table, p, ref rng);
                else Kiy.Core.Rack.Loosen(balls, table, p, ref rng);
            }
            return balls;
        }

        /// <summary>
        /// Games racked loose: 8-ball and 9-ball, broken at full power into a tight pack, where a perfect rack would
        /// break the same way every time. Not pyramid (a soft opening shot, tuned on its own) or snooker (a thin hit on
        /// the side of the reds): their breaks were not measured with a loose rack, so they keep the perfect one.
        /// </summary>
        public static bool LooseRack(GameMode mode) { return mode == GameMode.EightBall || mode == GameMode.NineBall; }

        /// <summary>A new rack seed from a random source (never 0, which means the perfect rack).</summary>
        public static ulong NewRackSeed(ref Rng rng)
        {
            ulong s = rng.Next();
            return s == 0 ? 1UL : s;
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
        /// <summary>
        /// 8-ball: ball in hand after a foul on the break, which is behind the head string only (WPA 8-ball 4.3 f-h);
        /// it lasts for the next stroke. See <see cref="KitchenBalls"/>.
        /// </summary>
        public bool HandInKitchen;
        /// <summary>
        /// With <see cref="HandInKitchen"/>: the object balls (bit per ball number) that lay behind the head string when
        /// the ball in hand was given. Hitting one of them first is a foul unless the cue ball crossed the head string
        /// before (WPA 3.11); the table here counts a cushion touched by the cue ball before the contact as crossing.
        /// </summary>
        public int KitchenBalls;
        /// <summary>
        /// Replays written before the placement zones (kiy-replay 1-3): after a foul on the 8-ball break the cue ball
        /// went anywhere, as it did then, so those matches still play back as they were played.
        /// </summary>
        public bool LegacyHand;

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

        /// <summary>Where the cue ball may go now (<see cref="HandZone.None"/> without ball in hand). Default: anywhere after a foul.</summary>
        public virtual HandZone Zone { get { return BallInHand ? HandZone.Anywhere : HandZone.None; } }

        /// <summary>With ball in hand: may the cue ball be put here? Checks <see cref="Zone"/>, the bed and the other balls.</summary>
        public virtual bool CanPlace(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos)
        {
            switch (Zone)
            {
                case HandZone.Anywhere: return CanPlaceCue(table, p, balls, pos);
                case HandZone.Kitchen: return InKitchen(table, p, balls, pos);
                default: return false;
            }
        }

        /// <summary>Applies a finished stroke. <paramref name="events"/> are that stroke's only; <paramref name="striker"/> the ball the cue hit.</summary>
        public abstract void Resolve(TableSpec table, PhysicsParams p, Ball[] balls, IList<SimEvent> events, int striker = 0);

        /// <summary>Where the bot may try putting the cue ball with ball in hand, besides behind each ball (the kitchen, snooker: the D).</summary>
        public virtual FxVec2[] HandSpots(TableSpec table, PhysicsParams p) { return Zone == HandZone.Kitchen ? KitchenSpots(table, p) : null; }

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

        /// <summary>
        /// Behind the head string ("the kitchen"; in free pyramid "the house", behind the line through the front spot),
        /// on the bed, not touching a ball. The centre may sit on the line itself: the cue ball is re-spotted on the
        /// head spot, and replays already hold breaks from there.
        /// </summary>
        public static bool InKitchen(TableSpec table, PhysicsParams p, Ball[] balls, FxVec2 pos)
        {
            return pos.Y <= HeadString(table) && CanPlaceCue(table, p, balls, pos);
        }

        /// <summary>The object balls lying behind the head string now (bit per ball number); one on the line is playable (WPA 1.6).</summary>
        public static int BallsInKitchen(TableSpec table, Ball[] balls)
        {
            int mask = 0;
            Fx line = HeadString(table);
            for (int i = 1; i < balls.Length && i < 31; i++)
                if (balls[i].OnTable && balls[i].Pos.Y < line) mask |= 1 << i;
            return mask;
        }

        /// <summary>Where the bot may put the cue ball behind the head string: a grid over the kitchen, the head spot first.</summary>
        protected static FxVec2[] KitchenSpots(TableSpec table, PhysicsParams p)
        {
            Fx y = HeadString(table), x = new Fx(table.HalfWidth.Raw / 2);
            Fx depth = y + table.HalfLength - p.BallRadius;   // from the head rail to the line, less a ball
            var spots = new List<FxVec2> { new FxVec2(Fx.Zero, y), new FxVec2(x, y), new FxVec2(-x, y) };
            for (int j = 1; j <= 2; j++)
                for (int i = -2; i <= 2; i++)
                    spots.Add(new FxVec2(new Fx(x.Raw * i / 2), y - new Fx(depth.Raw * j / 3)));
            return spots.ToArray();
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
    /// keeps the turn; the 9 potted on a legal shot (the break and combinations too) wins. A foul, a scratch on the
    /// break too, gives the opponent ball in hand anywhere (WPA 9-ball 5.7); a 9 potted on a foul comes back to the foot spot.
    /// </summary>
    public sealed class NineBallRules : Rules
    {
        public const int NineBall = 9;

        public override GameMode Mode { get { return GameMode.NineBall; } }

        public NineBallRules() { BallInHand = true; }   // the break: the cue ball anywhere behind the head string (WPA 9-ball 5.3 a)

        /// <summary>The break from the kitchen; after any foul, the break's scratch too, anywhere (WPA 9-ball 5.7).</summary>
        public override HandZone Zone { get { return !BallInHand ? HandZone.None : BreakShot ? HandZone.Kitchen : HandZone.Anywhere; } }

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
    /// The break is played with the striker from hand in the house, behind the line through the front spot (Russian
    /// pyramid rules 1.6 and 13). After it there is no ball in hand, not after a foul either (free pyramid 2.5.1, 2.7):
    /// the next player picks any ball as the cue ball and plays the balls where they lie.
    /// </summary>
    public sealed class PyramidRules : Rules
    {
        public const int ToWin = 8;

        public override GameMode Mode { get { return GameMode.Pyramid; } }

        public PyramidRules() { BallInHand = true; }   // the break: the striker from hand, in the house

        public override HandZone Zone { get { return BallInHand && BreakShot ? HandZone.Kitchen : HandZone.None; } }

        public override bool CanStrike(Ball[] balls, int ball)
        {
            if (ball < 0 || ball >= balls.Length || !balls[ball].OnTable) return false;
            return !BreakShot || ball == Rack.CueBall;
        }

        public override bool IsLegalTarget(Ball[] balls, int ball) { return ball >= 0 && ball < balls.Length && balls[ball].OnTable; }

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
