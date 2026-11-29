using System.Security.Cryptography;
using Kiy.Core;

namespace Kiy.Server;

/// <summary>
/// "Sürətli kubok": eight players, single elimination, free entry. Players join a waiting cup; when it is
/// full, or after a short wait, empty seats get practice opponents and the bracket starts. Each round's
/// human matches are ordinary rooms (kind Cup, no rating); a match between two practice opponents is played
/// out at once by the bots. Losers learn their place as they drop out; prizes are paid by <see cref="Progress"/>.
/// The same bracket runs the daily cup ("Günün kuboku", <see cref="Daily"/>, 64 seats at a fixed hour).
/// All calls come in under the lobby's lock.
/// </summary>
public sealed class QuickCup
{
    public sealed class Entry
    {
        public Seat Seat;          // template for the rooms this entry plays in
        public bool Out;
        public int Place;
    }

    public readonly string Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(5));
    public readonly List<Entry> Entries = new();
    public readonly DateTimeOffset Opened;
    public int Round;              // 0 while waiting, then 1 (quarter-final), 2 (semi), 3 (final); a 64-seat cup has 6 rounds
    public string GrandPrix;       // the weekend whose live final this is (null otherwise); it runs like the daily cup
    public string[] Absent;        // several servers: Grand Prix finalists who were not there at the start (kept for a takeover)
    public readonly bool Daily;    // the scheduled daily cup (its own prize table; bot pairs are decided without physics)
    public GameMode Game;          // every match of the cup is this game
    public bool Started => Round > 0;
    public bool Finished { get; private set; }

    private readonly int _size;
    private List<Entry> _alive = new();
    private readonly List<(Entry a, Entry b, Room room)> _matches = new();

    public QuickCup(int size, DateTimeOffset now, bool daily = false) { _size = size; Opened = now; Daily = daily; }

    /// <summary>A cup another server ran (ADR 0004): the same id, so its places are paid under the same keys.</summary>
    public QuickCup(int size, DateTimeOffset opened, bool daily, string id) : this(size, opened, daily) { Id = id; }

    /// <summary>Another server owns this cup now (several servers): this one stops running it and pays nothing more.</summary>
    public bool Abandoned { get; private set; }

    public void Abandon() => Abandoned = true;

    /// <summary>The current round's entries in bracket order (those knocked out this round included).</summary>
    public IReadOnlyList<Entry> Alive => _alive;

    /// <summary>Takes over a saved bracket: its round, the entries still in it, and whether it is over. No match is being played.</summary>
    public void Restore(int round, List<Entry> alive, bool finished)
    {
        Round = round;
        _alive = alive;
        Finished = finished;
    }

    public int Size => _size;
    public bool Full => Entries.Count >= _size;
    public bool IsFinal => Started && Round == Rounds;
    public int Rounds => (int)Math.Round(Math.Log2(_size));

    public Entry Of(Player p) => Entries.FirstOrDefault(e => e.Seat.Player == p);

    /// <summary>Fills the empty seats and pairs the first round. <paramref name="bot"/> makes a practice opponent.</summary>
    public void Start(Func<Seat> bot)
    {
        while (Entries.Count < _size) Entries.Add(new Entry { Seat = bot() });
        // shuffle so friends who joined together do not always meet first
        for (int i = Entries.Count - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(i + 1);
            (Entries[i], Entries[j]) = (Entries[j], Entries[i]);
        }
        _alive = Entries.ToList();
        Round = 1;
    }

    /// <summary>The pairs of the current round, in bracket order.</summary>
    public IEnumerable<(Entry a, Entry b)> Pairs()
    {
        for (int i = 0; i + 1 < _alive.Count; i += 2) yield return (_alive[i], _alive[i + 1]);
    }

    public void Playing(Entry a, Entry b, Room room) => _matches.Add((a, b, room));

    public bool IsPlaying(Entry a, Entry b) => _matches.Any(m => m.a == a && m.b == b);

    /// <summary>Records a finished match; returns the loser (who is now out with their place).</summary>
    public Entry Decide(Entry a, Entry b, bool aWon)
    {
        Entry loser = aWon ? b : a;
        loser.Out = true;
        loser.Place = _alive.Count / 2 + 1;   // out in the quarter-final: 5th; semi: 3rd; final: 2nd
        _matches.RemoveAll(m => m.a == a && m.b == b);
        return loser;
    }

    public (Entry a, Entry b)? MatchOf(Room room)
    {
        foreach (var m in _matches) if (m.room == room) return (m.a, m.b);
        return null;
    }

    /// <summary>True once every pair of this round has a winner; then the next round is paired (or the cup ends).</summary>
    public bool RoundOver => Pairs().All(p => p.a.Out || p.b.Out);

    public Entry NextRound()
    {
        _alive = _alive.Where(e => !e.Out).ToList();
        if (_alive.Count == 1)
        {
            Finished = true;
            _alive[0].Place = 1;
            return _alive[0];
        }
        Round++;
        return null;
    }

    /// <summary>For the waiting screen and the bracket: names in bracket order, who is out.</summary>
    public Msg Describe(string t)
    {
        return new Msg
        {
            t = t, code = Id, turn = Round, winner = _size, game = Games.Name(Game),
            items = Entries.Select(e => e.Seat.Name).ToArray(),
            faces = Entries.Select(e => Economy.Face(e.Seat.Player?.Loadout ?? e.Seat.Loadout)).ToArray(),
            serials = Entries.Select(e => e.Out ? e.Place : 0).ToArray(),
        };
    }

    /// <summary>
    /// Who wins between two practice opponents. The quick cup plays the whole game out (a few of them, fine);
    /// the daily cup has up to 31 such pairs a round, too many to simulate under the lobby lock, so it draws the
    /// winner weighted by bot level (level 2 beats level 0 three times in four).
    /// </summary>
    public bool BotPairWinsA(Seat a, Seat b)
    {
        // a whole 8-ball game is quick to simulate; the longer games (and the daily cup's many pairs) are drawn
        if (!Daily && Game == GameMode.EightBall) return BotWins(a, b, Game);
        int wa = 1 + Math.Max(0, a.BotLevel), wb = 1 + Math.Max(0, b.BotLevel);
        return RandomNumberGenerator.GetInt32(wa + wb) < wa;
    }

    /// <summary>A whole game between two practice opponents, played out at once.</summary>
    public static bool BotWins(Seat a, Seat b, GameMode game = GameMode.EightBall)
    {
        var (winner, _, _) = BotMatch.Play(Math.Max(0, a.BotLevel), Math.Max(0, b.BotLevel), (ulong)RandomNumberGenerator.GetInt32(int.MaxValue), mode: game);
        return winner == 0;
    }
}
