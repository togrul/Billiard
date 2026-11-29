namespace Kiy.Server.Cluster;

/// <summary>
/// Admin actions for a player whose socket is on this server, sent by the server that took the admin request
/// (<see cref="Lobby.PushElsewhere"/>): reload and send the profile, or tell why and close the socket.
/// </summary>
public static class ClusterPushes
{
    public static void Wire(IServiceProvider services)
    {
        Lobby lobby = services.GetRequiredService<Lobby>();
        lobby.PlayerPushed += (id, what, code) => _ = Apply(services, id, what, code);
    }

    private static async Task Apply(IServiceProvider services, string id, string what, string code)
    {
        Lobby lobby = services.GetRequiredService<Lobby>();
        Accounts accounts = services.GetRequiredService<Accounts>();
        try
        {
            switch (what)
            {
                case "profile":
                {
                    await accounts.Reload(id);   // the name, loadout or balance changed in the database
                    Session s = lobby.SessionOf(id);
                    if (s != null) await services.GetRequiredService<Shop>().SendProfile(s);
                    break;
                }
                case "ban":
                case "kick":
                {
                    if (what == "ban") accounts.SetBanned(id, true);
                    Session s = lobby.SessionOf(id);
                    if (s == null) break;
                    s.Error(code ?? "kicked");
                    await Task.Delay(300);   // the phone reads why before the socket closes
                    s.Kick();
                    break;
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            services.GetRequiredService<ILogger<Lobby>>().LogError(e, "admin push {What} for {Player} failed", what, id);
        }
    }
}
