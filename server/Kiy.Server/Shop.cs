using System.Threading.Channels;
using Kiy.Core;
using Kiy.Server.Store;

namespace Kiy.Server;

/// <summary>Wallet, cosmetics and store messages. They touch the database, so they run outside the lobby lock.</summary>
public sealed class Shop
{
    public static readonly HashSet<string> Messages = new() { "profile", "catalog", "buy", "equip", "iap", "delete_account", "rename", "replay", "progress", "quest_claim", "pass_claim", "pass_buy", "leaderboard", "tutorial_done" };

    private readonly Wallet _wallet;
    private readonly Economy _econ;
    private readonly Accounts _accounts;
    private readonly Lobby _lobby;
    private readonly Dictionary<string, IStoreVerifier> _verifiers;
    private readonly ILogger<Shop> _log;
    private readonly Progress _progress;
    private readonly Social _social;
    private readonly Vip _vip;

    public Shop(Wallet wallet, Economy econ, Accounts accounts, Lobby lobby, Progress progress, Social social, Vip vip, IEnumerable<IStoreVerifier> verifiers, IConfiguration config, ILogger<Shop> log)
    {
        _progress = progress; _social = social; _vip = vip;
        _wallet = wallet; _econ = econ; _accounts = accounts; _lobby = lobby; _log = log;
        bool allowFake = config.GetValue<bool>("Store:AllowFake");
        _verifiers = verifiers.Where(v => v.Store != "fake" || allowFake).ToDictionary(v => v.Store);
    }

    public async Task Handle(Session s, Msg m, CancellationToken ct)
    {
        Player p = s.Player;
        switch (m.t)
        {
            case "profile":
                await SendProfile(s, ct);
                break;
            case "catalog":
                // the phone says which catalog it has (code = its hash): the text goes only when it differs
                string hash = _econ.CatalogHash;
                s.Send(new Msg { t = "catalog", code = hash, data = m.code == hash ? null : _econ.CatalogJson });
                break;
            case "buy":
                Wallet.Outcome bought = await _wallet.Buy(p, m.code, m.key, ct);
                if (bought == Wallet.Outcome.Ok) s.Send(new Msg { t = "purchased", code = m.code });
                else if (bought != Wallet.Outcome.AlreadyDone) s.Error(Code(bought));
                await SendProfile(s, ct);
                break;
            case "equip":
                Wallet.Outcome equipped = await _wallet.Equip(p, m.code, m.slot, ct);
                if (equipped != Wallet.Outcome.Ok) s.Error(Code(equipped));
                await SendProfile(s, ct);
                break;
            case "iap":
                await Purchase(s, m, ct);
                break;
            case "tutorial_done":
            {
                // the tutorial pays once per account (its idempotency key), however often it is played
                int chalk = _econ.Rewards.tutorial;
                if (chalk <= 0) break;
                long? paid = await _wallet.Credit(p.Id, "chalk", chalk, "tutorial", "tutorial:" + p.Id, ct);
                if (paid != null) { s.Send(new Msg { t = "tutorial_reward", reward = chalk }); await SendProfile(s, ct); }
                break;
            }
            case "rename":
                string newName = await _accounts.Rename(p, m.name, ct);
                if (newName == null) s.Error("bad_name");
                await SendProfile(s, ct);
                break;
            case "replay":
                string text = await _accounts.Replay(p, m.code, ct);
                if (text == null) s.Error("no_replay");
                else s.Send(new Msg { t = "replay", code = m.code, data = text });
                break;
            case "progress":
                await SendProgress(s, null, ct);
                break;
            case "quest_claim":
            {
                var (outcome, report) = await _progress.ClaimQuest(p, int.TryParse(m.code, out int qi) ? qi : -1, ct);
                if (outcome != Progress.ClaimOutcome.Ok) s.Error("quest_" + outcome.ToString().ToLowerInvariant());
                await SendProgress(s, report, ct);
                await SendProfile(s, ct);
                break;
            }
            case "pass_claim":
            {
                var (outcome, report) = await _progress.ClaimPass(p, m.code, ct);
                if (outcome != Progress.ClaimOutcome.Ok) s.Error("pass_" + outcome.ToString().ToLowerInvariant());
                await SendProgress(s, report, ct);
                await SendProfile(s, ct);
                break;
            }
            case "pass_buy":
            {
                Progress.ClaimOutcome outcome = await _progress.BuyPass(p, m.code, ct);
                if (outcome == Progress.ClaimOutcome.NotEnough) s.Error("not_enough");
                else if (outcome != Progress.ClaimOutcome.Ok) s.Error("pass_" + outcome.ToString().ToLowerInvariant());
                await SendProgress(s, null, ct);
                await SendProfile(s, ct);
                break;
            }
            case "leaderboard":
            {
                var (board, error) = await _progress.Leaderboard(p, m.code, 50, ct, m.Game);
                if (error != null) s.Error(error);
                else s.Send(new Msg { t = "leaderboard", code = board.scope, game = Games.Name(m.Game), data = System.Text.Json.JsonSerializer.Serialize(board, Progress.Json) });
                break;
            }
            case "delete_account":
                _lobby.Remove(s);
                await _social.LeaveClub(p, ct);   // passes the club on (the rows themselves go with the account)
                await _accounts.Delete(p, ct);
                _log.LogInformation("account {Player} deleted", p.Id);
                s.Send(new Msg { t = "deleted" });
                await Task.Delay(200, ct);
                s.Kick();
                break;
        }
    }

    private async Task Purchase(Session s, Msg m, CancellationToken ct)
    {
        if (_vip.IsProduct(m.product)) { await _vip.Purchase(s, m, ct); return; }   // the VIP subscription (Vip.cs)
        GoldPack pack = _econ.Pack(m.product);
        Bundle bundle = pack == null ? _econ.BundleForProduct(m.product) : null;   // the starter bundle is sold for real money too
        if (pack == null && bundle == null) { s.Error("unknown_product"); return; }
        string product = pack?.product ?? bundle.product;
        if (m.store == null || !_verifiers.TryGetValue(m.store, out IStoreVerifier verifier)) { s.Error("unknown_store"); return; }
        StoreVerification v;
        try { v = await verifier.VerifyAsync(product, m.receipt, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            // the store could not be asked: the client keeps the purchase pending and retries later
            _log.LogWarning(e, "store {Store} unreachable", m.store);
            s.Error("store_unreachable");
            return;
        }
        if (!v.Valid) { s.Error("iap_" + v.Error); return; }
        int first = pack != null && (await _wallet.Profile(s.Player, ct)).FirstBonus > 1 ? _econ.FirstPurchaseMultiplier : 1;   // what this pack gives, to tell the player
        Wallet.Outcome granted = pack != null
            ? await _wallet.GrantPurchase(s.Player, m.store, v.TransactionId, pack, ct)
            : await _wallet.GrantBundlePurchase(s.Player, m.store, v.TransactionId, bundle, ct);
        if (granted == Wallet.Outcome.ReceiptUsed) { s.Error("receipt_used"); return; }
        if (granted == Wallet.Outcome.Once) { s.Error("once"); return; }
        s.Send(new Msg { t = "purchased", product = product, code = bundle?.id, gold = pack != null ? first * pack.gold : bundle.gold, receipt = m.receipt });
        await SendProfile(s, ct);
    }

    /// <summary>The whole progression state, with the report of what just happened (a match, a claim) when there is one.</summary>
    public async Task SendProgress(Session s, ReportDto report, CancellationToken ct = default)
    {
        ProgressDto dto = await _progress.State(s.Player, ct);
        if (dto.gp != null) dto.gp.finalIn = _lobby.GrandPrixFinalIn(s.Player.Id);
        dto.report = report;
        dto.daily = _lobby.Daily(s.Player);
        s.Send(new Msg { t = "progress", data = System.Text.Json.JsonSerializer.Serialize(dto, Progress.Json) });
    }

    public async Task SendProfile(Session s, CancellationToken ct = default)
    {
        Player p = s.Player;
        Profile pr = await _wallet.Profile(p, ct);
        s.Send(new Msg
        {
            t = "profile", id = p.Id, name = p.Name, rating = p.Rating, wins = p.Wins, losses = p.Losses, ratings = p.AllRatings(),
            mastery = p.Mastery.Select(kv => kv.Key + "=" + kv.Value).ToArray(),
            chalk = (int)pr.Chalk, gold = (int)pr.Gold,
            items = pr.Owned.Select(o => o.item).ToArray(), serials = pr.Owned.Select(o => o.serial).ToArray(),
            cue = pr.Cue, table = pr.Table, balls = pr.Balls, loadout = pr.Loadout, country = p.Country, city = p.City,
            reward = pr.FirstBonus, likes = await _social.Likes(p.Id, ct),
        });
    }

    private static string Code(Wallet.Outcome o) => o switch
    {
        Wallet.Outcome.NotEnough => "not_enough",
        Wallet.Outcome.Owned => "owned",
        Wallet.Outcome.SoldOut => "sold_out",
        Wallet.Outcome.NotForSale => "not_for_sale",
        Wallet.Outcome.UnknownItem => "unknown_item",
        Wallet.Outcome.NotOwned => "not_owned",
        Wallet.Outcome.BundleOnly => "bundle_only",
        Wallet.Outcome.PackOnly => "pack_only",
        Wallet.Outcome.NotAvailable => "not_available",
        Wallet.Outcome.IapOnly => "iap_only",
        Wallet.Outcome.Once => "once",
        Wallet.Outcome.BadSlot => "bad_slot",
        Wallet.Outcome.VipOnly => "vip_only",
        _ => "failed",
    };
}

public enum MatchKind { Ranked, Practice, Friend, Cup }

public sealed record MatchResult(Player Player, bool Won, int Reward, string RoomId, MatchKind Kind, MatchStats Stats, string Reason, int Delta, string Opponent = null, GameMode Game = GameMode.EightBall);

/// <summary>A player finished a quick cup (or the daily cup) in this place.</summary>
public sealed record CupResult(Player Player, string CupId, int Place, bool Daily = false, string GrandPrix = null);

/// <summary>A finished match as stored: who played, who won, the replay text and the game ("8ball", "9ball", "pyramid", "snooker").</summary>
public sealed record MatchRecord(string RoomId, MatchKind Kind, string Player0, string Player1, int Winner, string Reason, string Replay, string Game = "8ball");

/// <summary>Results of finished matches, written to the database in the background (the lobby never waits on it).</summary>
public sealed class ResultQueue
{
    public readonly Channel<MatchResult> Channel = System.Threading.Channels.Channel.CreateUnbounded<MatchResult>();
    public readonly Channel<MatchRecord> Matches = System.Threading.Channels.Channel.CreateUnbounded<MatchRecord>();
    public readonly Channel<CupResult> Cups = System.Threading.Channels.Channel.CreateUnbounded<CupResult>();
    /// <summary>Two players who just started a friend-code duel: they become friends.</summary>
    public readonly Channel<(string a, string b)> Friends = System.Threading.Channels.Channel.CreateUnbounded<(string a, string b)>();
}

public sealed class MatchWriter : BackgroundService
{
    private readonly ResultQueue _queue;
    private readonly Accounts _accounts;
    private readonly ILogger<MatchWriter> _log;

    public MatchWriter(ResultQueue queue, Accounts accounts, ILogger<MatchWriter> log) { _queue = queue; _accounts = accounts; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await foreach (MatchRecord r in _queue.Matches.Reader.ReadAllAsync(ct))
        {
            try { await _accounts.SaveMatch(r, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "saving the replay of {Room} failed", r.RoomId); }
        }
    }
}

public sealed class ResultWriter : BackgroundService
{
    private readonly ResultQueue _queue;
    private readonly Accounts _accounts;
    private readonly Wallet _wallet;
    private readonly Economy _econ;
    private readonly Lobby _lobby;
    private readonly IServiceProvider _services;
    private readonly TimeProvider _time;
    private readonly ILogger<ResultWriter> _log;
    private readonly Progress _progress;

    public ResultWriter(ResultQueue queue, Accounts accounts, Wallet wallet, Economy econ, Lobby lobby, Progress progress, IServiceProvider services, TimeProvider time, ILogger<ResultWriter> log)
    {
        _progress = progress;
        _queue = queue; _accounts = accounts; _wallet = wallet; _econ = econ; _lobby = lobby; _services = services; _time = time; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await foreach (MatchResult r in _queue.Channel.Reader.ReadAllAsync(ct))
        {
            try
            {
                await _accounts.SaveResult(r.Player, ct, r.Game);
                // the anti-cheat numbers never hold up the reward
                try { await _services.GetRequiredService<Integrity>().Record(r, ct); }
                catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "integrity record of {Match} failed", r.RoomId); }
                // reward with the streak multiplier, XP and the road, quests, pass, Grand Prix, achievements: one transaction
                ReportDto report = await _progress.ApplyMatch(r, r.Delta, ct);
                Session s = _lobby.SessionOf(r.Player.Id);
                if (s != null)
                {
                    Shop shop = _services.GetRequiredService<Shop>();
                    await shop.SendProgress(s, report, ct);
                    await shop.SendProfile(s, ct);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "saving the result of {Room} failed", r.RoomId); }
        }
    }
}

/// <summary>Pays quick cup places in the background and tells the player what they got.</summary>
public sealed class CupWriter : BackgroundService
{
    private readonly ResultQueue _queue;
    private readonly Progress _progress;
    private readonly Lobby _lobby;
    private readonly IServiceProvider _services;
    private readonly ILogger<CupWriter> _log;

    public CupWriter(ResultQueue queue, Progress progress, Lobby lobby, IServiceProvider services, ILogger<CupWriter> log)
    {
        _queue = queue; _progress = progress; _lobby = lobby; _services = services; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await foreach (CupResult r in _queue.Cups.Reader.ReadAllAsync(ct))
        {
            try
            {
                ReportDto report = r.GrandPrix != null ? await _progress.ApplyGrandPrixFinal(r.Player, r.GrandPrix, r.Place, ct) : await _progress.ApplyCup(r.Player, r.CupId, r.Place, ct, r.Daily);
                if (report == null) continue;   // paid before (a server that took the cup over pays decided places again)
                Session s = _lobby.SessionOf(r.Player.Id);
                if (s == null) continue;
                Shop shop = _services.GetRequiredService<Shop>();
                await shop.SendProgress(s, report, ct);
                await shop.SendProfile(s, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "paying cup {Cup} failed", r.CupId); }
        }
    }
}
