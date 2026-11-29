using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// Admin API: finished matches and their replays, and what is being played right now (docs/ADMIN_API.md).
/// A replay is re-simulated here with the same physics the room used, so the panel shows exactly what happened;
/// positions go out in millimetres from the table centre, 30 frames a second.
/// </summary>
public static partial class AdminApi
{
    private const int ReplayFps = 30;

    private static void MapMatches(RouteGroupBuilder g)
    {
        g.MapGet("/matches", async (Db db, string q, string kind, string game, int? page) =>
        {
            int p = Math.Max(0, page ?? 0);
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT m.id, m.kind, m.created_at, m.player0, coalesce(a.name, ''), m.player1, coalesce(b.name, ''), m.winner, m.reason, m.replay, m.game
                FROM matches m LEFT JOIN players a ON a.id = m.player0 LEFT JOIN players b ON b.id = m.player1
                WHERE ($1 = '' OR m.kind = $1) AND ($4 = '' OR m.game = $4)
                  AND ($2 = '' OR m.id = $2 OR m.player0 = $2 OR m.player1 = $2
                       OR a.name ILIKE '%' || $2 || '%' OR b.name ILIKE '%' || $2 || '%'
                       OR substr(md5(m.player0), 1, 12) = lower($2) OR substr(md5(m.player1), 1, 12) = lower($2))
                ORDER BY m.created_at DESC LIMIT 50 OFFSET $3
                """, c);
            cmd.Parameters.AddWithValue((kind ?? "").Trim()); cmd.Parameters.AddWithValue((q ?? "").Trim()); cmd.Parameters.AddWithValue(p * 50);
            cmd.Parameters.AddWithValue((game ?? "").Trim());
            var list = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MatchRow(r));
            return Results.Ok(new { page = p, matches = list });
        });

        g.MapGet("/matches/{id}", async (Db db, string id) =>
        {
            await using var c = await db.Open();
            object match; string replay;
            await using (var cmd = new NpgsqlCommand("""
                SELECT m.id, m.kind, m.created_at, m.player0, coalesce(a.name, ''), m.player1, coalesce(b.name, ''), m.winner, m.reason, m.replay, m.game
                FROM matches m LEFT JOIN players a ON a.id = m.player0 LEFT JOIN players b ON b.id = m.player1 WHERE m.id = $1
                """, c))
            {
                cmd.Parameters.AddWithValue(id);
                await using var r = await cmd.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return Results.NotFound();
                match = MatchRow(r); replay = r.GetString(9);
            }
            var stats = new List<object>();
            await using (var cmd = new NpgsqlCommand("""
                SELECT s.player_id, coalesce(p.name, ''), s.won, s.shots, s.pot_shots, s.pots, s.decide_ms
                FROM match_stats s LEFT JOIN players p ON p.id = s.player_id WHERE s.match_id = $1
                """, c))
            {
                cmd.Parameters.AddWithValue(id);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                    stats.Add(new { playerId = r.GetString(0), name = r.GetString(1), won = r.GetBoolean(2), shots = r.GetInt32(3), potShots = r.GetInt32(4), pots = r.GetInt32(5), decideMs = r.GetInt64(6) });
            }
            return Results.Ok(new { match, stats, replayText = replay });
        });

        g.MapGet("/matches/{id}/replay", async (Db db, string id) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT m.player0, coalesce(a.name, ''), m.player1, coalesce(b.name, ''), m.replay
                FROM matches m LEFT JOIN players a ON a.id = m.player0 LEFT JOIN players b ON b.id = m.player1 WHERE m.id = $1
                """, c);
            cmd.Parameters.AddWithValue(id);
            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return Results.NotFound();
            object[] players = { PlayerRef(r, 0), PlayerRef(r, 2) };
            Replay rep;
            try { rep = Replay.Read(r.GetString(4)); }
            catch (FormatException e) { return Results.BadRequest(new { error = "bad_replay: " + e.Message }); }
            return Results.Ok(Simulate(id, rep, players));
        });

        g.MapGet("/live", (Lobby lobby) => Results.Ok(lobby.AdminLive()));

        g.MapGet("/live/{id}", (Lobby lobby, string id) =>
        {
            var room = lobby.AdminRoom(id);
            if (room == null) return Results.NotFound();
            var (row, st) = room.Value;
            row["table"] = TableShape(st.Table, st.Params); row["balls"] = Snap(st.Balls); row["groups"] = st.Groups;
            row["score"] = st.Score;   // pyramid and snooker points (0, 0 in the other games)
            row["ballInHand"] = st.BallInHand; row["breakShot"] = st.BreakShot; row["secondsLeft"] = st.SecondsLeft;
            return Results.Ok(row);
        });
    }

    private static object PlayerRef(NpgsqlDataReader r, int col) =>
        r.IsDBNull(col) ? null : new { id = r.GetString(col), name = r.GetString(col + 1) };

    private static object MatchRow(NpgsqlDataReader r)
    {
        string replay = r.GetString(9);
        int shots = 0;
        foreach (string line in replay.Split('\n')) if (line.StartsWith("s ", StringComparison.Ordinal)) shots++;
        return new
        {
            id = r.GetString(0), game = r.GetString(10), kind = r.GetString(1), at = r.GetDateTime(2),
            players = new[] { PlayerRef(r, 3), PlayerRef(r, 5) }, winner = r.GetInt32(7), reason = r.GetString(8), shots,
        };
    }

    private static int Mm(Fx v) => (int)Math.Round(v.ToDouble() * 1000);

    /// <summary>Every ball as [x, y] in mm, or null when it is off the table.</summary>
    private static int[][] Snap(Ball[] balls)
    {
        var s = new int[balls.Length][];
        for (int i = 0; i < balls.Length; i++) s[i] = balls[i].OnTable ? new[] { Mm(balls[i].Pos.X), Mm(balls[i].Pos.Y) } : null;
        return s;
    }

    private static object TableShape(TableSpec t, PhysicsParams p) => new
    {
        halfWidth = Mm(t.HalfWidth), halfLength = Mm(t.HalfLength), ballRadius = Mm(p.BallRadius),
        pockets = t.Pockets.Select(k => new { x = Mm(k.Center.X), y = Mm(k.Center.Y), r = Mm(k.Radius) }).ToList(),
        cushions = t.Cushions.Select(k => new { ax = Mm(k.A.X), ay = Mm(k.A.Y), bx = Mm(k.B.X), by = Mm(k.B.Y) }).ToList(),
    };

    /// <summary>
    /// Plays the match again stroke by stroke like <see cref="Replay.Play"/> (same rack, rules and stop condition, so the
    /// table fingerprints still match), sampling the balls 30 times a second for the panel's player.
    /// The replay's own header says which game it was, and so which table, rack and rules to use.
    /// </summary>
    internal static object Simulate(string id, Replay rep, object[] players)
    {
        GameMode mode = rep.Mode;
        TableSpec table = Games.Table(mode);
        PhysicsParams p = Games.Physics(mode);
        Ball[] balls = Games.Rack(mode, table, p);
        Rules rules = Games.NewRules(mode);
        int mismatch = -1;
        var steps = new List<object>();
        int[][] start = Snap(balls);
        for (int i = 0; i < rep.Entries.Count && rules.Winner < 0; i++)
        {
            ReplayEntry e = rep.Entries[i];
            if (e.By != rules.Turn && e.Kind != ReplayStep.Resign) { mismatch = i; break; }
            var frames = new List<int[][]>();
            var events = new List<object>();
            var potted = new List<int>();
            object shot = null, place = null;
            string kind;
            if (e.Kind == ReplayStep.Timeout) { kind = "timeout"; frames.Add(Snap(balls)); rules.Timeout(); }
            else if (e.Kind == ReplayStep.Resign) { kind = "resign"; frames.Add(Snap(balls)); rules.Winner = 1 - e.By; }
            else
            {
                kind = "shot";
                if (e.PlaceCue)
                {
                    var cue = new FxVec2(new Fx(e.CueX), new Fx(e.CueY));
                    if (!rules.BallInHand || !rules.CanPlace(table, p, balls, cue)) { mismatch = i; break; }
                    balls[Rack.CueBall].Pos = cue;
                    place = new { x = Mm(cue.X), y = Mm(cue.Y) };
                }
                if (!rules.CanStrike(balls, e.Shot.Ball)) { mismatch = i; break; }
                shot = new { angle = Math.Round(e.Shot.Angle * 2 * Math.PI / FxTrig.FullTurn, 5), power = e.Shot.Power, spinX = e.Shot.SpinX, spinY = e.Shot.SpinY };
                frames.Add(Snap(balls));
                var sim = new ShotSim(table, p, balls);
                sim.Strike(e.Shot);
                int limit = ShotSim.MaxSeconds * p.StepsPerSecond, frame = 1;
                while (sim.StepCount < limit && sim.Step())
                    if (sim.StepCount * ReplayFps >= frame * p.StepsPerSecond) { frames.Add(Snap(balls)); frame++; }
                if (sim.AnyMoving)   // as RunToRest: a table still moving after a minute is stopped where it is
                    for (int b = 0; b < balls.Length; b++) { balls[b].Vel = FxVec2.Zero; balls[b].Wx = balls[b].Wy = balls[b].Wz = Fx.Zero; }
                frames.Add(Snap(balls));
                if (sim.Hash() != e.Hash && mismatch < 0) mismatch = i;
                foreach (SimEvent ev in sim.Events)
                {
                    if (ev.Type == SimEventType.Pocket && ev.A != Rack.CueBall) potted.Add(ev.A);   // ball 0 goes last (below)
                    events.Add(new { t = Math.Round(ev.Step / (double)p.StepsPerSecond, 3), type = ev.Type switch { SimEventType.BallBall => "ball", SimEventType.Cushion => "cushion", _ => "pocket" }, a = ev.A, b = ev.B });
                }
                if (sim.Events.Any(ev => ev.Type == SimEventType.Pocket && ev.A == Rack.CueBall)) potted.Add(0);
                rules.Resolve(table, p, balls, sim.Events, e.Shot.Ball);
            }
            steps.Add(new
            {
                i, by = e.By, kind, ball = kind == "shot" ? e.Shot.Ball : 0, shot, placeCue = place, frames, events, potted,
                foul = kind == "shot" ? rules.LastFoul.ToString() : (kind == "timeout" ? Foul.TimeOut.ToString() : "None"),
                keptTurn = kind == "shot" && rules.LastShotKeptTurn, turnAfter = rules.Turn,
                groups = new[] { rules.Groups[0].ToString(), rules.Groups[1].ToString() }, winner = rules.Winner,
                score = mode == GameMode.Pyramid || mode == GameMode.Snooker ? new[] { rules.Score[0], rules.Score[1] } : null,
            });
        }
        return new
        {
            id, game = Games.Name(mode), ballCount = balls.Length, fps = ReplayFps, valid = mismatch < 0, mismatchAt = mismatch,
            table = TableShape(table, p), players, start, steps,
        };
    }
}
