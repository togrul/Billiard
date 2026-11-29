using System.Security.Cryptography;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>A shared stroke as the phone plays it: the match up to and including the stroke, and who played it in what.</summary>
public sealed class WatchDto
{
    public string id, game, name, avatar, frame, cue, table, balls, replay;
    public int stroke, potted, views;
    public bool featured;
}

/// <summary>
/// Sharing one stroke: "share" (code = a match the player took part in, empty = their latest) stores the player's best
/// stroke of it (the one that potted the most balls, found by playing the replay again) under an 8-letter id and
/// answers with the id and a link; "watch" (code = id) sends what the phone needs to play it; "shot_week" sends the
/// shot of the week: the admin's pick if there is one this week, else the most watched stroke shared in the last 7 days.
/// A replay is a few hundred bytes (Kiy.Core.Replay), so a shared stroke costs next to nothing.
/// </summary>
public sealed class Shares
{
    public static readonly HashSet<string> Messages = new() { "share", "watch", "shot_week" };
    private const string Letters = "abcdefghijkmnpqrstuvwxyz23456789";
    private readonly Db _db;
    private readonly Economy _econ;

    public Shares(Db db, Economy econ) { _db = db; _econ = econ; }

    public async Task Handle(Session s, Msg m, CancellationToken ct)
    {
        switch (m.t)
        {
            case "share":
            {
                var (id, error) = await Share(s.Player, m.code, ct);
                if (error != null) s.Error(error);
                else s.Send(new Msg { t = "share", code = id, data = "/r/" + id });
                break;
            }
            case "watch":
            {
                WatchDto w = await Watch(m.code, s.Player.Id, ct);
                if (w == null) s.Error("no_share");
                else s.Send(new Msg { t = "watch", code = w.id, data = JsonSerializer.Serialize(w, Progress.Json) });
                break;
            }
            case "shot_week":
            {
                WatchDto w = await ShotOfTheWeek(ct);
                s.Send(new Msg { t = "shot_week", code = w?.id, data = w == null ? null : JsonSerializer.Serialize(w, Progress.Json) });
                break;
            }
        }
    }

    /// <summary>The best stroke this player played in the match: (entry index, balls potted); (-1, 0) when none potted.</summary>
    public static (int stroke, int potted) BestStroke(Replay replay, int seat)
    {
        TableSpec table = Games.Table(replay.Mode);
        PhysicsParams p = Games.Physics(replay.Mode);
        Ball[] balls = Games.Rack(replay.Mode, table, p);
        Rules rules = Games.NewRules(replay.Mode);
        int best = -1, bestPotted = 0;
        for (int i = 0; i < replay.Entries.Count && rules.Winner < 0; i++)
        {
            ReplayEntry e = replay.Entries[i];
            if (e.Kind == ReplayStep.Timeout) { rules.Timeout(); continue; }
            if (e.Kind == ReplayStep.Resign) break;
            if (e.PlaceCue) balls[Rack.CueBall].Pos = new FxVec2(new Fx(e.CueX), new Fx(e.CueY));
            var sim = new ShotSim(table, p, balls);
            sim.Strike(e.Shot);
            sim.RunToRest();
            int potted = 0;
            foreach (SimEvent ev in sim.Events) if (ev.Type == SimEventType.Pocket && (ev.A != Rack.CueBall || replay.Mode == GameMode.Pyramid)) potted++;
            if (e.By == seat && potted >= bestPotted && potted > 0) { best = i; bestPotted = potted; }
            rules.Resolve(table, p, balls, sim.Events, e.Shot);
        }
        return (best, bestPotted);
    }

    public async Task<(string id, string error)> Share(Player p, string matchId, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        string match, text, game; int seat;
        await using (var cmd = new NpgsqlCommand(string.IsNullOrEmpty(matchId)
            ? "SELECT id, replay, game, CASE WHEN player0 = $1 THEN 0 ELSE 1 END FROM matches WHERE player0 = $1 OR player1 = $1 ORDER BY created_at DESC LIMIT 1"
            : "SELECT id, replay, game, CASE WHEN player0 = $1 THEN 0 ELSE 1 END FROM matches WHERE id = $2 AND (player0 = $1 OR player1 = $1)", c))
        {
            cmd.Parameters.AddWithValue(p.Id);
            if (!string.IsNullOrEmpty(matchId)) cmd.Parameters.AddWithValue(matchId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return (null, "no_replay");
            match = r.GetString(0); text = r.GetString(1); game = r.GetString(2); seat = r.GetInt32(3);
        }
        // the same match shared again gives the same link
        await using (var existing = new NpgsqlCommand("SELECT id FROM shares WHERE match_id = $1 AND player_id = $2", c))
        {
            existing.Parameters.AddWithValue(match); existing.Parameters.AddWithValue(p.Id);
            if (await existing.ExecuteScalarAsync(ct) is string old) return (old, null);
        }
        Replay replay;
        try { replay = Replay.Read(text); } catch (FormatException) { return (null, "no_replay"); }
        var (stroke, potted) = BestStroke(replay, seat);
        if (stroke < 0) return (null, "nothing_to_share");   // no ball dropped on any of this player's strokes
        string id = new string(Enumerable.Range(0, 8).Select(_ => Letters[RandomNumberGenerator.GetInt32(Letters.Length)]).ToArray());
        await using (var ins = new NpgsqlCommand("INSERT INTO shares (id, match_id, player_id, stroke, potted, game) VALUES ($1, $2, $3, $4, $5, $6)", c))
        {
            ins.Parameters.AddWithValue(id); ins.Parameters.AddWithValue(match); ins.Parameters.AddWithValue(p.Id);
            ins.Parameters.AddWithValue(stroke); ins.Parameters.AddWithValue(potted); ins.Parameters.AddWithValue(game);
            await ins.ExecuteNonQueryAsync(ct);
        }
        return (id, null);
    }

    /// <summary>A shared stroke to play; a viewer other than the sharer counts as one view (once).</summary>
    public async Task<WatchDto> Watch(string id, string viewer, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 16) return null;
        await using var c = await _db.Open(ct);
        WatchDto w = await Load(c, "s.id = $1", id, ct);
        if (w == null) return null;
        if (viewer != null)
        {
            await using var v = new NpgsqlCommand("""
                WITH seen AS (INSERT INTO share_views (share_id, player_id) SELECT $1, $2 WHERE $2 <> (SELECT player_id FROM shares WHERE id = $1)
                              ON CONFLICT DO NOTHING RETURNING 1)
                UPDATE shares SET views = views + (SELECT count(*) FROM seen) WHERE id = $1 RETURNING views
                """, c);
            v.Parameters.AddWithValue(id); v.Parameters.AddWithValue(viewer);
            w.views = (int)(await v.ExecuteScalarAsync(ct))!;
        }
        return w;
    }

    public async Task<WatchDto> ShotOfTheWeek(CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        return await Load(c, "s.created_at > now() - interval '7 days' ORDER BY s.featured DESC, s.views DESC, s.potted DESC, s.created_at DESC LIMIT 1", null, ct);
    }

    private async Task<WatchDto> Load(NpgsqlConnection c, string where, string id, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"""
            SELECT s.id, s.game, pl.name, s.stroke, s.potted, s.views, s.featured, m.replay, s.player_id
            FROM shares s JOIN matches m ON m.id = s.match_id JOIN players pl ON pl.id = s.player_id
            WHERE {where}
            """, c);
        if (id != null) cmd.Parameters.AddWithValue(id);
        WatchDto w;
        string player;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return null;
            w = new WatchDto { id = r.GetString(0), game = r.GetString(1), name = r.GetString(2), stroke = r.GetInt32(3), potted = r.GetInt32(4), views = r.GetInt32(5), featured = r.GetBoolean(6) };
            string text = r.GetString(7);
            player = r.GetString(8);
            // only the match up to the stroke travels
            string[] lines = text.Replace("\r", "").Split('\n');
            w.replay = string.Join('\n', lines.Take(Math.Min(lines.Length, w.stroke + 2)));
        }
        var faces = await Inventory.Faces(c, _econ, new List<string> { player }, ct);
        (w.avatar, w.frame) = faces[player];
        string[] worn = _econ.Loadout(await Inventory.Rows(c, null, player, ct));
        w.cue = Economy.InSlot(worn, "cue"); w.table = Economy.InSlot(worn, "table"); w.balls = Economy.InSlot(worn, "balls");
        return w;
    }
}
