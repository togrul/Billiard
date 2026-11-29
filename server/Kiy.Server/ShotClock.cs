using System.Text.Json;

namespace Kiy.Server;

/// <summary>One kind of match's shot clock (shared/config/shotclock.json).</summary>
public sealed class ShotClockRule
{
    public int shotSeconds { get; set; } = 15;        // every shot
    public int bankSeconds { get; set; } = 60;        // drawn on when a shot's own time runs out; one bank per player per match
    public int breakExtraSeconds { get; set; } = 5;   // the break: placing the cue ball and settling in
    public int handExtraSeconds { get; set; } = 3;    // ball in hand: placing the cue ball
    public int lagGraceMaxMs { get; set; } = 1000;    // network delay credited per shot, at most this

    /// <summary>The old fixed clock (GameOptions.TurnSeconds > 0): that many seconds a shot, no bank, no lag credit.</summary>
    public static ShotClockRule Fixed(int seconds) => new() { shotSeconds = seconds, bankSeconds = 0, breakExtraSeconds = 0, handExtraSeconds = 0, lagGraceMaxMs = 0 };

    public string Check(string name)
    {
        if (shotSeconds < 5 || shotSeconds > 120) return name + ".shotSeconds must be 5..120";
        if (bankSeconds < 0 || bankSeconds > 600) return name + ".bankSeconds must be 0..600";
        if (breakExtraSeconds < 0 || breakExtraSeconds > 60 || handExtraSeconds < 0 || handExtraSeconds > 60) return name + ": extra seconds must be 0..60";
        if (lagGraceMaxMs < 0 || lagGraceMaxMs > 5000) return name + ".lagGraceMaxMs must be 0..5000";
        return null;
    }
}

/// <summary>
/// The shot clock rules per match kind: ranked (also practice against a bot), friend, tournament (quick cup, daily cup,
/// Grand Prix final). Read from shotclock.json in the config folder; built-in values when the file is missing.
/// </summary>
public sealed class ShotClocks
{
    public ShotClockRule Ranked { get; private set; } = new();
    public ShotClockRule Friend { get; private set; } = new() { shotSeconds = 20, bankSeconds = 120 };
    public ShotClockRule Tournament { get; private set; } = new() { shotSeconds = 12, bankSeconds = 45 };

    public ShotClocks(IConfiguration config) : this(config["Economy:Dir"] ?? Economy.FindConfigDir()) { }

    public ShotClocks(string dir)
    {
        string path = Path.Combine(dir, "shotclock.json");
        if (File.Exists(path)) Load(File.ReadAllText(path));
    }

    public ShotClocks() { }

    /// <summary>Reads the file's three blocks; throws on a broken value so a bad file never reaches a match.</summary>
    public void Load(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        ShotClockRule Read(string name, ShotClockRule fallback)
        {
            if (!doc.RootElement.TryGetProperty(name, out JsonElement e)) return fallback;
            ShotClockRule r = e.Deserialize<ShotClockRule>() ?? fallback;
            string bad = r.Check(name);
            if (bad != null) throw new FormatException("shotclock.json: " + bad);
            return r;
        }
        Ranked = Read("ranked", Ranked);
        Friend = Read("friend", Friend);
        Tournament = Read("tournament", Tournament);
    }

    public ShotClockRule For(MatchKind kind) => kind switch
    {
        MatchKind.Friend => Friend,
        MatchKind.Cup => Tournament,
        _ => Ranked,   // ranked, and practice against a bot
    };
}

/// <summary>
/// One match's clock, kept by the room. Each shot gets the rule's shot time (more on the break and with ball in hand) plus
/// the shooter's network delay; after that the shooter's own time bank runs; when the bank is empty the turn is lost.
///
/// Fair to a slow connection: the turn's clock starts on the server when the previous stroke has played out, but the shooter
/// sees that moment half a round trip later, and their shot reaches the server half a round trip after they make it. So each
/// shot is credited the shooter's round trip, measured by the room's ping/pong (smoothed, the first sample taken whole) and
/// capped by lagGraceMaxMs, so a player cannot buy time by answering pings late.
/// </summary>
public sealed class TurnClock
{
    public readonly ShotClockRule Rule;
    public readonly int[] BankMs = new int[2];
    public readonly int[] RttMs = new int[2];
    private readonly int[] _pingSeq = new int[2];
    private readonly DateTimeOffset[] _pingAt = new DateTimeOffset[2];
    private int _seat, _baseMs, _graceMs;
    private DateTimeOffset _start;

    public TurnClock(ShotClockRule rule)
    {
        Rule = rule;
        BankMs[0] = BankMs[1] = rule.bankSeconds * 1000;
    }

    public int Seat => _seat;
    /// <summary>The shot's own time this turn (with the extras and the lag credit), ms.</summary>
    public int TurnMs => _baseMs + _graceMs;
    public DateTimeOffset BaseEnds => _start + TimeSpan.FromMilliseconds(_baseMs + _graceMs);
    public DateTimeOffset Deadline => BaseEnds + TimeSpan.FromMilliseconds(BankMs[_seat]);

    /// <summary>Starts <paramref name="seat"/>'s turn at <paramref name="start"/> (when the previous stroke has played out).</summary>
    public void Arm(int seat, DateTimeOffset start, bool breakShot, bool ballInHand)
    {
        _seat = seat;
        _start = start;
        _baseMs = Rule.shotSeconds * 1000 + (breakShot ? Rule.breakExtraSeconds * 1000 : ballInHand ? Rule.handExtraSeconds * 1000 : 0);
        _graceMs = Math.Clamp(RttMs[seat], 0, Rule.lagGraceMaxMs);
    }

    /// <summary>Time left of the shot's own clock (0 once the bank is running).</summary>
    public int ShotMsLeft(DateTimeOffset now) => (int)Math.Clamp((BaseEnds - now).TotalMilliseconds, 0, int.MaxValue);
    /// <summary>Time left before the turn is lost: the shot's own time plus the bank.</summary>
    public int MsLeft(DateTimeOffset now) => (int)Math.Clamp((Deadline - now).TotalMilliseconds, 0, int.MaxValue);
    /// <summary>Each seat's bank as it stands now (the shooter's runs down once their shot time is over).</summary>
    public int[] Banks(DateTimeOffset now)
    {
        var b = new[] { BankMs[0], BankMs[1] };
        int over = (int)Math.Max(0, (now - BaseEnds).TotalMilliseconds);
        b[_seat] = Math.Max(0, b[_seat] - over);
        return b;
    }

    /// <summary>The shooter has shot at <paramref name="now"/>: what went past the shot's own time comes off their bank.</summary>
    public void Charge(DateTimeOffset now) => BankMs[_seat] = Banks(now)[_seat];

    /// <summary>The turn ran out: the bank is spent.</summary>
    public void Expire() => BankMs[_seat] = 0;

    /// <summary>A ping to send to <paramref name="seat"/> now (its number; an older unanswered ping is forgotten).</summary>
    public int Ping(int seat, DateTimeOffset now)
    {
        _pingAt[seat] = now;
        return ++_pingSeq[seat];
    }

    public DateTimeOffset LastPing(int seat) => _pingAt[seat];

    /// <summary>The answer to ping <paramref name="seq"/>; anything but the last ping sent is ignored.</summary>
    public void Pong(int seat, int seq, DateTimeOffset now)
    {
        if (seq <= 0 || seq != _pingSeq[seat]) return;
        _pingSeq[seat]++;   // one answer per ping
        int sample = (int)Math.Clamp((now - _pingAt[seat]).TotalMilliseconds, 0, 60000);
        RttMs[seat] = RttMs[seat] == 0 ? sample : (RttMs[seat] * 3 + sample) / 4;
    }

    /// <summary>A seat came back on a new connection: its old delay says nothing about the new one.</summary>
    public void Reset(int seat) => RttMs[seat] = 0;
}
