using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>What one venue of "Bakı turu" pays and when it opens (progression.json "tour.venues").</summary>
public sealed class TourVenueRules
{
    public string id { get; set; }
    public int unlockStars { get; set; }
    public int chalk { get; set; }            // each master, the first time it is beaten
    public int threeStarChalk { get; set; }   // each master, the first time it is beaten with three stars
    public string item { get; set; }          // every master of the venue beaten: this, once
}

public sealed class TourRules
{
    public List<TourVenueRules> venues { get; set; } = new();

    public TourVenueRules Venue(string id) => venues.FirstOrDefault(v => v.id == id) ?? new TourVenueRules { id = id, unlockStars = int.MaxValue };
}

/// <summary>A master's best in the tour, as the phone shows it.</summary>
public sealed class TourMasterDto
{
    public string id;
    public int stars;
}

/// <summary>The rack seed the server issued for a master: the next match against them is played from it.</summary>
public sealed class TourSeedDto
{
    public string master;
    public string key;     // the seed in hex (16 digits), as a claim sends it back
}

/// <summary>The tour for one player (data of a "tour" message), and after a claim what it came to.</summary>
public sealed class TourDto
{
    public TourMasterDto[] masters = Array.Empty<TourMasterDto>();
    public int stars;                       // all masters' best stars together
    public string[] open = Array.Empty<string>();   // venues open to this player
    public TourSeedDto[] seeds = Array.Empty<TourSeedDto>();   // the seed of the next match against each master of an open venue
    // after a tour_claim (empty otherwise)
    public string result = "";              // "ok", "dup" (this match was claimed before), "unknown" (a seed the server did not issue), "invalid", "locked", "bad"
    public string key = "";                 // the claim's seed, as sent
    public string master = "";
    public int claimStars;                  // what the server's replay gave
    public int reward;                      // chalk this claim paid
    public string item;                     // the venue prize this claim gave (null: none)
}

/// <summary>
/// Seeds: the server chooses every rack (tour_seeds). Each player has one open seed per master, issued with the tour state
/// ("tour", or "tour_seed" before a match) and the same until a verified win against that master uses it up; then the
/// next one is issued. Asking again, losing, or sending a claim the replay does not bear out leaves the seed as it is, so
/// rerolling for an easy rack is impossible. A claim with a seed the server did not issue gets "unknown", one with a used
/// seed "dup".
/// "Bakı turu": a single-player career against bots that works offline (Kiy.Core <see cref="TourCatalog"/>). The phone plays
/// the whole match itself and keeps the player's strokes; once online it claims each match (tour_claim: code = master,
/// key = seed in hex, data = the strokes, winner and s0 = the result and stars the phone saw). The bot's strokes follow from
/// the seed, so the server plays the match again from the seed and those strokes (<see cref="TourMatch.Verify(TourMaster, ulong, string)"/>)
/// and pays only when it comes to the very result the phone reported. Every match (master and seed) is answered once: a second claim of
/// the same match gets "dup" and nothing. The rewards are in progression.json ("tour"): chalk the first time a master is
/// beaten and the first time with three stars, the venue's item when all its masters are beaten, all through
/// <see cref="Wallet.Post"/> and <see cref="Inventory.GrantOne"/> with keys of their own. Messages: tour (the state), tour_claim.
/// </summary>
public sealed class Tour
{
    public static readonly HashSet<string> Messages = new() { "tour", "tour_seed", "tour_claim" };

    private readonly Db _db;
    private readonly Progression _progression;
    private readonly Economy _econ;
    private readonly ILogger<Tour> _log;
    private string _rulesFrom;
    private TourRules _rules;

    /// <summary>Where new rack seeds come from (tests set seeds they know the outcome of).</summary>
    public Func<ulong> NewSeed { get; set; } = () =>
    {
        ulong s;
        do s = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)); while (s == 0);
        return s;
    };

    public Tour(Db db, Progression progression, Economy econ, ILogger<Tour> log) { _db = db; _progression = progression; _econ = econ; _log = log; }

    /// <summary>The "tour" section of the running progression.json (read again when the admin panel saves it).</summary>
    public TourRules Rules
    {
        get
        {
            string json = _progression.Json;
            if (!ReferenceEquals(json, _rulesFrom))
            {
                using var doc = JsonDocument.Parse(json);
                _rules = doc.RootElement.TryGetProperty("tour", out JsonElement t) ? t.Deserialize<TourRules>() ?? new TourRules() : new TourRules();
                _rulesFrom = json;
            }
            return _rules;
        }
    }

    public async Task Handle(Session s, Msg m, CancellationToken ct, Shop shop)
    {
        switch (m.t)
        {
            case "tour":
            case "tour_seed":   // before a match: the state, with a seed for every master of an open venue
                s.Send(Message(await State(s.Player.Id, ct)));
                break;
            case "tour_claim":
                TourDto dto = await Claim(s.Player.Id, m.code, m.key, m.data, m.winner, m.s0, ct);
                s.Send(Message(dto));
                if (dto.reward > 0 || dto.item != null) await shop.SendProfile(s, ct);
                break;
        }
    }

    private static Msg Message(TourDto d) => new() { t = "tour", data = JsonSerializer.Serialize(d, Progress.Json) };

    public async Task<TourDto> State(string playerId, CancellationToken ct)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        TourDto d = Dto(await Stars(c, tx, playerId, ct));
        d.seeds = await Seeds(c, tx, playerId, d.open, ct);
        await tx.CommitAsync(ct);
        return d;
    }

    private TourDto Dto(Dictionary<string, int> best)
    {
        int total = best.Values.Sum();
        return new TourDto
        {
            masters = best.Select(kv => new TourMasterDto { id = kv.Key, stars = kv.Value }).OrderBy(x => x.id, StringComparer.Ordinal).ToArray(),
            stars = total,
            open = TourCatalog.Venues.Where(v => total >= Rules.Venue(v.Id).unlockStars).Select(v => v.Id).ToArray(),
        };
    }

    /// <summary>The open seed of every master in these venues; a master without one gets one now (idempotent: the open seed stays).</summary>
    private async Task<TourSeedDto[]> Seeds(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, string[] venues, CancellationToken ct)
    {
        var have = new Dictionary<string, long>();
        await using (var sel = new NpgsqlCommand("SELECT master, seed FROM tour_seeds WHERE player_id = $1 AND used_at IS NULL", c, tx))
        {
            sel.Parameters.AddWithValue(playerId);
            await using var r = await sel.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) have[r.GetString(0)] = r.GetInt64(1);
        }
        var list = new List<TourSeedDto>();
        foreach (string venue in venues)
            foreach (TourMaster m in TourCatalog.Venue(venue).Masters)
            {
                for (int tries = 0; !have.ContainsKey(m.Id); tries++)
                {
                    if (tries == 8) throw new InvalidOperationException("no new tour seed for " + m.Id);
                    // a second request at the same moment loses the race on the open-seed index and reads the winner's
                    await using (var ins = new NpgsqlCommand("INSERT INTO tour_seeds (player_id, master, seed) VALUES ($1, $2, $3) ON CONFLICT DO NOTHING", c, tx))
                    {
                        ins.Parameters.AddWithValue(playerId); ins.Parameters.AddWithValue(m.Id); ins.Parameters.AddWithValue(unchecked((long)NewSeed()));
                        await ins.ExecuteNonQueryAsync(ct);
                    }
                    await using var again = new NpgsqlCommand("SELECT seed FROM tour_seeds WHERE player_id = $1 AND master = $2 AND used_at IS NULL", c, tx);
                    again.Parameters.AddWithValue(playerId); again.Parameters.AddWithValue(m.Id);
                    // null: the new seed clashed with a used one of this master; another is drawn
                    if (await again.ExecuteScalarAsync(ct) is long got) have[m.Id] = got;
                }
                long seed = have[m.Id];
                list.Add(new TourSeedDto { master = m.Id, key = unchecked((ulong)seed).ToString("x16") });
            }
        return list.ToArray();
    }

    /// <summary>null: the server never issued this seed to the player for this master; else whether a win has used it.</summary>
    private static async Task<bool?> SeedUsed(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, string masterId, ulong seed, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT used_at IS NOT NULL FROM tour_seeds WHERE player_id = $1 AND master = $2 AND seed = $3", c, tx);
        cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(masterId); cmd.Parameters.AddWithValue(unchecked((long)seed));
        return await cmd.ExecuteScalarAsync(ct) as bool?;
    }

    private static async Task<Dictionary<string, int>> Stars(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        var best = new Dictionary<string, int>();
        await using var cmd = new NpgsqlCommand("SELECT master, stars FROM tour_stars WHERE player_id = $1", c, tx);
        cmd.Parameters.AddWithValue(playerId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) best[r.GetString(0)] = r.GetInt32(1);
        return best;
    }

    /// <summary>One offline match claimed: replayed, then answered once per master and seed (see the class summary).</summary>
    public async Task<TourDto> Claim(string playerId, string masterId, string seedHex, string shots, int reportedWinner, int reportedStars, CancellationToken ct)
    {
        TourMaster master = TourCatalog.Master(masterId);
        if (master == null || string.IsNullOrEmpty(seedHex) || seedHex.Length > 16
            || !ulong.TryParse(seedHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong seed))
            return Result(await State(playerId, ct), "bad", seedHex, masterId);

        // only seeds the server issued, and each once (checked again under the lock below)
        await using (var pre = await _db.Open(ct))
        {
            bool? used = await SeedUsed(pre, null, playerId, masterId, seed, ct);
            if (used != false) return Result(await State(playerId, ct), used == null ? "unknown" : "dup", seedHex, masterId);
        }

        // the replay is the expensive part (a whole match with the bot's own look-ahead): before any lock
        TourVerdict v = await Task.Run(() => TourMatch.Verify(master, seed, shots), ct);
        bool agrees = v.Valid && v.Winner == reportedWinner && v.Stars == reportedStars;
        string problem = !v.Valid ? v.Problem ?? "invalid" : agrees ? "" : "result_differs";
        if (!agrees) _log.LogWarning("tour claim {Master} {Seed} by {Player} refused: {Problem}", masterId, seedHex, playerId, problem);

        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Inventory.LockPlayer(c, tx, playerId, ct);
        bool? usedNow = await SeedUsed(c, tx, playerId, masterId, seed, ct);
        if (usedNow != false)
        {
            await tx.RollbackAsync(ct);
            return Result(await State(playerId, ct), usedNow == null ? "unknown" : "dup", seedHex, masterId);
        }
        Dictionary<string, int> best = await Stars(c, tx, playerId, ct);
        TourVenueRules venue = Rules.Venue(master.Venue);
        bool open = best.Values.Sum() >= venue.unlockStars;
        string result = !open ? "locked" : agrees ? "ok" : "invalid";
        if (result != "ok")
        {
            // nothing is used up: the seed stays the master's open one (a bad claim must not buy a new rack)
            await tx.RollbackAsync(ct);
            return Result(await State(playerId, ct), result, seedHex, masterId);
        }
        int stars = v.Stars;
        await using (var use = new NpgsqlCommand("UPDATE tour_seeds SET used_at = now() WHERE player_id = $1 AND master = $2 AND seed = $3", c, tx))
        {
            use.Parameters.AddWithValue(playerId); use.Parameters.AddWithValue(masterId); use.Parameters.AddWithValue(unchecked((long)seed));
            await use.ExecuteNonQueryAsync(ct);
        }
        await using (var ins = new NpgsqlCommand("INSERT INTO tour_runs (player_id, seed, master, valid, stars, problem) VALUES ($1, $2, $3, true, $4, '')", c, tx))
        {
            ins.Parameters.AddWithValue(playerId); ins.Parameters.AddWithValue(unchecked((long)seed)); ins.Parameters.AddWithValue(masterId);
            ins.Parameters.AddWithValue(stars);
            await ins.ExecuteNonQueryAsync(ct);
        }

        int paid = 0;
        string item = null;
        if (stars > 0)
        {
            best.TryGetValue(masterId, out int before);
            if (stars > before)
            {
                await using var up = new NpgsqlCommand(
                    "INSERT INTO tour_stars (player_id, master, stars) VALUES ($1, $2, $3) ON CONFLICT (player_id, master) DO UPDATE SET stars = GREATEST(tour_stars.stars, EXCLUDED.stars), updated_at = now()", c, tx);
                up.Parameters.AddWithValue(playerId); up.Parameters.AddWithValue(masterId); up.Parameters.AddWithValue(stars);
                await up.ExecuteNonQueryAsync(ct);
                best[masterId] = stars;
            }
            // first win, first three stars: each paid once whatever the order (the ledger key is the guard)
            if (venue.chalk > 0 && await Wallet.Post(c, tx, playerId, "chalk", venue.chalk, "tour_clear", "tour:" + playerId + ":" + masterId, false, ct) != null)
                paid += venue.chalk;
            if (stars == 3 && venue.threeStarChalk > 0
                && await Wallet.Post(c, tx, playerId, "chalk", venue.threeStarChalk, "tour_three_stars", "tour3:" + playerId + ":" + masterId, false, ct) != null)
                paid += venue.threeStarChalk;
            TourVenue place = TourCatalog.Venue(master.Venue);
            if (!string.IsNullOrEmpty(venue.item) && place.Masters.All(x => best.TryGetValue(x.Id, out int s) && s > 0)
                && _econ.Items.TryGetValue(venue.item, out CatalogItem prize))
            {
                if (await Inventory.GrantOne(c, tx, _econ, playerId, prize, "tour_" + place.Id, ct) == Inventory.Grant.Granted)
                {
                    item = prize.id;
                    await Inventory.CheckAuras(c, tx, _econ, playerId, ct);
                }
            }
        }
        TourDto dto = Result(Dto(best), result, seedHex, masterId);
        dto.seeds = await Seeds(c, tx, playerId, dto.open, ct);   // the next match against this master: a new seed
        await tx.CommitAsync(ct);
        dto.claimStars = stars;
        dto.reward = paid;
        dto.item = item;
        return dto;
    }

    private static TourDto Result(TourDto d, string result, string key, string master)
    {
        d.result = result; d.key = key ?? ""; d.master = master ?? "";
        return d;
    }
}
