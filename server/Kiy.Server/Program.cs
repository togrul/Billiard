using System.Net.WebSockets;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Kiy.Server.Data;
using Kiy.Server.Store;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrEmpty(builder.Configuration["urls"]) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
    builder.WebHost.UseUrls("http://0.0.0.0:8787");

builder.Services.Configure<GameOptions>(builder.Configuration.GetSection("Game"));
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<GameOptions>>().Value);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient();
builder.Services.AddSingleton<Db>();
builder.Services.AddSingleton<Economy>();
builder.Services.AddSingleton<Progression>();
builder.Services.AddSingleton<Progress>();
builder.Services.AddSingleton<Kiy.Server.Cluster.IBackplane>(sp => Kiy.Server.Cluster.Backplane.Create(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ILoggerFactory>()));
builder.Services.AddSingleton<Accounts>();
builder.Services.AddSingleton<Wallet>();
builder.Services.AddSingleton<ResultQueue>();
builder.Services.AddSingleton<Lobby>();
builder.Services.AddSingleton<Shop>();
builder.Services.AddSingleton<Social>();
builder.Services.AddSingleton<DailyShots>();
builder.Services.AddSingleton<WeeklyShots>();
builder.Services.AddSingleton<Tour>();
builder.Services.AddSingleton<Analytics>();
builder.Services.AddSingleton<Crashes>();
builder.Services.AddSingleton<Content>();
builder.Services.AddSingleton<Shares>();
builder.Services.AddSingleton<GhostDuels>();
builder.Services.AddHostedService<GhostSweeper>();
builder.Services.AddSingleton<Community>();
builder.Services.AddSingleton<Integrity>();
builder.Services.AddSingleton<Push>();
builder.Services.AddSingleton<GooglePlayVerifier>();
builder.Services.AddSingleton<AppleVerifier>();
builder.Services.AddSingleton<IStoreVerifier>(sp => sp.GetRequiredService<GooglePlayVerifier>());
builder.Services.AddSingleton<IStoreVerifier>(sp => sp.GetRequiredService<AppleVerifier>());
builder.Services.AddSingleton<IStoreVerifier, FakeStoreVerifier>();
builder.Services.AddVip();   // VIP subscription: service, subscription verifiers, renewal check (Store/VipStore.cs)
builder.Services.AddHostedService<LobbyTicker>();
builder.Services.AddHostedService<ResultWriter>();
builder.Services.AddHostedService<MatchWriter>();
builder.Services.AddHostedService<CupWriter>();
builder.Services.AddHostedService<FriendWriter>();
builder.Services.AddHostedService<GrandPrixPayer>();
builder.Services.AddHostedService<WeeklyShotCloser>();
builder.Services.AddHostedService<ClubWeekCloser>();
builder.Services.AddSingleton<SeasonCloser>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SeasonCloser>());
builder.Services.AddHostedService<GoogleRefundPoller>();
builder.Services.AddKiyLimits(builder.Configuration);

var app = builder.Build();
if (app.Configuration.GetValue("Database:Migrate", true)) await app.Services.GetRequiredService<Db>().Migrate();
app.UseKiyLimits();
Kiy.Server.Cluster.ClusterPushes.Wire(app.Services);
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

app.MapAdmin();
Content.Map(app);
GhostDuels.Map(app);
Community.Map(app);   // /i/<handle>: the https fallback of an invite link
VipStore.Map(app);

// a shared stroke's link: opens the game on the phone (kiy://watch/<id>), or says where to get it
app.MapGet("/r/{id}", async (Shares shares, string id) =>
{
    WatchDto w = await shares.Watch(id, null);
    if (w == null) return Results.NotFound();
    string name = System.Net.WebUtility.HtmlEncode(w.name), safe = System.Net.WebUtility.HtmlEncode(w.id);
    string html = $$"""
        <!doctype html><html lang="az"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <title>Kiy · {{name}}</title><meta property="og:title" content="{{name}}: {{w.potted}} top bir zərbədə">
        <style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#0c0b0c;color:#f3ead8;font:16px/1.5 -apple-system,Inter,sans-serif}
        main{max-width:340px;padding:24px;text-align:center}h1{font:600 28px Georgia,serif;margin:0 0 8px}p{color:#b9ad97;margin:0 0 24px}
        a{display:block;padding:14px;border-radius:14px;background:linear-gradient(#fce9b6,#d9a84f);color:#241703;font-weight:700;text-decoration:none}</style></head>
        <body><main><h1>{{name}}</h1><p>Bir zərbədə {{w.potted}} top. Kiy-də bax.</p><a href="kiy://watch/{{safe}}">Oyunda aç</a></main></body></html>
        """;
    return Results.Content(html, "text/html; charset=utf-8");
}).RequireRateLimiting(Limits.Store);
app.MapGet("/health", (Lobby lobby) => Results.Ok(new { ok = true, online = lobby.OnlineCount, rooms = lobby.RoomCount }));

// App Store Server Notifications v2: refunds and revocations take the gold back.
app.MapPost("/store/apple/notifications", async (HttpContext ctx, AppleVerifier apple, Wallet wallet, Vip vip, ILogger<AppleVerifier> log) =>
{
    using JsonDocument body = await JsonDocument.ParseAsync(ctx.Request.Body);
    if (!body.RootElement.TryGetProperty("signedPayload", out JsonElement signed)) return Results.BadRequest();
    JsonElement? n = apple.VerifyJws(signed.GetString(), out string error);
    if (n == null) { log.LogWarning("apple notification rejected: {Error}", error); return Results.BadRequest(); }
    string type = n.Value.GetProperty("notificationType").GetString();
    if (type is "REFUND" or "REVOKE"
        && n.Value.TryGetProperty("data", out JsonElement data) && data.TryGetProperty("signedTransactionInfo", out JsonElement info))
    {
        JsonElement? tx = apple.VerifyJws(info.GetString(), out error);
        if (tx == null) return Results.BadRequest();
        string player = await wallet.Refund("apple", tx.Value.GetProperty("transactionId").GetString());
        log.LogInformation("apple {Type}: taken back from {Player}", type, player ?? "(unknown)");
    }
    await VipStore.AppleNotification(apple, vip, n.Value, log);   // VIP renewals, cancellations, grace, expiry, refunds
    return Results.Ok();
}).RequireRateLimiting(Limits.Store);

// One WebSocket per device. The first message must be login (id + secret the device made up).
app.Map("/ws", async (HttpContext ctx, Accounts accounts, Lobby lobby, Shop shop, Social social, DailyShots dailyShots, WeeklyShots weeklyShots, Tour tour, Analytics analytics, Crashes crashes, Shares shares, GhostDuels ghosts, Community community, Push push, Progress progress, GameOptions options, LimitOptions limits, TimeProvider time, ILogger<Program> log) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
    using WebSocket ws = await ctx.WebSockets.AcceptWebSocketAsync();
    CancellationToken ct = ctx.RequestAborted;

    Player player = null;
    try
    {
        using var loginWait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        loginWait.CancelAfter(TimeSpan.FromSeconds(10));
        string first = await Session.ReceiveAsync(ws, loginWait.Token);
        Msg login = first == null ? null : Wire.Read(first);
        if (login?.t == "login") player = await accounts.Login(login.id, login.secret, login.name, ct);
        if (player != null) player.DeviceCountry = LiveOps.CleanCountry(login.country);
    }
    catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    if (player is { Banned: true })
    {
        try
        {
            await ws.SendAsync(System.Text.Encoding.UTF8.GetBytes(Wire.Write(new Msg { t = "error", error = "banned" })), WebSocketMessageType.Text, true, CancellationToken.None);
            await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, "banned", CancellationToken.None);
        }
        catch (WebSocketException) { }
        return;
    }
    if (player == null)
    {
        try { await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, "login", CancellationToken.None); } catch (WebSocketException) { }
        return;
    }

    var session = new Session(ws, player);
    var gate = new MessageGate(limits, time);
    Task writer = session.WriteLoopAsync(ct);
    lobby.Connect(session);
    await analytics.Track(player.Id, "session_start", "", ct);
    try
    {
        await shop.SendProfile(session, ct);
        // the day's first connection pays the login bonus; the phone shows the week
        ReportDto login = options.LoginBonus ? await progress.Login(player, ct) : null;
        if (login != null) { await shop.SendProgress(session, login, ct); await shop.SendProfile(session, ct); }
        while (ws.State == WebSocketState.Open)
        {
            string text = await Session.ReceiveAsync(ws, ct);
            if (text == null) break;
            Msg m = Wire.Read(text);
            if (m?.t == null) { session.Error("bad_message"); continue; }
            MessageGate.Verdict verdict = gate.Check(m.t);
            if (verdict == MessageGate.Verdict.Kick)
            {
                log.LogWarning("closing {Player}: message flood", player.Id);
                session.Error("rate_limited");
                break;
            }
            if (verdict == MessageGate.Verdict.Drop) { session.Error("rate_limited"); continue; }
            try
            {
                if (Shop.Messages.Contains(m.t)) await shop.Handle(session, m, ct);
                else if (Social.Messages.Contains(m.t)) await social.Handle(session, m, ct, shop);
                else if (DailyShots.Messages.Contains(m.t)) await dailyShots.Handle(session, m, ct, shop);
                else if (WeeklyShots.Messages.Contains(m.t)) await weeklyShots.Handle(session, m, ct);
                else if (Tour.Messages.Contains(m.t)) await tour.Handle(session, m, ct, shop);
                else if (Analytics.Messages.Contains(m.t)) await analytics.Handle(session, m, ct);
                else if (Crashes.Messages.Contains(m.t)) await crashes.Handle(session, m, ct);
                else if (Shares.Messages.Contains(m.t)) await shares.Handle(session, m, ct);
                else if (GhostDuels.Messages.Contains(m.t)) await ghosts.Handle(session, m, ct, shop);
                else if (Community.Messages.Contains(m.t)) await community.Handle(session, m, ct);
                else if (Push.Messages.Contains(m.t)) await push.Handle(session, m, ct);
                else if (Vip.Messages.Contains(m.t)) await ctx.RequestServices.GetRequiredService<Vip>().Handle(session, m, ct);
                else lobby.Handle(session, m);
            }
            catch (Exception e) when (e is not OperationCanceledException and not WebSocketException)
            {
                // one bad request must not drop the player's connection (or their match)
                log.LogError(e, "message {Type} from {Player} failed", m.t, player.Id);
                session.Error("server");
            }
        }
    }
    catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
    finally
    {
        lobby.Disconnect(session);
        session.CloseOutgoing();
        await writer;
    }
}).RequireRateLimiting(Limits.Connect);

app.Run();

public partial class Program { }
