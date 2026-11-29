using System;
using System.Collections.Generic;
using System.Text;

namespace Kiy.Core
{
    /// <summary>One stroke of the player in a tour match: the shot, and where the cue ball was put first (ball in hand).</summary>
    public struct TourShot
    {
        public Shot Shot;
        public bool PlaceCue;
        public long CueX, CueY;     // raw fixed-point

        public TourShot(Shot shot, bool placeCue, FxVec2 cue)
        {
            Shot = shot; PlaceCue = placeCue;
            CueX = placeCue ? cue.X.Raw : 0; CueY = placeCue ? cue.Y.Raw : 0;
        }

        public FxVec2 Cue { get { return new FxVec2(new Fx(CueX), new Fx(CueY)); } }
    }

    /// <summary>What a replayed tour match came to.</summary>
    public struct TourVerdict
    {
        public bool Valid;          // every stroke was legal and the list ended exactly where the match did
        public int Winner;          // 0 the player, 1 the master, -1 unfinished
        public int Stars;           // 0..3
        public int Visits, Fouls, Strokes;
        public string Problem;      // why it is not valid
    }

    /// <summary>
    /// A "Bakı turu" match: the player (seat 0, breaks) against a master (seat 1). Everything follows from the seed: the
    /// rack, then every decision of the master, drawn from the same generator in order. So the player's strokes alone
    /// rebuild the whole match, which is how a match played offline is checked: the phone plays it with this class, and
    /// the server plays the player's strokes again (<see cref="Verify"/>) and pays only if it comes to the same result.
    ///
    /// Stars: one for the win, one more for a win without a foul, one more for a win in at most
    /// <see cref="TourMaster.ParVisits"/> visits (a visit is a turn at the table: the break is the first).
    /// </summary>
    public sealed class TourMatch
    {
        public const int PlayerSeat = 0, MasterSeat = 1;
        /// <summary>A match longer than this (both sides' strokes) is not finished: the claim is refused.</summary>
        public const int MaxStrokes = 400;
        /// <summary>The most player strokes a claim may carry.</summary>
        public const int MaxPlayerShots = 180;

        public readonly TourMaster Master;
        public readonly ulong Seed, RackSeed;
        public readonly TableSpec Table;
        public readonly PhysicsParams Physics;
        public readonly Ball[] Balls;
        public readonly Rules Rules;
        public readonly List<TourShot> PlayerShots = new List<TourShot>();
        public int Visits = 1, Fouls, Strokes;
        /// <summary>The fingerprint of the table after the last stroke, before the rules re-spot.</summary>
        public ulong LastHash;
        private Rng _rng;

        public TourMatch(TourMaster master, ulong seed)
        {
            Master = master ?? throw new ArgumentNullException(nameof(master));
            Seed = seed;
            _rng = new Rng(seed);
            RackSeed = Games.NewRackSeed(ref _rng);
            Table = Games.Table(master.Game);
            Physics = Games.Physics(master.Game);
            Balls = Games.Rack(master.Game, Table, Physics, RackSeed);
            Rules = Games.NewRules(master.Game);
        }

        public bool Over { get { return Rules.Winner >= 0 || Strokes >= MaxStrokes; } }
        public bool MasterToPlay { get { return !Over && Rules.Turn == MasterSeat; } }
        public bool PlayerToPlay { get { return !Over && Rules.Turn == PlayerSeat; } }

        public int Stars { get { return StarsFor(Rules.Winner, Fouls, Visits, Master.ParVisits); } }

        public static int StarsFor(int winner, int fouls, int visits, int par)
        {
            if (winner != PlayerSeat) return 0;
            return 1 + (fouls == 0 ? 1 : 0) + (visits <= par ? 1 : 0);
        }

        /// <summary>
        /// The master's next move, drawn from the match's generator: ask once per master stroke, on the table as it
        /// stands, then play it with <see cref="PlayMaster"/>.
        /// </summary>
        public BotDecision DecideMaster()
        {
            if (!MasterToPlay) throw new InvalidOperationException("not the master's turn");
            return Bot.Choose(Table, Physics, Balls, Rules, Master.Style, ref _rng);
        }

        public void PlayMaster(BotDecision d)
        {
            if (d.PlaceCue) Balls[Rack.CueBall].Pos = d.CuePos;
            Stroke(d.Shot);
        }

        /// <summary>May the player play this stroke now (their turn, a legal cue ball spot, a ball the cue may strike)?</summary>
        public bool CanPlay(TourShot s)
        {
            if (!PlayerToPlay) return false;
            if (s.Shot.Power < 1 || s.Shot.Power > 1000 || s.Shot.SpinX < -1000 || s.Shot.SpinX > 1000 || s.Shot.SpinY < -1000 || s.Shot.SpinY > 1000) return false;
            if (s.Shot.Ball < 0 || s.Shot.Ball >= Balls.Length || s.Shot.Call < 0 || s.Shot.Call > Table.Pockets.Length) return false;
            if (s.PlaceCue && (!Rules.BallInHand || !Rules.CanPlace(Table, Physics, Balls, s.Cue))) return false;
            if (s.PlaceCue && s.Shot.Ball != Rack.CueBall) return false;
            if (!Rules.CanStrike(Balls, s.Shot.Ball)) return false;
            return true;
        }

        /// <summary>Plays a stroke of the player; false (and nothing changes) when it is not a legal one now.</summary>
        public bool PlayPlayer(TourShot s)
        {
            if (!CanPlay(s)) return false;
            if (s.PlaceCue) Balls[Rack.CueBall].Pos = s.Cue;
            PlayerShots.Add(s);
            Stroke(s.Shot);
            return true;
        }

        private void Stroke(Shot shot)
        {
            int shooter = Rules.Turn;
            Rules.BallInHand = false;   // as the phone does before it fires (the rules give it back after a foul)
            var sim = new ShotSim(Table, Physics, Balls);
            sim.Strike(shot);
            sim.RunToRest();
            LastHash = sim.Hash();
            Rules.Resolve(Table, Physics, Balls, sim.Events, shot);
            Strokes++;
            if (shooter == PlayerSeat && Rules.LastFoul != Foul.None) Fouls++;
            if (shooter != PlayerSeat && Rules.Turn == PlayerSeat && Rules.Winner < 0) Visits++;
        }

        /// <summary>Lets the master play until it is the player's turn or the match is over.</summary>
        public void RunMaster()
        {
            while (MasterToPlay) PlayMaster(DecideMaster());
        }

        /// <summary>
        /// Plays a whole match again from the seed and the player's strokes; the master's strokes are recomputed. Valid only
        /// if every stroke is legal, the list is used up exactly when the match ends, and it ends.
        /// </summary>
        public static TourVerdict Verify(TourMaster master, ulong seed, IList<TourShot> shots)
        {
            var v = new TourVerdict { Winner = -1 };
            if (master == null) { v.Problem = "unknown_master"; return v; }
            if (shots == null || shots.Count == 0 || shots.Count > MaxPlayerShots) { v.Problem = "bad_length"; return v; }
            var m = new TourMatch(master, seed);
            int next = 0;
            while (!m.Over)
            {
                if (m.MasterToPlay) { m.PlayMaster(m.DecideMaster()); continue; }
                if (next >= shots.Count) break;
                if (!m.PlayPlayer(shots[next])) { v.Problem = "illegal_stroke:" + next; Fill(ref v, m); return v; }
                next++;
            }
            Fill(ref v, m);
            if (m.Rules.Winner < 0) v.Problem = "unfinished";
            else if (next != shots.Count) v.Problem = "extra_strokes";
            else v.Valid = true;
            return v;
        }

        public static TourVerdict Verify(TourMaster master, ulong seed, string shots)
        {
            List<TourShot> list;
            try { list = ReadShots(shots); }
            catch (FormatException) { return new TourVerdict { Winner = -1, Problem = "bad_format" }; }
            catch (OverflowException) { return new TourVerdict { Winner = -1, Problem = "bad_format" }; }
            return Verify(master, seed, list);
        }

        private static void Fill(ref TourVerdict v, TourMatch m)
        {
            v.Winner = m.Rules.Winner;
            v.Visits = m.Visits;
            v.Fouls = m.Fouls;
            v.Strokes = m.Strokes;
            v.Stars = m.Stars;
        }

        // ---------------------------------------------------------------- the claim's stroke list

        /// <summary>
        /// The strokes as short text for a claim: strokes split by ';', fields by ',' in base 36 (a leading '-' for a negative
        /// number): angle, power, spinX, spinY, ball, call, and with ball in hand the cue ball's x and y (raw fixed-point).
        /// </summary>
        public static string WriteShots(IList<TourShot> shots)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < shots.Count; i++)
            {
                if (i > 0) sb.Append(';');
                TourShot s = shots[i];
                Num(sb, s.Shot.Angle); sb.Append(','); Num(sb, s.Shot.Power); sb.Append(','); Num(sb, s.Shot.SpinX); sb.Append(',');
                Num(sb, s.Shot.SpinY); sb.Append(','); Num(sb, s.Shot.Ball); sb.Append(','); Num(sb, s.Shot.Call);
                if (s.PlaceCue) { sb.Append(','); Num(sb, s.CueX); sb.Append(','); Num(sb, s.CueY); }
            }
            return sb.ToString();
        }

        public static List<TourShot> ReadShots(string text)
        {
            var list = new List<TourShot>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string part in text.Split(';'))
            {
                string[] f = part.Split(',');
                if (f.Length != 6 && f.Length != 8) throw new FormatException("bad stroke");
                if (list.Count >= MaxPlayerShots) throw new FormatException("too many strokes");
                var shot = new Shot(checked((int)Parse(f[0])), checked((int)Parse(f[1])), checked((int)Parse(f[2])), checked((int)Parse(f[3])),
                    checked((int)Parse(f[4])), checked((int)Parse(f[5])));
                var s = new TourShot { Shot = shot, PlaceCue = f.Length == 8 };
                if (s.PlaceCue) { s.CueX = Parse(f[6]); s.CueY = Parse(f[7]); }
                list.Add(s);
            }
            return list;
        }

        private const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";

        private static void Num(StringBuilder sb, long n)
        {
            if (n == 0) { sb.Append('0'); return; }
            if (n < 0) { sb.Append('-'); if (n == long.MinValue) throw new OverflowException(); n = -n; }
            var tmp = new char[14];
            int k = tmp.Length;
            while (n > 0) { tmp[--k] = Digits[(int)(n % 36)]; n /= 36; }
            sb.Append(tmp, k, tmp.Length - k);
        }

        private static long Parse(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 14) throw new FormatException("bad number");
            bool neg = s[0] == '-';
            int i = neg ? 1 : 0;
            if (i >= s.Length) throw new FormatException("bad number");
            long n = 0;
            for (; i < s.Length; i++)
            {
                int d = Digits.IndexOf(s[i]);
                if (d < 0) throw new FormatException("bad number");
                n = checked(n * 36 + d);
            }
            return neg ? -n : n;
        }
    }
}
