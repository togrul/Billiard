using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Kiy.Core
{
    public enum ReplayStep { Shot, Timeout, Resign }

    public struct ReplayEntry
    {
        public ReplayStep Kind;
        public int By;              // seat that played it
        public Shot Shot;
        public bool PlaceCue;       // ball in hand: the cue ball was put at CueX/CueY first
        public long CueX, CueY;     // raw fixed-point
        public ulong Hash;          // table fingerprint after the stroke, before the rules re-spot (shots only)
    }

    /// <summary>
    /// A whole match as the list of what the players did. Because the physics is deterministic,
    /// the list alone rebuilds every table position: it is a few hundred bytes, which is what
    /// makes sharing, spectating and dispute checks cheap. The server writes one per match.
    ///
    /// Text format, one entry per line after a header line "kiy-replay 1" (8-ball):
    ///   s by angle power spinX spinY [cueX cueY] hash   (a stroke; cue position only with ball in hand)
    /// Other games: header "kiy-replay 2 &lt;game&gt;" (9ball, pyramid) and strokes carry the struck ball:
    ///   s by ball angle power spinX spinY [cueX cueY] hash
    /// Written now, every game: header "kiy-replay 3 &lt;game&gt;", strokes carry the struck ball and the call
    /// (1 + the pocket called for the 8, 0 none):
    ///   s by ball call angle power spinX spinY [cueX cueY] hash
    /// Header "kiy-replay 4 &lt;game&gt;" has the same lines as 3; it marks matches played with the placement zones
    /// (8-ball: ball in hand behind the head string after a foul on the break). Versions 1-3 play back with the
    /// rules they were played under (<see cref="Rules.LegacyHand"/>).
    /// Written now: header "kiy-replay 5 &lt;game&gt; &lt;rack seed, hex&gt;", lines as in 4. The seed rebuilds the loose rack
    /// the match started from (<see cref="Games.Rack"/>); versions 1-4 were played on the perfect rack (seed 0).
    /// Written now: header "kiy-replay 6 &lt;game&gt; &lt;rack seed, hex&gt;", as 5; only the 9-ball rack differs: version 6
    /// loosens the diamond with its own spacing (<see cref="Rack.LoosenNineBall"/>), version 5 like the 8-ball triangle.
    ///   t by                                           (the shot clock ran out)
    ///   r by                                           (resigned)
    /// </summary>
    public sealed class Replay
    {
        public const string Header = "kiy-replay 1", Header2 = "kiy-replay 2", Header3 = "kiy-replay 3", Header4 = "kiy-replay 4",
            Header5 = "kiy-replay 5", Header6 = "kiy-replay 6";
        public const int CurrentVersion = 6;
        public readonly List<ReplayEntry> Entries = new List<ReplayEntry>();
        public GameMode Mode;
        /// <summary>The seed of the rack the match started from (0: the perfect rack, as in every replay before version 5).</summary>
        public ulong RackSeed;
        /// <summary>The format the replay was read from (1-6); a new one is <see cref="CurrentVersion"/>.</summary>
        public int Version = CurrentVersion;

        /// <summary>The rules to play this replay back with: those of its version.</summary>
        public Rules NewRules()
        {
            Rules rules = Games.NewRules(Mode);
            rules.LegacyHand = Version < 4;
            return rules;
        }

        public Replay() { }

        public Replay(GameMode mode, ulong rackSeed = 0) { Mode = mode; RackSeed = rackSeed; }

        /// <summary>The balls the match started from.</summary>
        public Ball[] NewRack(TableSpec table, PhysicsParams p) { return Games.Rack(Mode, table, p, RackSeed, Version < 6); }

        public void AddShot(int by, Shot shot, bool placeCue, FxVec2 cue, ulong hash)
        {
            Entries.Add(new ReplayEntry
            {
                Kind = ReplayStep.Shot, By = by, Shot = shot, PlaceCue = placeCue,
                CueX = placeCue ? cue.X.Raw : 0, CueY = placeCue ? cue.Y.Raw : 0, Hash = hash,
            });
        }

        public void AddTimeout(int by) { Entries.Add(new ReplayEntry { Kind = ReplayStep.Timeout, By = by }); }

        public void AddResign(int by) { Entries.Add(new ReplayEntry { Kind = ReplayStep.Resign, By = by }); }

        public string Write()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(Header6 + " " + Games.Name(Mode) + " " + RackSeed.ToString("x16", c)).Append('\n');
            foreach (ReplayEntry e in Entries)
            {
                switch (e.Kind)
                {
                    case ReplayStep.Shot:
                        sb.Append("s ").Append(e.By.ToString(c)).Append(' ');
                        sb.Append(e.Shot.Ball.ToString(c)).Append(' ').Append(e.Shot.Call.ToString(c)).Append(' ');
                        sb.Append(e.Shot.Angle.ToString(c)).Append(' ').Append(e.Shot.Power.ToString(c)).Append(' ')
                          .Append(e.Shot.SpinX.ToString(c)).Append(' ').Append(e.Shot.SpinY.ToString(c));
                        if (e.PlaceCue) sb.Append(' ').Append(e.CueX.ToString(c)).Append(' ').Append(e.CueY.ToString(c));
                        sb.Append(' ').Append(e.Hash.ToString("x16", c));
                        break;
                    case ReplayStep.Timeout: sb.Append("t ").Append(e.By.ToString(c)); break;
                    default: sb.Append("r ").Append(e.By.ToString(c)); break;
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public static Replay Read(string text)
        {
            if (text == null) throw new FormatException("empty replay");
            string[] lines = text.Replace("\r", "").Split('\n');
            string head = lines.Length > 0 ? lines[0].Trim() : "";
            bool v6 = head.StartsWith(Header6 + " ", StringComparison.Ordinal);
            bool v5 = v6 || head.StartsWith(Header5 + " ", StringComparison.Ordinal);
            bool v4 = v5 || head.StartsWith(Header4 + " ", StringComparison.Ordinal);
            bool v3 = v4 || head.StartsWith(Header3 + " ", StringComparison.Ordinal);
            bool v2 = v3 || head.StartsWith(Header2 + " ", StringComparison.Ordinal);
            if (head != Header && !v2) throw new FormatException("not a kiy replay");
            CultureInfo c = CultureInfo.InvariantCulture;
            // "kiy-replay <version> <game> [<rack seed>]"
            string[] h = head.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var r = new Replay(v2 && h.Length > 2 ? Games.Parse(h[2]) : GameMode.EightBall);
            r.Version = v6 ? 6 : v5 ? 5 : v4 ? 4 : v3 ? 3 : v2 ? 2 : 1;
            if (v5)
            {
                if (h.Length < 4) throw new FormatException("replay header has no rack seed");
                r.RackSeed = ulong.Parse(h[3], NumberStyles.HexNumber, c);
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] f = line.Split(' ');
                int by = int.Parse(f[1], c);
                if (by != 0 && by != 1) throw new FormatException("bad seat on line " + (i + 1));
                if (f[0] == "t") { r.AddTimeout(by); continue; }
                if (f[0] == "r") { r.AddResign(by); continue; }
                int o = v3 ? 2 : v2 ? 1 : 0;   // v2 lines carry the struck ball after the seat, v3 the call too
                if (f[0] != "s" || (f.Length != 7 + o && f.Length != 9 + o)) throw new FormatException("bad entry on line " + (i + 1));
                var shot = new Shot(int.Parse(f[2 + o], c), int.Parse(f[3 + o], c), int.Parse(f[4 + o], c), int.Parse(f[5 + o], c),
                    v2 ? int.Parse(f[2], c) : 0, v3 ? int.Parse(f[3], c) : 0);
                bool place = f.Length == 9 + o;
                var cue = place ? new FxVec2(new Fx(long.Parse(f[6 + o], c)), new Fx(long.Parse(f[7 + o], c))) : FxVec2.Zero;
                ulong hash = ulong.Parse(f[f.Length - 1], NumberStyles.HexNumber, c);
                r.AddShot(by, shot, place, cue, hash);
            }
            return r;
        }

        /// <summary>
        /// Plays the match again from the rack. <paramref name="onStep"/> sees the table after each
        /// entry (for a viewer). Returns the winner (-1 if the list ends mid-game) and the first entry
        /// whose stroke hash differs from the recorded one (-1 if all match), so a tampered or
        /// out-of-date replay is detected rather than shown wrong.
        /// </summary>
        public (int winner, int mismatch) Play(Action<int, Ball[], Rules> onStep = null)
        {
            TableSpec table = Games.Table(Mode);
            PhysicsParams p = Games.Physics(Mode);
            Ball[] balls = NewRack(table, p);
            Rules rules = NewRules();
            int mismatch = -1;
            for (int i = 0; i < Entries.Count && rules.Winner < 0; i++)
            {
                ReplayEntry e = Entries[i];
                if (e.By != rules.Turn && e.Kind != ReplayStep.Resign) { if (mismatch < 0) mismatch = i; break; }
                if (e.Kind == ReplayStep.Timeout) rules.Timeout();
                else if (e.Kind == ReplayStep.Resign) rules.Winner = 1 - e.By;
                else
                {
                    if (e.PlaceCue)
                    {
                        var cue = new FxVec2(new Fx(e.CueX), new Fx(e.CueY));
                        if (!rules.BallInHand || !rules.CanPlace(table, p, balls, cue)) { if (mismatch < 0) mismatch = i; break; }
                        balls[Rack.CueBall].Pos = cue;
                    }
                    if (!rules.CanStrike(balls, e.Shot.Ball)) { if (mismatch < 0) mismatch = i; break; }
                    var sim = new ShotSim(table, p, balls);
                    sim.Strike(e.Shot);
                    sim.RunToRest();
                    if (sim.Hash() != e.Hash && mismatch < 0) mismatch = i;
                    rules.Resolve(table, p, balls, sim.Events, e.Shot);
                }
                onStep?.Invoke(i, balls, rules);
            }
            return (rules.Winner, mismatch);
        }
    }
}
