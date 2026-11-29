using System.Security.Cryptography;
using Kiy.Core;

namespace Kiy.Server;

/// <summary>A copy of a live room's table for the admin panel.</summary>
public sealed class AdminRoomState
{
    public Ball[] Balls;
    public GameMode Game;
    public int Turn, Shots, SecondsLeft;
    public string[] Groups;
    public int[] Score;          // pyramid and snooker points
    public bool BallInHand, BreakShot;
    public TableSpec Table;
    public PhysicsParams Params;
}

public sealed class Seat
{
    public Player Player;          // null for a bot
    public Session Session;        // null while disconnected (and for a bot)
    public string Name;
    public int Rating;
    public int BotLevel = -1;
    public DateTimeOffset? LeftAt;
    public string Cue, Table, Balls;   // cosmetics on show
    public string[] Loadout = Array.Empty<string>();   // everything worn, "slot=item", taken when the match starts
    public int CueLevel;               // cue mastery level of the cue on show (0 for bots)
    public DateTimeOffset LastEmote = DateTimeOffset.MinValue;
    public DateTimeOffset LastPhrase = DateTimeOffset.MinValue;   // quick phrases have their own cooldown, as long as the emotes'
    public bool IsBot => BotLevel >= 0;
}

/// <summary>
/// One game (8-ball, 9-ball, free pyramid or snooker). The server is the only place where strokes are simulated for real:
/// clients send what they want to do, the room plays it with Kiy.Core and tells both sides
/// what happened (with a fingerprint of the table, so they can check their own animation).
/// All calls come in under the lobby's lock.
/// </summary>
public sealed class Room
{
    public readonly string Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6));
    public readonly Seat[] Seats = new Seat[2];
    public readonly MatchKind Kind;
    public readonly GameMode Game;
    public bool Ranked => Kind == MatchKind.Ranked;
    public bool Finished { get; private set; }
    public int Winner { get; private set; } = -1;
    public string EndReason { get; private set; }
    /// <summary>Everything that was played, enough to rebuild the match (saved when it ends).</summary>
    public readonly Replay Replay;
    /// <summary>What each seat did, for quests, achievements and tournament points.</summary>
    public readonly MatchStats[] Stats = { new(), new() };
    /// <summary>
    /// A practice bot stood in for a ranked opponent (nobody suitable in the queue). Winning it is not rated, but leaving it
    /// (resigning, or not coming back) costs rating like a ranked loss: quitting is never a free way out of a ranked queue.
    /// </summary>
    public bool FromRankedQueue;
    /// <summary>Set when the room is a tournament match: the cup is told who won.</summary>
    public QuickCup Cup;
    /// <summary>The round of the cup this match was started in (0 = not a cup match).</summary>
    public int CupRound;
    /// <summary>People watching (live final, top matches). They only ever receive; nothing they send reaches the room.</summary>
    public readonly List<Session> Spectators = new();
    private int _runSeat = -1, _run;

    private readonly GameOptions _o;
    private readonly TimeProvider _time;
    private readonly Action<Room> _onEnd;
    private readonly Action<MatchResult> _onResult;
    private readonly Rewards _rewards;
    private readonly TableSpec _table;
    private readonly PhysicsParams _p;
    private readonly Ball[] _balls;
    private readonly Rules _rules;
    private Rng _rng;
    private DateTimeOffset _rollEnds, _botActAt;
    /// <summary>The shot clock and time banks (ShotClock.cs); the lobby sets the rule from shotclock.json for this kind of match.</summary>
    public ShotClockRule ClockRule { init => _clock = new TurnClock(_o.TurnSeconds > 0 ? ShotClockRule.Fixed(_o.TurnSeconds) : value); }
    private TurnClock _clock;
    private readonly DateTimeOffset[] _lastAim = new DateTimeOffset[2];

    public Room(GameOptions o, TimeProvider time, Rewards rewards, Seat a, Seat b, MatchKind kind, Action<Room> onEnd, Action<MatchResult> onResult,
        GameMode game = GameMode.EightBall)
    {
        _o = o; _time = time; _rewards = rewards; _onEnd = onEnd; _onResult = onResult; Kind = kind; Game = game;
        // GameOptions.TurnSeconds > 0 keeps the old fixed clock (the tests); otherwise the built-in rule until ClockRule is set
        _clock = new TurnClock(o.TurnSeconds > 0 ? ShotClockRule.Fixed(o.TurnSeconds) : new ShotClocks().For(kind));
        Created = time.GetUtcNow();
        // the table, physics and rack differ per game (pyramid: narrower pockets, bigger balls)
        _table = Games.Table(game);
        _p = Games.Physics(game);
        _rng = new Rng(BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)));
        // the rack, as loose as a real triangle leaves it: the seed is this room's, the players get the positions in
        // match_start and the replay keeps the seed (perfect rack in pyramid and snooker, see Games.LooseRack)
        ulong rackSeed = Games.LooseRack(game) ? Games.NewRackSeed(ref _rng) : 0;
        _balls = Games.Rack(game, _table, _p, rackSeed);
        _rules = Games.NewRules(game);
        Replay = new Replay(game, rackSeed);
        bool swap = (_rng.Next() & 1) == 1;   // who breaks is a coin toss
        Seats[0] = swap ? b : a;
        Seats[1] = swap ? a : b;
    }

    private DateTimeOffset Now => _time.GetUtcNow();
    private int Turn => _rules.Turn;

    /// <summary>When the room was made (admin panel: live list).</summary>
    public DateTimeOffset Created { get; private set; }

    /// <summary>The table as it is now, for the admin panel's live view (called under the lobby's lock).</summary>
    public AdminRoomState AdminState() => new()
    {
        Game = Game, Score = new[] { _rules.Score[0], _rules.Score[1] },
        Balls = (Ball[])_balls.Clone(), Turn = _rules.Turn, Groups = new[] { _rules.Groups[0].ToString(), _rules.Groups[1].ToString() },
        BallInHand = _rules.BallInHand, BreakShot = _rules.BreakShot, Shots = Replay.Entries.Count, SecondsLeft = Finished ? 0 : MsLeft() / 1000,
        Table = _table, Params = _p,
    };

    public int SeatOf(Session s) => Seats[0].Session == s ? 0 : (Seats[1].Session == s ? 1 : -1);
    public int SeatOf(Player p) => Seats[0].Player == p ? 0 : (Seats[1].Player == p ? 1 : -1);

    public void Start()
    {
        _rollEnds = Now;
        ArmTurn(0);
        for (int i = 0; i < 2; i++) Seats[i].Session?.Send(StartMsg(i, false));
    }

    private Msg StartMsg(int i, bool resume)
    {
        Seat other = Seats[1 - i];
        var m = new Msg
        {
            t = "match_start", game = Games.Name(Game), code = Id, you = i, opponentName = other.Name, opponentRating = other.Rating,
            bot = other.IsBot, ranked = Ranked, resume = resume, connected = other.IsBot || other.Session != null,
            deadlineMs = MsLeft(), shotMs = _clock.ShotMsLeft(Now), banks = _clock.Banks(Now),
            cue = Seats[i].Cue, oppCue = other.Cue, table = Seats[0].Table, balls = Seats[0].Balls,   // the breaker's table
            myBalls = Seats[i].Balls, oppBalls = other.Balls, cup = CupRound,
            loadout = Seats[i].Loadout, oppLoadout = other.Loadout, cueLevels = new[] { Seats[i].CueLevel, other.CueLevel },
        };
        m.Capture(_balls, _rules);
        return m;
    }

    /// <summary>What a viewer needs to draw the match as it is now: both players, cosmetics, the table and the clock.</summary>
    public Msg SpectateMsg()
    {
        var m = new Msg
        {
            t = "spectate_start", game = Games.Name(Game), code = Id, you = -1,
            name = Seats[0].Name, rating = Seats[0].Rating, opponentName = Seats[1].Name, opponentRating = Seats[1].Rating,
            bot = Seats[0].IsBot || Seats[1].IsBot, ranked = Ranked, cup = CupRound,
            cue = Seats[0].Cue, oppCue = Seats[1].Cue, table = Seats[0].Table, balls = Seats[0].Balls,
            myBalls = Seats[0].Balls, oppBalls = Seats[1].Balls,
            loadout = Seats[0].Loadout, oppLoadout = Seats[1].Loadout, cueLevels = new[] { Seats[0].CueLevel, Seats[1].CueLevel },
            connected = (Seats[0].IsBot || Seats[0].Session != null) && (Seats[1].IsBot || Seats[1].Session != null),
            deadlineMs = MsLeft(), shotMs = _clock.ShotMsLeft(Now), banks = _clock.Banks(Now),
        };
        m.Capture(_balls, _rules);
        return m;
    }

    private int MsLeft() => _clock.MsLeft(Now);

    /// <summary>Starts the shot clock for the player to shoot, after <paramref name="rollMs"/> of animation.</summary>
    private void ArmTurn(int rollMs)
    {
        TimeSpan roll = _o.WaitForRoll ? TimeSpan.FromMilliseconds(rollMs) : TimeSpan.Zero;
        _rollEnds = Now + roll;
        _clock.Arm(Turn, _rollEnds, _rules.BreakShot, _rules.BallInHand);
        _botActAt = _rollEnds + TimeSpan.FromSeconds(_o.BotThinkSeconds);
    }

    // ---------------------------------------------------------------- from clients

    public void Shot(Session s, Msg m)
    {
        int seat = SeatOf(s);
        if (Finished || seat < 0) return;
        if (seat != Turn) { s.Error("not_your_turn"); return; }
        if (Now < _rollEnds - TimeSpan.FromMilliseconds(300)) { s.Error("still_rolling"); return; }
        if (m.power < 1 || m.power > 1000 || m.spinX < -1000 || m.spinX > 1000 || m.spinY < -1000 || m.spinY > 1000) { s.Error("bad_shot"); return; }
        // only the cue ball may be struck, except in free pyramid after the break (any ball on the table)
        if (!_rules.CanStrike(_balls, m.ball)) { s.Error("bad_shot"); return; }
        if (m.hasCue)
        {
            var cue = new FxVec2(new Fx(m.cueX), new Fx(m.cueY));
            if (!_rules.BallInHand || !_rules.CanPlace(_table, _p, _balls, cue)) { s.Error("bad_cue_position"); return; }
        }
        // 8-ball at the 8: the pocket must be called (1..6); otherwise no call is recorded
        bool needsCall = _rules.NeedsCall(_balls);
        if (needsCall && (m.call < 1 || m.call > _table.Pockets.Length)) { s.Error("call_pocket"); return; }
        Stats[seat].DecideMs += (long)Math.Max(0, (Now - _rollEnds).TotalMilliseconds);
        _clock.Charge(Now);   // time past the shot's own clock comes off the bank
        Shot shot = m.ToShot();
        if (!needsCall) shot.Call = 0;
        Execute(shot, m.hasCue, new FxVec2(new Fx(m.cueX), new Fx(m.cueY)));
    }

    public void Aim(Session s, Msg m)
    {
        int seat = SeatOf(s);
        if (Finished || seat != Turn) return;
        if (Now - _lastAim[seat] < TimeSpan.FromMilliseconds(60)) return;   // at most ~15 updates a second
        _lastAim[seat] = Now;
        var aim = new Msg
        {
            t = "aim", by = seat, angle = m.angle, power = Math.Clamp(m.power, 0, 1000), spinX = m.spinX, spinY = m.spinY,
            hasCue = m.hasCue, cueX = m.cueX, cueY = m.cueY, ball = m.ball, call = Math.Clamp(m.call, 0, 6),
        };
        Seats[1 - seat].Session?.Send(aim);
        foreach (Session v in Spectators) v.Send(aim);
    }

    /// <summary>
    /// A ready-made phrase from one of the player's emote slots, shown to both players and the viewers.
    /// Only what is in emote1..4 can be sent (equipping already checked ownership), at most one per cooldown.
    /// </summary>
    public void Emote(Session s, Msg m)
    {
        int seat = SeatOf(s);
        if (Finished || seat < 0) { s.Error("no_match"); return; }
        string[] worn = Seats[seat].Player?.Loadout ?? Seats[seat].Loadout;   // what they wear now (an emote equipped mid-match counts)
        if (string.IsNullOrEmpty(m.code) || !Economy.EmoteSlots.Any(e => Economy.InSlot(worn, e) == m.code)) { s.Error("not_owned"); return; }
        if (Now - Seats[seat].LastEmote < TimeSpan.FromSeconds(_o.EmoteCooldownSeconds)) { s.Error("emote_wait"); return; }
        Seats[seat].LastEmote = Now;
        Broadcast(new Msg { t = "emote", code = m.code, by = seat });
    }

    /// <summary>A quick phrase (Kiy.Core.QuickPhrases): only its id travels, each phone shows it in its own language.</summary>
    public void Phrase(Session s, Msg m)
    {
        int seat = SeatOf(s);
        if (Finished || seat < 0) { s.Error("no_match"); return; }
        if (!QuickPhrases.Known(m.code)) { s.Error("bad_phrase"); return; }
        if (Now - Seats[seat].LastPhrase < TimeSpan.FromSeconds(_o.EmoteCooldownSeconds)) { s.Error("emote_wait"); return; }
        Seats[seat].LastPhrase = Now;
        Broadcast(new Msg { t = "phrase", code = m.code, by = seat });
    }

    public void Resign(Session s)
    {
        int seat = SeatOf(s);
        if (Finished || seat < 0) return;
        Replay.AddResign(seat);
        End(1 - seat, "resign");
    }

    public void Detach(Session s)
    {
        int seat = SeatOf(s);
        if (seat < 0 || Finished) return;
        Seats[seat].Session = null;
        Seats[seat].LeftAt = Now;
        Seats[1 - seat].Session?.Send(new Msg { t = "opponent_status", connected = false });
        foreach (Session v in Spectators) v.Send(new Msg { t = "opponent_status", by = seat, connected = false });
    }

    public void Reattach(Session s)
    {
        int seat = SeatOf(s.Player);
        if (seat < 0 || Finished) return;
        Seats[seat].Session = s;
        Seats[seat].LeftAt = null;
        _clock.Reset(seat);
        s.Send(StartMsg(seat, true));
        Seats[1 - seat].Session?.Send(new Msg { t = "opponent_status", connected = true });
        foreach (Session v in Spectators) v.Send(new Msg { t = "opponent_status", by = seat, connected = true });
    }

    // ---------------------------------------------------------------- clock

    public void Tick()
    {
        if (Finished) return;
        for (int i = 0; i < 2; i++)
        {
            Seat seat = Seats[i];
            if (!seat.IsBot && seat.LeftAt.HasValue && Now - seat.LeftAt.Value > TimeSpan.FromSeconds(_o.ReconnectSeconds))
            {
                End(1 - i, "left");
                return;
            }
        }
        if (Seats[Turn].IsBot && Now >= _botActAt)
        {
            BotDecision d = Bot.Choose(_table, _p, _balls, _rules, Seats[Turn].BotLevel, ref _rng);
            Execute(d.Shot, d.PlaceCue, d.CuePos);
            return;
        }
        Ping();
        if (Now > _clock.Deadline)
        {
            int late = Turn;
            _clock.Expire();
            Replay.AddTimeout(late);
            Stats[late].Fouls++;
            _run = 0;
            _rules.Timeout();
            ArmTurn(0);
            var m = new Msg { t = "timeout", by = late, deadlineMs = MsLeft(), shotMs = _clock.ShotMsLeft(Now), banks = _clock.Banks(Now) };
            m.Capture(_balls, _rules);
            Broadcast(m);
        }
    }

    /// <summary>Round-trip probes to each connected player, every 2 s, so their network delay can be credited (TurnClock).</summary>
    private void Ping()
    {
        for (int i = 0; i < 2; i++)
        {
            Session s = Seats[i].Session;
            if (s == null || Now - _clock.LastPing(i) < TimeSpan.FromSeconds(2)) continue;
            s.Send(new Msg { t = "ping", seq = _clock.Ping(i, Now) });
        }
    }

    /// <summary>The answer to a ping (the client echoes its seq at once).</summary>
    public void Pong(Session s, Msg m)
    {
        int seat = SeatOf(s);
        if (Finished || seat < 0) return;
        _clock.Pong(seat, m.seq, Now);
    }

    // ---------------------------------------------------------------- the stroke

    private void Execute(Shot shot, bool placeCue, FxVec2 cue)
    {
        int shooter = Turn;
        if (placeCue) _balls[Rack.CueBall].Pos = cue;
        var sim = new ShotSim(_table, _p, _balls);
        sim.Strike(shot);
        int steps = sim.RunToRest();
        ulong hash = sim.Hash();                         // before the rules re-spot anything
        Replay.AddShot(shooter, shot, placeCue, cue, hash);
        bool breakShot = _rules.BreakShot;
        _rules.Resolve(_table, _p, _balls, sim.Events, shot);
        Count(shooter, sim.Events, breakShot);
        int rollMs = steps * 1000 / _p.StepsPerSecond;
        ArmTurn(rollMs);

        var m = new Msg
        {
            t = "shot", by = shooter, hasCue = placeCue, cueX = cue.X.Raw, cueY = cue.Y.Raw,
            hash = hash.ToString("x16"), rollMs = rollMs, deadlineMs = MsLeft(),
            shotMs = _clock.ShotMsLeft(Now), banks = _clock.Banks(Now),
        };
        m.SetShot(shot);
        m.Capture(_balls, _rules);
        Broadcast(m);
        if (_rules.Winner >= 0) End(_rules.Winner, Game switch
        {
            GameMode.NineBall => "nine",          // only a legal 9 wins
            GameMode.Pyramid => "points",         // reached the points to win
            GameMode.Snooker => "frame",          // the black, or a lead the other cannot catch
            _ => _rules.LastFoul == Foul.None ? "eight" : _rules.LastFoul == Foul.WrongPocket ? "eight_pocket" : "eight_foul",
        });
    }

    private void Count(int shooter, IReadOnlyList<SimEvent> events, bool breakShot)
    {
        int potted = 0;
        // in pyramid the striker ball scores like any other; elsewhere a potted cue ball is a scratch, not a pot
        foreach (SimEvent e in events) if (e.Type == SimEventType.Pocket && (e.A != Rack.CueBall || Game == GameMode.Pyramid)) potted++;
        MatchStats st = Stats[shooter];
        st.Shots++;
        if (potted > 0) st.PotShots++;
        st.Pots += potted;
        st.BestStroke = Math.Max(st.BestStroke, potted);
        if (breakShot) st.BreakPots += potted;
        if (_rules.LastFoul != Foul.None) st.Fouls++;
        // a visit lasts while the shooter keeps the turn
        if (_runSeat != shooter) { _runSeat = shooter; _run = 0; }
        _run += potted;
        st.BestRun = Math.Max(st.BestRun, _run);
        if (!_rules.LastShotKeptTurn) _run = 0;
    }

    /// <summary>Chalk for the match. Leaving or resigning earns the loser nothing, so quitting is never a way to farm.</summary>
    private int Reward(bool won, string reason)
    {
        if (!won && (reason == "left" || reason == "resign")) return 0;
        return Kind switch
        {
            MatchKind.Ranked => won ? _rewards.rankedWin : _rewards.rankedLoss,
            MatchKind.Practice => won ? _rewards.practiceWin : _rewards.practiceLoss,
            MatchKind.Cup => won ? _rewards.practiceWin : _rewards.practiceLoss,
            _ => _rewards.friendGame,
        };
    }

    private void Broadcast(Msg m)
    {
        Seats[0].Session?.Send(m);
        Seats[1].Session?.Send(m);
        foreach (Session v in Spectators) v.Send(m);
    }

    private void End(int winner, string reason)
    {
        if (Finished) return;
        Finished = true;
        Winner = winner; EndReason = reason;
        int[] delta = new int[2];
        if (Ranked && Seats[0].Player != null && Seats[1].Player != null)
        {
            // each game has its own rating: a strong snooker player starts at 1000 in 8-ball
            Player w = Seats[winner].Player, l = Seats[1 - winner].Player;
            double expected = 1.0 / (1.0 + Math.Pow(10, (l.RatingFor(Game) - w.RatingFor(Game)) / 400.0));
            int k = (int)Math.Round(32 * (1 - expected));
            if (k < 1) k = 1;
            w.Rated(Game, k, true); l.Rated(Game, -k, false);
            delta[winner] = k; delta[1 - winner] = -k;
        }
        else if (FromRankedQueue && (reason == "resign" || reason == "left") && Seats[1 - winner].Player is Player quitter && Seats[winner].IsBot)
        {
            // the leaver loses what a ranked loss to a player of the bot's strength would cost
            double expected = 1.0 / (1.0 + Math.Pow(10, (quitter.RatingFor(Game) - Seats[winner].Rating) / 400.0));
            int k = Math.Max(1, (int)Math.Round(32 * (1 - expected)));
            quitter.Rated(Game, -k, false);
            delta[1 - winner] = -k;
        }
        for (int i = 0; i < 2; i++)
        {
            Player p = Seats[i].Player;
            if (p == null) continue;
            bool won = i == winner;
            if (won) p.Wins++; else p.Losses++;
            int reward = Reward(won, reason);
            Seats[i].Session?.Send(new Msg
            {
                t = "match_end", winner = winner, reason = reason, delta = delta[i], rating = p.RatingFor(Game), wins = p.Wins, losses = p.Losses, reward = reward,
                game = Games.Name(Game), ratings = p.AllRatings(),
            });
            _onResult(new MatchResult(p, won, reward, Id, Kind, Stats[i], reason, delta[i], Seats[1 - i].Player?.Id, Game));
        }
        // viewers learn who won and why; no reward or rating is theirs to see
        foreach (Session v in Spectators) v.Send(new Msg { t = "match_end", winner = winner, reason = reason, you = -1 });
        _onEnd(this);
    }
}
