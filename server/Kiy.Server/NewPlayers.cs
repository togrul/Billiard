using Kiy.Server.Cluster;

namespace Kiy.Server;

/// <summary>
/// A new player's first online matches (progression.json "newPlayers"): while they have played fewer than
/// <see cref="matches"/> online matches, the ranked queue pairs them only with other new players, and when nobody
/// new is waiting, after the usual wait, they get the weakest practice bot (<see cref="botLevel"/>).
/// The bot is still labelled "Məşq rəqibi" (plan §2.5); beating it moves no rating, exactly like any other queue bot.
/// </summary>
public sealed class NewPlayerRules
{
    public int matches { get; set; } = 3;
    public int botLevel { get; set; }

    /// <summary>New: fewer than <see cref="matches"/> online matches (any kind) played so far.</summary>
    public bool IsNew(Player p) => matches > 0 && p.Wins + p.Losses < matches;
}

public sealed partial class Lobby
{
    private NewPlayerRules NewPlayers => _rules.NewPlayers ?? new NewPlayerRules();

    /// <summary>A queue entry that knows whether its player is still new (pairing keeps new and experienced players apart).</summary>
    private QueueEntry Queued(Session s, Kiy.Core.GameMode game) =>
        new(s, game, Now, _bp.Instance) { Newbie = NewPlayers.IsNew(s.Player) };

    /// <summary>The practice bot for a player left waiting: the weakest one for a new player, otherwise one of about their strength.</summary>
    private Seat QueueBot(Player p, Kiy.Core.GameMode game)
    {
        Seat bot = Bot(p.RatingFor(game));
        if (!NewPlayers.IsNew(p)) return bot;
        bot.BotLevel = Math.Clamp(NewPlayers.botLevel, 0, 2);
        // the default cue, table and balls: their pictures are in the app, so a fresh install downloads nothing for its
        // first matches (a store table, ball set and cue skin are ~2 MB from /content)
        bot.Cue = _econ.DefaultFor("cue"); bot.Table = _econ.DefaultFor("table"); bot.Balls = _econ.DefaultFor("balls");
        bot.Loadout = _econ.Loadout(new Dictionary<string, string> { ["cue"] = bot.Cue, ["table"] = bot.Table, ["balls"] = bot.Balls });
        return bot;
    }

    /// <summary>Tests and the admin: the levels of the bots this player is playing against right now.</summary>
    public List<int> BotLevelsAgainst(string playerId)
    {
        lock (_gate)
            return _rooms.Where(r => !r.Finished && r.Seats.Any(s => s.Player?.Id == playerId))
                .SelectMany(r => r.Seats).Where(s => s.IsBot).Select(s => s.BotLevel).ToList();
    }
}
