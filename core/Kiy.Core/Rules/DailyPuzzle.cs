using System.Collections.Generic;

namespace Kiy.Core
{
    /// <summary>What a daily puzzle asks for.</summary>
    public enum PuzzleKind
    {
        Pot = 0,           // 8-ball: the target into the named pocket, the cue ball stays up
        Combination = 1,   // 9-ball: the cue ball hits the lowest ball, the lowest ball sends the 9 into the pocket
        Carom = 2,         // 9-ball: the cue ball glances off the lowest ball onto the 9, the 9 drops
        CalledPocket = 3,  // pyramid: the named ball into the named pocket (any ball may be struck, the striker may drop too)
        Svoyak = 4,        // pyramid: the struck ball itself drops into the named pocket after touching another ("svoyak")
        Red = 5,           // snooker: a red into the named pocket, the ball on is red
        Colour = 6,        // snooker: the reds are gone, the colour on (the lowest) into the named pocket
        Escape = 7,        // snooker: snookered behind a colour; hit a red first (off a cushion), no foul
    }

    /// <summary>
    /// "Günün zərbəsi" for every table: one puzzle a day per game, the same for everyone, laid out from the day's number
    /// and the game alone (deterministic, like everything in the core). Each puzzle is native to its game and judged by
    /// that game's own <see cref="Rules"/>: a 9-ball combination must hit the lowest ball first, a pyramid shot must touch
    /// a ball, a snooker pot must be on the ball on. A layout is offered only when the physics itself finds the shot:
    /// the aim is solved by playing it (a secant search on where the ball actually goes, so throw and cut are included),
    /// then a fixed grid of <see cref="Grid"/> shots around it is played; <see cref="Solutions"/> of them must work, at
    /// least <see cref="MinSolutions"/>. The count is how forgiving the puzzle is (<see cref="Difficulty"/> 1..3), and the
    /// week climbs like a crossword: Monday and Tuesday easy, Wednesday to Friday medium, the weekend hard.
    /// 8-ball keeps its own generator (<see cref="DailyShot"/>) unchanged, so its days stay the same puzzles.
    /// </summary>
    public sealed class DailyPuzzle
    {
        public const int Grid = 39, MinSolutions = 5;
        private const int Degree = FxTrig.FullTurn / 360;
        private const int MaxTries = 3000, MaxCandidates = 8;

        public readonly GameMode Game;
        public readonly int Day;              // days since 1970-01-01 (game time)
        public readonly PuzzleKind Kind;
        public readonly int Target;           // the ball to pot (Svoyak: the ball to strike; Escape: a red behind the snooker)
        public readonly int Via;              // Combination/Carom: the lowest ball, hit first; Escape: the colour in the way; else -1
        public readonly int Pocket;           // TableSpec order; -1 for an escape (any pocket, or none)
        public readonly Ball[] Balls;         // the layout (the game's ball count; those not in it off the table)
        public readonly Shot Solution;        // one shot that works (tests, a hint some day)
        public readonly int Solutions;        // how many of the Grid shots around it work
        public readonly int Difficulty;       // 1 easy .. 3 hard, from Solutions
        public readonly int Band;             // the difficulty the day asked for (the weekday)

        private DailyPuzzle(GameMode game, int day, PuzzleKind kind, int target, int via, int pocket, Ball[] balls, Shot solution, int solutions, int band)
        {
            Game = game; Day = day; Kind = kind; Target = target; Via = via; Pocket = pocket; Balls = balls;
            Solution = solution; Solutions = solutions; Difficulty = DifficultyOf(solutions); Band = band;
        }

        /// <summary>1 easy (24+ of 39 work), 2 medium (12+), 3 hard (5..11).</summary>
        public static int DifficultyOf(int solutions) { return solutions >= 24 ? 1 : solutions >= 12 ? 2 : 3; }

        /// <summary>0 = Monday .. 6 = Sunday (day 0, 1970-01-01, was a Thursday).</summary>
        public static int Weekday(int day) { return ((day + 3) % 7 + 7) % 7; }

        /// <summary>The difficulty a day asks for: Mon-Tue easy, Wed-Fri medium, Sat-Sun hard.</summary>
        public static int BandFor(int day) { int w = Weekday(day); return w <= 1 ? 1 : w <= 4 ? 2 : 3; }

        public TableSpec Table { get { return Games.Table(Game); } }
        public PhysicsParams Physics { get { return Games.Physics(Game); } }

        // ---------------------------------------------------------------- playing it

        /// <summary>Does this shot solve the puzzle? <paramref name="after"/>: the table once everything stopped.</summary>
        public bool Solves(Shot shot, out Ball[] after)
        {
            after = (Ball[])Balls.Clone();
            if (!ValidShot(shot)) return false;
            TableSpec t = Table; PhysicsParams p = Physics;
            var sim = new ShotSim(t, p, after);
            sim.Strike(shot);
            sim.RunToRest();
            return Judge(Game, Kind, Target, Pocket, t, p, after, sim.Events, shot);
        }

        public bool Solves(Shot shot) { return Solves(shot, out _); }

        /// <summary>Power and spin in range; the struck ball is the cue ball, except in pyramid (any ball on the table).</summary>
        public bool ValidShot(Shot shot)
        {
            if (shot.Power < 1 || shot.Power > 1000 || shot.SpinX < -1000 || shot.SpinX > 1000 || shot.SpinY < -1000 || shot.SpinY > 1000) return false;
            if (shot.Ball < 0 || shot.Ball >= Balls.Length || !Balls[shot.Ball].OnTable) return false;
            return Game == GameMode.Pyramid || shot.Ball == Rack.CueBall;
        }

        /// <summary>
        /// The verdict on a played stroke, by the game's own rules: <paramref name="after"/> is the table at rest (not
        /// changed), <paramref name="events"/> the stroke's events. Shared by the generator, the server and the phone.
        /// </summary>
        public static bool Judge(GameMode game, PuzzleKind kind, int target, int pocket, TableSpec t, PhysicsParams p, Ball[] after, IList<SimEvent> events, Shot shot)
        {
            int goal = kind == PuzzleKind.Svoyak ? shot.Ball : target;
            if (kind != PuzzleKind.Escape && (goal < 0 || goal >= after.Length || after[goal].OnTable || after[goal].Pocket != pocket)) return false;
            var balls = (Ball[])after.Clone();   // the rules re-spot balls: work on a copy
            switch (game)
            {
                case GameMode.EightBall:
                    return after[Rack.CueBall].OnTable;
                case GameMode.NineBall:
                {
                    var r = new NineBallRules { BreakShot = false, BallInHand = false };
                    r.Resolve(t, p, balls, events, shot);
                    return r.Winner == 0 && r.LastFoul == Foul.None;
                }
                case GameMode.Pyramid:
                {
                    var r = new PyramidRules { BreakShot = false };
                    r.Resolve(t, p, balls, events, shot);
                    return r.LastFoul == Foul.None;
                }
                default:
                {
                    var r = new SnookerRules { BreakShot = false, BallInHand = false, Phase = 0 };
                    r.Resolve(t, p, balls, events, shot);
                    return r.LastFoul == Foul.None;
                }
            }
        }

        // ---------------------------------------------------------------- making one

        /// <summary>The puzzle of a day for a game. 8-ball is <see cref="DailyShot.For"/> as it always was.</summary>
        public static DailyPuzzle For(GameMode game, int day)
        {
            int band = BandFor(day);
            if (game == GameMode.EightBall)
            {
                DailyShot d = DailyShot.For(day);
                return new DailyPuzzle(game, day, PuzzleKind.Pot, d.Target, -1, d.Pocket, d.Balls, d.Solution, d.Solutions, band);
            }
            ulong salt = game == GameMode.NineBall ? 0x9B411_0001UL : game == GameMode.Pyramid ? 0x9F2A_3141UL : 0x5C00_CE47UL;
            var rng = new Rng(salt ^ ((ulong)(uint)day * 0x9E3779B97F4A7C15UL));
            PuzzleKind first = FirstKind(game);
            PuzzleKind kind = PickKind(game, ref rng);
            DailyPuzzle d2 = Search(game, day, kind, band, ref rng);
            if (d2 == null && kind != first) d2 = Search(game, day, first, band, ref rng);
            if (d2 == null) throw new System.InvalidOperationException("no daily puzzle for " + Games.Name(game) + " day " + day);
            return d2;
        }

        private static PuzzleKind FirstKind(GameMode game)
        {
            return game == GameMode.NineBall ? PuzzleKind.Combination : game == GameMode.Pyramid ? PuzzleKind.CalledPocket : PuzzleKind.Red;
        }

        private static PuzzleKind PickKind(GameMode game, ref Rng rng)
        {
            int roll = rng.Range(0, 99);
            switch (game)
            {
                case GameMode.NineBall: return roll < 55 ? PuzzleKind.Combination : PuzzleKind.Carom;
                case GameMode.Pyramid: return roll < 60 ? PuzzleKind.CalledPocket : PuzzleKind.Svoyak;
                default: return roll < 45 ? PuzzleKind.Red : roll < 70 ? PuzzleKind.Colour : PuzzleKind.Escape;
            }
        }

        /// <summary>Layouts until one in the day's band; after a few that work but miss it, the nearest of them.</summary>
        private static DailyPuzzle Search(GameMode game, int day, PuzzleKind kind, int band, ref Rng rng)
        {
            var maker = new Maker(game, day, kind, band);
            DailyPuzzle best = null;
            int found = 0;
            for (int tries = 0; tries < MaxTries && found < MaxCandidates; tries++)
            {
                DailyPuzzle d = maker.Try(ref rng);
                if (d == null) continue;
                if (d.Difficulty == band) return d;
                found++;
                if (best == null || Abs(d.Difficulty - band) < Abs(best.Difficulty - band)) best = d;
            }
            return best;
        }

        private static int Abs(int v) { return v < 0 ? -v : v; }

        /// <summary>One game's table and physics, and the layouts of one kind.</summary>
        private sealed class Maker
        {
            private readonly GameMode _game;
            private readonly int _day, _band;
            private readonly PuzzleKind _kind;
            private readonly TableSpec _t;
            private readonly PhysicsParams _p;
            private readonly Fx _r, _diam;
            private readonly int _count;
            // the grid's angle step: 0.05 degrees on a pool ball, wider for a wider ball (the same aim error moves the
            // contact point on a 68 mm pyramid ball less), so the difficulty means the same precision on every table
            private readonly int _step;

            public Maker(GameMode game, int day, PuzzleKind kind, int band)
            {
                _game = game; _day = day; _kind = kind; _band = band;
                _t = Games.Table(game); _p = Games.Physics(game);
                _r = _p.BallRadius; _diam = _r + _r;
                _step = (int)((long)(Degree / 20) * _r.Raw / PhysicsParams.Pool().BallRadius.Raw);
                _count = game == GameMode.NineBall ? 10 : game == GameMode.Snooker ? SnookerRules.BallCount : 16;
            }

            public DailyPuzzle Try(ref Rng rng)
            {
                switch (_kind)
                {
                    case PuzzleKind.Combination: return Combination(ref rng);
                    case PuzzleKind.Carom: return Carom(ref rng);
                    case PuzzleKind.CalledPocket: return CalledPocket(ref rng);
                    case PuzzleKind.Svoyak: return Svoyak(ref rng);
                    case PuzzleKind.Red: return SnookerPot(ref rng, false);
                    case PuzzleKind.Colour: return SnookerPot(ref rng, true);
                    default: return Escape(ref rng);
                }
            }

            // ------------------------------------------------ 9-ball

            /// <summary>The 9 near its pocket, the lowest ball behind its ghost, the cue ball behind the lowest ball's ghost.</summary>
            private DailyPuzzle Combination(ref Rng rng)
            {
                int pocket = rng.Range(0, 5);
                FxVec2 pc = _t.Pockets[pocket].Center;
                FxVec2 nine;
                if (!NearPocket(ref rng, pocket, 160000, 520000, out nine)) return null;
                FxVec2 line = (pc - nine).Normalized();
                FxVec2 ghost9 = nine - line * _diam;
                int low = rng.Range(1, 4);
                // the lowest ball: behind the 9's ghost at a small cut, a short way off
                int a2 = FxTrig.Atan2(line.Y, line.X) + Cut(ref rng, 160);
                FxVec2 lowPos = ghost9 - FxTrig.Direction(a2) * Span(ref rng, 90000, 330000);
                FxVec2 u = (ghost9 - lowPos).Normalized();
                FxVec2 ghostL = lowPos - u * _diam;
                int a1 = FxTrig.Atan2(u.Y, u.X) + Cut(ref rng, 250);
                FxVec2 cue = ghostL - FxTrig.Direction(a1) * Span(ref rng, 200000, 650000);

                Ball[] balls = Empty();
                if (!Put(balls, Rack.CueBall, cue) || !Put(balls, low, lowPos) || !Put(balls, NineBallRules.NineBall, nine)) return null;
                var paths = new[] { cue, ghostL, lowPos, ghost9, nine, pc };
                List<int> rest = Numbers(low + 1, 8);
                if (!Skim(ref rng, balls, cue, ghostL, rest)) return null;
                if (!Others(ref rng, balls, paths, rest, rng.Range(1, 2))) return null;
                int ideal = Angle(ghostL - cue);
                return Finish(balls, NineBallRules.NineBall, low, pocket, ideal, 0, new[] { 380, 520, 680 }, _step, NineBallRules.NineBall, false);
            }

            /// <summary>The cue ball cut off the lowest ball along the tangent line onto the 9's ghost.</summary>
            private DailyPuzzle Carom(ref Rng rng)
            {
                int pocket = rng.Range(0, 5);
                FxVec2 pc = _t.Pockets[pocket].Center;
                FxVec2 nine;
                if (!NearPocket(ref rng, pocket, 160000, 480000, out nine)) return null;
                FxVec2 line = (pc - nine).Normalized();
                FxVec2 ghost9 = nine - line * _diam;
                int cut9 = FxTrig.Atan2(line.Y, line.X) + Cut(ref rng, 220);
                FxVec2 w = FxTrig.Direction(cut9);                      // the cue ball's way after the lowest ball
                FxVec2 contact = ghost9 - w * Span(ref rng, 140000, 380000);
                FxVec2 lowPos, cue;
                Tangent(ref rng, contact, w, out lowPos, out cue);
                int low = rng.Range(1, 4);
                Ball[] balls = Empty();
                if (!Put(balls, Rack.CueBall, cue) || !Put(balls, low, lowPos) || !Put(balls, NineBallRules.NineBall, nine)) return null;
                var paths = new[] { cue, contact, ghost9, nine, pc };
                if (!Others(ref rng, balls, paths, Numbers(low + 1, 8), rng.Range(1, 2))) return null;
                int ideal = Angle(contact - cue);
                return Finish(balls, NineBallRules.NineBall, low, pocket, ideal, -rng.Range(0, 350), new[] { 450, 600, 750 }, _step, NineBallRules.NineBall, false);
            }

            // ------------------------------------------------ pyramid

            /// <summary>A numbered ball in front of a narrow pocket, the striker behind its ghost, a few balls around.</summary>
            private DailyPuzzle CalledPocket(ref Rng rng)
            {
                int pocket = rng.Range(0, 5);
                FxVec2 pc = _t.Pockets[pocket].Center;
                FxVec2 target;
                if (!NearPocket(ref rng, pocket, 140000, 600000, out target)) return null;
                FxVec2 line = (pc - target).Normalized();
                FxVec2 ghost = target - line * _diam;
                int aim = FxTrig.Atan2(line.Y, line.X) + Cut(ref rng, 300);
                FxVec2 cue = ghost - FxTrig.Direction(aim) * Span(ref rng, 220000, 700000);
                int n = rng.Range(1, 15);
                Ball[] balls = Empty();
                if (!Put(balls, Rack.CueBall, cue) || !Put(balls, n, target)) return null;
                var free = new List<int>();
                for (int i = 1; i <= 15; i++) if (i != n) free.Add(i);
                if (!Skim(ref rng, balls, cue, ghost, free)) return null;
                if (!Others(ref rng, balls, new[] { cue, ghost, target, pc }, free, rng.Range(2, 4))) return null;
                return Finish(balls, n, -1, pocket, Angle(ghost - cue), 0, new[] { 380, 520, 680 }, _step, n, false);
            }

            /// <summary>Svoyak: the striker stunned off a ball along the tangent line into the pocket.</summary>
            private DailyPuzzle Svoyak(ref Rng rng)
            {
                int pocket = rng.Range(0, 5);
                FxVec2 pc = _t.Pockets[pocket].Center;
                FxVec2 contact;
                if (!NearPocket(ref rng, pocket, 160000, 430000, out contact)) return null;
                FxVec2 w = (pc - contact).Normalized();
                FxVec2 objPos, cue;
                Tangent(ref rng, contact, w, out objPos, out cue);
                int n = rng.Range(1, 15);
                Ball[] balls = Empty();
                if (!Put(balls, Rack.CueBall, cue) || !Put(balls, n, objPos)) return null;
                var free = new List<int>();
                for (int i = 1; i <= 15; i++) if (i != n) free.Add(i);
                if (!Others(ref rng, balls, new[] { cue, contact, pc }, free, rng.Range(1, 3))) return null;
                return Finish(balls, Rack.CueBall, -1, pocket, Angle(contact - cue), -rng.Range(100, 450), new[] { 450, 600, 750 }, _step, Rack.CueBall, true);
            }

            // ------------------------------------------------ snooker

            /// <summary>A red (or, with the reds gone, the colour on) in front of a pocket, the colours on their spots.</summary>
            private DailyPuzzle SnookerPot(ref Rng rng, bool colour)
            {
                int pocket = rng.Range(0, 5);
                FxVec2 pc = _t.Pockets[pocket].Center;
                FxVec2 target;
                if (!NearPocket(ref rng, pocket, 120000, 560000, out target)) return null;
                FxVec2 line = (pc - target).Normalized();
                FxVec2 ghost = target - line * _diam;
                int aim = FxTrig.Atan2(line.Y, line.X) + Cut(ref rng, 300);
                FxVec2 cue = ghost - FxTrig.Direction(aim) * Span(ref rng, 200000, 750000);
                Ball[] balls = Empty();
                int on = colour ? rng.Range(SnookerRules.Yellow, SnookerRules.Black) : rng.Range(1, SnookerRules.Reds);
                if (!Put(balls, Rack.CueBall, cue) || !Put(balls, on, target)) return null;
                var paths = new[] { cue, ghost, target, pc };
                // the colours still up sit on their spots, and must leave the shot open
                for (int c = colour ? on + 1 : SnookerRules.Yellow; c <= SnookerRules.Black; c++)
                {
                    FxVec2 s = SnookerRules.Spot(_t, _p, c);
                    if (InWay(paths, s) || !Put(balls, c, s)) return null;
                }
                if (!colour)
                {
                    var free = new List<int>();
                    for (int i = 1; i <= SnookerRules.Reds; i++) if (i != on) free.Add(i);
                    if (!Skim(ref rng, balls, cue, ghost, free)) return null;
                    if (!Others(ref rng, balls, paths, free, rng.Range(2, 5))) return null;
                }
                return Finish(balls, on, -1, pocket, Angle(ghost - cue), 0, new[] { 380, 520, 680 }, _step, on, false);
            }

            /// <summary>Snookered: the cue ball tight behind a colour, the reds in its shadow; out off one cushion.</summary>
            private DailyPuzzle Escape(ref Rng rng)
            {
                Fx m = _diam * Fx.FromInt(3);
                var cue = new FxVec2(Fx.FromMicro(rng.Range(-460000, 460000)), Fx.FromMicro(rng.Range(-920000, 920000)));
                if (!Inside(cue, m)) return null;
                int phi = rng.Range(0, 359) * Degree;
                FxVec2 dir = FxTrig.Direction(phi);
                int blocker = rng.Range(SnookerRules.Yellow, SnookerRules.Black);
                FxVec2 bpos = cue + dir * (_diam + Fx.FromMicro(rng.Range(3000, 40000)));
                Ball[] balls = Empty();
                if (!Put(balls, Rack.CueBall, cue) || !Put(balls, blocker, bpos)) return null;
                int reds = rng.Range(1, 3);
                for (int k = 1; k <= reds; k++)
                {
                    int off = rng.Range(-25, 25) * Degree / 10;
                    FxVec2 rp = cue + FxTrig.Direction(phi + off) * ((bpos - cue).Length + Span(ref rng, 120000, 700000));
                    if (!Put(balls, k, rp)) return null;
                }
                for (int c = SnookerRules.Yellow; c <= SnookerRules.Black; c++)
                    if (c != blocker) { FxVec2 s = SnookerRules.Spot(_t, _p, c); if (Clear(balls, s)) Put(balls, c, s); }
                if (!Snookered(balls)) return null;

                // the ways out: each red's mirror image in each of the four cushions
                Fx ex = _t.HalfWidth - _r, ey = _t.HalfLength - _r;
                int step = Degree * 2 / 5;
                for (int k = 1; k <= reds; k++)
                {
                    FxVec2 rp = balls[k].Pos;
                    var mirrors = new[]
                    {
                        new FxVec2(ex + ex - rp.X, rp.Y), new FxVec2(-ex - ex - rp.X, rp.Y),
                        new FxVec2(rp.X, ey + ey - rp.Y), new FxVec2(rp.X, -ey - ey - rp.Y),
                    };
                    foreach (FxVec2 mp in mirrors)
                    {
                        int ideal = Angle(mp - cue);
                        int[] tries = { 0, step, -step };
                        foreach (int t in tries)
                        {
                            var probe = new Shot(ideal + t, 450, 0, 0);
                            if (!Works(balls, probe, k, -1, PuzzleKind.Escape)) continue;
                            DailyPuzzle d = GridFrom(balls, k, blocker, -1, ideal + t, 0, new[] { 300, 450, 600 }, step);
                            if (d != null) return d;
                        }
                    }
                }
                return null;
            }

            /// <summary>No red can be hit straight: every line of the cue ball onto a red meets another ball first.</summary>
            private bool Snookered(Ball[] balls)
            {
                FxVec2 cue = balls[Rack.CueBall].Pos;
                Fx reach = _diam, reachSq = _diam * _diam;
                for (int o = 1; o <= SnookerRules.Reds; o++)
                {
                    if (!balls[o].OnTable) continue;
                    FxVec2 w = balls[o].Pos - cue;
                    Fx dSq = w.LengthSq;
                    if (dSq <= reachSq) return false;
                    int baseAngle = Angle(w);
                    int half = FxTrig.Atan2(reach, Fx.Sqrt(dSq - reachSq));
                    for (int k = -15; k <= 15; k++)
                    {
                        FxVec2 u = FxTrig.Direction(baseAngle + (int)((long)half * k / 16));
                        int first = -1; Fx best = Fx.FromInt(100);
                        for (int b = 1; b < balls.Length; b++)
                        {
                            if (!balls[b].OnTable) continue;
                            FxVec2 v = balls[b].Pos - cue;
                            Fx t = FxVec2.Dot(v, u);
                            if (t.Raw <= 0) continue;
                            Fx perpSq = v.LengthSq - t * t;
                            if (perpSq >= reachSq) continue;
                            Fx entry = t - Fx.Sqrt(reachSq - perpSq);
                            if (entry < best) { best = entry; first = b; }
                        }
                        if (SnookerRules.IsRed(first)) return false;
                    }
                }
                return true;
            }

            // ------------------------------------------------ the physics decides

            /// <summary>
            /// Solves the aim by playing it (secant on where <paramref name="watch"/> heads, so throw and cut are in it),
            /// checks the result at the middle strength, then plays the grid around it.
            /// </summary>
            private DailyPuzzle Finish(Ball[] balls, int target, int via, int pocket, int ideal, int spinY, int[] powers, int step, int watch, bool afterTouch)
            {
                FxVec2 pc = _t.Pockets[pocket].Center;
                int mid = powers[1];
                var probe = new Shot(ideal, mid, 0, spinY);
                int aim = SolveAim(balls, probe, watch, afterTouch, pc);
                if (aim == int.MinValue) return null;
                if (!Works(balls, new Shot(aim, mid, 0, spinY), target, pocket, _kind)) return null;
                return GridFrom(balls, target, via, pocket, aim, spinY, powers, step);
            }

            private DailyPuzzle GridFrom(Ball[] balls, int target, int via, int pocket, int aim, int spinY, int[] powers, int step)
            {
                var good = new List<Shot>();
                foreach (int power in powers)
                    for (int off = -6; off <= 6; off++)
                    {
                        var shot = new Shot(aim + off * step, power, 0, spinY);
                        if (Works(balls, shot, target, pocket, _kind)) good.Add(shot);
                    }
                if (good.Count < MinSolutions) return null;
                return new DailyPuzzle(_game, _day, _kind, target, via, pocket, balls, good[good.Count / 2], good.Count, _band);
            }

            private bool Works(Ball[] balls, Shot shot, int target, int pocket, PuzzleKind kind)
            {
                var copy = (Ball[])balls.Clone();
                var sim = new ShotSim(_t, _p, copy);
                sim.Strike(shot);
                sim.RunToRest();
                return Judge(_game, kind, target, pocket, _t, _p, copy, sim.Events, shot);
            }

            /// <summary>The aim that sends <paramref name="watch"/> at the pocket centre; int.MinValue when it never moves.</summary>
            private int SolveAim(Ball[] balls, Shot probe, int watch, bool afterTouch, FxVec2 pc)
            {
                int a0 = probe.Angle, ideal = probe.Angle;
                long e0 = Error(balls, probe, watch, afterTouch, pc);
                if (e0 == long.MinValue) return int.MinValue;
                int a1 = a0 + Degree / 10;
                long e1 = Error(balls, new Shot(a1, probe.Power, probe.SpinX, probe.SpinY), watch, afterTouch, pc);
                if (e1 == long.MinValue) return a0;
                int best = Abs64(e0) <= Abs64(e1) ? a0 : a1;
                long bestErr = Abs64(e0) <= Abs64(e1) ? Abs64(e0) : Abs64(e1);
                for (int i = 0; i < 6 && bestErr > Degree / 200; i++)
                {
                    if (e1 == e0) break;
                    long next = a1 - e1 * (a1 - a0) / (e1 - e0);
                    if (next > ideal + 4 * Degree) next = ideal + 4 * Degree;
                    if (next < ideal - 4 * Degree) next = ideal - 4 * Degree;
                    a0 = a1; e0 = e1;
                    a1 = (int)next;
                    e1 = Error(balls, new Shot(a1, probe.Power, probe.SpinX, probe.SpinY), watch, afterTouch, pc);
                    if (e1 == long.MinValue) break;
                    if (Abs64(e1) < bestErr) { bestErr = Abs64(e1); best = a1; }
                }
                return best;
            }

            private static long Abs64(long v) { return v < 0 ? -v : v; }

            /// <summary>
            /// Plays the shot and measures the heading of <paramref name="watch"/> (from its start, or from where it touched
            /// another ball) once it has run part of the way to the pocket, against the line to the pocket centre.
            /// </summary>
            private long Error(Ball[] balls, Shot shot, int watch, bool afterTouch, FxVec2 pc)
            {
                var copy = (Ball[])balls.Clone();
                var sim = new ShotSim(_t, _p, copy);
                sim.Strike(shot);
                bool armed = !afterTouch;
                FxVec2 from = copy[watch].Pos;
                Fx dist = afterTouch ? (pc - from).Length : Fx.FromMicro(25000);
                bool distSet = !afterTouch;
                int seen = 0, limit = ShotSim.MaxSeconds * _p.StepsPerSecond;
                for (int n = 0; n < limit; n++)
                {
                    bool moving = sim.Step();
                    for (; seen < sim.Events.Count; seen++)
                    {
                        SimEvent e = sim.Events[seen];
                        if (!armed && e.Type == SimEventType.BallBall && (e.A == watch || e.B == watch))
                        {
                            armed = true; from = copy[watch].Pos;
                        }
                        else if (armed && e.A == watch && e.Type != SimEventType.BallBall)
                            return Heading(copy[watch].Pos, from, pc);
                    }
                    if (armed && !distSet) { dist = new Fx((pc - from).Length.Raw * 3 / 5); distSet = true; }
                    if (armed && (copy[watch].Pos - from).LengthSq >= dist * dist) return Heading(copy[watch].Pos, from, pc);
                    if (!moving) break;
                }
                return armed ? Heading(copy[watch].Pos, from, pc) : long.MinValue;
            }

            private static long Heading(FxVec2 at, FxVec2 from, FxVec2 pc)
            {
                FxVec2 d = at - from;
                if (d.IsZero) return long.MinValue;
                int x = (Angle(d) - Angle(pc - from)) & (FxTrig.FullTurn - 1);
                if (x >= FxTrig.FullTurn / 2) x -= FxTrig.FullTurn;
                return x;
            }

            // ------------------------------------------------ layout helpers

            /// <summary>
            /// A distance in [min, max] micrometres, leaning to the day's band: easy days short, hard days long (and a
            /// little past max), so the week's difficulty comes from the layouts, not only from picking among them.
            /// </summary>
            private Fx Span(ref Rng rng, int min, int max)
            {
                int w = max - min;
                int lo = _band == 1 ? min : _band == 2 ? min + w / 5 : min + w * 9 / 20;
                int hi = _band == 1 ? min + w * 11 / 20 : _band == 2 ? min + w * 4 / 5 : max + w * 3 / 20;
                return Fx.FromMicro(rng.Range(lo, hi));
            }

            /// <summary>A cut of up to <paramref name="tenths"/> tenths of a degree either way, thin on hard days.</summary>
            private int Cut(ref Rng rng, int tenths)
            {
                int lo = _band == 1 ? 0 : _band == 2 ? tenths / 5 : tenths / 2;
                int hi = _band == 1 ? tenths / 2 : _band == 2 ? tenths * 4 / 5 : tenths * 23 / 20;
                int a = rng.Range(lo, hi);
                return (rng.Range(0, 1) == 0 ? a : -a) * Degree / 10;
            }

            private Ball[] Empty()
            {
                var balls = new Ball[_count];
                for (int i = 0; i < balls.Length; i++) { balls[i].OnTable = false; balls[i].Pocket = -1; }
                return balls;
            }

            /// <summary>A point in front of a pocket, a little off the straight line into the table.</summary>
            private bool NearPocket(ref Rng rng, int pocket, int minMicro, int maxMicro, out FxVec2 pos)
            {
                FxVec2 pc = _t.Pockets[pocket].Center;
                FxVec2 inward = pocket >= 4 ? new FxVec2(pc.X.Raw > 0 ? -Fx.One : Fx.One, Fx.Zero) : (-pc).Normalized();
                int spread = pocket >= 4 ? 35 : 22;
                int a = FxTrig.Atan2(inward.Y, inward.X) + rng.Range(-spread * 10, spread * 10) * Degree / 10;
                pos = pc + FxTrig.Direction(a) * Span(ref rng, minMicro, maxMicro);
                return Inside(pos, _diam);
            }

            /// <summary>
            /// A stun off a ball along the tangent line: the striker touches at <paramref name="contact"/> and leaves along
            /// <paramref name="w"/>; the ball it hits sits across the tangent; the striker comes in at a 35..60 degree cut.
            /// </summary>
            private void Tangent(ref Rng rng, FxVec2 contact, FxVec2 w, out FxVec2 obj, out FxVec2 striker)
            {
                FxVec2 n = rng.Range(0, 1) == 0 ? new FxVec2(-w.Y, w.X) : new FxVec2(w.Y, -w.X);
                obj = contact + n * _diam;
                int theta = rng.Range(35, 60) * Degree;
                FxVec2 c = FxTrig.Direction(theta);                    // (cos, sin) of the cut
                FxVec2 approach = n * c.X + w * c.Y;
                striker = contact - approach * Span(ref rng, 150000, 480000);
            }

            /// <summary>
            /// Hard days: one ball of <paramref name="pool"/> just beside the cue ball's line a-b, a few millimetres clear
            /// of it, so the shot must be threaded past it. Other days nothing.
            /// </summary>
            private bool Skim(ref Rng rng, Ball[] balls, FxVec2 a, FxVec2 b, List<int> pool)
            {
                if (_band < 3 || pool.Count == 0) return true;
                FxVec2 d = b - a;
                if (d.LengthSq < _diam * _diam * Fx.FromInt(16)) return true;   // too short a line to thread
                FxVec2 u = d.Normalized();
                FxVec2 side = rng.Range(0, 1) == 0 ? new FxVec2(-u.Y, u.X) : new FxVec2(u.Y, -u.X);
                FxVec2 at = a + d * Fx.FromMicro(rng.Range(350000, 750000)) + side * (_diam + Fx.FromMicro(rng.Range(1500, 9000)));
                int n = pool[rng.Range(0, pool.Count - 1)];
                if (!Put(balls, n, at)) return false;
                pool.Remove(n);
                return true;
            }

            private bool Inside(FxVec2 pos, Fx margin)
            {
                return Fx.Abs(pos.X) < _t.HalfWidth - margin && Fx.Abs(pos.Y) < _t.HalfLength - margin;
            }

            private bool Clear(Ball[] balls, FxVec2 pos)
            {
                Fx min = _diam + Fx.FromMicro(2000);
                for (int i = 0; i < balls.Length; i++)
                    if (balls[i].OnTable && (balls[i].Pos - pos).LengthSq < min * min) return false;
                return true;
            }

            private bool Put(Ball[] balls, int n, FxVec2 pos)
            {
                if (!Inside(pos, _diam) || !Clear(balls, pos)) return false;
                balls[n].OnTable = true; balls[n].Pos = pos; balls[n].Pocket = -1;
                return true;
            }

            private bool InWay(FxVec2[] path, FxVec2 pos)
            {
                Fx keep = _diam * Fx.FromMicro(1600000);
                for (int i = 0; i + 1 < path.Length; i++) if (Near(path[i], path[i + 1], pos, keep)) return true;
                return false;
            }

            private static List<int> Numbers(int from, int to)
            {
                var l = new List<int>();
                for (int i = from; i <= to; i++) l.Add(i);
                return l;
            }

            /// <summary>A few more balls of <paramref name="pool"/> about the table, clear of each other and of the shot's lines.</summary>
            private bool Others(ref Rng rng, Ball[] balls, FxVec2[] path, List<int> pool, int count)
            {
                Fx spaced = _diam * Fx.FromInt(3);
                int hx = (int)(_t.HalfWidth.Raw * 1000000 / Fx.OneRaw), hy = (int)(_t.HalfLength.Raw * 1000000 / Fx.OneRaw);
                for (int k = 0; k < count && pool.Count > 0; k++)
                {
                    int n = pool[rng.Range(0, pool.Count - 1)];
                    pool.Remove(n);
                    bool placed = false;
                    for (int t = 0; t < 40 && !placed; t++)
                    {
                        var pos = new FxVec2(Fx.FromMicro(rng.Range(-hx, hx)), Fx.FromMicro(rng.Range(-hy, hy)));
                        if (!Inside(pos, _diam) || InWay(path, pos)) continue;
                        bool ok = true;
                        for (int i = 0; i < balls.Length && ok; i++)
                            if (balls[i].OnTable && (balls[i].Pos - pos).LengthSq < spaced * spaced) ok = false;
                        if (!ok) continue;
                        balls[n].OnTable = true; balls[n].Pos = pos; balls[n].Pocket = -1;
                        placed = true;
                    }
                    if (!placed) return false;
                }
                return true;
            }

            private static int Angle(FxVec2 v) { return FxTrig.Atan2(v.Y, v.X); }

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
}
