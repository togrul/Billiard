using System;
using System.Globalization;

namespace Kiy.Core
{
    /// <summary>
    /// Physical constants of one game type, in SI units (metres, seconds, radians).
    /// Changing any value changes every shot result: it is a deliberate rule change and the
    /// golden shots in shared/golden must be regenerated.
    /// </summary>
    public sealed class PhysicsParams
    {
        public Fx BallRadius;
        public Fx Gravity;
        public Fx SlideFriction;      // cloth, ball sliding
        public Fx RollFriction;       // cloth, ball rolling
        public Fx SpinDecel;          // rad/s^2, side spin dying out on the cloth
        public Fx BallRestitution;
        public Fx BallFriction;       // ball against ball (throw, spin transfer)
        public Fx CushionRestitution;
        public Fx CushionFriction;
        public Fx MaxCueSpeed;        // cue ball speed at full power, m/s
        public Fx MaxTipOffset;       // how far from the centre the tip may hit, fraction of the radius
        // Pockets. A ball whose centre is over the hole starts to fall; it is gone once it has been over the hole for
        // PocketFallTime. Until then the pocket's back wall (ball centre at most *PocketBack from the pocket centre)
        // throws it back with PocketBackRestitution, so a fast ball, above all one coming in at an angle, can rattle
        // back out over the lip, while a slow one sinks before it reaches the wall (Alciatore/Jewett: slower speed,
        // bigger pockets). A back of 0 means no wall.
        public Fx PocketFallTime;
        public Fx PocketBackRestitution;
        public Fx SidePocketBack;
        public Fx CornerPocketBack;
        public Fx Dt;                 // simulation step, seconds
        public int StepsPerSecond;

        /// <summary>
        /// American pool, 57.15 mm balls; full power is a strong amateur break (10.5 m/s, about 23 mph). The values are the "pool" block of shared/config/physics.json,
        /// compiled in so the phone and the server cannot load different files; a test checks they agree.
        /// </summary>
        public static PhysicsParams Pool()
        {
            return new PhysicsParams
            {
                BallRadius = Fx.FromMicro(28575),
                Gravity = Fx.FromMicro(9810000),
                SlideFriction = Fx.FromMicro(200000),
                RollFriction = Fx.FromMicro(11000),
                SpinDecel = Fx.FromMicro(38000000),
                BallRestitution = Fx.FromMicro(950000),
                BallFriction = Fx.FromMicro(50000),
                CushionRestitution = Fx.FromMicro(880000),
                CushionFriction = Fx.FromMicro(180000),
                MaxCueSpeed = Fx.FromMicro(10500000),
                MaxTipOffset = Fx.FromMicro(450000),
                PocketFallTime = Fx.FromMicro(100000),
                PocketBackRestitution = Fx.FromMicro(400000),
                SidePocketBack = Fx.FromMicro(50000),
                CornerPocketBack = Fx.FromMicro(0),
                Dt = Fx.FromRatio(1, 500),
                StepsPerSecond = 500,
            };
        }
        /// <summary>
        /// Russian pyramid, 68 mm balls (the "pyramid" block of shared/config/physics.json): heavier, a little
        /// less lively off each other and the cushions than pool balls.
        /// </summary>
        public static PhysicsParams Pyramid()
        {
            return new PhysicsParams
            {
                BallRadius = Fx.FromMicro(34000),
                Gravity = Fx.FromMicro(9810000),
                SlideFriction = Fx.FromMicro(200000),
                RollFriction = Fx.FromMicro(12000),
                SpinDecel = Fx.FromMicro(38000000),
                BallRestitution = Fx.FromMicro(930000),
                BallFriction = Fx.FromMicro(40000),
                CushionRestitution = Fx.FromMicro(850000),
                CushionFriction = Fx.FromMicro(180000),
                MaxCueSpeed = Fx.FromMicro(9000000),
                MaxTipOffset = Fx.FromMicro(450000),
                PocketFallTime = Fx.FromMicro(100000),
                PocketBackRestitution = Fx.FromMicro(400000),
                SidePocketBack = Fx.FromMicro(50000),
                CornerPocketBack = Fx.FromMicro(0),
                Dt = Fx.FromRatio(1, 500),
                StepsPerSecond = 500,
            };
        }

        /// <summary>
        /// Snooker, 48 mm balls here (the "snooker" block of shared/config/physics.json): a faster cloth than pool,
        /// so the balls run longer, a little less bounce off the cushions.
        /// </summary>
        public static PhysicsParams Snooker()
        {
            return new PhysicsParams
            {
                BallRadius = Fx.FromMicro(24000),
                Gravity = Fx.FromMicro(9810000),
                SlideFriction = Fx.FromMicro(200000),
                RollFriction = Fx.FromMicro(10000),
                SpinDecel = Fx.FromMicro(38000000),
                BallRestitution = Fx.FromMicro(940000),
                BallFriction = Fx.FromMicro(50000),
                CushionRestitution = Fx.FromMicro(840000),
                CushionFriction = Fx.FromMicro(180000),
                MaxCueSpeed = Fx.FromMicro(9000000),
                MaxTipOffset = Fx.FromMicro(450000),
                PocketFallTime = Fx.FromMicro(100000),
                PocketBackRestitution = Fx.FromMicro(400000),
                SidePocketBack = Fx.FromMicro(50000),
                CornerPocketBack = Fx.FromMicro(0),
                Dt = Fx.FromRatio(1, 500),
                StepsPerSecond = 500,
            };
        }

        /// <summary>
        /// Reads one block (e.g. "pool") of shared/config/physics.json. Values are integers in millionths.
        /// The file is flat and machine-written, so a small reader is enough and Core stays dependency-free.
        /// </summary>
        public static PhysicsParams FromJson(string json, string block)
        {
            int at = json.IndexOf("\"" + block + "\"", StringComparison.Ordinal);
            if (at < 0) throw new FormatException("physics block not found: " + block);
            int open = json.IndexOf('{', at), close = json.IndexOf('}', open);
            string body = json.Substring(open + 1, close - open - 1);
            long Get(string key)
            {
                int k = body.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
                if (k < 0) throw new FormatException("physics value missing: " + block + "." + key);
                int colon = body.IndexOf(':', k) + 1, end = colon;
                while (end < body.Length && body[end] != ',' && body[end] != '\n' && body[end] != '}') end++;
                return long.Parse(body.Substring(colon, end - colon).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
            }
            int steps = (int)Get("stepsPerSecond");
            return new PhysicsParams
            {
                BallRadius = Fx.FromMicro(Get("ballRadius")),
                Gravity = Fx.FromMicro(Get("gravity")),
                SlideFriction = Fx.FromMicro(Get("slideFriction")),
                RollFriction = Fx.FromMicro(Get("rollFriction")),
                SpinDecel = Fx.FromMicro(Get("spinDecel")),
                BallRestitution = Fx.FromMicro(Get("ballRestitution")),
                BallFriction = Fx.FromMicro(Get("ballFriction")),
                CushionRestitution = Fx.FromMicro(Get("cushionRestitution")),
                CushionFriction = Fx.FromMicro(Get("cushionFriction")),
                MaxCueSpeed = Fx.FromMicro(Get("maxCueSpeed")),
                MaxTipOffset = Fx.FromMicro(Get("maxTipOffset")),
                PocketFallTime = Fx.FromMicro(Get("pocketFallTime")),
                PocketBackRestitution = Fx.FromMicro(Get("pocketBackRestitution")),
                SidePocketBack = Fx.FromMicro(Get("sidePocketBack")),
                CornerPocketBack = Fx.FromMicro(Get("cornerPocketBack")),
                Dt = Fx.FromRatio(1, steps),
                StepsPerSecond = steps,
            };
        }

        /// <summary>Same constants, same physics.</summary>
        public bool SameAs(PhysicsParams o)
        {
            return BallRadius.Raw == o.BallRadius.Raw && Gravity.Raw == o.Gravity.Raw && SlideFriction.Raw == o.SlideFriction.Raw
                && RollFriction.Raw == o.RollFriction.Raw && SpinDecel.Raw == o.SpinDecel.Raw && BallRestitution.Raw == o.BallRestitution.Raw
                && BallFriction.Raw == o.BallFriction.Raw && CushionRestitution.Raw == o.CushionRestitution.Raw
                && CushionFriction.Raw == o.CushionFriction.Raw && MaxCueSpeed.Raw == o.MaxCueSpeed.Raw
                && MaxTipOffset.Raw == o.MaxTipOffset.Raw
                && PocketFallTime.Raw == o.PocketFallTime.Raw && PocketBackRestitution.Raw == o.PocketBackRestitution.Raw
                && SidePocketBack.Raw == o.SidePocketBack.Raw && CornerPocketBack.Raw == o.CornerPocketBack.Raw && Dt.Raw == o.Dt.Raw && StepsPerSecond == o.StepsPerSecond;
        }
    }
}
