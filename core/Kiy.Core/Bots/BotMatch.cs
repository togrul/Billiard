namespace Kiy.Core
{
    /// <summary>A whole game between two bots. Used by tests and by the balance simulator.</summary>
    public static class BotMatch
    {
        public static (int winner, int shots, int fouls) Play(int levelA, int levelB, ulong seed, int maxShots = 400, GameMode mode = GameMode.EightBall)
        {
            TableSpec table = Games.Table(mode);
            PhysicsParams p = Games.Physics(mode);
            var rng = new Rng(seed);
            Ball[] balls = Games.Rack(mode, table, p, Games.NewRackSeed(ref rng));   // racked loose, like a real game
            Rules rules = Games.NewRules(mode);
            int shots = 0, fouls = 0;
            while (rules.Winner < 0 && shots < maxShots)
            {
                BotDecision d = Bot.Choose(table, p, balls, rules, rules.Turn == 0 ? levelA : levelB, ref rng);
                if (d.PlaceCue) balls[Rack.CueBall].Pos = d.CuePos;
                var sim = new ShotSim(table, p, balls);
                sim.Strike(d.Shot);
                sim.RunToRest();
                rules.Resolve(table, p, balls, sim.Events, d.Shot);
                if (rules.LastFoul != Foul.None) fouls++;
                shots++;
            }
            return (rules.Winner, shots, fouls);
        }
    }
}
