namespace Kiy.Core
{
    /// <summary>One named bot of "Bakı turu": who it is, the game it plays and how (its <see cref="BotStyle"/>).</summary>
    public sealed class TourMaster
    {
        public string Id;          // "baku-1": venue id and place in the venue
        public string Venue;
        public int Index;          // 0.. within the venue
        public string Name;        // Azerbaijani, the client translates (Loc)
        public string Trait;       // the personality in one line
        public GameMode Game;
        public BotStyle Style;
        /// <summary>The third star: win in at most this many visits to the table.</summary>
        public int ParVisits;
    }

    /// <summary>A stop of the tour: a city and the club the masters play in.</summary>
    public sealed class TourVenue
    {
        public string Id, City, Club;
        public int Index;
        public TourMaster[] Masters;
        public bool Final;
    }

    /// <summary>
    /// "Bakı turu": a single-player career against named bots, played offline. The venues and masters live here, in the
    /// core, because the server replays every claimed match with the very same bot (<see cref="TourMatch"/>); what a
    /// venue pays and how many stars open it are in progression.json ("tour"), like every other reward.
    /// The masters get stronger venue by venue: aiming error from 1.5° down to the hard bot's 0.111°, more ideas tried
    /// in a private simulation, and each has a habit of its own (safety play, break power).
    /// Pyramid suits Baku, Ganja and Nakhchivan (Russian billiards is the club game there); Shaki and Lankaran play pool.
    /// </summary>
    public static class TourCatalog
    {
        public static readonly TourVenue[] Venues =
        {
            Venue(0, "baku", "Bakı", "İçərişəhər klubu", false,
                M("Əli dayı", "Köhnə məktəb: yavaş, səbirli, tez-tez müdafiə oynayır", GameMode.Pyramid, BotStyle.Of(1500, 0, 820, 80, 45, 300), 9),
                M("Leyla", "Cəsarətli: hər topa vurur, qırışı güclüdür", GameMode.EightBall, BotStyle.Of(1200, 1, 960, 40, 0, 420), 7),
                M("Rəşid müəllim", "Klubun sahibi, piramidanı əzbər bilir", GameMode.Pyramid, BotStyle.Of(950, 2, 880, 80, 25, 340), 8)),
            Venue(1, "gence", "Gəncə", "Cavad xan klubu", false,
                M("Nizami", "Sakit və hesablı, sənin səhvini gözləyir", GameMode.Pyramid, BotStyle.Of(850, 2, 860, 60, 50, 300), 8),
                M("Tural", "Sürətli oyunçu, riskdən qorxmur", GameMode.EightBall, BotStyle.Of(750, 3, 980, 20, 0, 420), 6),
                M("Mehriban xanım", "Dəqiq nişan, müdafiədə ustadır", GameMode.Pyramid, BotStyle.Of(620, 4, 880, 60, 40, 300), 7)),
            Venue(2, "seki", "Şəki", "Karvansaray zalı", false,
                M("Fərid", "Zarafatcıl, amma topu salmağı bilir", GameMode.EightBall, BotStyle.Of(600, 4, 940, 60, 10, 420), 6),
                M("Aygün", "9-top həvəskarı, sürətli və cəsur", GameMode.NineBall, BotStyle.Of(520, 5, 990, 10, 0, 420), 5),
                M("Xan Səlim", "Şəkinin ustası: hər zərbəni əvvəlcədən görür", GameMode.EightBall, BotStyle.Of(450, 6, 920, 60, 30, 360), 5)),
            Venue(3, "lenkeran", "Lənkəran", "Çay evi klubu", false,
                M("Kamran", "Güclü qırış, sonra tələsir", GameMode.NineBall, BotStyle.Of(440, 5, 1000, 0, 0, 420), 5),
                M("Səbinə", "Soyuqqanlı, nadir hallarda səhv edir", GameMode.EightBall, BotStyle.Of(380, 7, 930, 50, 35, 340), 5),
                M("Balıqçı Vaqif", "Səbirli ovçu: müdafiə qurub fürsət gözləyir", GameMode.NineBall, BotStyle.Of(340, 8, 900, 60, 60, 280), 5)),
            Venue(4, "naxcivan", "Naxçıvan", "Duzdağ salonu", false,
                M("Elçin", "Piramidada nadir istedad", GameMode.Pyramid, BotStyle.Of(300, 8, 900, 60, 30, 320), 6),
                M("Gülnar", "Dəqiq və amansız, 9-top çempionu", GameMode.NineBall, BotStyle.Of(260, 9, 980, 20, 20, 380), 4),
                M("Ağsaqqal Həsən", "Əfsanəvi usta: az danışır, çox salır", GameMode.Pyramid, BotStyle.Of(200, 10, 900, 60, 45, 300), 5)),
            Venue(5, "istanbul", "İstanbul", "Boğaziçi finalı", true,
                M("Emre", "Türkiyə çempionu, sürətli ritm", GameMode.EightBall, BotStyle.Of(200, 10, 980, 20, 10, 420), 4),
                M("Selin", "Soyuq məntiq, müdafiə ustası", GameMode.NineBall, BotStyle.Of(170, 11, 950, 40, 25, 320), 4),
                M("Murat usta", "Qəhvəxananın köhnə kralı: hər luzanı tanıyır", GameMode.EightBall, BotStyle.Of(140, 12, 960, 40, 30, 360), 4),
                M("Kənan", "Final: turun son sınağı, səhv bağışlamır", GameMode.NineBall, BotStyle.Of(111, 12, 1000, 0, 25, 380), 3)),
        };

        /// <summary>A master by id ("baku-1"), null if there is none.</summary>
        public static TourMaster Master(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (TourVenue v in Venues)
                foreach (TourMaster m in v.Masters)
                    if (m.Id == id) return m;
            return null;
        }

        public static TourVenue Venue(string id)
        {
            foreach (TourVenue v in Venues) if (v.Id == id) return v;
            return null;
        }

        /// <summary>The most stars the tour holds (three a master).</summary>
        public static int MaxStars
        {
            get
            {
                int n = 0;
                foreach (TourVenue v in Venues) n += v.Masters.Length * 3;
                return n;
            }
        }

        private static TourVenue Venue(int index, string id, string city, string club, bool final, params TourMaster[] masters)
        {
            for (int i = 0; i < masters.Length; i++)
            {
                masters[i].Venue = id;
                masters[i].Index = i;
                masters[i].Id = id + "-" + (i + 1);
            }
            return new TourVenue { Id = id, City = city, Club = club, Index = index, Masters = masters, Final = final };
        }

        private static TourMaster M(string name, string trait, GameMode game, BotStyle style, int par)
        {
            return new TourMaster { Name = name, Trait = trait, Game = game, Style = style, ParVisits = par };
        }
    }
}
