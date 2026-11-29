using System.Text.Json;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// The admin panel's only way in (docs/GAME_PLAN.md §4.1: the panel never writes the game's tables itself).
/// Every call needs "Authorization: Bearer &lt;Admin:Token&gt;"; with no token configured the whole API is off.
/// Money only moves through Wallet.Post (ledger, idempotency key), as everywhere else.
///
///   GET  /admin/kpis?days=14                    DAU, new players, matches, revenue per day; D1/D7 retention; online now
///   GET  /admin/players?q=&page=                players by name, handle or id
///   GET  /admin/players/{id}                    one player: balances, loadout, recent matches, purchases, flags, likes
///   POST /admin/players/{id}/grant              { currency, amount, reason }  (negative takes away; never below zero)
///   POST /admin/players/{id}/ban                { reason }   ·  POST /admin/players/{id}/unban
///   GET  /admin/flags?status=open               the anti-cheat review queue
///   POST /admin/flags/{id}                      { status: cleared|confirmed, note }
///   GET  /admin/purchases?page=                 store purchases, newest first
///   GET  /admin/events?days=7                   event counts per day and name
///   POST /admin/push                            { title, body, playerId? }  (no player = everyone)
/// </summary>
public static partial class AdminApi
{
    private sealed record Grant(string currency, long amount, string reason);
    private sealed record Ban(string reason);
    private sealed record FlagUpdate(string status, string note);
    private sealed record PushRequest(string title, string body, string playerId, Segment segment);
    private sealed record Segment(string country, int? minRating, int? maxRating, int? inactiveDays);

    public static void MapAdmin(this WebApplication app)
    {
        string token = app.Configuration["Admin:Token"] ?? "";
        RouteGroupBuilder g = app.MapGroup("/admin");
        g.RequireRateLimiting(Limits.Admin);
        Content.MapAdmin(g);
        g.AddEndpointFilter(async (ctx, next) =>
        {
            string auth = ctx.HttpContext.Request.Headers.Authorization.ToString();
            if (token.Length < 16 || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.UTF8.GetBytes(auth), System.Text.Encoding.UTF8.GetBytes("Bearer " + token)))
                return Results.Unauthorized();
            return await next(ctx);
        });
        // every change made from the panel is written down: who, what, on what, with which body, and how it went
        g.AddEndpointFilter(async (ctx, next) =>
        {
            object result = await next(ctx);
            HttpRequest req = ctx.HttpContext.Request;
            if (HttpMethods.IsGet(req.Method)) return result;
            int status = result is IStatusCodeHttpResult sc ? sc.StatusCode ?? 200 : 200;
            object body = ctx.Arguments.FirstOrDefault(a => a != null && a.GetType().DeclaringType == typeof(AdminApi));
            string detail = body == null ? "" : JsonSerializer.Serialize(body, Pretty);
            if (detail.Length > 4000) detail = detail[..4000] + "…";
            string pattern = (ctx.HttpContext.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? req.Path.ToString();
            string target = string.Join(" ", req.RouteValues.Select(v => v.Key + "=" + v.Value));
            string user = req.Headers["X-Admin-User"].ToString();
            await using var c = await ctx.HttpContext.RequestServices.GetRequiredService<Db>().Open();
            await using var cmd = new NpgsqlCommand("INSERT INTO admin_audit (usr, action, target, detail, status) VALUES ($1, $2, $3, $4, $5)", c);
            cmd.Parameters.AddWithValue(user.Length > 120 ? user[..120] : user); cmd.Parameters.AddWithValue(req.Method + " " + pattern);
            cmd.Parameters.AddWithValue(target); cmd.Parameters.AddWithValue(detail); cmd.Parameters.AddWithValue(status);
            await cmd.ExecuteNonQueryAsync();
            return result;
        });
        MapMatches(g);
        MapEconomy(g);
        MapCommunity(g);
        MapWeeklyShot(g);

        g.MapGet("/kpis", async (Db db, Lobby lobby, Economy econ, TimeProvider time, int? days) =>
        {
            int n = Math.Clamp(days ?? 14, 1, 90);
            await using var c = await db.Open();
            var rows = new List<object>();
            var prices = econ.GoldPacks.ToDictionary(p => p.product, p => (double)p.priceUsd);
            // real-money bundles carry their price in the SKU's cents ("kiy.starter.199" = $1.99)
            foreach (var b in econ.Bundles.Values.Where(b => !string.IsNullOrEmpty(b.product)))
                if (int.TryParse(b.product[(b.product.LastIndexOf('.') + 1)..], out int cents)) prices[b.product] = cents / 100.0;
            await using (var cmd = new NpgsqlCommand($"""
                WITH d AS (SELECT generate_series(current_date - {n - 1}, current_date, interval '1 day')::date AS day)
                SELECT d.day,
                  (SELECT count(DISTINCT player_id) FROM events e WHERE e.name = 'session_start' AND e.at::date = d.day),
                  (SELECT count(*) FROM players p WHERE p.created_at::date = d.day),
                  (SELECT count(*) FROM events e WHERE e.name = 'session_start' AND e.at::date = d.day),
                  (SELECT count(*) FROM matches m WHERE m.created_at::date = d.day),
                  (SELECT coalesce(string_agg(product_id, ','), '') FROM purchases pu WHERE pu.created_at::date = d.day AND pu.status = 'granted')
                FROM d ORDER BY d.day
                """, c))
            {
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    string[] sold = r.GetString(5).Split(',', StringSplitOptions.RemoveEmptyEntries);
                    double revenue = sold.Sum(p => prices.TryGetValue(p, out double usd) ? usd : 0);
                    long dau = r.GetInt64(1);
                    rows.Add(new
                    {
                        day = r.GetDateTime(0).ToString("yyyy-MM-dd"), dau, newPlayers = r.GetInt64(2), sessions = r.GetInt64(3), matches = r.GetInt64(4),
                        purchases = sold.Length, revenueUsd = Math.Round(revenue, 2), arpdau = dau > 0 ? Math.Round(revenue / dau, 4) : 0,
                    });
                }
            }
            // retention of the players who joined in the window: came back the next day / a week later
            double d1 = 0, d7 = 0;
            await using (var cmd = new NpgsqlCommand($"""
                SELECT
                  avg(CASE WHEN EXISTS (SELECT 1 FROM events e WHERE e.player_id = p.id AND e.name = 'session_start' AND e.at::date = p.created_at::date + 1) THEN 1.0 ELSE 0 END)
                    FILTER (WHERE p.created_at::date <= current_date - 1),
                  avg(CASE WHEN EXISTS (SELECT 1 FROM events e WHERE e.player_id = p.id AND e.name = 'session_start' AND e.at::date = p.created_at::date + 7) THEN 1.0 ELSE 0 END)
                    FILTER (WHERE p.created_at::date <= current_date - 7)
                FROM players p WHERE p.created_at > now() - interval '{n + 7} days'
                """, c))
            {
                await using var r = await cmd.ExecuteReaderAsync();
                if (await r.ReadAsync()) { d1 = r.IsDBNull(0) ? 0 : (double)r.GetDecimal(0); d7 = r.IsDBNull(1) ? 0 : (double)r.GetDecimal(1); }
            }
            // matches per game type in the window (8ball, 9ball, pyramid, snooker), most played first
            var games = new List<object>();
            await using (var cmd = new NpgsqlCommand($"SELECT game, count(*) FROM matches WHERE created_at > now() - interval '{n} days' GROUP BY game ORDER BY count(*) DESC, game", c))
            {
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) games.Add(new { game = r.GetString(0), matches = r.GetInt64(1) });
            }
            long players = (long)(await new NpgsqlCommand("SELECT count(*) FROM players", c).ExecuteScalarAsync())!;
            long flags = (long)(await new NpgsqlCommand("SELECT count(*) FROM flags WHERE status = 'open'", c).ExecuteScalarAsync())!;
            long activeVip = await Vip.ActiveCount(c, time.GetUtcNow());   // VIP subscriptions running now
            return Results.Ok(new { days = rows, games, retention = new { d1 = Math.Round(d1, 3), d7 = Math.Round(d7, 3) }, online = lobby.OnlineCount, rooms = lobby.RoomCount, players, openFlags = flags, activeVip });
        });

        g.MapGet("/players", async (Db db, Lobby lobby, TimeProvider time, string q, int? page, string sort, int? banned) =>
        {
            int p = Math.Max(0, page ?? 0);
            string order = sort == "rating" ? "p.rating DESC, p.created_at DESC" : "p.created_at DESC";
            string ban = banned == 1 ? "AND p.banned_at IS NOT NULL" : banned == 0 ? "AND p.banned_at IS NULL" : "";
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT p.id, substr(md5(p.id), 1, 12), p.name, p.rating, p.wins, p.losses, p.created_at, p.banned_at,
                  coalesce((SELECT balance FROM wallets w WHERE w.player_id = p.id AND w.currency = 'chalk'), 0),
                  coalesce((SELECT balance FROM wallets w WHERE w.player_id = p.id AND w.currency = 'gold'), 0),
                  (SELECT max(v.expires_at) FROM vip_subscriptions v WHERE v.player_id = p.id AND v.state <> 'refunded' AND v.expires_at > $3)
                FROM players p
                WHERE ($1 = '' OR p.name ILIKE '%' || $1 || '%' OR p.id = $1 OR substr(md5(p.id), 1, 12) = lower($1)) {ban}
                ORDER BY {order} LIMIT 50 OFFSET $2
                """.Replace("{ban}", ban).Replace("{order}", order), c);
            cmd.Parameters.AddWithValue((q ?? "").Trim()); cmd.Parameters.AddWithValue(p * 50); cmd.Parameters.AddWithValue(time.GetUtcNow());
            var list = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new
                {
                    id = r.GetString(0), handle = r.GetString(1), name = r.GetString(2), rating = r.GetInt32(3), wins = r.GetInt32(4), losses = r.GetInt32(5),
                    createdAt = r.GetDateTime(6), bannedAt = r.IsDBNull(7) ? (DateTime?)null : r.GetDateTime(7), chalk = r.GetInt64(8), gold = r.GetInt64(9),
                    online = lobby.IsOnline(r.GetString(0)), vipUntil = r.IsDBNull(10) ? (DateTime?)null : r.GetDateTime(10),
                });
            return Results.Ok(new { page = p, players = list });
        });

        g.MapGet("/players/{id}", async (Db db, Wallet wallet, Accounts accounts, Economy econ, Progression rules, Lobby lobby, TimeProvider time, string id) =>
        {
            await using var c = await db.Open();
            object head = null;
            await using (var cmd = new NpgsqlCommand("SELECT name, rating, wins, losses, created_at, banned_at, ban_reason, coalesce(country, ''), coalesce(city, ''), substr(md5(id), 1, 12) FROM players WHERE id = $1", c))
            {
                cmd.Parameters.AddWithValue(id);
                await using var r = await cmd.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return Results.NotFound();
                head = new
                {
                    id, name = r.GetString(0), rating = r.GetInt32(1), wins = r.GetInt32(2), losses = r.GetInt32(3), createdAt = r.GetDateTime(4),
                    bannedAt = r.IsDBNull(5) ? (DateTime?)null : r.GetDateTime(5), banReason = r.IsDBNull(6) ? null : r.GetString(6),
                    country = r.GetString(7), city = r.GetString(8), handle = r.GetString(9),
                };
            }
            async Task<List<Dictionary<string, object>>> Rows(string sql)
            {
                var list = new List<Dictionary<string, object>>();
                await using var cmd = new NpgsqlCommand(sql, c);
                cmd.Parameters.AddWithValue(id);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    var row = new Dictionary<string, object>();
                    for (int i = 0; i < r.FieldCount; i++) row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                    list.Add(row);
                }
                return list;
            }
            var balances = await Rows("SELECT currency, balance FROM wallets WHERE player_id = $1");
            var items = await Rows("SELECT item_id, serial, source, acquired_at FROM inventory WHERE player_id = $1 ORDER BY acquired_at DESC");
            var equipped = await Rows("SELECT slot, item_id FROM equipped WHERE player_id = $1 ORDER BY slot");
            var matches = await Rows("""
                SELECT s.match_id, coalesce(m.game, '8ball') AS game, s.kind, s.won, s.shots, s.pot_shots, s.pots, s.decide_ms, s.opponent_id, coalesce(o.name, '') AS opponent_name, s.at
                FROM match_stats s LEFT JOIN players o ON o.id = s.opponent_id LEFT JOIN matches m ON m.id = s.match_id
                WHERE s.player_id = $1 ORDER BY s.at DESC LIMIT 30
                """);
            var purchases = await Rows("SELECT store, transaction_id, product_id, gold, status, created_at FROM purchases WHERE player_id = $1 ORDER BY created_at DESC LIMIT 50");
            var flags = await Rows("SELECT id, kind, detail, status, at, note FROM flags WHERE player_id = $1 ORDER BY at DESC");
            var ledger = await Rows("SELECT currency, amount, reason, created_at FROM ledger WHERE player_id = $1 ORDER BY created_at DESC LIMIT 50");
            long likes;
            await using (var lk = new NpgsqlCommand("SELECT count(*) FROM profile_likes WHERE owner_id = $1", c)) { lk.Parameters.AddWithValue(id); likes = (long)(await lk.ExecuteScalarAsync())!; }
            var prog = await Rows("""
                SELECT xp, streak, best_streak AS "bestStreak", matches, pots, best_run AS "bestRun", clean_wins AS "cleanWins", cup_wins AS "cupWins",
                       max_rating AS "maxRating", login_streak AS "loginStreak" FROM progress WHERE player_id = $1
                """);
            var club = await Rows("SELECT cl.id, cl.name, cl.code, cl.owner FROM club_members m JOIN clubs cl ON cl.id = m.club_id WHERE m.player_id = $1");
            int season = rules.Season(time.GetUtcNow()).season;
            var pass = await Rows($"SELECT season, xp, premium FROM pass WHERE player_id = $1 AND season = {season}");
            var trophies = await Rows("SELECT kind, place, label, created_at AS \"createdAt\" FROM trophies WHERE player_id = $1 ORDER BY created_at DESC");
            // the other games' ratings (8-ball is player.rating)
            var games = await Rows("SELECT game, rating, wins, losses, max_rating AS \"maxRating\" FROM game_ratings WHERE player_id = $1 ORDER BY game");
            return Results.Ok(new
            {
                player = head, balances, items, equipped, matches, purchases, flags, ledger, likes, games,
                progress = prog.FirstOrDefault(), club = club.FirstOrDefault(), pass = pass.FirstOrDefault(), trophies, online = lobby.IsOnline(id),
                vip = await Vip.AdminStatus(c, id, time.GetUtcNow()),
            });
        });

        g.MapPost("/players/{id}/grant", async (Db db, Lobby lobby, IServiceProvider services, string id, Grant body) =>
        {
            if (body == null || (body.currency != "chalk" && body.currency != "gold") || body.amount == 0 || Math.Abs(body.amount) > 1_000_000 || string.IsNullOrWhiteSpace(body.reason))
                return Results.BadRequest(new { error = "currency chalk|gold, a non-zero amount and a reason" });
            await using var c = await db.Open();
            await using var tx = await c.BeginTransactionAsync();
            long? balance;
            try { balance = await Wallet.Post(c, tx, id, body.currency, body.amount, "admin: " + body.reason.Trim(), "admin:" + Guid.NewGuid().ToString("N"), false, default); }
            catch (Wallet.NotEnoughException) { return Results.BadRequest(new { error = "not_enough" }); }
            catch (PostgresException e) when (e.SqlState == "23503") { return Results.NotFound(); }
            await tx.CommitAsync();
            Session s = lobby.SessionOf(id);
            if (s != null) await services.GetRequiredService<Shop>().SendProfile(s);
            else lobby.PushElsewhere(id, "profile");   // online on another server
            return Results.Ok(new { balance });
        });

        g.MapPost("/players/{id}/ban", async (Db db, Accounts accounts, Lobby lobby, string id, Ban body) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("UPDATE players SET banned_at = now(), ban_reason = $2 WHERE id = $1", c);
            cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(body?.reason ?? "");
            if (await cmd.ExecuteNonQueryAsync() == 0) return Results.NotFound();
            accounts.SetBanned(id, true);
            Session s = lobby.SessionOf(id);
            if (s != null) { s.Error("banned"); _ = Task.Delay(300).ContinueWith(_ => s.Kick()); }   // the phone reads why before the socket closes
            else lobby.PushElsewhere(id, "ban", "banned");
            return Results.Ok();
        });

        g.MapPost("/players/{id}/unban", async (Db db, Accounts accounts, string id) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("UPDATE players SET banned_at = NULL, ban_reason = NULL WHERE id = $1", c);
            cmd.Parameters.AddWithValue(id);
            if (await cmd.ExecuteNonQueryAsync() == 0) return Results.NotFound();
            accounts.SetBanned(id, false);
            return Results.Ok();
        });

        g.MapGet("/flags", async (Db db, string status) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT f.id, f.player_id, p.name, f.kind, f.detail, f.status, f.at, f.closed_at, f.note,
                  ARRAY(SELECT s.match_id FROM match_stats s WHERE s.player_id = f.player_id ORDER BY s.at DESC LIMIT 5)
                FROM flags f JOIN players p ON p.id = f.player_id WHERE f.status = $1 ORDER BY f.at DESC LIMIT 200
                """, c);
            cmd.Parameters.AddWithValue(string.IsNullOrEmpty(status) ? "open" : status);
            var list = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new
                {
                    id = r.GetInt64(0), playerId = r.GetString(1), name = r.GetString(2), kind = r.GetString(3), detail = r.GetString(4), status = r.GetString(5),
                    at = r.GetDateTime(6), closedAt = r.IsDBNull(7) ? (DateTime?)null : r.GetDateTime(7), note = r.IsDBNull(8) ? null : r.GetString(8),
                    matchIds = r.GetFieldValue<string[]>(9),
                });
            return Results.Ok(new { flags = list });
        });

        g.MapPost("/flags/{id:long}", async (Db db, long id, FlagUpdate body) =>
        {
            if (body == null || (body.status != "cleared" && body.status != "confirmed")) return Results.BadRequest(new { error = "status cleared|confirmed" });
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("UPDATE flags SET status = $2, note = $3, closed_at = now() WHERE id = $1 AND status = 'open'", c);
            cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(body.status); cmd.Parameters.AddWithValue(body.note ?? "");
            return await cmd.ExecuteNonQueryAsync() == 0 ? Results.NotFound() : Results.Ok();
        });

        g.MapGet("/purchases", async (Db db, int? page) =>
        {
            int p = Math.Max(0, page ?? 0);
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT pu.store, pu.transaction_id, pu.player_id, coalesce(pl.name, ''), pu.product_id, pu.gold, pu.status, pu.created_at
                FROM purchases pu LEFT JOIN players pl ON pl.id = pu.player_id ORDER BY pu.created_at DESC LIMIT 50 OFFSET $1
                """, c);
            cmd.Parameters.AddWithValue(p * 50);
            var list = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new
                {
                    store = r.GetString(0), transactionId = r.GetString(1), playerId = r.IsDBNull(2) ? null : r.GetString(2), name = r.GetString(3),
                    product = r.GetString(4), gold = r.GetInt32(5), status = r.GetString(6), at = r.GetDateTime(7),
                });
            return Results.Ok(new { page = p, purchases = list });
        });

        g.MapGet("/events", async (Db db, int? days) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("SELECT at::date, name, count(*) FROM events WHERE at > now() - make_interval(days => $1) GROUP BY 1, 2 ORDER BY 1, 2", c);
            cmd.Parameters.AddWithValue(Math.Clamp(days ?? 7, 1, 90));
            var list = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(new { day = r.GetDateTime(0).ToString("yyyy-MM-dd"), name = r.GetString(1), count = r.GetInt64(2) });
            return Results.Ok(new { events = list });
        });

        // shared strokes (most watched first) and the pick for the shot of the week
        g.MapGet("/shares", async (Db db, int? days) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT s.id, s.match_id, s.player_id, pl.name, s.game, s.potted, s.views, s.featured, s.created_at
                FROM shares s JOIN players pl ON pl.id = s.player_id
                WHERE s.created_at > now() - make_interval(days => $1) ORDER BY s.featured DESC, s.views DESC, s.created_at DESC LIMIT 200
                """, c);
            cmd.Parameters.AddWithValue(Math.Clamp(days ?? 7, 1, 90));
            var list = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new
                {
                    id = r.GetString(0), matchId = r.GetString(1), playerId = r.GetString(2), name = r.GetString(3), game = r.GetString(4),
                    potted = r.GetInt32(5), views = r.GetInt32(6), featured = r.GetBoolean(7), createdAt = r.GetDateTime(8),
                });
            return Results.Ok(new { shares = list });
        });

        g.MapPost("/shares/{id}/feature", async (Db db, string id, FeatureBody body) =>
        {
            await using var c = await db.Open();
            await using var tx = await c.BeginTransactionAsync();
            // one pick at a time
            if (body?.featured != false)
                await using (var clear = new NpgsqlCommand("UPDATE shares SET featured = false WHERE featured", c, tx)) await clear.ExecuteNonQueryAsync();
            await using var up = new NpgsqlCommand("UPDATE shares SET featured = $2 WHERE id = $1", c, tx);
            up.Parameters.AddWithValue(id ?? ""); up.Parameters.AddWithValue(body?.featured != false);
            int n = await up.ExecuteNonQueryAsync();
            await tx.CommitAsync();
            return n == 0 ? Results.NotFound() : Results.Ok(new { ok = true });
        });

        // crash reports grouped by fingerprint (most frequent first), and the latest samples of one group
        g.MapGet("/crashes", async (Db db, int? days) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand("""
                SELECT fingerprint, min(kind), (array_agg(message ORDER BY at DESC))[1], count(*), count(DISTINCT player_id), max(at), min(at),
                       string_agg(DISTINCT version, ', '), string_agg(DISTINCT platform, ', ')
                FROM crashes WHERE at > now() - make_interval(days => $1)
                GROUP BY fingerprint ORDER BY count(*) DESC LIMIT 200
                """, c);
            cmd.Parameters.AddWithValue(Math.Clamp(days ?? 7, 1, 90));
            var list = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new
                {
                    fingerprint = r.GetString(0), kind = r.GetString(1), message = r.GetString(2), count = r.GetInt64(3), players = r.GetInt64(4),
                    lastSeen = r.GetDateTime(5), firstSeen = r.GetDateTime(6), versions = r.GetString(7), platforms = r.GetString(8),
                });
            return Results.Ok(new { crashes = list });
        });

        g.MapGet("/crashes/{fingerprint}", async (Db db, string fingerprint) =>
        {
            await using var c = await db.Open();
            await using var cmd = new NpgsqlCommand(
                "SELECT kind, message, stack, version, platform, device, screen, at, player_id FROM crashes WHERE fingerprint = $1 ORDER BY at DESC LIMIT 20", c);
            cmd.Parameters.AddWithValue(fingerprint ?? "");
            var list = new List<object>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new
                {
                    kind = r.GetString(0), message = r.GetString(1), stack = r.GetString(2), version = r.GetString(3), platform = r.GetString(4),
                    device = r.GetString(5), screen = r.GetString(6), at = r.GetDateTime(7), playerId = r.IsDBNull(8) ? null : r.GetString(8),
                });
            return list.Count == 0 ? Results.NotFound() : Results.Ok(new { fingerprint, samples = list });
        });

        g.MapPost("/push", async (Db db, Push push, PushRequest body) =>
        {
            if (body == null || string.IsNullOrWhiteSpace(body.title) || string.IsNullOrWhiteSpace(body.body)) return Results.BadRequest(new { error = "title and body" });
            if (body.title.Length > 80 || body.body.Length > 300) return Results.BadRequest(new { error = "title ≤ 80, body ≤ 300" });
            List<string> who = await PushTargets(db, body.playerId, body.segment);
            int sent = await push.Send(who, body.title.Trim(), body.body.Trim());
            return Results.Ok(new { sent, apple = push.AppleReady, google = push.GoogleReady });
        });
    }
}

public sealed class FeatureBody { public bool? featured { get; set; } }
