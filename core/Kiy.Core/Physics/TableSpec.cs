using System.Collections.Generic;

namespace Kiy.Core
{
    /// <summary>One straight piece of cushion. Balls live on the side the normal points to.</summary>
    public struct CushionSegment
    {
        public FxVec2 A, B;
        public FxVec2 Dir;     // unit, A to B
        public FxVec2 Normal;  // unit, towards the playing side
        public Fx Length;
    }

    public struct Pocket
    {
        public FxVec2 Center;
        public Fx Radius;      // a ball whose centre comes this close has dropped
    }

    /// <summary>
    /// Table shape seen from above. Origin is the table centre, X runs across (short side),
    /// Y runs along (long side), so the table stands upright on a portrait screen.
    /// </summary>
    public sealed class TableSpec
    {
        public Fx HalfWidth, HalfLength;   // playing surface between cushion noses
        public CushionSegment[] Cushions;
        public Pocket[] Pockets;           // 0-3 corners (BL, BR, TL, TR), 4-5 sides (L, R)

        /// <summary>9-foot pool table: 1.27 m x 2.54 m playing surface.</summary>
        public static TableSpec Pool9Ft()
        {
            return Build(
                halfWidth: Fx.FromMicro(635000), halfLength: Fx.FromMicro(1270000),
                cornerCut: Fx.FromMicro(86000),        // rail ends this far from the corner (mouth ~122 mm)
                cornerJawX: Fx.FromMicro(47300), cornerJawY: Fx.FromMicro(36900),   // 60 mm jaw turned 38 degrees
                cornerPocketOffset: Fx.FromMicro(10000), cornerPocketRadius: Fx.FromMicro(46000),
                sideHalfMouth: Fx.FromMicro(66000),    // side pocket mouth 132 mm
                sideJawOut: Fx.FromMicro(38800), sideJawIn: Fx.FromMicro(9700),     // 40 mm jaw turned 76 degrees
                sidePocketOffset: Fx.FromMicro(50000), sidePocketRadius: Fx.FromMicro(43000));
        }

        /// <summary>
        /// The table the game is played on. Proportions of a 7-foot table (0.92 m x 1.84 m), so on a
        /// phone the balls read large against the table. Pocket mouths follow a 7-foot table's spec:
        /// about 116 mm (2 balls) at the corners and 124 mm (2.2 balls) at the sides. With the earlier
        /// 1.85-ball corners a full break dropped only 0.5 balls on average.
        /// </summary>
        public static TableSpec Game()
        {
            return Build(
                halfWidth: Fx.FromMicro(460000), halfLength: Fx.FromMicro(920000),
                cornerCut: Fx.FromMicro(82000),
                cornerJawX: Fx.FromMicro(43660), cornerJawY: Fx.FromMicro(34130),
                cornerPocketOffset: Fx.FromMicro(12000), cornerPocketRadius: Fx.FromMicro(44000),
                sideHalfMouth: Fx.FromMicro(62000),
                sideJawOut: Fx.FromMicro(34000), sideJawIn: Fx.FromMicro(8500),
                sidePocketOffset: Fx.FromMicro(45000), sidePocketRadius: Fx.FromMicro(40000));
        }

        /// <summary>
        /// Russian pyramid on the same bed as <see cref="Game"/>, with the narrow pockets the game is known for: the
        /// corner mouth is about 1.15 balls (68 mm) wide, the side mouth about 1.35, so only a clean shot drops.
        /// </summary>
        public static TableSpec Pyramid()
        {
            return Build(
                halfWidth: Fx.FromMicro(460000), halfLength: Fx.FromMicro(920000),
                cornerCut: Fx.FromMicro(62000),
                cornerJawX: Fx.FromMicro(33000), cornerJawY: Fx.FromMicro(25800),
                cornerPocketOffset: Fx.FromMicro(14000), cornerPocketRadius: Fx.FromMicro(42000),
                sideHalfMouth: Fx.FromMicro(46000),
                sideJawOut: Fx.FromMicro(30000), sideJawIn: Fx.FromMicro(7000),
                sidePocketOffset: Fx.FromMicro(46000), sidePocketRadius: Fx.FromMicro(40000));
        }

        /// <summary>
        /// Snooker on the same 2:1 bed, to the proportions of a 12-foot table for its spots and the D, with the
        /// rounded, narrow pockets of the game: the corner mouth about 1.6 balls (48 mm) wide, the side about 1.75.
        /// </summary>
        public static TableSpec Snooker()
        {
            return Build(
                halfWidth: Fx.FromMicro(460000), halfLength: Fx.FromMicro(920000),
                cornerCut: Fx.FromMicro(54500),
                cornerJawX: Fx.FromMicro(29000), cornerJawY: Fx.FromMicro(22700),
                cornerPocketOffset: Fx.FromMicro(12000), cornerPocketRadius: Fx.FromMicro(36000),
                sideHalfMouth: Fx.FromMicro(42000),
                sideJawOut: Fx.FromMicro(27000), sideJawIn: Fx.FromMicro(6300),
                sidePocketOffset: Fx.FromMicro(42000), sidePocketRadius: Fx.FromMicro(36000));
        }

        private static TableSpec Build(Fx halfWidth, Fx halfLength, Fx cornerCut, Fx cornerJawX, Fx cornerJawY,
            Fx cornerPocketOffset, Fx cornerPocketRadius, Fx sideHalfMouth, Fx sideJawOut, Fx sideJawIn,
            Fx sidePocketOffset, Fx sidePocketRadius)
        {
            var t = new TableSpec { HalfWidth = halfWidth, HalfLength = halfLength };
            var segs = new List<CushionSegment>();
            var pockets = new Pocket[6];
            Fx hx = halfWidth, hy = halfLength, zero = Fx.Zero;
            FxVec2 centre = FxVec2.Zero;

            // Everything is built for the +X/+Y quarter and mirrored with sx, sy.
            int corner = 0;
            for (int my = 0; my < 2; my++)
            {
                for (int mx = 0; mx < 2; mx++)
                {
                    Fx sx = mx == 0 ? -Fx.One : Fx.One, sy = my == 0 ? -Fx.One : Fx.One;
                    var pocket = new FxVec2(sx * (hx + cornerPocketOffset), sy * (hy + cornerPocketOffset));
                    pockets[corner++] = new Pocket { Center = pocket, Radius = cornerPocketRadius };

                    var endRail = new FxVec2(sx * (hx - cornerCut), sy * hy);   // where the end rail stops
                    var sideRail = new FxVec2(sx * hx, sy * (hy - cornerCut));  // where the side rail stops

                    // half of the end rail (the other half comes from the mirrored quarter)
                    segs.Add(Segment(new FxVec2(zero, sy * hy), endRail, centre));
                    // side rail from the side pocket up to the corner
                    segs.Add(Segment(new FxVec2(sx * hx, sy * sideHalfMouth), sideRail, centre));
                    // corner jaws
                    segs.Add(Segment(endRail, new FxVec2(endRail.X + sx * cornerJawX, endRail.Y + sy * cornerJawY), pocket));
                    segs.Add(Segment(sideRail, new FxVec2(sideRail.X + sx * cornerJawY, sideRail.Y + sy * cornerJawX), pocket));
                    // side pocket jaw on this quarter
                    var sidePocket = new FxVec2(sx * (hx + sidePocketOffset), zero);
                    var jawStart = new FxVec2(sx * hx, sy * sideHalfMouth);
                    segs.Add(Segment(jawStart, new FxVec2(jawStart.X + sx * sideJawOut, jawStart.Y - sy * sideJawIn), sidePocket));
                }
            }
            pockets[4] = new Pocket { Center = new FxVec2(-(hx + sidePocketOffset), zero), Radius = sidePocketRadius };
            pockets[5] = new Pocket { Center = new FxVec2(hx + sidePocketOffset, zero), Radius = sidePocketRadius };

            t.Cushions = segs.ToArray();
            t.Pockets = pockets;
            return t;
        }

        private static CushionSegment Segment(FxVec2 a, FxVec2 b, FxVec2 playSide)
        {
            FxVec2 d = b - a;
            Fx len = d.Length;
            FxVec2 dir = new FxVec2(d.X / len, d.Y / len);
            FxVec2 n = new FxVec2(-dir.Y, dir.X);
            if (FxVec2.Dot(playSide - a, n).Raw < 0) n = -n;
            return new CushionSegment { A = a, B = b, Dir = dir, Normal = n, Length = len };
        }
    }
}
