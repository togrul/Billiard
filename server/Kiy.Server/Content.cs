using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kiy.Server;

/// <summary>
/// Cosmetic art delivered by the server, so a new item (or a fixed picture) reaches phones without an app update.
/// The files live in one folder (config "Content:Dir"; default shared/content next to shared/config; in production a
/// volume, see infra/), at the same paths the app uses under Resources ("DesignArt/card-cue_x.png", "CueSkins/cue_x.png",
/// "Felts/table_x.png", "BallSets/balls_x/ball_03.png", "Table3D/oak.jpg"). The phone reads /content/manifest.json
/// (path → short hash) when it connects, downloads what it lacks or what changed, and keeps it on disk.
/// The admin panel uploads and deletes files (PUT/DELETE /admin/content/...). The store items' pictures that the
/// app no longer carries (client/Assets/_Project/RemoteArt) are put here by `make content` (tools/content.py), with
/// AnimatedArt/animated.json, the animated pictures' frame layout, so a new animated avatar needs no app update.
/// </summary>
public sealed class Content
{
    public const long MaxBytes = 4 * 1024 * 1024;
    private static readonly Regex PathRule = new(@"^((DesignArt|CueSkins|Felts|Table3D|AnimatedArt|BallSets/[a-z0-9_\-]+)/[a-z0-9_\-]+\.(png|jpg)|AnimatedArt/animated\.json)$", RegexOptions.Compiled);
    public readonly string Dir;
    private readonly object _gate = new();
    private string _manifest;

    public Content(IConfiguration config)
    {
        Dir = config["Content:Dir"];
        if (string.IsNullOrEmpty(Dir))
        {
            string shared;
            try { shared = Path.GetDirectoryName(Economy.FindConfigDir()); }
            catch (FileNotFoundException) { shared = AppContext.BaseDirectory; }
            Dir = Path.Combine(shared!, "content");
        }
        Directory.CreateDirectory(Dir);
    }

    /// <summary>A path the app can use: one of the art folders, lower-case name, png or jpg (or the animated layout), nothing else.</summary>
    public static bool ValidPath(string path) => path != null && PathRule.IsMatch(path);

    public string FullPath(string path) => Path.Combine(Dir, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>{"version": hash of everything, "files": {"DesignArt/card-x.png": "hash", ...}}; built once, rebuilt after a change.</summary>
    public string Manifest()
    {
        lock (_gate)
        {
            if (_manifest != null) return _manifest;
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string full in Directory.EnumerateFiles(Dir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(Dir, full).Replace(Path.DirectorySeparatorChar, '/');
                if (!ValidPath(rel)) continue;
                using FileStream f = File.OpenRead(full);
                files[rel] = Convert.ToHexString(SHA256.HashData(f))[..16].ToLowerInvariant();
            }
            string version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(files)))[..16].ToLowerInvariant();
            _manifest = JsonSerializer.Serialize(new { version, files });
            return _manifest;
        }
    }

    public void Changed() { lock (_gate) _manifest = null; }

    /// <summary>Checks the bytes really are the image the name says (PNG or JPEG signature), or JSON for a .json.</summary>
    public static bool LooksLikeImage(string path, byte[] data)
    {
        if (path.EndsWith(".json", StringComparison.Ordinal))
        {
            try { using JsonDocument _ = JsonDocument.Parse(data); return true; }
            catch (JsonException) { return false; }
        }
        if (data.Length < 8) return false;
        if (path.EndsWith(".png", StringComparison.Ordinal)) return data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47;
        return data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;
    }

    public static void Map(WebApplication app)
    {
        app.MapGet("/content/manifest.json", (Content content, HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-cache";
            return Results.Text(content.Manifest(), "application/json");
        });
        app.MapGet("/content/{**path}", (Content content, HttpContext ctx, string path) =>
        {
            if (!ValidPath(path)) return Results.NotFound();
            string full = content.FullPath(path);
            if (!File.Exists(full)) return Results.NotFound();
            // the phone asks with ?h=<hash>: a changed file has a new URL, so a cached one can live forever
            ctx.Response.Headers.CacheControl = ctx.Request.Query.ContainsKey("h") ? "public, max-age=31536000, immutable" : "no-cache";
            return Results.File(full, TypeOf(path), enableRangeProcessing: false);
        });
    }

    private static string TypeOf(string path) =>
        path.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : path.EndsWith(".json", StringComparison.Ordinal) ? "application/json" : "image/jpeg";

    public static void MapAdmin(RouteGroupBuilder g)
    {
        g.MapGet("/content", (Content content) =>
        {
            var list = new List<ContentFile>();
            foreach (string full in Directory.EnumerateFiles(content.Dir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(content.Dir, full).Replace(Path.DirectorySeparatorChar, '/');
                if (!ValidPath(rel)) continue;
                var info = new FileInfo(full);
                list.Add(new ContentFile(rel, info.Length, info.LastWriteTimeUtc));
            }
            using JsonDocument m = JsonDocument.Parse(content.Manifest());
            return Results.Ok(new { version = m.RootElement.GetProperty("version").GetString(), files = list.OrderBy(f => f.path, StringComparer.Ordinal).ToList() });
        });

        g.MapPut("/content/{**path}", async (Content content, HttpRequest req, string path) =>
        {
            if (!ValidPath(path)) return Results.BadRequest(new { error = "path" });
            if (req.ContentLength is > MaxBytes) return Results.BadRequest(new { error = "too_big" });
            using var buffer = new MemoryStream();
            await req.Body.CopyToAsync(buffer);
            byte[] data = buffer.ToArray();
            if (data.Length > MaxBytes) return Results.BadRequest(new { error = "too_big" });
            if (!LooksLikeImage(path, data)) return Results.BadRequest(new { error = "not_an_image" });
            string full = content.FullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            string tmp = full + ".part";
            await File.WriteAllBytesAsync(tmp, data);
            File.Move(tmp, full, true);
            content.Changed();
            return Results.Ok(new { ok = true, path, size = data.Length });
        });

        g.MapDelete("/content/{**path}", (Content content, string path) =>
        {
            if (!ValidPath(path)) return Results.BadRequest(new { error = "path" });
            string full = content.FullPath(path);
            if (!File.Exists(full)) return Results.NotFound();
            File.Delete(full);
            content.Changed();
            return Results.Ok(new { ok = true });
        });
    }
}

public sealed record ContentFile(string path, long size, DateTime modified);
