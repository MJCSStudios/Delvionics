using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Diagnostics;
using System.Net;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>External boundaries used by the tray coordinator; defaults retain normal desktop behavior.</summary>
internal sealed class TrayApplicationServices
{
    internal Func<string?> DiscoverProfile { get; init; } = () => GameProfile.Discover(AppContext.BaseDirectory);
    internal Func<string, IGameClient> CreateGameClient { get; init; } = phrase => new GameClient(phrase);
    internal Func<PassphraseForm, IWin32Window?, DialogResult> ShowPassphrase { get; init; } =
        (dialog, owner) => owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
    internal Func<GameInstallationForm, IWin32Window, DialogResult> ShowGameInstallation { get; init; } =
        (dialog, owner) => dialog.ShowDialog(owner);

    /// <summary>Desktop and persistence boundaries remain replaceable without touching the user's Windows settings.</summary>
    internal string? Executable { get; init; } = Environment.ProcessPath;
    internal Func<bool> StartupEnabled { get; init; } = () => new StartupRegistration().IsEnabled();
    internal Func<string, bool> StartupPointsTo { get; init; } = path => new StartupRegistration().PointsTo(path);
    internal Action<string> EnableStartup { get; init; } = path => new StartupRegistration().Enable(path);
    internal Action DisableStartup { get; init; } = () => new StartupRegistration().Disable();
    internal Action<IWin32Window?, string> ShowStartupError { get; init; } = (owner, message) =>
        MessageBox.Show(owner, message, "MJCS Delvionics", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    internal Func<string?, int, FirewallState> ReadFirewall { get; init; } = FirewallAccess.Read;
    internal Func<string, Task> AllowFirewall { get; init; } = async executable =>
    {
        using Process? helper = Process.Start(new ProcessStartInfo(executable, CompanionOptions.FirewallSwitch)
            { UseShellExecute = true, Verb = "runas" });
        if (helper is not null) await helper.WaitForExitAsync();
    };
    internal Action<Uri> OpenBrowser { get; init; } = uri =>
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    internal Func<PairingSession, bool> RenewCertificate { get; init; } = session => session.Renew();
    internal Func<CompanionRuntime, IPAddress[], Task<string?>> Rebind { get; init; } =
        (runtime, addresses) => runtime.RebindAsync(addresses);

    /// <summary>The coordinator owns and disposes this handler when supplied.</summary>
    internal HttpMessageHandler? UpdatesHandler { get; init; }

    /// <summary>Suppress shell notifications for an isolated coordinator without changing its lifecycle.</summary>
    internal bool ShowTrayIcon { get; init; } = true;
}
