using System.Globalization;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>progression.json "clubWeek": what a member's win brings the club, and what the week's places pay (cosmetics and chalk only).</summary>
public sealed class ClubWeekRules
{
    /// <summary>Points for a win by match kind ("ranked", "cup", "friend", "practice"); a kind not listed brings nothing.</summary>
    public Dictionary<string, int> winPoints { get; set; } = new();
    /// <summary>A club needs this many points in the week to be ranked (and to get a feed line).</summary>
    public int minPoints { get; set; } = 1;
    /// <summary>Prizes by place for every member of the club (an entry covers its place down to the next one's); empty = no rewards.</summary>
    public List<PlacePrize> prizes { get; set; } = new();
    /// <summary>Clubs the club page lists.</summary>
    public int boardSize { get; set; } = 10;

    public int PointsFor(MatchKind kind) => winPoints != null && winPoints.TryGetValue(kind.ToString().ToLowerInvariant(), out int p) ? Math.Max(0, p) : 0;
}

public sealed class ClubWeekRowDto { public int place, points; public string name; public bool mine; }

/// <summary>The club's week as the club page shows it (ClubDto.week).</summary>
public sealed class ClubWeekDto
{
    public string week;            // Monday of the week, Baku time
    public int secondsLeft;
    public int points, wins;       // this club's
    public int place;              // this club's place now (0: not ranked yet)
    public int clubs;              // clubs ranked this week
    public ClubWeekRowDto[] top = Array.Empty<ClubWeekRowDto>();
}

/// <summary>
/// The club weekly league: Monday 00:00 to Sunday 23:59 Baku time, every win of a member adds clubWeek.winPoints[kind] to
/// the member's club (inside the match's own transaction, so a retried match adds nothing twice). When the week is over
/// <see cref="ClubWeekCloser"/> ranks the clubs (equal points, equal place), writes a "club_week" [place] line in each
/// ranked club's feed and, only if clubWeek.prizes says so, gives every member the place's chalk and/or cosmetic item
/// (Wallet.Post / Inventory.GrantOne with keys "clubweek:week:club:player:..."). The club_week_paid row, inserted first,
/// makes a second server or pass do nothing (as weekly_shot_paid).
/// </summary>
public static class ClubWeek
{
    public static (string week, int secondsLeft) Window(Progression rules, DateTimeOffset now)
    {
        DateTime l = rules.Local(now);
        DateTime monday = l.Date.AddDays(-(((int)l.DayOfWeek + 6) % 7));
        return (monday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), (int)Math.Ceiling((monday.AddDays(7) - l).TotalSeconds));
    }

    /// <summary>A member won a match: their club's points for the week (nothing when not in a club or the kind brings none).</summary>
    public static async Task AddWin(NpgsqlConnection c, NpgsqlTransaction tx, Progression rules, string playerId, MatchKind kind, DateTimeOffset now, CancellationToken ct)
    {
        int points = rules.ClubWeek.PointsFor(kind);
        if (points <= 0) return;
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO club_week_points (week, club_id, points, wins)
            SELECT $1, club_id, $3, 1 FROM club_members WHERE player_id = $2
            ON CONFLICT (week, club_id) DO UPDATE SET points = club_week_points.points + EXCLUDED.points, wins = club_week_points.wins + 1
            """, c, tx);
        cmd.Parameters.AddWithValue(Window(rules, now).week); cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(points);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private const string Ranked = """
        SELECT p.club_id, cl.name, p.points, p.wins, rank() OVER (ORDER BY p.points DESC)::int
        FROM club_week_points p JOIN clubs cl ON cl.id = p.club_id
        WHERE p.week = $1 AND p.points >= $2
        ORDER BY 5, 1
        """;

    /// <summary>The standings of the running week for a club (its place, points and the top of the table).</summary>
    public static async Task<ClubWeekDto> Standing(NpgsqlConnection c, Progression rules, long clubId, DateTimeOffset now, CancellationToken ct)
    {
        var (week, left) = Window(rules, now);
        var dto = new ClubWeekDto { week = week, secondsLeft = left };
        var top = new List<ClubWeekRowDto>();
        await using (var cmd = new NpgsqlCommand(Ranked, c))
        {
            cmd.Parameters.AddWithValue(week); cmd.Parameters.AddWithValue(Math.Max(1, rules.ClubWeek.minPoints));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                dto.clubs++;
                bool mine = r.GetInt64(0) == clubId;
                if (mine) { dto.points = r.GetInt32(2); dto.wins = r.GetInt32(3); dto.place = r.GetInt32(4); }
                if (top.Count < Math.Max(1, rules.ClubWeek.boardSize))
                    top.Add(new ClubWeekRowDto { place = r.GetInt32(4), name = r.GetString(1), points = r.GetInt32(2), mine = mine });
            }
        }
        if (dto.place == 0)
            await using (var own = new NpgsqlCommand("SELECT points, wins FROM club_week_points WHERE week = $1 AND club_id = $2", c))
            {
                own.Parameters.AddWithValue(week); own.Parameters.AddWithValue(clubId);
                await using var r = await own.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct)) { dto.points = r.GetInt32(0); dto.wins = r.GetInt32(1); }
            }
        dto.top = top.ToArray();
        return dto;
    }

    /// <summary>
    /// Closes a finished week once (see the class summary). Returns how many clubs were ranked, -1 when the week was closed
    /// before, null while it is not over.
    /// </summary>
    public static async Task<int?> Close(Db db, Progression rules, Economy econ, string week, DateTimeOffset now, CancellationToken ct = default)
    {
        if (string.CompareOrdinal(week, Window(rules, now).week) >= 0) return null;
        await using var c = await db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await using (var mark = new NpgsqlCommand("INSERT INTO club_week_paid (week) VALUES ($1) ON CONFLICT DO NOTHING", c, tx))
        {
            mark.Parameters.AddWithValue(week);
            if (await mark.ExecuteNonQueryAsync(ct) == 0) return -1;
        }
        var ranked = new List<(long club, int place)>();
        await using (var cmd = new NpgsqlCommand(Ranked, c, tx))
        {
            cmd.Parameters.AddWithValue(week); cmd.Parameters.AddWithValue(Math.Max(1, rules.ClubWeek.minPoints));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) ranked.Add((r.GetInt64(0), r.GetInt32(4)));
        }
        foreach (var (club, place) in ranked)
        {
            await ClubFeed.AddTo(c, tx, rules, club, null, "club_week", ct, place.ToString(CultureInfo.InvariantCulture));
            PlacePrize prize = Progression.PrizeFor(rules.ClubWeek.prizes ?? new(), place);
            if (prize == null || prize.chalk <= 0 && string.IsNullOrEmpty(prize.item)) continue;
            var members = new List<string>();
            await using (var sel = new NpgsqlCommand("SELECT player_id FROM club_members WHERE club_id = $1 ORDER BY player_id", c, tx))
            {
                sel.Parameters.AddWithValue(club);
                await using var r = await sel.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) members.Add(r.GetString(0));
            }
            foreach (string player in members)
            {
                string key = "clubweek:" + week + ":" + club + ":" + player;
                int chalk = Math.Max(0, prize.chalk);
                // the item is no ledger row: a zero-amount mark guards it, as for the weekly shot's prizes
                if (!string.IsNullOrEmpty(prize.item) && econ.Items.TryGetValue(prize.item, out CatalogItem it)
                    && await Wallet.Post(c, tx, player, "chalk", 0, "club_week", key + ":item", false, ct) != null)
                {
                    Inventory.Grant g = await Inventory.GrantOne(c, tx, econ, player, it, "club_week", ct);
                    if (g == Inventory.Grant.Granted) await Inventory.CheckAuras(c, tx, econ, player, ct);
                    else chalk += it.chalk > 0 ? it.chalk : 0;   // already owned: its chalk value, like any duplicate prize
                }
                if (chalk > 0) await Wallet.Post(c, tx, player, "chalk", chalk, "club_week", key + ":chalk", false, ct);
            }
        }
        await using (var done = new NpgsqlCommand("UPDATE club_week_paid SET clubs = $2 WHERE week = $1", c, tx))
        {
            done.Parameters.AddWithValue(week); done.Parameters.AddWithValue(ranked.Count);
            await done.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return ranked.Count;
    }

    /// <summary>Finished weeks with points that nobody has closed yet.</summary>
    public static async Task<List<string>> UnclosedWeeks(Db db, Progression rules, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var c = await db.Open(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT DISTINCT p.week FROM club_week_points p
            WHERE p.week < $1 AND NOT EXISTS (SELECT 1 FROM club_week_paid d WHERE d.week = p.week) ORDER BY 1 LIMIT 8
            """, c);
        cmd.Parameters.AddWithValue(Window(rules, now).week);
        var weeks = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) weeks.Add(r.GetString(0));
        return weeks;
    }
}

/// <summary>Closes each finished club week (checked every minute, on every server; the paid mark makes it once).</summary>
public sealed class ClubWeekCloser : BackgroundService
{
    private readonly Db _db;
    private readonly Progression _rules;
    private readonly Economy _econ;
    private readonly TimeProvider _time;
    private readonly ILogger<ClubWeekCloser> _log;

    public ClubWeekCloser(Db db, Progression rules, Economy econ, TimeProvider time, ILogger<ClubWeekCloser> log) { _db = db; _rules = rules; _econ = econ; _time = time; _log = log; }

    /// <summary>One pass (also for tests).</summary>
    public async Task Run(CancellationToken ct = default)
    {
        DateTimeOffset now = _time.GetUtcNow();
        foreach (string week in await ClubWeek.UnclosedWeeks(_db, _rules, now, ct))
        {
            int? n = await ClubWeek.Close(_db, _rules, _econ, week, now, ct);
            if (n >= 0) _log.LogInformation("club week {Week}: {Count} clubs ranked", week, n);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { await Run(ct); }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "closing the club week failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
