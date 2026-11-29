namespace Kiy.Server;

public sealed partial class Lobby
{
    private ShotClocks _clockRules;

    /// <summary>The shot clock rules (shotclock.json next to economy.json), read once on first use.</summary>
    private ShotClocks _clocks => _clockRules ??= new ShotClocks(_econ.Dir ?? Economy.FindConfigDir());
}
