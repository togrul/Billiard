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
    public int claimDays { get; set; } = 7;      // an account older than this is not "new": no invite (link, install referrer, typed code) claims it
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
/// "referral" (code = the inviter's handle, from a kiy:// link, the Play install referrer or typed by hand) → referral(code = "ok")
/// or error(referral_closed | referral_self | no_player) — only a new account (created at most referral.claimDays ago) is
/// recorded, once, never as its own referrer and never by an account younger than itself (see Claim);
/// "referral_status" → referral_status(code = "open" | "closed"): whether this account can still record an inviter (while it is
/// open the phone offers "Dəvət kodun var?", for installs that came through a store without a link: iOS);
/// "club_feed" (code = the last id seen, empty = the newest) → club_feed(data = ClubFeedDto).
/// </summary>
public sealed class Community
{
    public static readonly HashSet<string> Messages = new() { "invite", "referral", "referral_status", "club_feed" };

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
            case "referral_status":
                s.Send(new Msg { t = "referral_status", code = await CanClaim(s.Player.Id, ct) ? "open" : "closed" });
                break;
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

    /// <summary>
    /// A handle as people type it from the invite page ("A1B2 C3D4 E5F6"): case, spaces and dashes do not matter, and the
    /// letters that look like hex digits (o → 0, i / l → 1) are read as them. Null when it is not 12 hex digits.
    /// </summary>
    public static string CleanHandle(string text)
    {
        var sb = new System.Text.StringBuilder(12);
        foreach (char raw in text ?? "")
        {
            char ch = char.ToLowerInvariant(raw);
            if (ch is ' ' or '-' or '.' or '·') continue;
            if (ch == 'o') ch = '0';
            else if (ch is 'i' or 'l') ch = '1';
            if (!(ch is >= '0' and <= '9' or >= 'a' and <= 'f') || sb.Length == 12) return null;
            sb.Append(ch);
        }
        return sb.Length == 12 ? sb.ToString() : null;
    }

    /// <summary>The handle as the invite page shows it, easy to read out and type: "A1B2 C3D4 E5F6".</summary>
    public static string ShowHandle(string handle) =>
        handle.Length == 12 ? (handle[..4] + " " + handle[4..8] + " " + handle[8..]).ToUpperInvariant() : handle.ToUpperInvariant();

    /// <summary>Whether this account can still record an inviter: within claimDays of its creation and none recorded yet.</summary>
    public async Task<bool> CanClaim(string playerId, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT EXISTS (SELECT 1 FROM players p WHERE p.id = $1 AND p.created_at > now() - make_interval(days => $2)
                           AND NOT EXISTS (SELECT 1 FROM referrals f WHERE f.player_id = p.id))
            """, c);
        cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(Math.Max(1, _rules.Referral.claimDays));
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>
    /// Records who invited this new account. Returns an error code, or null when recorded. The rules are the same whichever
    /// way the handle came (a kiy:// link, the Play install referrer after a store install, typed from the invite page):
    /// once per account (the table's key), within claimDays of this account's creation, never oneself, and the inviter's
    /// account must be older than this one (two fresh accounts cannot invite each other). Matches finished before the claim
    /// do not count towards the reward: the count starts at 0 here.
    /// </summary>
    public async Task<string> Claim(string playerId, string handle, CancellationToken ct = default)
    {
        handle = CleanHandle(handle);
        if (handle == null) return "no_player";
        await using var c = await _db.Open(ct);
        string referrer;
        await using (var cmd = new NpgsqlCommand("SELECT id FROM players WHERE substr(md5(id), 1, 12) = $1 LIMIT 1", c))
        {
            cmd.Parameters.AddWithValue(handle);
            referrer = await cmd.ExecuteScalarAsync(ct) as string;
        }
        if (referrer == null) return "no_player";
        if (referrer == playerId) return "referral_self";
        await using var ins = new NpgsqlCommand("""
            INSERT INTO referrals (player_id, referrer_id)
            SELECT p.id, r.id FROM players p, players r
            WHERE p.id = $1 AND r.id = $2
              AND p.created_at > now() - make_interval(days => $3)
              AND r.created_at < p.created_at
            ON CONFLICT DO NOTHING
            """, c);
        ins.Parameters.AddWithValue(playerId); ins.Parameters.AddWithValue(referrer); ins.Parameters.AddWithValue(Math.Max(1, _rules.Referral.claimDays));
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

    /// <summary>The Play Store page of the game carrying the inviter: Google Play hands "kiy_ref=&lt;handle&gt;" to the app
    /// after the install (Install Referrer API, client InstallReferrer.cs), so the referral survives the store.</summary>
    public static string PlayLink(string package, string handle) =>
        "https://play.google.com/store/apps/details?id=" + Uri.EscapeDataString(package) + "&referrer=" + Uri.EscapeDataString("kiy_ref=" + handle);

    // the invite page's words: az (default), tr, ru, en — picked from Accept-Language only
    private static readonly Dictionary<string, string[]> PageText = new()
    {
        // title, line, friend code, open in game, get it, invite code, copy, copied, how-to (iOS: typed in the game)
        ["az"] = new[] { "Dost dueli", "Səni Kiy-də bilyard oynamağa çağırırlar.", "Duel kodu", "Oyunda aç", "Oyunu yüklə", "Dəvət kodun", "Köçür", "Köçürüldü",
                         "Oyunu yüklədikdən sonra ilk açılışda «Dəvət kodun var?» soruşulanda bu kodu yaz: 5 onlayn matçdan sonra ikinizə də «Dost» ad lövhəsi." },
        ["tr"] = new[] { "Arkadaş düellosu", "Seni Kiy'de bilardo oynamaya çağırıyorlar.", "Düello kodu", "Oyunda aç", "Oyunu indir", "Davet kodun", "Kopyala", "Kopyalandı",
                         "Oyunu indirdikten sonra ilk açılışta «Davet kodun var mı?» sorulunca bu kodu yaz: 5 online maçtan sonra ikinize de «Dost» isim plakası." },
        ["ru"] = new[] { "Дружеская дуэль", "Тебя зовут сыграть в бильярд в Kiy.", "Код дуэли", "Открыть в игре", "Скачать игру", "Твой код приглашения", "Копировать", "Скопировано",
                         "После установки при первом запуске на вопрос «Есть код приглашения?» введи этот код: после 5 онлайн-матчей вы оба получите табличку «Dost»." },
        ["en"] = new[] { "Friend duel", "You're invited to play billiards in Kiy.", "Duel code", "Open in the game", "Get the game", "Your invite code", "Copy", "Copied",
                         "After installing, when the game first asks \"Have an invite code?\", type this code: after 5 online matches you both get the \"Dost\" nameplate." },
    };

    private static string PageLang(HttpContext ctx)
    {
        foreach (string part in ctx.Request.Headers.AcceptLanguage.ToString().Split(','))
        {
            string tag = part.Trim();
            if (tag.Length < 2) continue;
            string lang = tag[..2].ToLowerInvariant();
            if (PageText.ContainsKey(lang)) return lang;
        }
        return "az";
    }

    /// <summary>
    /// The https fallback of an invite: opens the game at the invite, or says where to get it. The store links carry the
    /// inviter where a store allows it (Google Play's referrer); for iOS the page shows the inviter's code, big and with a
    /// copy button, to type into the game's "Dəvət kodun var?" (nothing is read from the clipboard by the game, no device is
    /// matched by its address). Invite:AppStoreUrl (empty = no App Store button yet) and Store:Google:PackageName set the links.
    /// </summary>
    public static void Map(WebApplication app)
    {
        string appStore = app.Configuration["Invite:AppStoreUrl"] ?? "";
        string package = app.Configuration["Store:Google:PackageName"] ?? "com.kiy.game";
        app.MapGet("/i/{handle}", (HttpContext ctx, string handle) =>
        {
            handle = (handle ?? "").Trim().ToLowerInvariant();
            if (handle.Length != 12 || !handle.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f')) return Results.NotFound();
            string code = CleanCode(ctx.Request.Query["c"].ToString());
            string link = "kiy://invite/" + code + "?ref=" + handle;
            string lang = PageLang(ctx);
            string[] w = PageText[lang];
            string shown = ShowHandle(handle);
            string play = System.Net.WebUtility.HtmlEncode(PlayLink(package, handle));
            string ios = appStore.StartsWith("https://", StringComparison.Ordinal)
                ? "<a class=\"line\" href=\"" + System.Net.WebUtility.HtmlEncode(appStore) + "\">App Store</a>" : "";
            string html = $$"""
                <!doctype html><html lang="{{lang}}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
                <title>Kiy · {{w[0]}}</title><meta property="og:title" content="Kiy · {{w[0]}}">
                <style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#0c0b0c;color:#f3ead8;font:16px/1.5 -apple-system,Inter,sans-serif}
                main{max-width:340px;padding:24px;text-align:center}h1{font:600 28px Georgia,serif;margin:0 0 8px}p{color:#b9ad97;margin:0 0 20px}
                b{color:#e3bc6a;letter-spacing:4px}small{display:block;color:#b9ad97;font-size:13px;margin:22px 0 6px}
                a,button{display:block;width:100%;box-sizing:border-box;padding:14px;margin:0 0 10px;border-radius:14px;border:0;background:linear-gradient(#fce9b6,#d9a84f);color:#241703;font:700 16px -apple-system,Inter,sans-serif;text-decoration:none;cursor:pointer}
                .line{background:none;border:1px solid #6b5a3a;color:#f3ead8}
                #ref{font:800 26px ui-monospace,Menlo,monospace;letter-spacing:3px;color:#e3bc6a;margin:0 0 10px;user-select:all;-webkit-user-select:all}
                .note{font-size:13px;margin:6px 0 0}</style></head>
                <body><main><h1>{{w[0]}}</h1><p>{{w[1]}}{{(code.Length > 0 ? " " + w[2] + ": <b>" + code + "</b>" : "")}}</p>
                <a href="{{link}}">{{w[3]}}</a>
                <small>{{w[4]}}</small><a class="line" href="{{play}}">Google Play</a>{{ios}}
                <small>{{w[5]}}</small><div id="ref">{{shown}}</div>
                <button class="line" id="copy" type="button">{{w[6]}}</button>
                <p class="note">{{w[8]}}</p></main>
                <script>document.getElementById('copy').onclick=function(){var b=this,t='{{shown}}';
                function ok(){b.textContent='{{w[7]}}';}
                if(navigator.clipboard&&navigator.clipboard.writeText){navigator.clipboard.writeText(t).then(ok,function(){});}
                else{var r=document.createRange();r.selectNodeContents(document.getElementById('ref'));var s=getSelection();s.removeAllRanges();s.addRange(r);try{document.execCommand('copy');ok();}catch(e){} }
                };</script>
                </body></html>
                """;
            return Results.Content(html, "text/html; charset=utf-8");
        }).RequireRateLimiting(Limits.Store);
    }
}
