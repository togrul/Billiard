using Npgsql;

namespace Kiy.Server;

/// <summary>
/// Who is in a leaderboard scope, as one SQL condition on a players row aliased "o" ($1 = the asking player): "global",
/// "country", "city" (same country and city), "friends" (me and my friends) or "club" (my club). Shared by the rating
/// table (Progress.Leaderboard) and the weekly trick-shot contest (WeeklyShots.Board), so both mean the same people.
/// </summary>
public static class LeaderScope
{
    /// <returns>(condition, label: the country code, city or club name, error code or null)</returns>
    public static async Task<(string where, string label, string error)> Where(NpgsqlConnection c, Player p, string scope, CancellationToken ct)
    {
        switch (scope)
        {
            case "global": return ("true", null, null);
            case "country":
                if (string.IsNullOrEmpty(p.Country)) return (null, null, "no_place");
                return ("o.country = (SELECT country FROM players WHERE id = $1)", p.Country, null);
            case "city":
                if (string.IsNullOrEmpty(p.City)) return (null, null, "no_place");
                return ("(o.country, lower(o.city)) = (SELECT country, lower(city) FROM players WHERE id = $1)", p.City, null);
            case "friends":
                return ("(o.id = $1 OR o.id IN (SELECT b FROM friendships WHERE a = $1 UNION SELECT a FROM friendships WHERE b = $1))", null, null);
            case "club":
                string club;
                await using (var cmd = new NpgsqlCommand("SELECT cl.name FROM club_members m JOIN clubs cl ON cl.id = m.club_id WHERE m.player_id = $1", c))
                {
                    cmd.Parameters.AddWithValue(p.Id);
                    club = await cmd.ExecuteScalarAsync(ct) as string;
                }
                if (club == null) return (null, null, "no_club");
                return ("o.id IN (SELECT player_id FROM club_members WHERE club_id = (SELECT club_id FROM club_members WHERE player_id = $1))", club, null);
            default: return (null, null, "bad_scope");
        }
    }
}
