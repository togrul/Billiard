using Kiy.Core;
using System.Diagnostics;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// Admin API: more player actions, the ledger, leaderboards, Grand Prix, season, daily puzzle, clubs, push segments,
/// the audit log and the server's health (docs/ADMIN_API.md).
/// </summary>
public static partial class AdminApi
{
    private sealed record ItemBody(string itemId, string reason);
    private sealed record RenameBody(string name);
    private sealed record RatingBody(int rating, string reason);
    private sealed record PreviewBody(string playerId, Segment segment);

    private static readonly DateTimeOffset StartedAt = DateTimeOffset.UtcNow;

    private static void MapCommunity(RouteGroupBuilder g)
    {
        // ------------------------------------------------------------ players

        g.MapPost("/players/{id}/items", async (Db db, Economy econ, Accounts accounts, Lobby lobby, IServiceProvider services, string id, ItemBody body) =>
        {
            if (body == null || string.IsNullOrWhiteSpace(body.reason)) return Results.BadRequest(new { error = "itemId and reason" });
            if (!econ.Items.TryGetValue(body.itemId ?? "", out CatalogItem item)) return Results.BadRequest(new { error = "unknown_item" });
            await using var c = await db.Open();
            await using var tx = await c.BeginTransactionAsync();
            if (!await Exists(c, tx, id)) return Results.NotFound();
            await Inventory.LockPlayer(c, tx, id, default);
            Inventory.Grant got = await Inventory.GrantOne(c, tx, econ, id, item, "admin", default);
            if (got == Inventory.Grant.Owned) return Results.BadRequest(new { error = "already_owned" });
            if (got == Inventory.Grant.SoldOut) return Results.BadRequest(new { error = "limited_sold_out" });
            await Inventory.CheckAuras(c, tx, econ, id, default);
            await tx.CommitAsync();
            await Refresh(db, econ, accounts, lobby, services, id);
            return Results.Ok(new { ok = true });
        });

        g.MapDelete("/players/{id}/items/{itemId}", async (Db db, Economy econ, Accounts accounts, Lobby lobby, IServiceProvider services, string id, string itemId) =>
        {
            if (econ.Items.TryGetValue(itemId, out CatalogItem item) && (item.isDefault || item.free)) return Results.BadRequest(new { error = "default_item" });
            await using var c = await db.Open();
            await using var tx = await c.BeginTransactionAsync();
            await using (var del = new NpgsqlCommand("DELETE FROM inventory WHERE player_id = $1 AND item_id = $2", c, tx))
            {
                del.Parameters.AddWithValue(id); del.Parameters.AddWithValue(itemId);
                if (await del.ExecuteNonQueryAsync() == 0) return Results.NotFound();
            }
            await using (var off = new NpgsqlCommand("DELETE FROM equipped WHERE player_id = $1 AND item_id = $2", c, tx))
            {
                off.Parameters.AddWithValue(id); off.Parameters.AddWithValue(itemId);
                await off.ExecuteNonQueryAsync();
            }
            await tx.CommitAsync();
            await Refresh(db, econ, accounts, lobby, services, id);
            return Results.Ok(new { ok = true });
        });

        g.MapPost("/players/{id}/rename", async (Db db, Accounts accounts, Lobby lobby, IServiceProvider services, string id, RenameBody body) =>
        {
            string clean = Accounts.Clean(body?.name);
            if (clean == null || clean.Length < 2) return Results.BadRequest(new { error = "name: 2–16 letters" });
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("UPDATE players SET name = $2 WHERE id = $1", c);
            cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(clean);
            if (await cmd.ExecuteNonQueryAsync() == 0) return Results.NotFound();
            Player p = accounts.Cached(id);
            if (p != null) p.Name = clean;
            Session s = lobby.SessionOf(id);
            if (s != null) await services.GetRequiredService<Shop>().SendProfile(s);
            else lobby.PushElsewhere(id, "profile");   // online on another server
            return Results.Ok(new { ok = true, name = clean });
        });

        g.MapPost("/players/{id}/rating", async (Db db, Accounts accounts, string id, RatingBody body) =>
        {
            if (body == null || body.rating < 0 || body.rating > 4000 || string.IsNullOrWhiteSpace(body.reason)) return Results.BadRequest(new { error = "rating 0–4000 and a reason" });
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("UPDATE players SET rating = $2 WHERE id = $1", c);
            cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(body.rating);
            if (await cmd.ExecuteNonQueryAsync() == 0) return Results.NotFound();
            Player p = accounts.Cached(id);
            if (p != null) p.Rating = body.rating;
            return Results.Ok(new { ok = true });
        });

        g.MapPost("/players/{id}/kick", (Lobby lobby, string id) =>
        {
            Session s = lobby.SessionOf(id);
            if (s != null) { s.Error("kicked"); _ = Task.Delay(300).ContinueWith(_ => s.Kick()); }
            bool elsewhere = s == null && lobby.PushElsewhere(id, "kick", "kicked");
            return Results.Ok(new { ok = true, wasOnline = s != null || elsewhere });
        });

        // ------------------------------------------------------------ money

        g.MapGet("/ledger", async (Db db, string playerId, string currency, int? page) =>
        {
            int p = Math.Max(0, page ?? 0);
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT l.player_id, coalesce(p.name, ''), l.currency, l.amount, l.reason, l.created_at
                FROM ledger l LEFT JOIN players p ON p.id = l.player_id
                WHERE ($1 = '' OR l.player_id = $1) AND ($2 = '' OR l.currency = $2)
                ORDER BY l.created_at DESC, l.id DESC LIMIT 100 OFFSET $3
                """, c);
            cmd.Parameters.AddWithValue((playerId ?? "").Trim()); cmd.Parameters.AddWithValue((currency ?? "").Trim()); cmd.Parameters.AddWithValue(p * 100);
            var rows = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                rows.Add(new { playerId = r.GetString(0), name = r.GetString(1), currency = r.GetString(2), amount = r.GetInt64(3), reason = r.GetString(4), createdAt = r.GetDateTime(5) });
            return Results.Ok(new { page = p, rows });
        });

        // ------------------------------------------------------------ competition

        g.MapGet("/leaderboard", async (Db db, string country, int? page) =>
        {
            int p = Math.Max(0, page ?? 0);
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT id, name, rating, wins, losses, country, city FROM players
                WHERE banned_at IS NULL AND ($1 = '' OR country = upper($1))
                ORDER BY rating DESC, wins DESC, id LIMIT 100 OFFSET $2
                """, c);
            cmd.Parameters.AddWithValue((country ?? "").Trim()); cmd.Parameters.AddWithValue(p * 100);
            var rows = new List<object>();
            int rank = p * 100;
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                rows.Add(new { rank = ++rank, id = r.GetString(0), name = r.GetString(1), rating = r.GetInt32(2), wins = r.GetInt32(3), losses = r.GetInt32(4), country = r.GetString(5), city = r.GetString(6) });
            return Results.Ok(new { page = p, rows });
        });

        g.MapGet("/grandprix", async (Db db, Progression rules, TimeProvider time, string weekend) =>
        {
            string current = rules.GrandPrixWindow(time.GetUtcNow()).weekend;
            string wk = string.IsNullOrWhiteSpace(weekend) ? current : weekend.Trim();
            await using var c = await db.Open();
            var weekends = new List<string>();
            await using (var cmd = new NpgsqlCommand("SELECT DISTINCT weekend FROM gp_scores ORDER BY weekend DESC LIMIT 20", c))
            await using (var r = await cmd.ExecuteReaderAsync())
                while (await r.ReadAsync()) weekends.Add(r.GetString(0));
            if (!weekends.Contains(current)) weekends.Insert(0, current);
            var top = new List<object>();
            await using (var cmd = new NpgsqlCommand($"SELECT s.player_id, coalesce(p.name, ''), s.points, s.played, s.place FROM ({Progress.Standings()}) s LEFT JOIN players p ON p.id = s.player_id ORDER BY s.place LIMIT 100", c))
            {
                cmd.Parameters.AddWithValue(wk); cmd.Parameters.AddWithValue(rules.Tournaments.grandPrix.countBest);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) top.Add(new { playerId = r.GetString(0), name = r.GetString(1), points = r.GetInt32(2), matches = r.GetInt32(3), place = (int)r.GetInt64(4) });
            }
            bool paid;
            await using (var cmd = new NpgsqlCommand("SELECT 1 FROM gp_paid WHERE weekend = $1", c)) { cmd.Parameters.AddWithValue(wk); paid = await cmd.ExecuteScalarAsync() != null; }
            int finalSize = rules.Tournaments.grandPrix.finalSize;
            return Results.Ok(new { weekend = wk, current, weekends, top, paid, finalSize, finalists = top.Take(finalSize).ToList(), closesAt = rules.GrandPrixCloses(wk) });
        });

        g.MapGet("/trophies", async (Db db, int? page) =>
        {
            int p = Math.Max(0, page ?? 0);
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT t.player_id, coalesce(p.name, ''), t.kind, t.place, t.label, t.created_at
                FROM trophies t LEFT JOIN players p ON p.id = t.player_id ORDER BY t.created_at DESC LIMIT 100 OFFSET $1
                """, c);
            cmd.Parameters.AddWithValue(p * 100);
            var rows = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                rows.Add(new { playerId = r.GetString(0), name = r.GetString(1), kind = r.GetString(2), place = r.GetInt32(3), label = r.GetString(4), createdAt = r.GetDateTime(5) });
            return Results.Ok(new { page = p, rows });
        });

        g.MapGet("/season", async (Db db, Progression rules, TimeProvider time) =>
        {
            var (season, name, left) = rules.Season(time.GetUtcNow());
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("SELECT count(*), count(*) FILTER (WHERE premium >= 1), count(*) FILTER (WHERE premium >= 2) FROM pass WHERE season = $1", c);
            cmd.Parameters.AddWithValue(season);
            long passPlayers, premium, premiumPlus;
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                await r.ReadAsync();
                passPlayers = r.GetInt64(0); premium = r.GetInt64(1); premiumPlus = r.GetInt64(2);
            }
            // the seasons closed so far (SeasonCloser): when, how many were paid, by league
            var closed = new List<object>();
            await using (var cl = new NpgsqlCommand("""
                SELECT sc.season, sc.players, sc.closed_at,
                       coalesce((SELECT json_object_agg(league, n) FROM (SELECT league, count(*) AS n FROM season_results sr WHERE sr.season = sc.season GROUP BY league) x), '{}')::text
                FROM seasons_closed sc ORDER BY sc.season DESC LIMIT 12
                """, c))
            await using (var r = await cl.ExecuteReaderAsync())
                while (await r.ReadAsync())
                    closed.Add(new { season = r.GetInt32(0), players = r.GetInt32(1), closedAt = r.GetDateTime(2), leagues = System.Text.Json.JsonDocument.Parse(r.GetString(3)).RootElement.Clone() });
            return Results.Ok(new
            {
                season, name, secondsLeft = left, levels = rules.Pass.levels, passPlayers, premium, premiumPlus, closed,
                seasonEnd = new { rules.SeasonEnd.minMatches, rules.SeasonEnd.softReset },
            });
        });

        g.MapGet("/dailyshot", async (Db db, DailyShots shots, Progression rules, int? days) =>
        {
            await using var c = await db.Open();
            // per day and table: players who tried, tries, solves; a day's row adds the tables up (players counted once)
            var perDay = new SortedDictionary<int, (long players, long attempts, long solved, Dictionary<string, object> games)>();
            await using (var cmd = new NpgsqlCommand("""
                SELECT day, count(DISTINCT player_id), sum(attempts), count(*) FILTER (WHERE solved) FROM daily_shots
                WHERE day > (extract(epoch FROM now()) / 86400)::int - $1 GROUP BY day
                """, c))
            {
                cmd.Parameters.AddWithValue(Math.Clamp(days ?? 14, 1, 90));
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) perDay[r.GetInt32(0)] = (r.GetInt64(1), r.GetInt64(2), r.GetInt64(3), new Dictionary<string, object>());
            }
            await using (var cmd = new NpgsqlCommand("""
                SELECT day, game, count(*), sum(attempts), count(*) FILTER (WHERE solved) FROM daily_shots
                WHERE day > (extract(epoch FROM now()) / 86400)::int - $1 GROUP BY day, game
                """, c))
            {
                cmd.Parameters.AddWithValue(Math.Clamp(days ?? 14, 1, 90));
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                    if (perDay.TryGetValue(r.GetInt32(0), out var d))
                        d.games[r.GetString(1)] = new { players = r.GetInt64(2), attempts = r.GetInt64(3), solved = r.GetInt64(4) };
            }
            var rows = perDay.Select(kv => new
            {
                day = DateTime.UnixEpoch.AddDays(kv.Key).ToString("yyyy-MM-dd"),
                players = kv.Value.players, attempts = kv.Value.attempts, solved = kv.Value.solved, games = kv.Value.games,
            }).ToList();

            // today's puzzles: what each table asks, how forgiving it is, how long it took to make
            int today = shots.Today;
            var puzzles = new List<object>();
            foreach (GameMode game in Games.All)
            {
                DailyPuzzle p = await shots.PuzzleAsync(today, game);
                DailyShotGame cfg = rules.DailyShot.Game(Games.Name(game));
                puzzles.Add(new
                {
                    game = Games.Name(game), kind = DailyShots.KindName(p.Kind), target = p.Target, pocket = p.Pocket, via = p.Via,
                    solutions = p.Solutions, grid = DailyPuzzle.Grid, difficulty = p.Difficulty, band = p.Band,
                    attempts = cfg.attempts, chalk = cfg.chalk, ms = shots.MadeIn(today, game),
                });
            }
            return Results.Ok(new { days = rows, today = DateTime.UnixEpoch.AddDays(today).ToString("yyyy-MM-dd"), puzzles });
        });

        // ------------------------------------------------------------ clubs

        g.MapGet("/clubs", async (Db db, string q, int? page) =>
        {
            int p = Math.Max(0, page ?? 0);
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT cl.id, cl.name, cl.code, cl.owner, coalesce(o.name, ''), (SELECT count(*) FROM club_members m WHERE m.club_id = cl.id), cl.created_at
                FROM clubs cl LEFT JOIN players o ON o.id = cl.owner
                WHERE $1 = '' OR cl.name ILIKE '%' || $1 || '%' OR cl.code = upper($1)
                ORDER BY 6 DESC, cl.created_at DESC LIMIT 50 OFFSET $2
                """, c);
            cmd.Parameters.AddWithValue((q ?? "").Trim()); cmd.Parameters.AddWithValue(p * 50);
            var clubs = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) clubs.Add(ClubRow(r));
            return Results.Ok(new { page = p, clubs });
        });

        g.MapGet("/clubs/{id:long}", async (Db db, long id) =>
        {
            await using var c = await db.Open();
            object club;
            await using (var cmd = new NpgsqlCommand("""
                SELECT cl.id, cl.name, cl.code, cl.owner, coalesce(o.name, ''), (SELECT count(*) FROM club_members m WHERE m.club_id = cl.id), cl.created_at
                FROM clubs cl LEFT JOIN players o ON o.id = cl.owner WHERE cl.id = $1
                """, c))
            {
                cmd.Parameters.AddWithValue(id);
                await using var r = await cmd.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return Results.NotFound();
                club = ClubRow(r);
            }
            var members = new List<object>();
            await using (var cmd = new NpgsqlCommand("""
                SELECT p.id, p.name, p.rating, m.joined_at FROM club_members m JOIN players p ON p.id = m.player_id WHERE m.club_id = $1 ORDER BY m.joined_at
                """, c))
            {
                cmd.Parameters.AddWithValue(id);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) members.Add(new { id = r.GetString(0), name = r.GetString(1), rating = r.GetInt32(2), joinedAt = r.GetDateTime(3) });
            }
            return Results.Ok(new { club, members });
        });

        g.MapDelete("/clubs/{id:long}/members/{playerId}", async (Db db, Social social, long id, string playerId) =>
        {
            await using (var c = await db.Open())
            await using (var cmd = new NpgsqlCommand("SELECT 1 FROM club_members WHERE club_id = $1 AND player_id = $2", c))
            {
                cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(playerId);
                if (await cmd.ExecuteScalarAsync() == null) return Results.NotFound();
            }
            await social.LeaveClub(playerId);
            return Results.Ok(new { ok = true });
        });

        g.MapDelete("/clubs/{id:long}", async (Db db, long id) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("DELETE FROM clubs WHERE id = $1", c);   // members go with it (ON DELETE CASCADE)
            cmd.Parameters.AddWithValue(id);
            return await cmd.ExecuteNonQueryAsync() == 0 ? Results.NotFound() : Results.Ok(new { ok = true });
        });

        // ------------------------------------------------------------ push, audit, system

        g.MapPost("/push/preview", async (Db db, PreviewBody body) =>
        {
            List<string> who = await PushTargets(db, body?.playerId, body?.segment);
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand(who == null
                ? "SELECT count(DISTINCT player_id), count(*), (SELECT count(*) FROM players WHERE banned_at IS NULL) FROM push_tokens"
                : "SELECT count(DISTINCT player_id), count(*), cardinality($1::text[]) FROM push_tokens WHERE player_id = ANY($1)", c);
            if (who != null) cmd.Parameters.AddWithValue(who.ToArray());
            await using var r = await cmd.ExecuteReaderAsync();
            await r.ReadAsync();
            return Results.Ok(new { players = Convert.ToInt64(r.GetValue(2)), reachable = r.GetInt64(0), devices = r.GetInt64(1) });
        });

        g.MapGet("/audit", async (Db db, int? page) =>
        {
            int p = Math.Max(0, page ?? 0);
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("SELECT id, at, usr, action, target, detail, status FROM admin_audit ORDER BY id DESC LIMIT 100 OFFSET $1", c);
            cmd.Parameters.AddWithValue(p * 100);
            var rows = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                rows.Add(new { id = r.GetInt64(0), at = r.GetDateTime(1), user = r.GetString(2), action = r.GetString(3), target = r.GetString(4), detail = r.GetString(5), status = r.GetInt32(6) });
            return Results.Ok(new { page = p, rows });
        });

        g.MapGet("/system", async (Db db, Lobby lobby, Economy econ, Push push, IConfiguration config) =>
        {
            await using var c = await db.Open();
            int schema = Convert.ToInt32(await new NpgsqlCommand("SELECT max(version) FROM schema_version", c).ExecuteScalarAsync());
            long size = Convert.ToInt64(await new NpgsqlCommand("SELECT pg_database_size(current_database())", c).ExecuteScalarAsync());
            DateTimeOffset now = DateTimeOffset.UtcNow;
            return Results.Ok(new
            {
                version = typeof(AdminApi).Assembly.GetName().Version?.ToString() ?? "", startedAt = StartedAt, uptimeSeconds = (long)(now - StartedAt).TotalSeconds,
                schemaVersion = schema, dbSizeBytes = size, online = lobby.OnlineCount, rooms = lobby.RoomCount, queue = lobby.QueueCount, configDir = econ.Dir,
                memoryMb = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024),
                push = new { apple = push.AppleReady, google = push.GoogleReady },
                store = new
                {
                    apple = !string.IsNullOrEmpty(config["APPLE_ISSUER_ID"]) && !string.IsNullOrEmpty(config["APPLE_KEY_ID"]) && !string.IsNullOrEmpty(config["APPLE_PRIVATE_KEY"]),
                    google = !string.IsNullOrEmpty(config["GOOGLE_PLAY_SERVICE_ACCOUNT_JSON"]) && !string.IsNullOrEmpty(config["Store:Google:PackageName"]),
                    fake = config.GetValue<bool>("Store:AllowFake"),
                },
            });
        });
    }

    private static object ClubRow(NpgsqlDataReader r) => new
    {
        id = r.GetInt64(0), name = r.GetString(1), code = r.GetString(2),
        owner = r.IsDBNull(3) ? null : new { id = r.GetString(3), name = r.GetString(4) }, members = r.GetInt64(5), createdAt = r.GetDateTime(6),
    };

    private static async Task<bool> Exists(NpgsqlConnection c, NpgsqlTransaction tx, string playerId)
    {
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM players WHERE id = $1", c, tx);
        cmd.Parameters.AddWithValue(playerId);
        return await cmd.ExecuteScalarAsync() != null;
    }

    /// <summary>After the panel changed what a player owns: the cached loadout follows, and the phone (if online) is told.</summary>
    private static async Task Refresh(Db db, Economy econ, Accounts accounts, Lobby lobby, IServiceProvider services, string id)
    {
        Player p = accounts.Cached(id);
        if (p != null)
        {
            await using var c = await db.Open();
            Accounts.SetLoadout(p, await Inventory.Rows(c, null, id, default), econ);
        }
        Session s = lobby.SessionOf(id);
        if (s != null) await services.GetRequiredService<Shop>().SendProfile(s);
        else lobby.PushElsewhere(id, "profile");   // online on another server
    }

    /// <summary>Who a push goes to: one player, a segment, or everyone (null).</summary>
    private static async Task<List<string>> PushTargets(Db db, string playerId, Segment seg)
    {
        if (!string.IsNullOrWhiteSpace(playerId)) return new List<string> { playerId.Trim() };
        if (seg == null || (string.IsNullOrWhiteSpace(seg.country) && seg.minRating == null && seg.maxRating == null && seg.inactiveDays == null)) return null;
        await using var c = await db.Open();
        await using var cmd = new NpgsqlCommand("""
            SELECT p.id FROM players p
            WHERE p.banned_at IS NULL
              AND ($1 = '' OR p.country = upper($1))
              AND ($2::int IS NULL OR p.rating >= $2) AND ($3::int IS NULL OR p.rating <= $3)
              AND ($4::int IS NULL OR NOT EXISTS (SELECT 1 FROM events e WHERE e.player_id = p.id AND e.name = 'session_start' AND e.at > now() - make_interval(days => $4)))
            """, c);
        cmd.Parameters.AddWithValue((seg.country ?? "").Trim());
        cmd.Parameters.Add(new NpgsqlParameter { Value = (object)seg.minRating ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Integer });
        cmd.Parameters.Add(new NpgsqlParameter { Value = (object)seg.maxRating ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Integer });
        cmd.Parameters.Add(new NpgsqlParameter { Value = (object)seg.inactiveDays ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Integer });
        var ids = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) ids.Add(r.GetString(0));
        return ids;
    }
}
