using System.Collections.Generic;

namespace Kiy.Core
{
    /// <summary>
    /// Simulates one stroke from the cue hit until every ball is at rest.
    /// The server runs it to the end in one go; the client calls <see cref="Step"/> as time passes
    /// to animate exactly the same motion.
    ///
    /// Model: balls slide then roll on the cloth (friction with full 3-axis spin), ball-ball impacts
    /// with restitution and friction (throw, spin transfer), cushions with restitution and side-spin
    /// effect, pockets with jaws. Each fixed step is split at the exact moment of every impact, so
    /// contact geometry does not depend on the step size.
    /// </summary>
    public sealed class ShotSim
    {
        public const int MaxSeconds = 60;
        private const int MaxImpactsPerStep = 64;

        public readonly Ball[] Balls;
        public readonly TableSpec Table;
        public readonly PhysicsParams P;
        public readonly List<SimEvent> Events = new List<SimEvent>();
        public int StepCount { get; private set; }

        // derived constants
        private readonly Fx _r, _dt, _diamSq, _rSq, _slideDv, _slideDw, _slideEnd, _rollDv, _spinDw, _invR;
        private readonly Fx _twoSevenths, _fiveOverSevenR, _fiveOverTwoR, _oneSeventh, _twoOverSeven;
        private readonly Fx _slipEpsSq, _soundMinSpeed, _outX, _outY, _shelfStopSq;
        private readonly Fx[] _reach;

        // contacts solved together in one impact
        private const int MaxContacts = 48, SolverIterations = 24;
        private readonly int[] _cA = new int[MaxContacts], _cB = new int[MaxContacts];
        private readonly FxVec2[] _cN = new FxVec2[MaxContacts];
        private readonly Fx[] _cLambda = new Fx[MaxContacts], _cSpeed = new Fx[MaxContacts];
        private readonly Fx[] _cFx = new Fx[MaxContacts], _cFy = new Fx[MaxContacts], _cFz = new Fx[MaxContacts];
        private readonly Fx _touchGap, _touchTol;
        private int _contacts;

        public ShotSim(TableSpec table, PhysicsParams p, Ball[] balls)
        {
            Table = table; P = p; Balls = balls;
            _reach = new Fx[balls.Length];
            _r = p.BallRadius; _dt = p.Dt;
            _rSq = _r * _r;
            _diamSq = (_r + _r) * (_r + _r);
            _invR = Fx.One / _r;
            Fx seven = Fx.FromInt(7), five = Fx.FromInt(5), two = Fx.Two;
            Fx muG = p.SlideFriction * p.Gravity;
            _slideDv = muG * _dt;                                 // speed lost per step while sliding
            _slideDw = five * muG * _dt / (two * _r);             // spin gained per step while sliding
            _slideEnd = Fx.FromRatio(7, 2) * _slideDv;            // slip speed that dies within one step
            _rollDv = p.RollFriction * p.Gravity * _dt;
            _spinDw = p.SpinDecel * _dt;
            _twoSevenths = Fx.FromRatio(2, 7);
            _twoOverSeven = _twoSevenths;
            _oneSeventh = Fx.FromRatio(1, 7);
            _fiveOverSevenR = five / (seven * _r);
            _fiveOverTwoR = five / (two * _r);
            Fx slipEps = Fx.FromMicro(10);
            _slipEpsSq = slipEps * slipEps;
            _soundMinSpeed = Fx.FromMicro(20000);
            _touchGap = Fx.FromMicro(50);                         // pairs this close count as touching
            _touchTol = (_r + _r) * _touchGap * Fx.Two;
            _outX = table.HalfWidth + Fx.FromMicro(200000);
            _outY = table.HalfLength + Fx.FromMicro(200000);
            Fx shelfStop = Fx.FromMicro(50000);
            _shelfStopSq = shelfStop * shelfStop;
        }

        /// <summary>Applies the cue hit to the struck ball (the cue ball, or in free pyramid the ball the player chose).</summary>
        public void Strike(Shot shot)
        {
            int power = shot.Power < 1 ? 1 : (shot.Power > 1000 ? 1000 : shot.Power);
            int sx = Clamp1000(shot.SpinX), sy = Clamp1000(shot.SpinY);

            FxVec2 dir = FxTrig.Direction(shot.Angle);
            Fx speed = P.MaxCueSpeed * Fx.FromRatio(power, 1000);

            // tip offset as a fraction of the radius, kept inside the miscue circle
            Fx a = Fx.FromRatio(sx, 1000), b = Fx.FromRatio(sy, 1000);
            Fx lenSq = a * a + b * b;
            if (lenSq > Fx.One)
            {
                Fx len = Fx.Sqrt(lenSq);
                a = a / len; b = b / len;
            }
            a = a * P.MaxTipOffset; b = b * P.MaxTipOffset;

            // A level cue hitting at offset (a, b): omega = 5/(2R) * speed * offset
            Fx k = Fx.FromRatio(5, 2) * speed * _invR;
            int s = shot.Ball >= 0 && shot.Ball < Balls.Length && Balls[shot.Ball].OnTable ? shot.Ball : Rack.CueBall;
            Balls[s].Vel = dir * speed;
            Balls[s].Wz = k * a;
            Balls[s].Wx = -(k * b * dir.Y);
            Balls[s].Wy = k * b * dir.X;
        }

        public bool AnyMoving
        {
            get
            {
                for (int i = 0; i < Balls.Length; i++) if (Balls[i].IsMoving) return true;
                return false;
            }
        }

        /// <summary>Runs until rest. Returns the number of steps taken.</summary>
        public int RunToRest()
        {
            int limit = MaxSeconds * P.StepsPerSecond, start = StepCount;
            while (StepCount - start < limit && Step()) { }
            if (AnyMoving)
            {
                for (int i = 0; i < Balls.Length; i++)
                {
                    Balls[i].Vel = FxVec2.Zero;
                    Balls[i].Wx = Balls[i].Wy = Balls[i].Wz = Fx.Zero;
                }
            }
            return StepCount - start;
        }

        /// <summary>Advances one fixed step. Returns true while any ball still moves.</summary>
        public bool Step()
        {
            var balls = Balls;
            for (int i = 0; i < balls.Length; i++)
            {
                if (balls[i].IsMoving) ApplyCloth(ref balls[i]);
                _reach[i] = (Fx.Abs(balls[i].Vel.X) + Fx.Abs(balls[i].Vel.Y)) * _dt;
            }

            Fx remaining = _dt;
            for (int iter = 0; iter < MaxImpactsPerStep; iter++)
            {
                Fx best = remaining;
                int kind = 0, ia = -1, ib = -1;
                FxVec2 normal = FxVec2.Zero;

                FindBallImpact(ref best, ref kind, ref ia, ref ib);
                FindCushionImpact(ref best, ref kind, ref ia, ref normal);

                if (best.Raw > 0)
                {
                    for (int i = 0; i < balls.Length; i++)
                        if (balls[i].OnTable && !balls[i].Vel.IsZero) balls[i].Pos = balls[i].Pos + balls[i].Vel * best;
                }
                if (kind == 0) break;

                if (kind == 1) ResolveBalls(ia, ib); else { ResolveCushion(ia, normal); UpdateReach(ia); }
                remaining = remaining - best;
                if (remaining.Raw < 0) break;
            }

            DropPocketed();
            StepCount++;
            return AnyMoving;
        }

        private void UpdateReach(int i)
        {
            _reach[i] = (Fx.Abs(Balls[i].Vel.X) + Fx.Abs(Balls[i].Vel.Y)) * _dt;
        }

        // ---------------------------------------------------------------- cloth

        private void ApplyCloth(ref Ball b)
        {
            // velocity of the point touching the cloth
            Fx ux = b.Vel.X - _r * b.Wy, uy = b.Vel.Y + _r * b.Wx;
            Fx uu = ux * ux + uy * uy;

            if (uu > _slipEpsSq)
            {
                Fx um = Fx.Sqrt(uu);
                if (um <= _slideEnd)
                {
                    // sliding ends inside this step: land exactly on rolling
                    b.Vel.X = b.Vel.X - _twoSevenths * ux;
                    b.Vel.Y = b.Vel.Y - _twoSevenths * uy;
                    b.Wx = b.Wx - _fiveOverSevenR * uy;
                    b.Wy = b.Wy + _fiveOverSevenR * ux;
                }
                else
                {
                    Fx nx = ux / um, ny = uy / um;
                    b.Vel.X = b.Vel.X - _slideDv * nx;
                    b.Vel.Y = b.Vel.Y - _slideDv * ny;
                    b.Wx = b.Wx - _slideDw * ny;
                    b.Wy = b.Wy + _slideDw * nx;
                }
            }
            else
            {
                Fx vv = b.Vel.LengthSq;
                Fx vm = Fx.Sqrt(vv);
                if (vm <= _rollDv)
                {
                    b.Vel = FxVec2.Zero;
                    b.Wx = Fx.Zero; b.Wy = Fx.Zero;
                }
                else
                {
                    Fx scale = (vm - _rollDv) / vm;
                    b.Vel = b.Vel * scale;
                    b.Wx = -(b.Vel.Y * _invR);
                    b.Wy = b.Vel.X * _invR;
                }
            }

            if (b.Wz.Raw != 0)
            {
                if (Fx.Abs(b.Wz) <= _spinDw) b.Wz = Fx.Zero;
                else b.Wz = b.Wz.Raw > 0 ? b.Wz - _spinDw : b.Wz + _spinDw;
            }
        }

        // ---------------------------------------------------------------- ball against ball

        private void FindBallImpact(ref Fx best, ref int kind, ref int ia, ref int ib)
        {
            var balls = Balls;
            Fx diam = _r + _r;
            for (int i = 0; i < balls.Length; i++)
            {
                if (!balls[i].OnTable) continue;
                bool iMoves = !balls[i].Vel.IsZero;
                for (int j = i + 1; j < balls.Length; j++)
                {
                    if (!balls[j].OnTable) continue;
                    if (!iMoves && balls[j].Vel.IsZero) continue;

                    Fx dx = balls[j].Pos.X - balls[i].Pos.X, dy = balls[j].Pos.Y - balls[i].Pos.Y;
                    Fx range = diam + _reach[i] + _reach[j];
                    if (Fx.Abs(dx) > range || Fx.Abs(dy) > range) continue;

                    Fx wx = balls[j].Vel.X - balls[i].Vel.X, wy = balls[j].Vel.Y - balls[i].Vel.Y;
                    Fx b = dx * wx + dy * wy;
                    if (b.Raw >= 0) continue; // moving apart

                    Fx c = dx * dx + dy * dy - _diamSq;
                    Fx t;
                    if (c.Raw <= 0) t = Fx.Zero;
                    else
                    {
                        Fx a = wx * wx + wy * wy;
                        Fx disc = b * b - a * c;
                        if (disc.Raw < 0) continue;
                        t = c / (Fx.Sqrt(disc) - b);
                    }
                    if (t < best) { best = t; kind = 1; ia = i; ib = j; }
                }
            }
        }

        /// <summary>
        /// Resolves the impact between i and j together with every other pair that is touching and
        /// closing at the same instant. Solving them as one system is what makes a rack break open
        /// evenly: a ball driven into two neighbours shares its push between them instead of giving
        /// everything to whichever pair happens to be processed first.
        /// Normal impulses: compression solved for all contacts at once, then scaled by (1 + restitution).
        /// </summary>
        private void ResolveBalls(int first, int second)
        {
            var balls = Balls;
            _contacts = 0;
            AddContact(first, second);
            for (int i = 0; i < balls.Length; i++)
            {
                if (!balls[i].OnTable) continue;
                for (int j = i + 1; j < balls.Length; j++)
                {
                    if (!balls[j].OnTable || (i == first && j == second)) continue;
                    Fx dx = balls[j].Pos.X - balls[i].Pos.X, dy = balls[j].Pos.Y - balls[i].Pos.Y;
                    Fx reach = _r + _r + _touchGap;
                    if (Fx.Abs(dx) > reach || Fx.Abs(dy) > reach) continue;
                    if (dx * dx + dy * dy - _diamSq > _touchTol) continue;
                    Fx closing = dx * (balls[j].Vel.X - balls[i].Vel.X) + dy * (balls[j].Vel.Y - balls[i].Vel.Y);
                    if (closing.Raw >= 0) continue;
                    AddContact(i, j);
                }
            }

            int count = _contacts;
            for (int k = 0; k < count; k++)
            {
                _cLambda[k] = Fx.Zero;
                _cSpeed[k] = FxVec2.Dot(balls[_cA[k]].Vel - balls[_cB[k]].Vel, _cN[k]);
            }

            // compression: push until no pair is closing any more
            for (int iter = 0; iter < SolverIterations; iter++)
            {
                for (int k = 0; k < count; k++)
                {
                    int i = _cA[k], j = _cB[k];
                    Fx closing = FxVec2.Dot(balls[i].Vel - balls[j].Vel, _cN[k]);
                    Fx lambda = _cLambda[k] + closing * Fx.Half;
                    if (lambda.Raw < 0) lambda = Fx.Zero;
                    Fx d = lambda - _cLambda[k];
                    _cLambda[k] = lambda;
                    balls[i].Vel = balls[i].Vel - _cN[k] * d;
                    balls[j].Vel = balls[j].Vel + _cN[k] * d;
                }
            }
            // restitution
            for (int k = 0; k < count; k++)
            {
                Fx d = _cLambda[k] * P.BallRestitution;
                balls[_cA[k]].Vel = balls[_cA[k]].Vel - _cN[k] * d;
                balls[_cB[k]].Vel = balls[_cB[k]].Vel + _cN[k] * d;
            }

            // friction between the two surfaces (throw and spin transfer), all taken from the same state
            for (int k = 0; k < count; k++)
            {
                int i = _cA[k], j = _cB[k];
                FxVec2 n = _cN[k];
                Fx jn = _cLambda[k] * (Fx.One + P.BallRestitution);
                _cFx[k] = _cFy[k] = _cFz[k] = Fx.Zero;
                if (jn.Raw <= 0) continue;

                Fx relX = balls[i].Vel.X - balls[j].Vel.X, relY = balls[i].Vel.Y - balls[j].Vel.Y;
                Fx vn = relX * n.X + relY * n.Y;
                Fx swx = balls[i].Wx + balls[j].Wx, swy = balls[i].Wy + balls[j].Wy, swz = balls[i].Wz + balls[j].Wz;
                Fx utx = relX - vn * n.X - _r * swz * n.Y;
                Fx uty = relY - vn * n.Y + _r * swz * n.X;
                Fx utz = _r * (swx * n.Y - swy * n.X);
                Fx um = Fx.Sqrt(utx * utx + uty * uty + utz * utz);
                if (um.Raw <= 0) continue;

                Fx jt = Fx.Min(P.BallFriction * jn, um * _oneSeventh);
                _cFx[k] = -(jt * utx / um); _cFy[k] = -(jt * uty / um); _cFz[k] = -(jt * utz / um);
            }
            for (int k = 0; k < count; k++)
            {
                int i = _cA[k], j = _cB[k];
                FxVec2 n = _cN[k];
                Fx fx = _cFx[k], fy = _cFy[k], fz = _cFz[k];
                balls[i].Vel.X = balls[i].Vel.X + fx; balls[i].Vel.Y = balls[i].Vel.Y + fy;
                balls[j].Vel.X = balls[j].Vel.X - fx; balls[j].Vel.Y = balls[j].Vel.Y - fy;
                // both balls get the same spin change: 5/(2R) * (n x f)
                Fx dwx = _fiveOverTwoR * (n.Y * fz);
                Fx dwy = _fiveOverTwoR * -(n.X * fz);
                Fx dwz = _fiveOverTwoR * (n.X * fy - n.Y * fx);
                balls[i].Wx = balls[i].Wx + dwx; balls[i].Wy = balls[i].Wy + dwy; balls[i].Wz = balls[i].Wz + dwz;
                balls[j].Wx = balls[j].Wx + dwx; balls[j].Wy = balls[j].Wy + dwy; balls[j].Wz = balls[j].Wz + dwz;

                UpdateReach(i); UpdateReach(j);
                if (_cSpeed[k] > _soundMinSpeed)
                    Events.Add(new SimEvent { Type = SimEventType.BallBall, Step = StepCount, A = i, B = j, Speed = _cSpeed[k] });
            }
        }

        private void AddContact(int i, int j)
        {
            if (_contacts >= MaxContacts) return;
            FxVec2 n = (Balls[j].Pos - Balls[i].Pos).Normalized();
            if (n.IsZero) n = new FxVec2(Fx.One, Fx.Zero);
            _cA[_contacts] = i; _cB[_contacts] = j; _cN[_contacts] = n;
            _contacts++;
        }

        // ---------------------------------------------------------------- cushions

        private void FindCushionImpact(ref Fx best, ref int kind, ref int ia, ref FxVec2 normal)
        {
            var balls = Balls;
            var segs = Table.Cushions;
            for (int i = 0; i < balls.Length; i++)
            {
                if (!balls[i].OnTable || balls[i].Vel.IsZero) continue;
                FxVec2 p = balls[i].Pos, v = balls[i].Vel;
                Fx margin = _r + _reach[i];
                if (Fx.Abs(p.X) < Table.HalfWidth - margin && Fx.Abs(p.Y) < Table.HalfLength - margin) continue;

                for (int s = 0; s < segs.Length; s++)
                {
                    FxVec2 rel = p - segs[s].A;
                    Fx dist = FxVec2.Dot(rel, segs[s].Normal);
                    Fx vn = FxVec2.Dot(v, segs[s].Normal);

                    if (vn.Raw < 0 && dist > -_r)
                    {
                        Fx gap = dist - _r;
                        if (gap.Raw <= 0 || gap < -(vn * best))
                        {
                            Fx t = gap.Raw <= 0 ? Fx.Zero : gap / -vn;
                            Fx along = FxVec2.Dot(rel + v * t, segs[s].Dir);
                            if (along.Raw >= 0 && along <= segs[s].Length && t < best)
                            {
                                best = t; kind = 2; ia = i; normal = segs[s].Normal;
                                continue;
                            }
                        }
                    }
                    PointImpact(i, p, v, segs[s].A, ref best, ref kind, ref ia, ref normal);
                    PointImpact(i, p, v, segs[s].B, ref best, ref kind, ref ia, ref normal);
                }
            }
        }

        /// <summary>The rounded tip of a cushion: a ball against a fixed point.</summary>
        private void PointImpact(int i, FxVec2 p, FxVec2 v, FxVec2 point, ref Fx best, ref int kind, ref int ia, ref FxVec2 normal)
        {
            FxVec2 d = p - point;
            Fx b = FxVec2.Dot(d, v);
            if (b.Raw >= 0) return;
            Fx c = d.LengthSq - _rSq;
            Fx t;
            if (c.Raw <= 0) t = Fx.Zero;
            else
            {
                Fx a = v.LengthSq;
                Fx disc = b * b - a * c;
                if (disc.Raw < 0) return;
                t = c / (Fx.Sqrt(disc) - b);
            }
            if (t < best)
            {
                FxVec2 n = (d + v * t).Normalized();
                if (n.IsZero) return;
                best = t; kind = 2; ia = i; normal = n;
            }
        }

        private void ResolveCushion(int i, FxVec2 n)
        {
            var balls = Balls;
            Fx vn = FxVec2.Dot(balls[i].Vel, n);
            if (vn.Raw >= 0) return;
            FxVec2 tan = new FxVec2(-n.Y, n.X);
            Fx vt = FxVec2.Dot(balls[i].Vel, tan);

            Fx jn = (Fx.One + P.CushionRestitution) * -vn;
            // slip along the cushion, including side spin
            Fx ut = vt - _r * balls[i].Wz;
            Fx jt = Fx.Min(P.CushionFriction * jn, Fx.Abs(ut) * _twoOverSeven);
            if (ut.Raw > 0) jt = -jt;

            balls[i].Vel = balls[i].Vel + n * jn + tan * jt;
            balls[i].Wz = balls[i].Wz - _fiveOverTwoR * jt;

            // the cushion kills the roll that was carrying the ball into it
            Fx wt = balls[i].Wx * tan.X + balls[i].Wy * tan.Y;
            balls[i].Wx = balls[i].Wx - wt * tan.X;
            balls[i].Wy = balls[i].Wy - wt * tan.Y;

            if (-vn > _soundMinSpeed)
                Events.Add(new SimEvent { Type = SimEventType.Cushion, Step = StepCount, A = i, B = -1, Speed = -vn });
        }

        // ---------------------------------------------------------------- pockets

        private void DropPocketed()
        {
            var balls = Balls;
            var pockets = Table.Pockets;
            Fx hx = Table.HalfWidth, hy = Table.HalfLength;
            for (int i = 0; i < balls.Length; i++)
            {
                if (!balls[i].OnTable || !balls[i].IsMoving) continue;
                FxVec2 p = balls[i].Pos;
                Fx margin = _r + _r + _r;
                if (Fx.Abs(p.X) < hx - margin && Fx.Abs(p.Y) < hy - margin) continue;

                // the pocket this ball is over or in the mouth of: the nearest one
                int k = NearestPocket(p);
                FxVec2 d = p - pockets[k].Center;
                Fx distSq = d.LengthSq;
                Fx back = k >= 4 ? P.SidePocketBack : P.CornerPocketBack;
                bool outside = Fx.Abs(p.X) > hx || Fx.Abs(p.Y) > hy;

                // the back wall of the pocket, behind the cushion line: throws a ball that has not sunk yet back out
                if (back.Raw > 0 && outside && distSq > back * back)
                {
                    Fx dist = Fx.Sqrt(distSq);
                    FxVec2 n = d * (Fx.One / dist);
                    Fx vn = FxVec2.Dot(balls[i].Vel, n);
                    if (vn.Raw > 0)
                    {
                        balls[i].Vel = balls[i].Vel - n * ((Fx.One + P.PocketBackRestitution) * vn);
                        balls[i].Pos = pockets[k].Center + n * back;
                        balls[i].Wx = balls[i].Wy = Fx.Zero;
                        if (vn > _soundMinSpeed)
                            Events.Add(new SimEvent { Type = SimEventType.Cushion, Step = StepCount, A = i, B = -1, Speed = vn });
                    }
                }

                bool drop;
                if (distSq < pockets[k].Radius * pockets[k].Radius)
                {
                    balls[i].Fall = balls[i].Fall + _dt;
                    drop = balls[i].Fall >= P.PocketFallTime;
                }
                else
                {
                    // half sunk on the far side of the hole it keeps falling; back on the cloth it climbs out
                    if (!outside) balls[i].Fall = Fx.Zero;
                    // past the far edge of the world, or, having been over the hole, almost stopped behind the cushion line
                    drop = Fx.Abs(p.X) > _outX || Fx.Abs(p.Y) > _outY
                        || (outside && balls[i].Fall.Raw > 0 && balls[i].Vel.LengthSq < _shelfStopSq);
                }
                if (!drop) continue;

                Fx speed = balls[i].Vel.Length;
                balls[i].OnTable = false;
                balls[i].Pocket = k;
                balls[i].Pos = pockets[k].Center;
                balls[i].Vel = FxVec2.Zero;
                balls[i].Wx = balls[i].Wy = balls[i].Wz = Fx.Zero;
                balls[i].Fall = Fx.Zero;
                Events.Add(new SimEvent { Type = SimEventType.Pocket, Step = StepCount, A = i, B = k, Speed = speed });
            }
        }

        private int NearestPocket(FxVec2 p)
        {
            int best = 0;
            Fx bestD = (p - Table.Pockets[0].Center).LengthSq;
            for (int k = 1; k < Table.Pockets.Length; k++)
            {
                Fx d = (p - Table.Pockets[k].Center).LengthSq;
                if (d < bestD) { bestD = d; best = k; }
            }
            return best;
        }

        // ---------------------------------------------------------------- hash

        /// <summary>Fingerprint of the table. Client and server compare it after every stroke.</summary>
        public ulong Hash()
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < Balls.Length; i++)
            {
                h = Mix(h, Balls[i].OnTable ? 1UL : 0UL);
                h = Mix(h, (ulong)(Balls[i].Pocket + 1));
                h = Mix(h, (ulong)Balls[i].Pos.X.Raw);
                h = Mix(h, (ulong)Balls[i].Pos.Y.Raw);
            }
            return h;
        }

        private static ulong Mix(ulong h, ulong v)
        {
            for (int k = 0; k < 8; k++)
            {
                h ^= v & 0xFF;
                h *= 1099511628211UL;
                v >>= 8;
            }
            return h;
        }

        private static int Clamp1000(int v) { return v < -1000 ? -1000 : (v > 1000 ? 1000 : v); }
    }
}
