namespace Kiy.Server;

public sealed partial class Lobby
{
    private ShotClocks _clockRules;

    /// <summary>The shot clock rules (shotclock.json next to economy.json), read on first use and again after a config save (admin panel).</summary>
    private ShotClocks _clocks => _clockRules ??= new ShotClocks(_econ.Dir ?? Economy.FindConfigDir());

    /// <summary>The file changed: the next match reads it again (matches already running keep their clock).</summary>
    private void ReloadClocks() => _clockRules = null;
}
