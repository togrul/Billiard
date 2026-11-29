using System.Globalization;
using System.Text.Json;
using Kiy.Core;

namespace Kiy.Server;

/// <summary>
/// The LiveOps calendar (economy.json "events", docs/LIVEOPS_CALENDAR.md). An event is a time window that may be
/// limited to some countries; while it is open for a player it opens its shop (bundles with availability "event"),
/// adds its quests to the player's daily quests, and (global events only) sets the daily cup's game and hour.
/// A player's country is the one set on the profile (set_place), else the one the phone guessed at login.
/// </summary>
public static class LiveOps
{
    public static readonly string[] Tones = { "festive", "calm", "quiet" };
    private static readonly string[] GameNames = { "8ball", "9ball", "pyramid", "snooker" };

    /// <summary>At most this many events open at once for one player (more would bury the shop).</summary>
    public const int MaxOpenAtOnce = 4;
    /// <summary>At most this many event quests on top of the three daily ones.</summary>
    public const int MaxEventQuests = 3;
    /// <summary>An event longer than this is a permanent shop, not an event.</summary>
    public const int MaxDays = 45;

    /// <summary>"az" → "AZ"; anything that is not two latin letters → "".</summary>
    public static string CleanCountry(string c)
    {
        c = (c ?? "").Trim().ToUpperInvariant();
        return c.Length == 2 && c.All(ch => ch is >= 'A' and <= 'Z') ? c : "";
    }

    public static string CountryOf(Player p) => !string.IsNullOrEmpty(p.Country) ? p.Country : p.DeviceCountry ?? "";

    /// <summary>Whether the event is for players of this country (global events are for everyone, also the unknown "").</summary>
    public static bool Targets(EventWindow w, string country) =>
        w.Global || (!string.IsNullOrEmpty(country) && w.countries.Contains(country));

    public static bool Covers(EventWindow w, DateTimeOffset t) => t >= w.from && t < w.to;

    /// <summary>Whether the event is open now for a player of this country, or forced open by Game:OpenEvents.</summary>
    public static bool IsOpen(Economy econ, GameOptions o, string id, string country, DateTimeOffset now)
    {
        if (o != null && o.EventForcedOpen(id)) return true;
        return id != null && econ.Events.TryGetValue(id, out EventWindow w) && Targets(w, country) && Covers(w, now);
    }

    public sealed class OpenEventDto
    {
        public string id, name, nameEn, nameRu, nameTr, theme;
        public int left;   // seconds until it closes
    }

    public sealed class OpenEventsDto { public OpenEventDto[] events = Array.Empty<OpenEventDto>(); }

    /// <summary>"events": what is open for this player now (the phone shows only these events' bundles).</summary>
    public static Msg OpenMsg(Economy econ, GameOptions o, Player p, DateTimeOffset now)
    {
        string country = CountryOf(p);
        var dto = new OpenEventsDto
        {
            events = econ.Events.Where(e => IsOpen(econ, o, e.Key, country, now)).OrderBy(e => e.Value.to)
                .Select(e => new OpenEventDto
                {
                    id = e.Key, name = e.Value.name ?? e.Key, nameEn = e.Value.nameEn, nameRu = e.Value.nameRu, nameTr = e.Value.nameTr,
                    theme = e.Value.theme,
                    left = (int)Math.Clamp((e.Value.to - now).TotalSeconds, 0, int.MaxValue),
                }).ToArray(),
        };
        return new Msg { t = "events", data = JsonSerializer.Serialize(dto, Progress.Json) };
    }

    /// <summary>Noon of a Baku day ("yyyy-MM-dd"): the instant that decides which events a day belongs to.</summary>
    public static DateTimeOffset Noon(Progression rules, string day) =>
        new(DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddHours(12), TimeSpan.FromHours(rules.UtcOffsetHours));

    /// <summary>The day's three quests and, after them, the quests of the events this player has on that day.</summary>
    public static List<QuestDef> QuestsFor(Progression rules, Economy econ, Player p, string day)
    {
        List<QuestDef> list = rules.QuestsFor(p.Id, day);
        DateTimeOffset noon = Noon(rules, day);
        string country = CountryOf(p);
        foreach (var (id, w) in econ.Events.OrderBy(e => e.Value.from).ThenBy(e => e.Key, StringComparer.Ordinal))
            if (w.quests is { Count: > 0 } && Targets(w, country) && Covers(w, noon))
                foreach (QuestDef q in w.quests)
                    list.Add(new QuestDef { kind = q.kind, tier = q.tier, target = q.target, chalk = q.chalk, xp = q.xp, text = q.text, ev = id });
        return list;
    }

    // ---------------------------------------------------------------- the daily puzzle's theme

    /// <summary>What an event puts on "Günün zərbəsi" for a day: id, theme, title (four languages), table and ball set.</summary>
    public sealed class PuzzleThemeDto
    {
        public string ev, theme, title, titleEn, titleRu, titleTr, table, balls;
    }

    /// <summary>
    /// The theme of a Baku day's puzzles: the earliest global event open at that day's noon (one puzzle for everyone, so
    /// only global events count, like the daily cup), preferring one that defines a <see cref="EventPuzzle"/>. Its title
    /// falls back to the event's name. Null when no event is open. Only the dress changes; the layout stays the day's.
    /// </summary>
    public static PuzzleThemeDto PuzzleTheme(Economy econ, DateTimeOffset noon)
    {
        EventWindow w = null; string id = null;
        foreach (var (k, e) in econ.Events.Where(e => e.Value.Global && Covers(e.Value, noon))
                     .OrderBy(e => e.Value.puzzle == null).ThenBy(e => e.Value.from).ThenBy(e => e.Key, StringComparer.Ordinal))
        { w = e; id = k; break; }
        if (w == null) return null;
        EventPuzzle p = w.puzzle ?? new EventPuzzle();
        return new PuzzleThemeDto
        {
            ev = id, theme = w.theme,
            title = p.title ?? w.name ?? id, titleEn = p.titleEn ?? w.nameEn, titleRu = p.titleRu ?? w.nameRu, titleTr = p.titleTr ?? w.nameTr,
            table = p.table, balls = p.balls,
        };
    }

    // ---------------------------------------------------------------- the daily cup

    private static EventWindow CupEvent(Economy econ, DateTimeOffset at, Func<EventWindow, bool> sets) =>
        econ.Events.Values.Where(w => w.Global && sets(w) && Covers(w, at)).OrderBy(w => w.from).FirstOrDefault();

    /// <summary>The daily cup's game at this start: the event's, else the weekday's.</summary>
    public static GameMode CupGame(Progression rules, Economy econ, DateTimeOffset start)
    {
        EventWindow w = CupEvent(econ, start, e => !string.IsNullOrEmpty(e.cupGame));
        return w != null ? Games.Parse(w.cupGame) : rules.DailyCupGame(start);
    }

    /// <summary>The next daily cup start after <paramref name="now"/>: the configured hour, or an event's (e.g. after iftar).</summary>
    public static DateTimeOffset CupStart(Progression rules, Economy econ, DateTimeOffset now)
    {
        DateTime today = DateTime.SpecifyKind(rules.Local(now).Date, DateTimeKind.Unspecified);
        for (int d = 0; d < 3; d++)
        {
            DateTimeOffset at = CupAt(rules, econ, today.AddDays(d));
            if (at > now) return at;
        }
        return CupAt(rules, econ, today.AddDays(3));
    }

    private static DateTimeOffset CupAt(Progression rules, Economy econ, DateTime localDate)
    {
        var offset = TimeSpan.FromHours(rules.UtcOffsetHours);
        EventWindow w = CupEvent(econ, new DateTimeOffset(localDate.AddHours(12), offset), e => e.cupHour != null);
        int hour = w?.cupHour ?? rules.Tournaments.dailyCup.hour;
        int minute = w != null ? w.cupMinute ?? 0 : rules.Tournaments.dailyCup.minute;
        return new DateTimeOffset(localDate.AddHours(hour).AddMinutes(minute), offset).ToUniversalTime();
    }

    // ---------------------------------------------------------------- checks

    /// <summary>What would break the server or the phone: checked on every load (throws).</summary>
    public static void Validate(Economy econ)
    {
        void Fail(string what) => throw new InvalidOperationException("events: " + what);
        foreach (var (id, w) in econ.Events)
        {
            if (w.to <= w.from) Fail(id + " ends before it starts");
            if (w.countries != null && w.countries.Any(c => CleanCountry(c) != c)) Fail(id + " countries must be ISO codes like AZ");
            if (w.tone != null && !Tones.Contains(w.tone)) Fail(id + " tone must be festive, calm or quiet");
            foreach (QuestDef q in w.quests ?? new List<QuestDef>())
            {
                if (!Progression.QuestKinds.Contains(q.kind)) Fail(id + " has unknown quest kind " + q.kind);
                if (q.target < 1 || q.chalk < 0 || q.xp < 0 || string.IsNullOrWhiteSpace(q.text)) Fail(id + " quest " + q.kind + " needs target >= 1, a text and no negative reward");
            }
            if (w.cupGame != null && !GameNames.Contains(w.cupGame)) Fail(id + " cupGame " + w.cupGame + " is not a game");
            if (w.cupHour is < 0 or > 23 || w.cupMinute is < 0 or > 59) Fail(id + " cup time");
            if (!w.Global && (w.cupGame != null || w.cupHour != null)) Fail(id + ": the daily cup is one for everyone, only a global event can change it");
            if (w.puzzle != null)
            {
                if (!w.Global) Fail(id + ": the daily puzzle is one for everyone, only a global event can dress it");
                if (w.puzzle.table != null && !(econ.Items.TryGetValue(w.puzzle.table, out CatalogItem t) && t.slot == "table")) Fail(id + " puzzle table " + w.puzzle.table + " is not a table");
                if (w.puzzle.balls != null && !(econ.Items.TryGetValue(w.puzzle.balls, out CatalogItem b) && b.slot == "balls")) Fail(id + " puzzle balls " + w.puzzle.balls + " is not a ball set");
            }
        }
    }

    /// <summary>
    /// The calendar's rules, checked when the admin panel saves economy.json and by the calendar test: an event is at
    /// most <see cref="MaxDays"/> long; two events that change the daily cup never overlap; nothing festive runs beside a
    /// quiet event (Ramadan, a day of mourning) for the same players; a player never has more than
    /// <see cref="MaxOpenAtOnce"/> events or <see cref="MaxEventQuests"/> event quests at once. Returns the problems.
    /// </summary>
    public static List<string> CheckCalendar(Economy econ)
    {
        var problems = new List<string>();
        var all = econ.Events.OrderBy(e => e.Value.from).ThenBy(e => e.Key, StringComparer.Ordinal).ToList();
        foreach (var (id, w) in all)
            if ((w.to - w.from).TotalDays > MaxDays) problems.Add("event " + id + " is longer than " + MaxDays + " days");

        static bool Overlap(EventWindow a, EventWindow b) => a.from < b.to && b.from < a.to;
        static bool SharePlayers(EventWindow a, EventWindow b) => a.Global || b.Global || a.countries.Intersect(b.countries).Any();
        static bool ChangesCup(EventWindow w) => w.cupGame != null || w.cupHour != null;
        for (int i = 0; i < all.Count; i++)
            for (int j = i + 1; j < all.Count; j++)
            {
                var (a, wa) = all[i];
                var (b, wb) = all[j];
                if (!Overlap(wa, wb)) continue;
                if (ChangesCup(wa) && ChangesCup(wb)) problems.Add("events " + a + " and " + b + " both change the daily cup at the same time");
                if (SharePlayers(wa, wb) && (wa.tone == "quiet" && wb.tone == "festive" || wa.tone == "festive" && wb.tone == "quiet"))
                    problems.Add("festive " + (wa.tone == "festive" ? a : b) + " overlaps quiet " + (wa.tone == "quiet" ? a : b));
            }

        // count at every start: the most that is ever open together is open at some event's start
        var audiences = all.Where(e => !e.Value.Global).SelectMany(e => e.Value.countries).Append("").Distinct().ToList();
        foreach (string country in audiences)
            foreach (var (_, start) in all)
            {
                var open = all.Where(e => Targets(e.Value, country) && Covers(e.Value, start.from)).ToList();
                string who = country == "" ? "players with no country" : country;
                if (open.Count > MaxOpenAtOnce)
                    problems.Add(open.Count + " events open at once for " + who + " at " + start.from.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture));
                int quests = open.Sum(e => e.Value.quests?.Count ?? 0);
                if (quests > MaxEventQuests)
                    problems.Add(quests + " event quests at once for " + who + " at " + start.from.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture));
            }
        return problems.Distinct().ToList();
    }
}
