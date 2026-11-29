using Kiy.Core;
using Xunit;

/// <summary>Floods are cut off: too many messages on a connection, too many purchases and renames, too many logins.</summary>
public class RateLimitTests
{
    private static async Task<string> NextError(TestClient c) => (await c.Expect("error")).error;

    [Fact]
    public async Task A_message_flood_is_refused_until_the_bucket_refills()
    {
        using var host = new TestHost(limits: new Dictionary<string, string> { ["MessagesPerSecond"] = "1", ["MessageBurst"] = "5" });
        var (c, _) = await host.Ready("flood");
        // live aiming outside a match gets no answer: only the limit speaks
        for (int i = 0; i < 8; i++) await c.Send(new Msg { t = "aim", angle = i });
        Assert.Equal("rate_limited", await NextError(c));

        host.Time.Advance(TimeSpan.FromSeconds(30));
        await c.Send(new Msg { t = "catalog" });
        await c.Expect("catalog");
        await c.DisposeAsync();
    }

    [Fact]
    public async Task Database_writes_have_their_own_tighter_limit()
    {
        using var host = new TestHost(limits: new Dictionary<string, string> { ["HeavyPerMinute"] = "1", ["HeavyBurst"] = "2" });
        var (c, _) = await host.Ready("renamer");
        for (int i = 0; i < 3; i++) await c.Send(new Msg { t = "rename", name = "Kiy" + i });
        Assert.Equal("rate_limited", await NextError(c));
        // reading is not a write: still answered
        await c.Send(new Msg { t = "catalog" });
        await c.Expect("catalog");
        await c.DisposeAsync();
    }

    [Fact]
    public async Task A_connection_that_keeps_flooding_is_closed()
    {
        using var host = new TestHost(limits: new Dictionary<string, string>
        {
            ["MessagesPerSecond"] = "1", ["MessageBurst"] = "2", ["DropsBeforeKick"] = "5",
        });
        var (c, _) = await host.Ready("spammer");
        for (int i = 0; i < 10; i++)
        {
            try { await c.Send(new Msg { t = "aim", angle = i }); }
            catch (Exception) { break; }   // the server may close before the last ones
        }
        await Assert.ThrowsAsync<InvalidOperationException>(async () => { while (true) await c.Expect("never"); });
    }

    [Fact]
    public async Task Too_many_logins_from_one_address_are_refused()
    {
        using var host = new TestHost(limits: new Dictionary<string, string> { ["ConnectsPerMinute"] = "2" });
        var (a, _) = await host.Ready("one");
        var (b, _) = await host.Ready("two");
        await Assert.ThrowsAnyAsync<Exception>(() => host.Ready("three"));
        await a.DisposeAsync();
        await b.DisposeAsync();
    }

    [Fact]
    public async Task The_admin_api_is_limited_per_address()
    {
        using var host = new TestHost(limits: new Dictionary<string, string> { ["AdminPerMinute"] = "3" });
        using HttpClient admin = host.Admin();
        for (int i = 0; i < 3; i++) Assert.True((await admin.GetAsync("/admin/kpis")).IsSuccessStatusCode);
        Assert.Equal(System.Net.HttpStatusCode.TooManyRequests, (await admin.GetAsync("/admin/kpis")).StatusCode);
    }
}
