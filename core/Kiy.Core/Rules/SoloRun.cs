using System;
using System.Collections.Generic;

namespace Kiy.Core
{
    /// <summary>
    /// "Ruh duel" (an asynchronous duel): one player alone at the table clears a seeded rack, and a friend (or a stored run
    /// of a player of similar skill) clears the same rack later. Both runs are played by the server stroke by stroke, as an
    /// online match is; only the numbers below decide who was better.
    ///
    /// The game: 8-ball "clear the table" (the 15 object balls in any order) or 9-ball rotation (the lowest ball on the
    /// table must be hit first, all 9 to clear). Turn is always seat 0. The break is played from behind the head string.
    /// Fouls: the cue ball potted (scratch: ball in hand anywhere next), no ball touched, and in 9-ball the wrong ball
    /// touched first. A foul counts against the run and the object balls it potted come back to the foot spot. A run ends
    /// when the table is clear or after <see cref="MaxStrokes"/> strokes (or when the player stops it).
    /// </summary>
    public sealed class SoloRules : Rules
    {
        private readonly GameMode _mode;

        public override GameMode Mode { get { return _mode; } }

        /// <summary>The stroke limit of the run (0: none).</summary>
        public readonly int MaxStrokes;
        public int Strokes, Fouls;
        /// <summary>Object balls potted on the last stroke (fouls' re-spotted balls not counted).</summary>
        public int LastPotted;

        public SoloRules(GameMode mode, int maxStrokes)
        {
            if (!SoloRun.Supports(mode)) throw new ArgumentException("solo runs are 8-ball or 9-ball");
            _mode = mode;
            MaxStrokes = maxStrokes;
            BallInHand = true;   // the break: from behind the head string
        }

        /// <summary>The run is over: the table is clear, or the stroke limit is reached.</summary>
        public bool Done { get { return Winner >= 0; } }

        public override HandZone Zone { get { return !BallInHand ? HandZone.None : BreakShot ? HandZone.Kitchen : HandZone.Anywhere; } }

        public override bool IsLegalTarget(Ball[] balls, int ball)
        {
            if (ball <= 0 || ball >= balls.Length || !balls[ball].OnTable) return false;
            return _mode != GameMode.NineBall || ball == NineBallRules.Lowest(balls);
        }

        /// <summary>How many object balls are off the table.</summary>
        public static int Cleared(Ball[] balls)
        {
            int n = 0;
            for (int i = 1; i < balls.Length; i++) if (!balls[i].OnTable) n++;
            return n;
        }

        public override void Resolve(TableSpec table, PhysicsParams p, Ball[] balls, IList<SimEvent> events, int striker = 0)
        {
            if (Winner >= 0) return;
            // the lowest ball before the stroke (9-ball): on the table now, or dropped during it
            int lowest = int.MaxValue;
            for (int i = 1; i < balls.Length; i++) if (balls[i].OnTable) { lowest = i; break; }
            bool cuePotted = false;
            var dropped = new List<int>();
            for (int i = 0; i < events.Count; i++)
            {
                SimEvent e = events[i];
                if (e.Type != SimEventType.Pocket) continue;
                if (e.A == Rack.CueBall) cuePotted = true;
                else { dropped.Add(e.A); if (e.A < lowest) lowest = e.A; }
            }
            int first = FirstContact(events, Rack.CueBall);
            Foul foul = Foul.None;
            if (cuePotted) foul = Foul.Scratch;
            else if (first < 0) foul = Foul.NoHit;
            else if (_mode == GameMode.NineBall && first != lowest) foul = Foul.WrongBall;
            LastFoul = foul;
            Strokes++;
            BreakShot = false;
            LastPotted = foul == Foul.None ? dropped.Count : 0;
            if (foul != Foul.None)
            {
                Fouls++;
                // a foul pots nothing: its balls come back, the lowest number first
                dropped.Sort();
                foreach (int b in dropped) Respot(table, p, balls, b, FootSpot(table), true);
            }
            if (cuePotted) Respot(table, p, balls, Rack.CueBall, HeadSpot(table), false);
            BallInHand = cuePotted;
            LastShotKeptTurn = true;
            Turn = 0;
            if (Cleared(balls) >= balls.Length - 1 || (MaxStrokes > 0 && Strokes >= MaxStrokes))
            {
                Winner = 0;
                BallInHand = false;
            }
        }

        /// <summary>No shot clock in a solo run: nothing happens.</summary>
        public override void Timeout() { }
    }

    /// <summary>The result of one run, as the server compares it.</summary>
    public struct SoloScore
    {
        public int Cleared;     // object balls potted (more is better)
        public int Strokes;     // strokes played
        public int Fouls;       // fouls (each costs <c>foulPenalty</c> strokes)
        public long ThinkMs;    // time at the table, measured by the server (the last tie-break)

        /// <summary>Strokes with the fouls' penalty added: what the run "cost".</summary>
        public int Penalized(int foulPenalty) { return Strokes + Fouls * foulPenalty; }

        /// <summary>
        /// &gt; 0 when <paramref name="a"/> is the better run, &lt; 0 when <paramref name="b"/> is, 0 a draw. In order: more balls
        /// cleared; then fewer strokes counting each foul as <paramref name="foulPenalty"/> more; then less time (whole seconds).
        /// </summary>
        public static int Compare(SoloScore a, SoloScore b, int foulPenalty)
        {
            if (a.Cleared != b.Cleared) return a.Cleared > b.Cleared ? 1 : -1;
            int pa = a.Penalized(foulPenalty), pb = b.Penalized(foulPenalty);
            if (pa != pb) return pa < pb ? 1 : -1;
            long sa = a.ThinkMs / 1000, sb = b.ThinkMs / 1000;
            if (sa != sb) return sa < sb ? 1 : -1;
            return 0;
        }
    }

    /// <summary>
    /// A solo run kept as a <see cref="Replay"/> (seat 0 only; its header carries the game and the rack seed), so it is a
    /// few hundred bytes and the phone plays it back with the same physics.
    /// </summary>
    public static class SoloRun
    {
        public static bool Supports(GameMode mode) { return mode == GameMode.EightBall || mode == GameMode.NineBall; }

        /// <summary>The run's rack: the loose rack of the seed (the same for both players).</summary>
        public static Ball[] Rack(GameMode mode, ulong seed)
        {
            return Games.Rack(mode, Games.Table(mode), Games.Physics(mode), seed);
        }

        /// <summary>
        /// Plays a stroke on the run's table: checks it (the struck ball, the cue ball's place with ball in hand), strikes,
        /// resolves. Returns false (nothing changed) for a stroke the rules do not allow.
        /// </summary>
        public static bool Play(SoloRules rules, Ball[] balls, Shot shot, bool placeCue, FxVec2 cue, out ShotSim sim)
        {
            sim = null;
            if (rules.Done) return false;
            if (shot.Power < 1 || shot.Power > 1000 || shot.SpinX < -1000 || shot.SpinX > 1000 || shot.SpinY < -1000 || shot.SpinY > 1000) return false;
            if (!rules.CanStrike(balls, shot.Ball)) return false;
            TableSpec table = Games.Table(rules.Mode);
            PhysicsParams p = Games.Physics(rules.Mode);
            if (placeCue)
            {
                if (!rules.BallInHand || !rules.CanPlace(table, p, balls, cue)) return false;
                balls[Kiy.Core.Rack.CueBall].Pos = cue;
            }
            shot.Call = 0;
            sim = new ShotSim(table, p, balls);
            sim.Strike(shot);
            sim.RunToRest();
            rules.Resolve(table, p, balls, sim.Events, shot);
            return true;
        }

        /// <summary>
        /// Rebuilds a run from its replay. <paramref name="onStep"/> sees the table after each stroke. Returns the rules
        /// (strokes, fouls, done) and the balls as they stand; <paramref name="mismatch"/> is the first stroke that is not
        /// allowed or whose table fingerprint differs (-1 when all agree).
        /// </summary>
        public static SoloRules Replay(Replay run, int maxStrokes, out Ball[] balls, out int mismatch, Action<int, Ball[], SoloRules> onStep = null)
        {
            var rules = new SoloRules(run.Mode, maxStrokes);
            balls = Rack(run.Mode, run.RackSeed);
            mismatch = -1;
            for (int i = 0; i < run.Entries.Count && !rules.Done; i++)
            {
                ReplayEntry e = run.Entries[i];
                if (e.Kind != ReplayStep.Shot) continue;
                var cue = new FxVec2(new Fx(e.CueX), new Fx(e.CueY));
                ShotSim sim;
                if (!Play(rules, balls, e.Shot, e.PlaceCue, cue, out sim)) { mismatch = i; break; }
                if (e.Hash != 0 && sim.Hash() != e.Hash && mismatch < 0) mismatch = i;
                if (onStep != null) onStep(i, balls, rules);
            }
            return rules;
        }

        /// <summary>The table and what the run has done so far, as numbers (no time: only the server measures it).</summary>
        public static SoloScore Score(SoloRules rules, Ball[] balls)
        {
            return new SoloScore { Cleared = SoloRules.Cleared(balls), Strokes = rules.Strokes, Fouls = rules.Fouls };
        }
    }
}
