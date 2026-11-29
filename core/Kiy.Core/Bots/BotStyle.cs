namespace Kiy.Core
{
    /// <summary>
    /// How a bot plays: the three levels are styles, and every "Bakı turu" master has its own (<see cref="TourCatalog"/>).
    /// Everything is whole numbers, so a style plays the same on the phone and on the server.
    /// </summary>
    public struct BotStyle
    {
        /// <summary>Largest aiming error, in <see cref="FxTrig"/> units (the error is drawn evenly from ± this).</summary>
        public int AimError;
        /// <summary>How many of its best ideas the bot tries in a private simulation before it shoots.</summary>
        public int Verified;
        /// <summary>The break: base power (1..1000) and the random extra on top of it (0..spread).</summary>
        public int BreakPower, BreakSpread;
        /// <summary>0..100: the chance of playing safe (a soft touch on the nearest ball) when no tried idea pots.</summary>
        public int Safety;
        /// <summary>The power of that safety touch.</summary>
        public int SafetyPower;

        /// <summary>Level 0 easy, 1 medium, 2 hard: the bot as it always played.</summary>
        public static BotStyle ForLevel(int level) { return Bot.LevelStyle(level); }

        /// <summary>A style from readable numbers: the aiming error in thousandths of a degree.</summary>
        public static BotStyle Of(int aimMilliDegrees, int verified, int breakPower, int breakSpread, int safety, int safetyPower)
        {
            return new BotStyle
            {
                AimError = FxTrig.FullTurn / 360 * aimMilliDegrees / 1000, Verified = verified,
                BreakPower = breakPower, BreakSpread = breakSpread, Safety = safety, SafetyPower = safetyPower,
            };
        }
    }
}
