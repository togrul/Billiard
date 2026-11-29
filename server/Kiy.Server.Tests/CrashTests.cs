using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Xunit;

/// <summary>Crash reports from the phone reach the admin panel, grouped, and a crash loop cannot flood the table.</summary>
public class CrashTests
{
    private static Msg Crash(string kind, string message, string stack) => new()
    {
        t = "crash", code = kind,
        data = JsonSerializer.Serialize(new Dictionary<string, string> { ["m"] = message, ["s"] = stack, ["v"] = "1.0.0", ["p"] = "ios", ["d"] = "iPhone17,1", ["sc"] = "Lobbi" }),
    };

    [Fact]
    public void The_same_crash_with_other_numbers_has_one_fingerprint()
    {
        string a = Crashes.Fingerprint("exception", "Index 3 out of range", "at A.B () [0x0001a]\nat C.D ()");
        string b = Crashes.Fingerprint("exception", "Index 17 out of range", "at A.B () [0x00ff2]\nat C.D ()");
        string other = Crashes.Fingerprint("exception", "Null reference", "at A.B ()");
        Assert.Equal(a, b);
        Assert.NotEqual(a, other);
    }

    [Fact]
    public async Task Reports_are_grouped_for_the_admin_panel()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("crashy");
        await c.Send(Crash("exception", "Index 3 out of range", "at Kiy.Shop.Open () [0x1]\nat Kiy.Ui.Tap ()"));
        await c.Send(Crash("exception", "Index 9 out of range", "at Kiy.Shop.Open () [0x2]\nat Kiy.Ui.Tap ()"));
        await c.Send(Crash("unclean_exit", "", ""));
        await c.Send(Crash("not_a_kind", "x", "y"));                            // ignored
        await c.Send(new Msg { t = "catalog" });
        await c.Expect("catalog");                                              // the reports before it are handled

        using HttpClient admin = host.Admin();
        using JsonDocument list = JsonDocument.Parse(await admin.GetStringAsync("/admin/crashes"));
        JsonElement[] groups = list.RootElement.GetProperty("crashes").EnumerateArray().ToArray();
        Assert.Equal(2, groups.Length);
        JsonElement top = groups[0];
        Assert.Equal(2, top.GetProperty("count").GetInt64());
        Assert.Equal("exception", top.GetProperty("kind").GetString());
        Assert.Equal("ios", top.GetProperty("platforms").GetString());

        using JsonDocument one = JsonDocument.Parse(await admin.GetStringAsync("/admin/crashes/" + top.GetProperty("fingerprint").GetString()));
        JsonElement sample = one.RootElement.GetProperty("samples")[0];
        Assert.Contains("Kiy.Shop.Open", sample.GetProperty("stack").GetString());
        Assert.Equal("Lobbi", sample.GetProperty("screen").GetString());
        await c.DisposeAsync();
    }

    [Fact]
    public async Task A_crash_loop_stops_at_the_daily_cap()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("looper");
        for (int i = 0; i < Crashes.PerPlayerPerDay + 15; i++) await c.Send(Crash("error", "boom", "at X ()"));
        await c.Send(new Msg { t = "catalog" });
        await c.Expect("catalog");
        using HttpClient admin = host.Admin();
        using JsonDocument list = JsonDocument.Parse(await admin.GetStringAsync("/admin/crashes"));
        Assert.Equal(Crashes.PerPlayerPerDay, list.RootElement.GetProperty("crashes")[0].GetProperty("count").GetInt64());
        await c.DisposeAsync();
    }
}
