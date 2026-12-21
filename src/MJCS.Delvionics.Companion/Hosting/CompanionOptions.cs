using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
namespace MJCS.Delvionics.Companion.Hosting;

/// <summary>Command-line switches for the desktop companion.</summary>
/// <param name="Hidden">Start in the notification area without opening the window, as used at Windows sign-in.</param>
/// <param name="ListenerArgs">Remaining arguments for <see cref="LanSettings.Resolve(string[], string)"/>, such as --bind.</param>
/// <param name="AllowFirewall">Add the Windows Firewall rule, then exit. Started with administrator rights by the window.</param>
/// <param name="Quit">Ask the running copy to quit cleanly, then exit. Used by the publish script.</param>
public sealed record CompanionOptions(bool Hidden, string[] ListenerArgs, bool Quit = false, bool AllowFirewall = false)
{
    /// <summary>Switch written to the Windows sign-in entry.</summary>
    public const string HiddenSwitch = "--hidden";

    /// <summary>Switch that stops a running copy, as if Quit Delvionics were selected.</summary>
    public const string QuitSwitch = "--quit";

    /// <summary>Switch for the elevated helper that adds the firewall rule.</summary>
    public const string FirewallSwitch = "--allow-firewall";

    /// <summary>Separate the tray switches from listener arguments. Listener validation stays in <see cref="PairingSession.Listeners"/>.</summary>
    public static CompanionOptions Parse(string[] args)
    {
	    bool hidden = args.Any(arg => Is(arg, HiddenSwitch));
        bool quit = args.Any(arg => Is(arg, QuitSwitch));
        bool firewall = args.Any(arg => Is(arg, FirewallSwitch));
        string[] rest = [.. args.Where(arg => !Is(arg, HiddenSwitch) && !Is(arg, QuitSwitch) && !Is(arg, FirewallSwitch))];
        return new CompanionOptions(hidden, rest, quit, firewall);
        static bool Is(string arg, string name) => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase);
    }
}