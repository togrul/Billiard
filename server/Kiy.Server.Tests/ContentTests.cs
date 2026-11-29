using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Kiy.Core;
using Xunit;

/// <summary>Art uploaded in the admin panel is listed in the manifest and served to phones; anything else is refused.</summary>
public class ContentTests
{
    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3 };

    private static ByteArrayContent Body(byte[] data)
    {
        var c = new ByteArrayContent(data);
        c.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return c;
    }

    [Fact]
    public async Task An_uploaded_picture_is_in_the_manifest_and_served()
    {
        using var host = new TestHost();
        using HttpClient admin = host.Admin();
        Assert.True((await admin.PutAsync("/admin/content/DesignArt/card-cue_novruz.png", Body(Png))).IsSuccessStatusCode);

        using HttpClient phone = host.Admin(token: false);
        using JsonDocument m = JsonDocument.Parse(await phone.GetStringAsync("/content/manifest.json"));
        string hash = m.RootElement.GetProperty("files").GetProperty("DesignArt/card-cue_novruz.png").GetString();
        Assert.Equal(16, hash.Length);
        string before = m.RootElement.GetProperty("version").GetString();

        HttpResponseMessage file = await phone.GetAsync("/content/DesignArt/card-cue_novruz.png?h=" + hash);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("image/png", file.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Png, await file.Content.ReadAsByteArrayAsync());
        Assert.Contains("immutable", file.Headers.CacheControl!.ToString());

        // a change is a new version; a deleted file leaves the manifest
        byte[] changed = (byte[])Png.Clone(); changed[^1] = 9;
        await admin.PutAsync("/admin/content/DesignArt/card-cue_novruz.png", Body(changed));
        using JsonDocument m2 = JsonDocument.Parse(await phone.GetStringAsync("/content/manifest.json"));
        Assert.NotEqual(before, m2.RootElement.GetProperty("version").GetString());
        Assert.True((await admin.DeleteAsync("/admin/content/DesignArt/card-cue_novruz.png")).IsSuccessStatusCode);
        using JsonDocument m3 = JsonDocument.Parse(await phone.GetStringAsync("/content/manifest.json"));
        Assert.False(m3.RootElement.GetProperty("files").TryGetProperty("DesignArt/card-cue_novruz.png", out _));
    }

    [Fact]
    public async Task The_animated_layout_is_content_and_the_manifest_matches_the_sync_tool()
    {
        using var host = new TestHost();
        using HttpClient admin = host.Admin();
        Assert.True((await admin.PutAsync("/admin/content/CueSkins/cue_x.png", Body(Png))).IsSuccessStatusCode);
        byte[] layout = System.Text.Encoding.UTF8.GetBytes("{\"entries\":[]}");
        Assert.True((await admin.PutAsync("/admin/content/AnimatedArt/animated.json", Body(layout))).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsync("/admin/content/AnimatedArt/animated.json", Body(new byte[] { 1, 2, 3 }))).StatusCode);
        Assert.False((await admin.PutAsync("/admin/content/AnimatedArt/other.json", Body(layout))).IsSuccessStatusCode);

        using HttpClient phone = host.Admin(token: false);
        HttpResponseMessage file = await phone.GetAsync("/content/AnimatedArt/animated.json");
        Assert.Equal("application/json", file.Content.Headers.ContentType!.MediaType);
        // tools/content.py writes the same manifest.json for these two files (python3 -c "import content; content.manifest(dir)")
        using JsonDocument m = JsonDocument.Parse(await phone.GetStringAsync("/content/manifest.json"));
        Assert.Equal("7958408b714eb030", m.RootElement.GetProperty("files").GetProperty("CueSkins/cue_x.png").GetString());
        Assert.Equal("d801aa1fb7ddcc33", m.RootElement.GetProperty("files").GetProperty("AnimatedArt/animated.json").GetString());
        Assert.Equal("81a5db2495e389c8", m.RootElement.GetProperty("version").GetString());
    }

    [Theory]
    [InlineData("../secrets/key.png")]
    [InlineData("DesignArt/../../x.png")]
    [InlineData("Scripts/hack.png")]
    [InlineData("DesignArt/Card.PNG")]
    [InlineData("DesignArt/card.exe")]
    public async Task Only_art_paths_are_accepted(string path)
    {
        using var host = new TestHost();
        using HttpClient admin = host.Admin();
        HttpResponseMessage r = await admin.PutAsync("/admin/content/" + path, Body(Png));
        Assert.False(r.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Bytes_that_are_not_an_image_are_refused_and_the_upload_needs_the_token()
    {
        using var host = new TestHost();
        using HttpClient admin = host.Admin();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsync("/admin/content/CueSkins/cue_x.png", Body(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }))).StatusCode);
        using HttpClient anon = host.Admin(token: false);
        Assert.False((await anon.PutAsync("/admin/content/CueSkins/cue_x.png", Body(Png))).IsSuccessStatusCode);
    }

    [Fact]
    public async Task The_catalog_text_is_sent_only_when_the_phone_has_another()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("cat");
        await c.Send(new Msg { t = "catalog", code = "0000000000000000" });
        Msg full = await c.Expect("catalog");
        Assert.False(string.IsNullOrEmpty(full.data));
        await c.Send(new Msg { t = "catalog", code = full.code });
        Msg same = await c.Expect("catalog");
        Assert.True(string.IsNullOrEmpty(same.data));
        Assert.Equal(full.code, same.code);
        await c.DisposeAsync();
    }
}
