using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

public class SocialTests
{
    private static LeaderboardDto Board(Msg m) => JsonSerializer.Deserialize<LeaderboardDto>(m.data, Progress.Json);
    private static ClubDto Club(Msg m) => string.IsNullOrEmpty(m.data) ? null : JsonSerializer.Deserialize<ClubDto>(m.data, Progress.Json);

    private static async Task<Msg> Ask(TestClient c, Msg m, params string[] replies)
    {
        await c.Send(m);
        return await c.Expect(replies);
    }

    private static async Task SetRating(TestHost host, string id, int rating)
    {
        var accounts = host.Get<Accounts>();
        Player p = await accounts.Login(id, "s3cret", null);
        p.Rating = rating;
        await accounts.SaveResult(p);
    }

    [Fact]
    public async Task Country_and_city_scopes_rank_only_the_players_there()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        var (c, _) = await host.Ready("dev-c", "Cem");
        await using var _a = a; await using var _b = b; await using var _c = c;

        Assert.Equal("no_place", (await Ask(a, new Msg { t = "leaderboard", code = "country" }, "error", "leaderboard")).error);
        Assert.Equal("bad_place", (await Ask(a, new Msg { t = "set_place", country = "Azer", city = "Bakı" }, "error")).error);
        await a.Expect("profile");

        Msg pa = await Ask(a, new Msg { t = "set_place", country = "az", city = "  Bakı!! " }, "profile");
        Assert.Equal("AZ", pa.country);
        Assert.Equal("Bakı", pa.city);
        await Ask(b, new Msg { t = "set_place", country = "AZ", city = "Gəncə" }, "profile");
        await Ask(c, new Msg { t = "set_place", country = "TR", city = "Bakı" }, "profile");   // same city name, other country
        await SetRating(host, "dev-b", 1200);
        await SetRating(host, "dev-c", 1500);

        LeaderboardDto global = Board(await Ask(a, new Msg { t = "leaderboard" }, "leaderboard"));
        Assert.Equal("global", global.scope);
        Assert.Equal(3, global.players);
        Assert.Equal(3, global.myRank);

        LeaderboardDto country = Board(await Ask(a, new Msg { t = "leaderboard", code = "country" }, "leaderboard"));
        Assert.Equal("AZ", country.label);
        Assert.Equal(2, country.players);
        Assert.Equal(2, country.myRank);
        Assert.Equal(new[] { "Banu", "Ali" }, country.top.Select(r => r.name));

        LeaderboardDto city = Board(await Ask(a, new Msg { t = "leaderboard", code = "city" }, "leaderboard"));
        Assert.Equal("Bakı", city.label);
        Assert.Equal(1, city.players);
        Assert.Equal(1, city.myRank);
        Assert.True(city.top[0].me);

        // the progress message carries the place too, and a reconnect remembers it
        await a.DisposeAsync();
        var (again, profile) = await host.Ready("dev-a", "Ali");
        await using var _again = again;
        Assert.Equal("AZ", profile.country);
        await again.Send(new Msg { t = "progress" });
        ProgressDto s = JsonSerializer.Deserialize<ProgressDto>((await again.Expect("progress")).data, Progress.Json);
        Assert.Equal("Bakı", s.city);
        Assert.Equal("", s.clubName);
        Assert.Equal("bad_scope", (await Ask(again, new Msg { t = "leaderboard", code = "moon" }, "error")).error);
    }

    [Fact]
    public async Task A_friend_code_duel_makes_friends_and_the_friends_scope_ranks_them()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        var (x, _) = await host.Ready("dev-x", "Xaver");
        await using var _a = a; await using var _x = x;

        FriendsDto none = JsonSerializer.Deserialize<FriendsDto>((await Ask(a, new Msg { t = "friends" }, "friends")).data, Progress.Json);
        Assert.Empty(none.friends);
        Assert.Equal(1, Board(await Ask(a, new Msg { t = "leaderboard", code = "friends" }, "leaderboard")).players);   // just me

        string code = (await Ask(a, new Msg { t = "friend_create" }, "friend_code")).code;
        await b.Send(new Msg { t = "friend_join", code = code });
        await a.Expect("match_start");
        await a.Send(new Msg { t = "leave" });
        await a.Expect("match_end");

        FriendsDto friends = null;
        for (int tries = 0; tries < 50; tries++)
        {
            friends = JsonSerializer.Deserialize<FriendsDto>((await Ask(a, new Msg { t = "friends" }, "friends")).data, Progress.Json);
            if (friends.friends.Length > 0) break;
            await Task.Delay(20);
        }
        PersonDto banu = Assert.Single(friends.friends);
        Assert.Equal("Banu", banu.name);
        Assert.True(banu.online);

        // mutual: Banu sees Ali; Xaver is nobody's friend
        FriendsDto ofB = JsonSerializer.Deserialize<FriendsDto>((await Ask(b, new Msg { t = "friends" }, "friends")).data, Progress.Json);
        Assert.Equal("Ali", Assert.Single(ofB.friends).name);
        await SetRating(host, "dev-x", 2000);
        LeaderboardDto board = Board(await Ask(a, new Msg { t = "leaderboard", code = "friends" }, "leaderboard"));
        Assert.Equal(2, board.players);
        Assert.DoesNotContain(board.top, r => r.name == "Xaver");

        await b.DisposeAsync();
        for (int tries = 0; tries < 50 && banu.online; tries++)
        {
            await Task.Delay(20);
            banu = JsonSerializer.Deserialize<FriendsDto>((await Ask(a, new Msg { t = "friends" }, "friends")).data, Progress.Json).friends[0];
        }
        Assert.False(banu.online);
    }

    [Fact]
    public async Task Clubs_have_unique_names_a_code_to_join_and_pass_on_when_the_owner_leaves()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("dev-a", "Ali");
        var (b, _) = await host.Ready("dev-b", "Banu");
        var (c, _) = await host.Ready("dev-c", "Cem");
        await using var _a = a; await using var _b = b; await using var _c = c;

        Assert.Null(Club(await Ask(a, new Msg { t = "club" }, "club")));
        Assert.Equal("no_club", (await Ask(a, new Msg { t = "leaderboard", code = "club" }, "error")).error);
        Assert.Equal("bad_name", (await Ask(a, new Msg { t = "club_create", name = "a!" }, "error")).error);
        await a.Expect("club");

        ClubDto made = Club(await Ask(a, new Msg { t = "club_create", name = " Ustalar " }, "club"));
        Assert.Equal("Ustalar", made.name);
        Assert.Equal(6, made.code.Length);
        Assert.All(made.code, ch => Assert.Contains(ch, Lobby.CodeAlphabet));
        Assert.True(made.owner);
        Assert.Equal(30, made.maxMembers);
        Assert.Equal("Ali", Assert.Single(made.members).name);

        Assert.Equal("club_name_taken", (await Ask(b, new Msg { t = "club_create", name = "USTALAR" }, "error")).error);
        Assert.Null(Club(await b.Expect("club")));
        Assert.Equal("club_not_found", (await Ask(b, new Msg { t = "club_join", code = "ZZZZZZ" }, "error")).error);
        await b.Expect("club");
        ClubDto joined = Club(await Ask(b, new Msg { t = "club_join", code = made.code.ToLowerInvariant() }, "club"));
        Assert.False(joined.owner);
        Assert.Equal(2, joined.members.Length);
        Assert.Contains(joined.members, m => m.name == "Ali" && m.online);
        Assert.Equal("in_club", (await Ask(a, new Msg { t = "club_create", name = "Başqa" }, "error")).error);
        await a.Expect("club");

        // the club is full at clubs.maxMembers
        host.Get<Progression>().Clubs.maxMembers = 2;
        Assert.Equal("club_full", (await Ask(c, new Msg { t = "club_join", code = made.code }, "error")).error);
        await c.Expect("club");
        host.Get<Progression>().Clubs.maxMembers = 30;

        LeaderboardDto board = Board(await Ask(b, new Msg { t = "leaderboard", code = "club" }, "leaderboard"));
        Assert.Equal("club", board.scope);
        Assert.Equal("Ustalar", board.label);
        Assert.Equal(2, board.players);
        await b.Send(new Msg { t = "progress" });
        Assert.Equal("Ustalar", JsonSerializer.Deserialize<ProgressDto>((await b.Expect("progress")).data, Progress.Json).clubName);

        // the owner leaves: the oldest member takes over
        Assert.Null(Club(await Ask(a, new Msg { t = "club_leave" }, "club")));
        await Ask(c, new Msg { t = "club_join", code = made.code }, "club");
        ClubDto now = Club(await Ask(b, new Msg { t = "club" }, "club"));
        Assert.True(now.owner);
        Assert.Equal(2, now.members.Length);

        // the new owner deletes the account: Cem owns it; the last member leaving closes it and frees the name
        await b.Send(new Msg { t = "delete_account" });
        await b.Expect("deleted");
        ClubDto ofC = Club(await Ask(c, new Msg { t = "club" }, "club"));
        Assert.True(ofC.owner);
        Assert.Equal("Cem", Assert.Single(ofC.members).name);
        Assert.Null(Club(await Ask(c, new Msg { t = "club_leave" }, "club")));
        Assert.Equal("Ustalar", Club(await Ask(a, new Msg { t = "club_create", name = "Ustalar" }, "club")).name);
        Assert.NotEqual(made.code, Club(await Ask(a, new Msg { t = "club" }, "club")).code);
    }
}

public class ProfileLikeTests
{
    [Fact]
    public async Task A_visitor_sees_the_room_and_likes_it_once()
    {
        using var host = new TestHost();
        var (a, _) = await host.Ready("lk-a", "Ana"); var (b, _) = await host.Ready("lk-b", "Bəy");
        await using var _a = a; await using var _b = b;
        await b.Send(new Kiy.Core.Msg { t = "leaderboard", code = "global" });
        var board = System.Text.Json.JsonSerializer.Deserialize<Kiy.Server.LeaderboardDto>((await b.Expect("leaderboard")).data, Kiy.Server.Progress.Json);
        string handle = board.top.First(r => r.name == "Ana").handle;
        Assert.Equal(12, handle.Length);
        Assert.DoesNotContain("lk-a", (await Task.FromResult(handle)));

        Kiy.Server.VisitDto Read(Kiy.Core.Msg m) => System.Text.Json.JsonSerializer.Deserialize<Kiy.Server.VisitDto>(m.data, Kiy.Server.Progress.Json);
        await b.Send(new Kiy.Core.Msg { t = "visit", code = handle });
        var v = Read(await b.Expect("visit"));
        Assert.Equal("Ana", v.name); Assert.Equal(0, v.likes); Assert.False(v.liked); Assert.False(v.me);
        Assert.Contains("frame=frame_gumus", v.loadout);

        await b.Send(new Kiy.Core.Msg { t = "like", code = handle });
        v = Read(await b.Expect("visit"));
        Assert.Equal(1, v.likes); Assert.True(v.liked);
        await a.Send(new Kiy.Core.Msg { t = "profile" });
        Assert.Equal(1, (await a.Expect("profile")).likes);

        await b.Send(new Kiy.Core.Msg { t = "like", code = handle });   // again: the like is taken back
        Assert.Equal(0, Read(await b.Expect("visit")).likes);
        await a.Send(new Kiy.Core.Msg { t = "like", code = handle });   // one's own room
        Assert.True(Read(await a.Expect("visit")).me);
        await b.Send(new Kiy.Core.Msg { t = "visit", code = "nobody" });
        Assert.Equal("no_player", (await b.Expect("error")).error);
    }
}
