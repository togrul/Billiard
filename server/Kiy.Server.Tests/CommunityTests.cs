using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

/// <summary>The social layer: quick phrases in a match, bring a friend (invite link, referral, the "Dost" nameplate), the club feed.</summary>
public class CommunityTests
{
    private static async Task<long> Scalar(TestHost host, string sql, params object[] args)
    {
        await using var c = new NpgsqlConnection(host.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    private static Task<long> Owns(TestHost host, string id, string item) =>
        Scalar(host, "SELECT count(*) FROM inventory WHERE player_id = $1 AND item_id = $2", id, item);

    private static async Task<Msg> Ask(TestClient c, Msg m, params string[] replies)
    {
        await c.Send(m);
        return await c.Expect(replies);
    }

    private static Task<Player> Player(TestHost host, string id) => host.Get<Accounts>().Login(id, "s3cret", null);

    /// <summary>A finished online match of <paramref name="p"/> against a person, as the room reports it.</summary>
    private static Task<ReportDto> Played(TestHost host, Player p, string room, string opponent, MatchKind kind = MatchKind.Friend, bool won = false, int delta = 0) =>
        host.Get<Progress>().ApplyMatch(new MatchResult(p, won, 0, room, kind, new MatchStats(), "eight", delta, opponent), delta);

    // ---------------------------------------------------------------- quick phrases

    [Fact]
    public async Task Quick_phrases_reach_both_players_and_viewers_by_id_with_a_cooldown()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        Assert.Equal("no_match", (await Ask(a, new Msg { t = "phrase", code = "good_luck" }, "error")).error);

        await a.Send(new Msg { t = "queue" }); await b.Send(new Msg { t = "queue" });
        Msg sa = await a.Expect("match_start"); Msg sb = await b.Expect("match_start");
        var (v, _) = await host.Ready("dev-v");
        await using var _v = v;
        await v.Send(new Msg { t = "spectate" });
        await v.Expect("spectate_start");

        await a.Send(new Msg { t = "phrase", code = "good_luck" });
        foreach (TestClient c in new[] { a, b, v })
        {
            Msg p = await c.Expect("phrase");
            Assert.Equal("good_luck", p.code);   // only the id travels; each phone shows it in its own language
            Assert.Equal(sa.you, p.by);
        }
        // one per cooldown (10 s), like the emotes, and its own: an emote still goes
        Assert.Equal("emote_wait", (await Ask(a, new Msg { t = "phrase", code = "thanks" }, "error")).error);
        await a.Send(new Msg { t = "emote", code = "emote_gg" });
        Assert.Equal("emote_gg", (await b.Expect("emote")).code);
        // no free text: an unknown id is refused, so is anything from a viewer
        Assert.Equal("bad_phrase", (await Ask(b, new Msg { t = "phrase", code = "Salam, necəsən?" }, "error")).error);
        Assert.Equal("no_match", (await Ask(v, new Msg { t = "phrase", code = "thanks" }, "error")).error);
        // the other player has a cooldown of their own
        await b.Send(new Msg { t = "phrase", code = "rematch" });
        Assert.Equal(sb.you, (await a.Expect("phrase")).by);
        Assert.Equal("rematch", (await b.Expect("phrase")).code);   // the sender sees its own bubble from the server too

        host.Time.Advance(TimeSpan.FromSeconds(10));
        await a.Send(new Msg { t = "phrase", code = "thanks" });
        Assert.Equal("thanks", (await b.Expect("phrase")).code);
        Assert.All(QuickPhrases.Ids, id => Assert.NotNull(QuickPhrases.Text(id)));
        Assert.InRange(QuickPhrases.Ids.Length, 8, 10);
    }

    // ---------------------------------------------------------------- invite link and bring a friend

    [Fact]
    public async Task The_invite_carries_the_friend_code_and_the_handle_with_a_web_fallback()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        await using var _a = a;
        string code = (await Ask(a, new Msg { t = "friend_create" }, "friend_code")).code;
        InviteDto inv = JsonSerializer.Deserialize<InviteDto>((await Ask(a, new Msg { t = "invite", code = code }, "invite")).data, Progress.Json);
        string handle = Social.Handle("dev-a");
        Assert.Equal("kiy://invite/" + code + "?ref=" + handle, inv.link);
        Assert.Equal("/i/" + handle + "?c=" + code, inv.web);
        // a code that is not one is left out (the link still brings the friend)
        InviteDto bare = JsonSerializer.Deserialize<InviteDto>((await Ask(a, new Msg { t = "invite", code = "<b>" }, "invite")).data, Progress.Json);
        Assert.Equal("kiy://invite/?ref=" + handle, bare.link);

        using HttpClient http = host.Admin(false);
        string page = await http.GetStringAsync(inv.web);
        Assert.Contains("kiy://invite/" + code + "?ref=" + handle, page);
        // the store install keeps the inviter: Google Play's referrer carries it, the code is shown to type in on iOS
        Assert.Contains(System.Net.WebUtility.HtmlEncode(Community.PlayLink("com.kiy.game", handle)), page);
        Assert.Contains("&amp;referrer=kiy_ref%3D" + handle, page);
        Assert.Contains(Community.ShowHandle(handle), page);
        Assert.Equal(14, Community.ShowHandle(handle).Length);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await http.GetAsync("/i/not-a-handle")).StatusCode);
        // the page speaks the browser's language when it is one of the game's
        var ru = new HttpRequestMessage(HttpMethod.Get, inv.web);
        ru.Headers.AcceptLanguage.ParseAdd("ru-RU,ru;q=0.9");
        Assert.Contains("lang=\"ru\"", await (await http.SendAsync(ru)).Content.ReadAsStringAsync());
    }

    // ---------------------------------------------------------------- deferred invite: after a store install

    [Fact]
    public async Task A_typed_or_install_referrer_code_is_accepted_once_in_any_spelling()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        var (e, _) = await host.Ready("dev-e", "Elnur");
        await using var _a = a; await using var _b = b; await using var _e = e;
        string handleA = Social.Handle("dev-a");

        // a new account is offered the code entry; it types the code as the invite page shows it
        Assert.Equal("open", (await Ask(b, new Msg { t = "referral_status" }, "referral_status")).code);
        Assert.Equal("ok", (await Ask(b, new Msg { t = "referral", code = " " + Community.ShowHandle(handleA).ToLowerInvariant() + " " }, "referral")).code);
        Assert.Equal("closed", (await Ask(b, new Msg { t = "referral_status" }, "referral_status")).code);
        // once: neither the same code again nor another inviter's
        Assert.Equal("referral_closed", (await Ask(b, new Msg { t = "referral", code = handleA }, "error")).error);
        Assert.Equal("referral_closed", (await Ask(b, new Msg { t = "referral", code = Social.Handle("dev-e") }, "error")).error);
        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM referrals WHERE player_id = 'dev-b'"));
        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM referrals WHERE player_id = 'dev-b' AND referrer_id = 'dev-a'"));

        // misreadable letters and dashes are forgiven; anything that is not a handle is "no player"
        Assert.Equal(handleA, Community.CleanHandle(handleA.ToUpperInvariant().Insert(4, "-").Insert(9, "-").Replace('0', 'O').Replace('1', 'l')));
        Assert.Null(Community.CleanHandle(handleA + "0"));
        Assert.Null(Community.CleanHandle("kiy_ref=" + handleA));
        Assert.Equal("no_player", (await Ask(e, new Msg { t = "referral", code = "zzzz zzzz zzzz" }, "error")).error);
    }

    [Fact]
    public async Task A_referral_closes_after_the_claim_window()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        var (c, _) = await host.Ready("dev-c", "Cem");
        await using var _a = a; await using var _b = b; await using var _c = c;
        string handleA = Social.Handle("dev-a");
        Assert.Equal(7, host.Get<Progression>().Referral.claimDays);
        await Scalar(host, "UPDATE players SET created_at = now() - interval '30 days' WHERE id = 'dev-a' RETURNING 1");

        // a day before the window ends: still open
        await Scalar(host, "UPDATE players SET created_at = now() - interval '6 days' WHERE id = 'dev-b' RETURNING 1");
        Assert.Equal("open", (await Ask(b, new Msg { t = "referral_status" }, "referral_status")).code);
        Assert.Equal("ok", (await Ask(b, new Msg { t = "referral", code = handleA }, "referral")).code);

        // past it: closed, and the claim is refused
        await Scalar(host, "UPDATE players SET created_at = now() - interval '7 days 1 hour' WHERE id = 'dev-c' RETURNING 1");
        Assert.Equal("closed", (await Ask(c, new Msg { t = "referral_status" }, "referral_status")).code);
        Assert.Equal("referral_closed", (await Ask(c, new Msg { t = "referral", code = handleA }, "error")).error);
        Assert.Equal(0, await Scalar(host, "SELECT count(*) FROM referrals WHERE player_id = 'dev-c'"));
    }

    [Fact]
    public async Task A_player_cannot_refer_themselves_nor_be_referred_by_a_younger_account()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        Assert.Equal("referral_self", (await Ask(a, new Msg { t = "referral", code = Social.Handle("dev-a") }, "error")).error);
        Assert.Equal("referral_self", (await Ask(a, new Msg { t = "referral", code = Community.ShowHandle(Social.Handle("dev-a")) }, "error")).error);
        // two fresh accounts cannot pay each other: the inviter must be the older one
        Assert.Equal("referral_closed", (await Ask(a, new Msg { t = "referral", code = Social.Handle("dev-b") }, "error")).error);
        Assert.Equal("ok", (await Ask(b, new Msg { t = "referral", code = Social.Handle("dev-a") }, "referral")).code);
        Assert.Equal("open", (await Ask(a, new Msg { t = "referral_status" }, "referral_status")).code);   // nothing recorded for a
        Assert.Equal(0, await Scalar(host, "SELECT count(*) FROM referrals WHERE player_id = 'dev-a'"));
    }

    [Fact]
    public async Task A_deferred_referral_pays_its_reward_once()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        // the code arrives after the install (typed, or from the Play install referrer) — same path, same reward
        Assert.Equal("ok", (await Ask(b, new Msg { t = "referral", code = Community.ShowHandle(Social.Handle("dev-a")) }, "referral")).code);
        Player pb = await Player(host, "dev-b");
        for (int i = 0; i < 5; i++) await Played(host, pb, "dm" + i, "dev-x");
        for (int i = 0; i < 5; i++) await Played(host, pb, "dm" + i, "dev-x");   // the same matches reported again
        for (int i = 5; i < 9; i++) await Played(host, pb, "dm" + i, "dev-x");   // and more matches after the reward
        Assert.Equal("referral_closed", (await Ask(b, new Msg { t = "referral", code = Social.Handle("dev-a") }, "error")).error);

        Assert.Equal(1, await Owns(host, "dev-b", "name_dost"));
        Assert.Equal(1, await Owns(host, "dev-a", "name_dost"));
        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM referrals WHERE done_at IS NOT NULL AND referrer_paid"));
        Assert.Equal(5, await Scalar(host, "SELECT matches FROM referrals WHERE player_id = 'dev-b'"));
        Assert.Equal(0, await Scalar(host, "SELECT count(*) FROM ledger WHERE reason LIKE '%referral%'"));   // a cosmetic: no currency moves
    }

    [Fact]
    public async Task A_new_account_records_its_inviter_once_and_both_get_the_friend_nameplate_after_five_online_matches()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        string handleA = Social.Handle("dev-a");

        Assert.Equal("referral_self", (await Ask(a, new Msg { t = "referral", code = handleA }, "error")).error);   // not oneself
        Assert.Equal("no_player", (await Ask(b, new Msg { t = "referral", code = "000000000000" }, "error")).error);
        Assert.Equal("ok", (await Ask(b, new Msg { t = "referral", code = handleA }, "referral")).code);
        Assert.Equal("referral_closed", (await Ask(b, new Msg { t = "referral", code = handleA }, "error", "referral")).error);   // once
        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM referrals"));

        // an account older than the window (referral.claimDays) cannot be claimed
        var (c, _) = await host.Ready("dev-c", "Cem");
        await using var _c = c;
        await Scalar(host, "UPDATE players SET created_at = now() - interval '8 days' WHERE id = 'dev-c' RETURNING 1");
        Assert.Equal("referral_closed", (await Ask(c, new Msg { t = "referral", code = handleA }, "error")).error);
        // a new account that already played (an iOS player types the code after the tutorial and a match): it counts from now
        var (d, _) = await host.Ready("dev-d", "Dan");
        await using var _d = d;
        await Played(host, await Player(host, "dev-d"), "rd0", "dev-a");
        Assert.Equal("ok", (await Ask(d, new Msg { t = "referral", code = handleA }, "referral")).code);
        Assert.Equal(0, await Scalar(host, "SELECT matches FROM referrals WHERE player_id = 'dev-d'"));

        Player pb = await Player(host, "dev-b");
        // practice against a bot does not count; the same match reported twice counts once
        await Played(host, pb, "rp", null, MatchKind.Practice);
        for (int i = 0; i < 4; i++) await Played(host, pb, "rm" + i, "dev-a");
        await Played(host, pb, "rm3", "dev-a");
        Assert.Equal(4, await Scalar(host, "SELECT matches FROM referrals WHERE player_id = 'dev-b'"));
        Assert.Equal(0, await Owns(host, "dev-b", "name_dost"));
        await Played(host, pb, "rm4", "dev-a", MatchKind.Ranked, won: true, delta: 16);
        Assert.Equal(1, await Owns(host, "dev-b", "name_dost"));
        Assert.Equal(1, await Owns(host, "dev-a", "name_dost"));
        await Played(host, pb, "rm5", "dev-a");   // done: nothing more
        Assert.Equal(5, await Scalar(host, "SELECT matches FROM referrals WHERE player_id = 'dev-b'"));
        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM inventory WHERE item_id = 'name_dost' AND player_id = 'dev-a'"));
        // a cosmetic only: no currency moved for it, and it is not for sale
        Assert.Equal(0, await Scalar(host, "SELECT count(*) FROM ledger WHERE reason LIKE '%referral%'"));
        Msg buy = await Ask(a, new Msg { t = "buy", code = "name_dost", key = "x1" }, "error", "purchased");
        Assert.Contains(buy.error, new[] { "owned", "not_for_sale" });
    }

    [Fact]
    public async Task A_referrer_is_rewarded_for_at_most_ten_friends()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        await using var _a = a;
        var community = host.Get<Community>();
        for (int f = 0; f < 12; f++)
        {
            string id = "dev-f" + f;
            Player p = await Player(host, id);   // created now
            Assert.Null(await community.Claim(id, Social.Handle("dev-a")));
            for (int i = 0; i < 5; i++) await Played(host, p, "f" + f + "m" + i, "dev-a");
            Assert.Equal(1, await Owns(host, id, "name_dost"));   // every friend gets theirs
        }
        Assert.Equal(12, await Scalar(host, "SELECT count(*) FROM referrals WHERE done_at IS NOT NULL"));
        Assert.Equal(10, await Scalar(host, "SELECT count(*) FROM referrals WHERE referrer_paid"));
        Assert.Equal(1, await Owns(host, "dev-a", "name_dost"));
    }

    // ---------------------------------------------------------------- club feed

    private static ClubFeedDto Feed(Msg m) => JsonSerializer.Deserialize<ClubFeedDto>(m.data, Progress.Json);

    [Fact]
    public async Task The_club_feed_records_members_and_their_results_newest_first()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        await using var _a = a; await using var _b = b;
        var social = host.Get<Social>();
        Player pa = await Player(host, "dev-a"), pb = await Player(host, "dev-b");
        Assert.Null(await social.CreateClub(pa, "Qızıl Kiy"));
        string code = (await social.Club(pa)).code;
        Assert.Null(await social.JoinClub(pb, code));

        // a cup won, a Grand Prix podium, a league promotion, a cue mastery level
        var progress = host.Get<Progress>();
        await progress.ApplyCup(pa, "Q1", 1);
        await progress.ApplyCup(pa, "Q2", 3);                         // not a win: not in the feed
        await progress.ApplyGrandPrixFinal(pb, "2026-11-27", 2);
        pb.Rating = 1105;
        await Played(host, pb, "promo1", "dev-x", MatchKind.Ranked, won: true, delta: 12);
        await Scalar(host, "INSERT INTO cue_mastery (player_id, item_id, wins) VALUES ('dev-a', $1, 9) RETURNING 1", pa.Cue);
        await Played(host, pa, "mast1", "dev-x", MatchKind.Ranked, won: true, delta: 1);
        await social.LeaveClub(pb);

        ClubFeedDto feed = Feed(await Ask(a, new Msg { t = "club_feed" }, "club_feed"));
        Assert.Equal(new[] { "leave", "mastery", "promo", "cup", "cup", "join" }, feed.items.Select(i => i.kind));
        Assert.False(feed.more);
        FeedItemDto leave = feed.items[0], mastery = feed.items[1], promo = feed.items[2], gp = feed.items[3], cup = feed.items[4];
        Assert.Equal("Banu", leave.name);
        Assert.Equal(Social.Handle("dev-b"), leave.handle);
        Assert.Equal(new[] { pa.Cue, "1" }, mastery.args);
        Assert.Equal(new[] { "silver", "Gümüş" }, promo.args);
        Assert.Equal(new[] { "gp", "2" }, gp.args);
        Assert.Equal(new[] { "quick", "1" }, cup.args);
        Assert.Equal("Ali", cup.name);
        // the one who left sees no club feed
        Assert.Empty(Feed(await Ask(b, new Msg { t = "club_feed" }, "club_feed")).items);
    }

    [Fact]
    public async Task The_club_week_ranks_clubs_by_members_wins_writes_the_feed_and_pays_only_by_config_once()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        Assert.NotEmpty(rules.ClubWeek.prizes);   // shipped config pays chalk (ProgressionTests checks its balance); this test sets its own
        rules.ClubWeek.winPoints = new() { ["ranked"] = 3, ["cup"] = 2 };
        rules.ClubWeek.prizes = new() { new PlacePrize { place = 1, chalk = 40 }, new PlacePrize { place = 2 } };
        foreach (var (id, name) in new[] { ("cw-a", "Ali"), ("cw-b", "Banu"), ("cw-c", "Cavid"), ("cw-d", "Dilan") })
            await (await host.Ready(id, name)).c.DisposeAsync();
        var social = host.Get<Social>();
        Player pa = await Player(host, "cw-a"), pb = await Player(host, "cw-b"), pc = await Player(host, "cw-c"), pd = await Player(host, "cw-d");
        Assert.Null(await social.CreateClub(pa, "Qızıl Kiy"));
        Assert.Null(await social.JoinClub(pb, (await social.Club(pa)).code));
        Assert.Null(await social.CreateClub(pc, "Mavi Top"));

        await Played(host, pa, "cw1", "x", MatchKind.Ranked, won: true);    // +3
        await Played(host, pb, "cw2", "x", MatchKind.Ranked, won: true);    // +3
        await Played(host, pb, "cw2", "x", MatchKind.Ranked, won: true);    // the same match again: nothing
        await Played(host, pb, "cw3", "x", MatchKind.Friend, won: true);    // friend games bring nothing
        await Played(host, pa, "cw4", "x", MatchKind.Ranked, won: false);   // a loss brings nothing
        await Played(host, pc, "cw5", "x", MatchKind.Cup, won: true);       // +2
        await Played(host, pd, "cw6", "x", MatchKind.Ranked, won: true);    // no club

        ClubWeekDto w = (await social.Club(pa)).week;
        Assert.Equal((6, 2, 1, 2), (w.points, w.wins, w.place, w.clubs));
        Assert.Equal(new[] { "Qızıl Kiy", "Mavi Top" }, w.top.Select(r => r.name));
        Assert.True(w.top[0].mine);
        Assert.Equal(2, (await social.Club(pc)).week.place);
        long before = await Scalar(host, "SELECT coalesce(sum(balance), 0) FROM wallets WHERE currency = 'chalk' AND player_id = 'cw-b'");

        var closer = host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<ClubWeekCloser>().Single();
        await closer.Run();
        Assert.Equal(0, await Scalar(host, "SELECT count(*) FROM club_week_paid"));   // still running
        host.Time.Advance(TimeSpan.FromHours(32));   // Monday, Baku time
        await Task.WhenAll(closer.Run(), closer.Run());
        await closer.Run();

        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM club_week_paid WHERE clubs = 2"));
        var a = await host.Ready("cw-a", "Ali");
        await using var _a = a.c;
        ClubFeedDto feed = Feed(await Ask(a.c, new Msg { t = "club_feed" }, "club_feed"));
        FeedItemDto week = feed.items.First();
        Assert.Equal("club_week", week.kind);
        Assert.Equal(new[] { "1" }, week.args);
        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM club_feed WHERE kind = 'club_week' AND args = ARRAY['2']"));
        // place 1: each member's chalk once; place 2: an empty prize, nothing
        Assert.Equal(before + 40, await Scalar(host, "SELECT coalesce(sum(balance), 0) FROM wallets WHERE currency = 'chalk' AND player_id = 'cw-b'"));
        Assert.Equal(2, await Scalar(host, "SELECT count(*) FROM ledger WHERE idem_key LIKE 'clubweek:%:chalk'"));
        Assert.Equal(0, await Scalar(host, "SELECT count(*) FROM ledger WHERE idem_key LIKE 'clubweek:%:cw-c:%'"));
        // the new week starts empty
        Assert.Equal((0, 0), ((await social.Club(pa)).week.points, (await social.Club(pa)).week.place));
    }

    [Fact]
    public async Task The_club_feed_is_paged_and_keeps_only_the_newest_events()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        await using var _a = a;
        Player pa = await Player(host, "dev-a");
        Assert.Null(await host.Get<Social>().CreateClub(pa, "Qızıl Kiy"));
        var db = host.Get<Kiy.Server.Data.Db>();
        var rules = host.Get<Progression>();
        int keep = rules.Clubs.feedKeep, page = rules.Clubs.feedPage;
        for (int i = 1; i <= keep + 15; i++) await ClubFeed.Add(db, rules, "dev-a", "mastery", default, "cue_x", i.ToString());
        Assert.Equal(keep, await Scalar(host, "SELECT count(*) FROM club_feed"));

        var seen = new List<FeedItemDto>();
        string cursor = "";
        while (true)
        {
            ClubFeedDto f = Feed(await Ask(a, new Msg { t = "club_feed", code = cursor }, "club_feed"));
            Assert.True(f.items.Length <= page);
            seen.AddRange(f.items);
            if (!f.more) break;
            cursor = f.items[^1].id.ToString();
        }
        Assert.Equal(keep, seen.Count);
        Assert.Equal((keep + 15).ToString(), seen[0].args[1]);   // newest first
        Assert.Equal("16", seen[^1].args[1]);                     // the oldest 15 were dropped
        Assert.Equal(seen.Count, seen.Select(i => i.id).Distinct().Count());
    }
}
