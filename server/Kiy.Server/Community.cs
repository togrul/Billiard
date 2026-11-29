using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>Bring a friend (progression.json "referral"). Rewards are a cosmetic only (ADR 0003): no currency moves, nothing is gifted.</summary>
public sealed class ReferralRules
{
    public int matches { get; set; } = 5;        // online matches the friend finishes before both are rewarded
    public int maxRewarded { get; set; } = 10;   // friends a referrer is rewarded for, at most
    public int claimMinutes { get; set; } = 30;  // an account older than this is not "new": a link cannot claim it
    public string item { get; set; } = "name_dost";
}

/// <summary>One line of a club's feed: what happened, to whom, with the template's arguments (the phone localises).</summary>
public sealed class FeedItemDto { public long id; public string kind, name, handle; public string[] args = Array.Empty<string>(); public long at; }
public sealed class ClubFeedDto { public FeedItemDto[] items = Array.Empty<FeedItemDto>(); public bool more; }
public sealed class InviteDto { public string link, web, code, handle; }

/// <summary>
/// The club feed: the server records what club members do (a cup won or a Grand Prix podium, a league promotion, a cue mastery
/// level, a club week result, members joining and leaving) inside the transaction that does it, so a retried match records
/// nothing twice. Each club keeps its newest clubs.feedKeep events; older ones are dropped as new ones come.
/// Kinds and args: join, leave; cup [quick|daily|gp, place]; promo [league id, league name]; mastery [cue id, level];
/// club_week [place] (the club's own result, no member).
/// </summary>
public static class ClubFeed
{
    public static readonly string[] Kinds = { "join", "leave", "cup", "promo", "mastery", "club_week" };

    /// <summary>Records an event of a member in the club they are in now (nothing when they are in none).</summary>
    public static async Task Add(NpgsqlConnection c, NpgsqlTransaction tx, Progression rules, string playerId, string kind, CancellationToken ct, params string[] args)
    {
        long? club;
        await using (var sel = new NpgsqlCommand("SELECT club_id FROM club_members WHERE player_id = $1", c, tx))
        {
            sel.Parameters.AddWithValue(playerId);
            club = await sel.ExecuteScalarAsync(ct) as long?;
        }
        if (club == null) return;
        await AddTo(c, tx, rules, club.Value, playerId, kind, ct, args);
    }

    /// <summary>Records an event in a given club (a member leaving, or the club's own result with no member).</summary>
    public static async Task AddTo(NpgsqlConnection c, NpgsqlTransaction tx, Progression rules, long clubId, string playerId, string kind, CancellationToken ct, params string[] args)
    {
        await using (var ins = new NpgsqlCommand("""
            INSERT INTO club_feed (club_id, player_id, name, kind, args)
            VALUES ($1, $2, coalesce((SELECT name FROM players WHERE id = $2), ''), $3, $4)
            """, c, tx))
        {
            ins.Parameters.AddWithValue(clubId);
            ins.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text, (object)playerId ?? DBNull.Value);
            ins.Parameters.AddWithValue(kind);
            ins.Parameters.AddWithValue(args ?? Array.Empty<string>());
            await ins.ExecuteNonQueryAsync(ct);
        }
        // retention: the newest feedKeep events of the club stay
        await using var trim = new NpgsqlCommand("""
            DELETE FROM club_feed WHERE club_id = $1 AND id < coalesce(
                (SELECT id FROM club_feed WHERE club_id = $1 ORDER BY id DESC OFFSET $2 - 1 LIMIT 1), 0)
            """, c, tx);
        trim.Parameters.AddWithValue(clubId);
        trim.Parameters.AddWithValue(Math.Max(1, rules.Clubs.feedKeep));
        await trim.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Same, in a transaction of its own (Social's joins and leaves call it with theirs).</summary>
    public static async Task Add(Db db, Progression rules, string playerId, string kind, CancellationToken ct, params string[] args)
    {
        await using var c = await db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Add(c, tx, rules, playerId, kind, ct, args);
        await tx.CommitAsync(ct);
    }

    /// <summary>A page of the player's club feed, newest first; <paramref name="before"/> = the last id of the page before (0 = newest).</summary>
    public static async Task<ClubFeedDto> Page(NpgsqlConnection c, Progression rules, string playerId, long before, CancellationToken ct)
    {
        int size = Math.Clamp(rules.Clubs.feedPage, 1, 100);
        var dto = new ClubFeedDto();
        var list = new List<FeedItemDto>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT f.id, f.kind, f.name, f.player_id, f.args, f.at FROM club_feed f
            WHERE f.club_id = (SELECT club_id FROM club_members WHERE player_id = $1) AND ($2 = 0 OR f.id < $2)
            ORDER BY f.id DESC LIMIT $3
            """, c))
        {
            cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(before); cmd.Parameters.AddWithValue(size + 1);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                list.Add(new FeedItemDto
                {
                    id = r.GetInt64(0), kind = r.GetString(1), name = r.GetString(2),
                    handle = r.IsDBNull(3) ? null : Social.Handle(r.GetString(3)),
                    args = r.GetFieldValue<string[]>(4), at = new DateTimeOffset(r.GetDateTime(5), TimeSpan.Zero).ToUnixTimeSeconds(),
                });
        }
        dto.more = list.Count > size;
        dto.items = list.Take(size).ToArray();
        return dto;
    }
}

/// <summary>
/// Bring a friend and the club feed, over the socket:
/// "invite" (code = the player's friend code, may be empty) → invite(data = InviteDto: the kiy:// link and the https page);
/// "referral" (code = the inviter's handle) → referral(code = "ok") or error(referral_closed | no_player) — only a new account
/// (created at most claimMinutes ago, no match finished) is recorded, once, and never as its own referrer;
/// "club_feed" (code = the last id seen, empty = the newest) → club_feed(data = ClubFeedDto).
/// </summary>
public sealed class Community
{
    public static readonly HashSet<string> Messages = new() { "invite", "referral", "club_feed" };

    private readonly Db _db;
    private readonly Progression _rules;

    public Community(Db db, Progression rules) { _db = db; _rules = rules; }

    public async Task Handle(Session s, Msg m, CancellationToken ct)
    {
        switch (m.t)
        {
            case "invite":
                s.Send(new Msg { t = "invite", data = JsonSerializer.Serialize(Invite(s.Player.Id, m.code), Progress.Json) });
                break;
            case "referral":
            {
                string error = await Claim(s.Player.Id, m.code, ct);
                if (error != null) s.Error(error);
                else s.Send(new Msg { t = "referral", code = "ok" });
                break;
            }
            case "club_feed":
            {
                long.TryParse(m.code, out long before);
                await using var c = await _db.Open(ct);
                ClubFeedDto feed = await ClubFeed.Page(c, _rules, s.Player.Id, Math.Max(0, before), ct);
                s.Send(new Msg { t = "club_feed", code = m.code ?? "", data = JsonSerializer.Serialize(feed, Progress.Json) });
                break;
            }
        }
    }

    /// <summary>The player's invite: kiy://invite/&lt;code&gt;?ref=&lt;handle&gt; opens the game at the friend code; /i/… is the web fallback.</summary>
    public static InviteDto Invite(string playerId, string friendCode)
    {
        string handle = Social.Handle(playerId);
        string code = CleanCode(friendCode);
        return new InviteDto
        {
            handle = handle, code = code,
            link = "kiy://invite/" + code + "?ref=" + handle,
            web = "/i/" + handle + (code.Length > 0 ? "?c=" + code : ""),
        };
    }

    /// <summary>A friend code as the lobby makes them (5 letters of its alphabet), or "".</summary>
    public static string CleanCode(string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        return code.Length == 5 && code.All(ch => Lobby.CodeAlphabet.Contains(ch)) ? code : "";
    }

    /// <summary>Records who invited this new account. Returns an error code, or null when recorded.</summary>
    public async Task<string> Claim(string playerId, string handle, CancellationToken ct = default)
    {
        handle = (handle ?? "").Trim().ToLowerInvariant();
        if (handle.Length != 12) return "no_player";
        await using var c = await _db.Open(ct);
        string referrer;
        await using (var cmd = new NpgsqlCommand("SELECT id FROM players WHERE substr(md5(id), 1, 12) = $1 LIMIT 1", c))
        {
            cmd.Parameters.AddWithValue(handle);
            referrer = await cmd.ExecuteScalarAsync(ct) as string;
        }
        if (referrer == null) return "no_player";
        if (referrer == playerId) return "referral_closed";
        // new: made a moment ago (the link opened the game on its first start) and not one match finished
        await using var ins = new NpgsqlCommand("""
            INSERT INTO referrals (player_id, referrer_id)
            SELECT p.id, $2 FROM players p
            WHERE p.id = $1 AND p.created_at > now() - make_interval(mins => $3)
              AND NOT EXISTS (SELECT 1 FROM progress g WHERE g.player_id = p.id AND g.matches > 0)
              AND p.wins + p.losses = 0
            ON CONFLICT DO NOTHING
            """, c);
        ins.Parameters.AddWithValue(playerId); ins.Parameters.AddWithValue(referrer); ins.Parameters.AddWithValue(Math.Max(1, _rules.Referral.claimMinutes));
        return await ins.ExecuteNonQueryAsync(ct) == 1 ? null : "referral_closed";
    }

    /// <summary>
    /// Called in the transaction of a finished match (Progress.ApplyMatch, once per match and player) that was played online against
    /// a person: a referred friend's count goes up; at referral.matches both get the item — the friend always, the referrer while
    /// fewer than maxRewarded of their friends have paid them. Granting an item already owned changes nothing (idempotent).
    /// </summary>
    public static async Task OnMatch(NpgsqlConnection c, NpgsqlTransaction tx, Economy econ, Progression rules, string playerId, CancellationToken ct)
    {
        ReferralRules rr = rules.Referral;
        string referrer;
        int matches;
        await using (var up = new NpgsqlCommand("UPDATE referrals SET matches = matches + 1 WHERE player_id = $1 AND done_at IS NULL RETURNING referrer_id, matches", c, tx))
        {
            up.Parameters.AddWithValue(playerId);
            await using var r = await up.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return;
            referrer = r.GetString(0); matches = r.GetInt32(1);
        }
        if (matches < rr.matches) return;
        // one referrer's friends finishing at the same moment must not both slip under the cap
        await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext('referral:' || $1))", c, tx))
        {
            lk.Parameters.AddWithValue(referrer);
            await lk.ExecuteNonQueryAsync(ct);
        }
        long paid;
        await using (var cnt = new NpgsqlCommand("SELECT count(*) FROM referrals WHERE referrer_id = $1 AND referrer_paid", c, tx))
        {
            cnt.Parameters.AddWithValue(referrer);
            paid = (long)(await cnt.ExecuteScalarAsync(ct))!;
        }
        bool payReferrer = paid < rr.maxRewarded;
        await using (var done = new NpgsqlCommand("UPDATE referrals SET done_at = now(), referrer_paid = $2 WHERE player_id = $1", c, tx))
        {
            done.Parameters.AddWithValue(playerId); done.Parameters.AddWithValue(payReferrer);
            await done.ExecuteNonQueryAsync(ct);
        }
        if (string.IsNullOrEmpty(rr.item) || !econ.Items.TryGetValue(rr.item, out CatalogItem item)) return;
        await Inventory.GrantOne(c, tx, econ, playerId, item, "referral", ct);
        if (payReferrer) await Inventory.GrantOne(c, tx, econ, referrer, item, "referral", ct);
    }

    /// <summary>The https fallback of an invite: opens the game at the invite, or says where to get it.</summary>
    public static void Map(WebApplication app)
    {
        app.MapGet("/i/{handle}", (HttpContext ctx, string handle) =>
        {
            handle = (handle ?? "").Trim().ToLowerInvariant();
            if (handle.Length != 12 || !handle.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f')) return Results.NotFound();
            string code = CleanCode(ctx.Request.Query["c"].ToString());
            string link = "kiy://invite/" + code + "?ref=" + handle;
            string html = $$"""
                <!doctype html><html lang="az"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
                <title>Kiy · dost dueli</title><meta property="og:title" content="Kiy-də mənimlə oyna">
                <style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#0c0b0c;color:#f3ead8;font:16px/1.5 -apple-system,Inter,sans-serif}
                main{max-width:340px;padding:24px;text-align:center}h1{font:600 28px Georgia,serif;margin:0 0 8px}p{color:#b9ad97;margin:0 0 24px}
                b{color:#e3bc6a;letter-spacing:4px}
                a{display:block;padding:14px;border-radius:14px;background:linear-gradient(#fce9b6,#d9a84f);color:#241703;font-weight:700;text-decoration:none}</style></head>
                <body><main><h1>Dost dueli</h1><p>Səni Kiy-də bilyard oynamağa çağırırlar.{{(code.Length > 0 ? " Kod: <b>" + code + "</b>" : "")}}</p><a href="{{link}}">Oyunda aç</a></main></body></html>
                """;
            return Results.Content(html, "text/html; charset=utf-8");
        }).RequireRateLimiting(Limits.Store);
    }
}
