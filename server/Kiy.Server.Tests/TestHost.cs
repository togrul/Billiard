using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using Kiy.Core;
using Kiy.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

/// <summary>One PostgreSQL 16 container for the whole test run (Docker must be running); every host gets its own database.</summary>
public static class TestDatabase
{
    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(async () =>
    {
        var c = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
        await c.StartAsync();
        return c;
    });

    public static async Task<string> Create()
    {
        PostgreSqlContainer c = await Container.Value;
        string name = "t" + Guid.NewGuid().ToString("N")[..12];
        await using (var conn = new NpgsqlConnection(c.GetConnectionString()))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("CREATE DATABASE " + name, conn);
            await cmd.ExecuteNonQueryAsync();
        }
        return new NpgsqlConnectionStringBuilder(c.GetConnectionString()) { Database = name, Pooling = false }.ConnectionString;
    }
}

/// <summary>Clock the tests move by hand.</summary>
public sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private readonly object _gate = new();
    public override DateTimeOffset GetUtcNow() { lock (_gate) return _now; }
    public void Advance(TimeSpan by) { lock (_gate) _now += by; }
}

/// <summary>The real server in memory, with fast timings and a hand-moved clock.</summary>
public sealed class TestHost : IDisposable
{
    public readonly ManualTime Time = new();
    public readonly GameOptions Options = new()
    {
        TurnSeconds = 30, ReconnectSeconds = 30, BotAfterSeconds = 8, BotThinkSeconds = 0,
        TickMs = 15, WaitForRoll = false, LoginBonus = false, CloseSeasons = false,   // the login bonus and the season end have their own tests
    };
    private readonly WebApplicationFactory<Program> _factory;

    public readonly string ConnectionString;

    /// <summary>This host's own content folder (art served at /content), empty at the start.</summary>
    public readonly string ContentDir = Directory.CreateTempSubdirectory("kiy-content-").FullName;

    /// <param name="connectionString">reuse a database (a server restart); null = a fresh one</param>
    /// <param name="configDir">a copy of shared/config the test may change (null = the repo's own, read only)</param>
    /// <param name="limits">rate limit settings ("Limits:*"); by default the tests open many connections, so the limits are raised</param>
    /// <param name="redis">several servers (ADR 0004): "Redis:*" settings (Connection, Prefix, Instance); null = one server in memory</param>
    public TestHost(string connectionString = null, bool allowFake = true, string configDir = null, IDictionary<string, string> limits = null,
        IDictionary<string, string> redis = null)
    {
        ConnectionString = connectionString ?? TestDatabase.Create().GetAwaiter().GetResult();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Kiy", ConnectionString);
            b.UseSetting("Store:AllowFake", allowFake ? "true" : "false");
            b.UseSetting("Admin:Token", AdminToken);
            if (configDir != null) b.UseSetting("Economy:Dir", configDir);
            b.UseSetting("Content:Dir", ContentDir);
            b.UseSetting("Limits:ConnectsPerMinute", "100000");
            b.UseSetting("Limits:MessagesPerSecond", "100000");
            b.UseSetting("Limits:MessageBurst", "100000");
            b.UseSetting("Limits:HeavyPerMinute", "1000000");
            b.UseSetting("Limits:HeavyBurst", "100000");
            if (limits != null) foreach (var kv in limits) b.UseSetting("Limits:" + kv.Key, kv.Value);
            if (redis != null) foreach (var kv in redis) b.UseSetting("Redis:" + kv.Key, kv.Value);
            b.ConfigureServices(s =>
            {
                s.AddSingleton<TimeProvider>(Time);
                s.AddSingleton(Options);
            });
        });
        _ = _factory.Server;   // start it
    }

    public const string AdminToken = "test-admin-token-0123456789";

    public T Get<T>() => _factory.Services.GetRequiredService<T>();

    /// <summary>An HTTP client for the admin API (with the token, or without when <paramref name="token"/> is false).</summary>
    public HttpClient Admin(bool token = true)
    {
        HttpClient http = _factory.CreateClient();
        if (token) http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AdminToken);
        return http;
    }

    public async Task<TestClient> Connect(string id, string name = null, string secret = "s3cret", string country = null)
    {
        WebSocket ws = await _factory.Server.CreateWebSocketClient().ConnectAsync(new Uri(_factory.Server.BaseAddress, "ws"), CancellationToken.None);
        var c = new TestClient(ws);
        await c.Send(new Msg { t = "login", id = id, secret = secret, name = name ?? id, country = country });
        return c;
    }

    /// <summary>Connects and waits until the account is ready (hello and the first profile).</summary>
    public async Task<(TestClient c, Msg profile)> Ready(string id, string name = null)
    {
        TestClient c = await Connect(id, name);
        await c.Expect("hello");
        return (c, await c.Expect("profile"));
    }

    public IServiceProvider Services => _factory.Services;

    public void Dispose() => _factory.Dispose();
}

public sealed class TestClient : IAsyncDisposable
{
    private readonly WebSocket _ws;
    private readonly Channel<Msg> _in = Channel.CreateUnbounded<Msg>();
    private readonly Task _reader;

    public TestClient(WebSocket ws)
    {
        _ws = ws;
        _reader = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    string text = await Session.ReceiveAsync(_ws, CancellationToken.None, 256 * 1024);   // server messages may be large (progress, catalog)
                    if (text == null) break;
                    _in.Writer.TryWrite(Wire.Read(text));
                }
            }
            catch (Exception) { }
            _in.Writer.TryComplete();
        });
    }

    public Task Send(Msg m) => _ws.SendAsync(Encoding.UTF8.GetBytes(Wire.Write(m)), WebSocketMessageType.Text, true, CancellationToken.None);

    /// <summary>Next message of one of the given types; others (live aiming, status) are skipped.</summary>
    public async Task<Msg> Expect(params string[] types)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            Msg m;
            try { m = await _in.Reader.ReadAsync(cts.Token); }
            catch (OperationCanceledException) { throw new TimeoutException("no " + string.Join("/", types)); }
            catch (ChannelClosedException) { throw new InvalidOperationException("socket closed while waiting for " + string.Join("/", types)); }
            if (types.Contains(m.t)) return m;
        }
    }

    /// <summary>True when nothing of these types arrives within the wait.</summary>
    public async Task<bool> Quiet(TimeSpan wait, params string[] types)
    {
        using var cts = new CancellationTokenSource(wait);
        try
        {
            while (true)
            {
                Msg m = await _in.Reader.ReadAsync(cts.Token);
                if (types.Contains(m.t)) return false;
            }
        }
        catch (OperationCanceledException) { return true; }
    }

    public void Abort() => _ws.Abort();

    public async ValueTask DisposeAsync()
    {
        _ws.Abort();
        await _reader;
    }
}
