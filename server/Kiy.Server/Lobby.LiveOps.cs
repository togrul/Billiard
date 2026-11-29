namespace Kiy.Server;

public sealed partial class Lobby
{
    /// <summary>Tells the phone which LiveOps events are open for this player now (after login and when the country changes).</summary>
    public void SendEvents(Session s) => s.Send(LiveOps.OpenMsg(_econ, _o, s.Player, Now));
}
