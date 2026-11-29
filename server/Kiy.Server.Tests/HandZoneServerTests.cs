using System.Text.Json;
using Kiy.Core;
using Xunit;

/// <summary>The server holds ball in hand to each game's zone: 8-ball after a scratch on the break, the kitchen only.</summary>
public class HandZoneServerTests
{
    private static async Task<TestClient[]> EightBallFriends(TestHost host)
    {
        TestClient ca = await host.Connect("dev-a", "Ali"), cb = await host.Connect("dev-b", "Banu");
        await ca.Expect("hello"); await cb.Expect("hello");
        await ca.Send(new Msg { t = "friend_create", game = "8ball" });
        Msg code = await ca.Expect("friend_code");
        await cb.Send(new Msg { t = "friend_join", code = code.code });
        Msg sa = await ca.Expect("match_start"), sb = await cb.Expect("match_start");
        Assert.True(sa.ballInHand && sa.breakShot);
        var seat = new TestClient[2];
        seat[sa.you] = ca; seat[sb.you] = cb;
        return seat;
    }

    private static Msg Shot(FxVec2 cue, FxVec2 dir, int power)
    {
        var m = new Msg { t = "shot", hasCue = true, cueX = cue.X.Raw, cueY = cue.Y.Raw };
        m.SetShot(new Shot(FxTrig.Atan2(dir.Y, dir.X), power, 0, 0));
        return m;
    }

    [Fact]
    public async Task After_a_scratch_on_the_break_the_cue_ball_may_only_go_behind_the_head_string()
    {
        using var host = new TestHost();
        TestClient[] seat = await EightBallFriends(host);
        await using var _0 = seat[0]; await using var _1 = seat[1];
        TableSpec table = Games.Table(GameMode.EightBall);
        Fx head = Rules.HeadString(table);

        // the break may not start in front of the head string
        await seat[0].Send(Shot(new FxVec2(Fx.Zero, Fx.Zero), new FxVec2(Fx.Zero, Fx.One), 900));
        Assert.Equal("bad_cue_position", (await seat[0].Expect("error", "shot")).error);

        // the breaker sends the cue ball straight into the near corner pocket
        FxVec2 pocket = table.Pockets[1].Center;
        FxVec2 cue = pocket + new FxVec2(-Fx.FromMicro(120000), Fx.FromMicro(120000));
        await seat[0].Send(Shot(cue, pocket - cue, 220));
        Msg brk = await seat[0].Expect("shot");
        await seat[1].Expect("shot");
        Assert.Equal((int)Foul.Scratch, brk.foul);
        Assert.Equal(1, brk.turn);
        Assert.True(brk.ballInHand);
        Assert.True(brk.handKitchen);
        Assert.False(brk.breakShot);

        // in front of the head string is refused, behind it is played
        await seat[1].Send(Shot(new FxVec2(Fx.Zero, Fx.Zero), new FxVec2(Fx.Zero, Fx.One), 400));
        Assert.Equal("bad_cue_position", (await seat[1].Expect("error", "shot")).error);
        await seat[1].Send(Shot(new FxVec2(Fx.Zero, head + Fx.FromMicro(30000)), new FxVec2(Fx.Zero, Fx.One), 400));
        Assert.Equal("bad_cue_position", (await seat[1].Expect("error", "shot")).error);
        var from = new FxVec2(Fx.FromMicro(80000), head - Fx.FromMicro(80000));
        await seat[1].Send(Shot(from, new FxVec2(Fx.Zero, Fx.One), 400));
        Msg next = await seat[1].Expect("shot");
        await seat[0].Expect("shot");
        Assert.False(next.handKitchen);

        // the stored replay (version 4) plays back without a mismatch
        await seat[0].Send(new Msg { t = "leave" });
        await seat[1].Expect("match_end");
        HttpClient admin = host.Admin();
        for (int tries = 0; ; tries++)
        {
            using JsonDocument list = JsonDocument.Parse(await admin.GetStringAsync("/admin/matches?game=8ball"));
            JsonElement rows = list.RootElement.GetProperty("matches");
            if (rows.GetArrayLength() > 0)
            {
                string id = rows[0].GetProperty("id").GetString();
                using JsonDocument rp = JsonDocument.Parse(await admin.GetStringAsync($"/admin/matches/{id}/replay"));
                Assert.True(rp.RootElement.GetProperty("valid").GetBoolean());
                break;
            }
            Assert.True(tries < 50, "the match was not stored");
            await Task.Delay(100);
        }
    }
}
