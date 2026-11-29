using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

namespace Kiy.Server;

/// <summary>
/// How much one address and one connection may ask of the server (config section "Limits"). Production values
/// are the defaults; they are far above what a person playing does, so only scripts and floods hit them.
/// </summary>
public sealed class LimitOptions
{
    public bool Enabled { get; set; } = true;
    /// <summary>Behind Caddy the client address is in X-Forwarded-For (the server port is not published, see infra/).</summary>
    public bool TrustProxy { get; set; }
    public int ConnectsPerMinute { get; set; } = 30;        // new WebSockets (logins) per address
    public int AdminPerMinute { get; set; } = 600;          // /admin/* calls per address
    public int StorePerMinute { get; set; } = 120;          // store notifications per address
    public double MessagesPerSecond { get; set; } = 20;     // messages on one connection, sustained ...
    public int MessageBurst { get; set; } = 60;             // ... and in a burst (a reconnect resends a little)
    public double HeavyPerMinute { get; set; } = 30;        // messages that write to the database (purchases, renames, clubs ...)
    public int HeavyBurst { get; set; } = 10;
    public int DropsBeforeKick { get; set; } = 200;         // a connection that keeps flooding after being told is closed
}

/// <summary>A token bucket on the server's clock (tests move it by hand).</summary>
public sealed class TokenBucket
{
    private readonly TimeProvider _time;
    private readonly double _perSecond, _capacity;
    private double _tokens;
    private DateTimeOffset _at;

    public TokenBucket(TimeProvider time, double perSecond, double capacity)
    {
        _time = time; _perSecond = perSecond; _capacity = capacity; _tokens = capacity;
        _at = time.GetUtcNow();
    }

    public bool Take()
    {
        DateTimeOffset now = _time.GetUtcNow();
        double seconds = Math.Max(0, (now - _at).TotalSeconds);
        _tokens = Math.Min(_capacity, _tokens + seconds * _perSecond);
        _at = now;
        if (_tokens < 1) return false;
        _tokens -= 1;
        return true;
    }
}

/// <summary>Per-connection message limits: every message, and separately the ones that write to the database.</summary>
public sealed class MessageGate
{
    /// <summary>Messages that cost a database write or an outside call, limited more tightly than the rest.</summary>
    public static readonly HashSet<string> Heavy = new()
    {
        "buy", "iap", "rename", "delete_account", "quest_claim", "pass_claim", "pass_buy", "tutorial_done",
        "set_place", "club_create", "club_join", "club_leave", "like", "dshot_try", "wshot_try", "tour_claim", "push_token", "equip", "replay",
        "friend_create", "daily_join", "daily_leave", "share", "watch", "referral",
    };

    private readonly LimitOptions _o;
    private readonly TokenBucket _all, _heavy;
    private int _drops;

    public MessageGate(LimitOptions o, TimeProvider time)
    {
        _o = o;
        _all = new TokenBucket(time, o.MessagesPerSecond, o.MessageBurst);
        _heavy = new TokenBucket(time, o.HeavyPerMinute / 60.0, o.HeavyBurst);
    }

    public enum Verdict { Ok, Drop, Kick }

    public Verdict Check(string type)
    {
        if (!_o.Enabled) return Verdict.Ok;
        bool ok = _all.Take() && (!Heavy.Contains(type) || _heavy.Take());
        if (ok) return Verdict.Ok;
        return ++_drops >= _o.DropsBeforeKick ? Verdict.Kick : Verdict.Drop;
    }
}

public static class Limits
{
    public const string Connect = "connect", Admin = "admin", Store = "store";

    public static void AddKiyLimits(this IServiceCollection services, IConfiguration config)
    {
        var o = config.GetSection("Limits").Get<LimitOptions>() ?? new LimitOptions();
        services.AddSingleton(o);
        services.AddRateLimiter(r =>
        {
            r.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            r.AddPolicy(Connect, ctx => PerAddress(ctx, o, o.ConnectsPerMinute));
            r.AddPolicy(Admin, ctx => PerAddress(ctx, o, o.AdminPerMinute));
            r.AddPolicy(Store, ctx => PerAddress(ctx, o, o.StorePerMinute));
        });
    }

    public static void UseKiyLimits(this WebApplication app)
    {
        var o = app.Services.GetRequiredService<LimitOptions>();
        if (o.TrustProxy)
        {
            var fwd = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, ForwardLimit = 1 };
            fwd.KnownNetworks.Clear();   // the only way in is the Caddy container on the compose network
            fwd.KnownProxies.Clear();
            app.UseForwardedHeaders(fwd);
        }
        app.UseRateLimiter();
    }

    private static RateLimitPartition<string> PerAddress(HttpContext ctx, LimitOptions o, int perMinute)
    {
        if (!o.Enabled) return RateLimitPartition.GetNoLimiter("off");
        string key = ctx.Connection.RemoteIpAddress?.ToString() ?? IPAddress.None.ToString();
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, perMinute), Window = TimeSpan.FromMinutes(1), QueueLimit = 0,
        });
    }
}
