using Kiy.Core;

namespace Kiy.Server;

/// <summary>
/// Closes each monthly season once it is over (Progress.CloseSeason): pays the leagues, then the soft reset; players
/// online get their season report and fresh profile, the rest a push. Runs every minute; closing is idempotent.
/// </summary>
public sealed class SeasonCloser : BackgroundService
{
    private readonly Progress _progress;
    private readonly Progression _rules;
    private readonly Accounts _accounts;
    private readonly Lobby _lobby;
    private readonly Push _push;
    private readonly IServiceProvider _services;
    private readonly TimeProvider _time;
    private readonly ILogger<SeasonCloser> _log;

    public SeasonCloser(Progress progress, Progression rules, Accounts accounts, Lobby lobby, Push push, IServiceProvider services, TimeProvider time, ILogger<SeasonCloser> log)
    {
        _progress = progress; _rules = rules; _accounts = accounts; _lobby = lobby; _push = push; _services = services; _time = time; _log = log;
    }

    /// <summary>One pass (also for tests and the admin panel): closes the season before the current one if it is still open.</summary>
    public async Task<int> Run(CancellationToken ct = default)
    {
        int last = _rules.Season(_time.GetUtcNow()).season - 1;
        if (last < 1) return -1;
        List<Progress.SeasonPrize> paid = await _progress.CloseSeason(last, ct);
        if (paid == null) return -1;   // closed before
        _accounts.SoftReset(_rules.SoftReset);   // once, right after the database
        if (paid.Count == 0) return 0;
        _log.LogInformation("season {Season} closed: {Count} players paid", last, paid.Count);
        Shop shop = _services.GetRequiredService<Shop>();
        var offline = new List<string>();
        foreach (Progress.SeasonPrize prize in paid)
        {
            Session s = _lobby.SessionOf(prize.PlayerId);
            if (s == null) { offline.Add(prize.PlayerId); continue; }
            await shop.SendProgress(s, prize.Report, ct);
            await shop.SendProfile(s, ct);
        }
        if (offline.Count > 0) await _push.Send(offline, "Mövsüm " + last + " bitdi", "Liqana görə mükafatın hesabındadır. Yeni mövsüm başladı!", ct);
        return paid.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_services.GetRequiredService<GameOptions>().CloseSeasons) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { await Run(ct); }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "closing the season failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
