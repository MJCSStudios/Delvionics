using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Companion.Tray;
using MJCS.Delvionics.Core;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace MJCS.Delvionics.Tests;

/// <summary>Exercise the real tray coordinator with isolated shell, profile, game and HTTP boundaries.</summary>
[Collection(DesktopCollection.Name)]
public sealed class TrayApplicationTests
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    /// <summary>Hide signals and a user close preserve service and pairing; activation remains available.</summary>
    [Fact]
    public void HideAndUserCloseKeepDashboardRunning() => WinFormsTest.Run(async () =>
    {
        using Fixture fixture = new(new TrayApplicationServices { ShowTrayIcon = false, DiscoverProfile = () => null });
        await fixture.Ready();
        Assert.False(fixture.Application.Window.Visible);
        string link = Assert.Single(fixture.Runtime.Links()).PrivateLink;
        Assert.True(SingleInstance.SignalExisting(fixture.InstanceName));
        await WinFormsTest.WaitFor(() => fixture.Application.Window.Visible);
        Assert.True(SingleInstance.SignalHide(fixture.InstanceName));
        await WinFormsTest.WaitFor(() => !fixture.Application.Window.Visible);
        Assert.Equal(ServiceState.Running, fixture.Runtime.Status.Service);
        Assert.Equal(link, Assert.Single(fixture.Runtime.Links()).PrivateLink);
        Assert.True(SingleInstance.SignalExisting(fixture.InstanceName));
        await WinFormsTest.WaitFor(() => fixture.Application.Window.Visible);
        fixture.Application.Window.Close();
        Assert.False(fixture.Application.Window.Visible);
        Assert.Equal(ServiceState.Running, fixture.Runtime.Status.Service);
        string log = File.ReadAllText(Path.Combine(fixture.Directory, "tray-lifecycle.log"));
        Assert.Contains("show source=activation", log);
        Assert.Contains("hide source=command", log);
        Assert.Contains("hide source=window-close", log);
        Assert.Contains("close reason=UserClosing", log);
        fixture.DisposeApplication();
        fixture.Application.Dispose();
        Assert.Equal(ServiceState.Stopped, fixture.Runtime.Status.Service);
    });

    /// <summary>An external WM_CLOSE keeps its task-manager shutdown semantics, with repeatable cleanup.</summary>
    [Fact]
    public void ExternalCloseQuitsAndDisposalIsRepeatable() => WinFormsTest.Run(async () =>
    {
        using Fixture fixture = new(new TrayApplicationServices { ShowTrayIcon = false, DiscoverProfile = () => null });
        await fixture.Ready();
        fixture.Application.ShowWindow();
        TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Application.ThreadExit += (_, _) => exited.TrySetResult();
        SendMessage(fixture.Application.Window.Handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
        await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(ServiceState.Stopped, fixture.Runtime.Status.Service);
        Assert.Contains("close reason=TaskManagerClosing", File.ReadAllText(Path.Combine(fixture.Directory, "tray-lifecycle.log")));
        fixture.DisposeApplication();
        fixture.Application.Dispose();
    });

    /// <summary>A configured passphrase wins without reading the profile; activation and quit use the real instance signals.</summary>
    [Fact]
    public void ConfiguredStartupActivationAndQuit() => WinFormsTest.Run(async () =>
    {
        TrackingGame game = new();
        string? received = null;
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false,
            DiscoverProfile = () => throw new InvalidOperationException("Configured startup must not inspect profiles."),
            CreateGameClient = phrase => { received = phrase; return game; }
        }, "configured");
        await fixture.Ready();
        Assert.Equal("configured", received);
        await WinFormsTest.WaitFor(() => fixture.Runtime.Status.Telemetry == TelemetryState.Connected);
        Assert.True(fixture.Session.Pin.IsActive);
        Assert.False(fixture.Application.Window.Visible);
        Assert.True(SingleInstance.SignalExisting(fixture.InstanceName));
        await WinFormsTest.WaitFor(() => fixture.Application.Window.Visible);
        fixture.Application.Window.WindowState = FormWindowState.Minimized;
        Assert.True(SingleInstance.SignalExisting(fixture.InstanceName));
        await WinFormsTest.WaitFor(() => fixture.Application.Window.WindowState == FormWindowState.Normal);
        TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Application.ThreadExit += (_, _) => exited.TrySetResult();
        Assert.True(SingleInstance.SignalQuit(fixture.InstanceName));
        await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(ServiceState.Stopped, fixture.Runtime.Status.Service);
        Assert.True(game.Disposed);
    });

    /// <summary>Missing or invalid configured values use a discovered profile rather than attempting an invalid game session.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("bad\tvalue")]
    public void ProfileFallbackStartsTheDiscoveredClient(string? configured) => WinFormsTest.Run(async () =>
    {
        string? received = null;
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false,
            DiscoverProfile = () => "from-profile",
            CreateGameClient = phrase => { received = phrase; return new TrackingGame(); }
        }, configured);
        await fixture.Ready();
        Assert.Equal("from-profile", received);
        await WinFormsTest.WaitFor(() => fixture.Runtime.Status.Telemetry == TelemetryState.Connected);
        if (configured is not null)
            Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), control => control.Text.Contains("Ignoring it."));
    });

    /// <summary>Missing credentials still start HTTPS and issue pairing without creating a game connection.</summary>
    [Fact]
    public void NoProfileRunsWithoutTelemetryAndDisposesCleanly() => WinFormsTest.Run(async () =>
    {
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false,
            DiscoverProfile = () => null,
            CreateGameClient = _ => throw new InvalidOperationException("No passphrase was supplied.")
        });
        await fixture.Ready();
        Assert.Equal(TelemetryState.NeedsPassphrase, fixture.Runtime.Status.Telemetry);
        Assert.True(fixture.Session.Pin.IsActive);
        Assert.Single(fixture.Runtime.Links());
        fixture.DisposeApplication();
        Assert.Equal(ServiceState.Stopped, fixture.Runtime.Status.Service);
    });

    /// <summary>Retry reports a missing profile, retries again, then replaces the client while preserving browser pairing.</summary>
    [Fact]
    public void PromptRetriesDiscoveryAndCancelKeepsTheCurrentClient() => WinFormsTest.Run(async () =>
    {
        int discoveries = 0;
        int prompts = 0;
        int clients = 0;
        bool cancel = false;
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false,
            DiscoverProfile = () => Interlocked.Increment(ref discoveries) >= 3 ? "retry-profile" : null,
            CreateGameClient = phrase => { Assert.Equal("retry-profile", phrase); clients++; return new TrackingGame(); },
            ShowPassphrase = (dialog, _) =>
            {
                prompts++;
                if (prompts == 2)
                    Assert.Contains(WinFormsTest.Descendants(dialog), control => control.Text.Contains("Still no usable passphrase"));
                return cancel ? DialogResult.Cancel : DialogResult.Retry;
            }
        });
        await fixture.Ready();
        string token = Assert.Single(fixture.Runtime.Links()).PrivateLink.Split('#')[1];
        await fixture.Application.PromptPassphraseAsync("Synthetic lookup");
        Assert.Equal(2, prompts);
        Assert.Equal(1, clients);
        Assert.Equal(token, Assert.Single(fixture.Runtime.Links()).PrivateLink.Split('#')[1]);
        cancel = true;
        await fixture.Application.PromptPassphraseAsync(null);
        Assert.Equal(1, clients);
        Assert.Equal(ServiceState.Running, fixture.Runtime.Status.Service);
    });

    /// <summary>Saving retries discovery and replaces the client; cancellation leaves discovery and the active client untouched.</summary>
    [Fact]
    public void InstallationSaveRetriesDiscoveryAndCancelKeepsCurrentClient() => WinFormsTest.Run(async () =>
    {
        int discoveries = 0;
        int clients = 0;
        bool cancel = false;
        TrackingGame original = new();
        TrackingGame replacement = new();
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false,
            DiscoverProfile = () => Interlocked.Increment(ref discoveries) == 1 ? "original" : "replacement",
            CreateGameClient = phrase =>
            {
                clients++;
                Assert.Equal(clients == 1 ? "original" : "replacement", phrase);
                return clients == 1 ? original : replacement;
            },
            ShowGameInstallation = (_, _) => cancel ? DialogResult.Cancel : DialogResult.OK
        });
        await fixture.Ready();
        string token = Assert.Single(fixture.Runtime.Links()).PrivateLink.Split('#')[1];
        cancel = true;
        await fixture.Application.ChooseGameInstallationAsync();
        Assert.Equal(1, discoveries);
        Assert.Equal(1, clients);
        Assert.False(original.Disposed);
        cancel = false;
        await fixture.Application.ChooseGameInstallationAsync();
        Assert.Equal(2, discoveries);
        Assert.Equal(2, clients);
        Assert.True(original.Disposed);
        Assert.False(replacement.Disposed);
        Assert.Equal(token, Assert.Single(fixture.Runtime.Links()).PrivateLink.Split('#')[1]);
        cancel = true;
        await fixture.Application.ChooseGameInstallationAsync();
        Assert.Equal(2, discoveries);
        Assert.Equal(2, clients);
        Assert.False(replacement.Disposed);
        Assert.Equal(ServiceState.Running, fixture.Runtime.Status.Service);
    });

    /// <summary>Late startup discovery cannot replace a client connected using the saved installation.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("old-profile")]
    public void InstallationConnectionSurvivesLateStartupDiscovery(string? startupProfile) => WinFormsTest.Run(async () =>
    {
        int discoveries = 0;
        int clients = 0;
        using ManualResetEventSlim releaseStartup = new(false);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource returned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TrackingGame selected = new();
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false,
            DiscoverProfile = () =>
            {
                if (Interlocked.Increment(ref discoveries) != 1) return "selected-profile";
                started.TrySetResult();
                try
                {
                    if (!releaseStartup.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Startup lookup was not released.");
                    return startupProfile;
                }
                finally { returned.TrySetResult(); }
            },
            CreateGameClient = phrase =>
            {
                Assert.Equal("selected-profile", phrase);
                clients++;
                return selected;
            },
            ShowGameInstallation = (_, _) => DialogResult.OK
        });
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await fixture.Application.ChooseGameInstallationAsync();
            await fixture.Ready();
            releaseStartup.Set();
            await returned.Task.WaitAsync(TimeSpan.FromSeconds(10));
            // Let the queued startup continuation run before inspecting the active client.
            await Task.Delay(100);
            Assert.Equal(2, discoveries);
            Assert.Equal(1, clients);
            Assert.False(selected.Disposed);
            Assert.Equal(ServiceState.Running, fixture.Runtime.Status.Service);
            await WinFormsTest.WaitFor(() => fixture.Runtime.Status.Telemetry == TelemetryState.Connected);
        }
        finally { releaseStartup.Set(); }
    });

    /// <summary>Manual input is consumed once, and a reentrant request cannot open a second prompt.</summary>
    [Fact]
    public void ManualPromptClearsInputAndPreventsReentrancy() => WinFormsTest.Run(async () =>
    {
        Fixture? current = null;
        PassphraseForm? captured = null;
        int prompts = 0;
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false,
            DiscoverProfile = () => null,
            CreateGameClient = phrase => { Assert.Equal("manual", phrase); return new TrackingGame(); },
            ShowPassphrase = (dialog, _) =>
            {
                captured = dialog;
                prompts++;
                Assert.True(current!.Application.PromptPassphraseAsync(null).IsCompletedSuccessfully);
                Assert.Single(WinFormsTest.Descendants(dialog).OfType<TextBox>()).Text = "  manual  ";
                return DialogResult.OK;
            }
        });
        current = fixture;
        await fixture.Ready();
        await fixture.Application.PromptPassphraseAsync(null);
        Assert.Equal(1, prompts);
        Assert.NotNull(captured);
        Assert.True(captured.IsDisposed);
        await WinFormsTest.WaitFor(() => fixture.Runtime.Status.Telemetry == TelemetryState.Connected);
    });

    /// <summary>An unavailable adapter leaves the listener unchanged; selecting loopback persists without invalidating pairing.</summary>
    [Fact]
    public void NetworkSelectionRejectsMissingAdapterAndPersistsLoopback() => WinFormsTest.Run(async () =>
    {
        using Fixture fixture = new(new TrayApplicationServices { ShowTrayIcon = false, DiscoverProfile = () => null });
        await fixture.Ready();
        string token = Assert.Single(fixture.Runtime.Links()).PrivateLink.Split('#')[1];
        await fixture.Application.ApplyNetworkAsync("missing-adapter-" + Guid.NewGuid().ToString("N"));
        Assert.False(File.Exists(Path.Combine(fixture.Directory, "lan.json")));
        Assert.Equal(token, Assert.Single(fixture.Runtime.Links()).PrivateLink.Split('#')[1]);
        await fixture.Application.ApplyNetworkAsync(string.Empty);
        Assert.Equal(string.Empty, LanSettings.Configured(fixture.Directory));
        Assert.Equal(token, Assert.Single(fixture.Runtime.Links()).PrivateLink.Split('#')[1]);
    });

    /// <summary>Checks require opt-in or manual action and concurrent requests share the existing in-flight check.</summary>
    [Fact]
    public void UpdatesDoNotRunAutomaticallyOrDuplicateRequests() => WinFormsTest.Run(async () =>
    {
        TaskCompletionSource<HttpResponseMessage> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestHandler handler = new((_, token) => response.Task.WaitAsync(token));
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null, UpdatesHandler = handler
        });
        await fixture.Ready();
        await fixture.Application.CheckUpdatesAsync(false);
        Assert.Equal(0, handler.Calls);
        Task check = fixture.Application.CheckUpdatesAsync(true);
        Assert.Equal(1, handler.Calls);
        await fixture.Application.CheckUpdatesAsync(true);
        Assert.Equal(1, handler.Calls);
        response.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v999.0.0\"}")
        });
        await check;
        Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), control => control.Text.Contains("999.0.0"));
    });

    /// <summary>Quitting cancels outstanding update HTTP and rejects further client ownership without restarting the server.</summary>
    [Fact]
    public void QuitCancelsUpdatesAndDisposesLateClients() => WinFormsTest.Run(async () =>
    {
        bool cancelled = false;
        TestHandler handler = new(async (_, token) =>
        {
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { cancelled = true; throw; }
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null, UpdatesHandler = handler
        });
        await fixture.Ready();
        Task check = fixture.Application.CheckUpdatesAsync(true);
        TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Application.ThreadExit += (_, _) => exited.TrySetResult();
        Assert.True(SingleInstance.SignalQuit(fixture.InstanceName));
        await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await check;
        Assert.True(cancelled);
        TrackingGame late = new();
        await fixture.Application.StartAsync(late);
        Assert.True(late.Disposed);
        await fixture.Application.PromptPassphraseAsync(null);
        await fixture.Application.ApplyNetworkAsync(string.Empty);
        await fixture.Application.CheckUpdatesAsync(true);
        Assert.Equal(ServiceState.Stopped, fixture.Runtime.Status.Service);
        Assert.Equal(1, handler.Calls);
    });

    /// <summary>A failed bind is reported without issuing a pairing code or retaining the attempted game client.</summary>
    [Fact]
    public void BusyPortReportsStartupFailure() => WinFormsTest.Run(async () =>
    {
        using TcpListener busy = new(IPAddress.Loopback, 0);
        busy.Start();
        TrackingGame game = new();
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null, CreateGameClient = _ => game
        }, "configured", ((IPEndPoint)busy.LocalEndpoint).Port);
        await WinFormsTest.WaitFor(() => fixture.Runtime.Status.Service == ServiceState.Failed);
        Assert.True(game.Disposed);
        Assert.False(fixture.Session.Pin.IsActive);
        Assert.Contains("port", fixture.Runtime.Status.Error);
        await WinFormsTest.WaitFor(() => WinFormsTest.Descendants(fixture.Application.Window)
            .Any(control => control.Text == fixture.Runtime.Status.Error));
    });

    /// <summary>Startup preferences reflect the actual registration and report denied writes without changing Windows.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void StartupRegistrationReflectsTheCurrentCopy(bool enabled, bool sameCopy) => WinFormsTest.Run(async () =>
    {
        bool registered = enabled;
        int enables = 0;
        int disables = 0;
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null,
            Executable = @"C:\Delvionics\MJCS.Delvionics.Companion.exe",
            StartupEnabled = () => registered,
            StartupPointsTo = _ => sameCopy,
            EnableStartup = _ => { enables++; registered = true; },
            DisableStartup = () => { disables++; registered = false; }
        });
        await fixture.Ready();
        Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), c => c.Text.Contains(
            !enabled ? "Off. Nothing" : sameCopy ? "Starts hidden" : "another folder"));
        fixture.Application.SetStartup(true);
        fixture.Application.SetStartup(false);
        Assert.Equal(1, enables);
        Assert.Equal(1, disables);
        Assert.False(registered);
    });

    /// <summary>Unreadable startup settings default to off; write errors show an actionable warning.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StartupErrorsAreReported(bool argumentError) => WinFormsTest.Run(async () =>
    {
        string? warning = null;
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null,
            StartupEnabled = () => throw new UnauthorizedAccessException(),
            EnableStartup = _ => throw (argumentError ? new ArgumentException("published executable required") : new IOException()),
            ShowStartupError = (_, message) => warning = message
        });
        await fixture.Ready();
        fixture.Application.SetStartup(true);
        Assert.Contains(argumentError ? "published executable required" : "account permissions", warning);
    });

    /// <summary>Elevation results are determined by the subsequent rule read, including cancelled and ineffective helpers.</summary>
    [Theory]
    [InlineData(FirewallState.Allowed, false, "now allows")]
    [InlineData(FirewallState.PublicNetwork, false, "now allows")]
    [InlineData(FirewallState.Blocked, false, "did not accept")]
    [InlineData(FirewallState.Blocked, true, "Permission was not given")]
    public void FirewallElevationReportsObservedRules(FirewallState state, bool cancelled, string expected) => WinFormsTest.Run(async () =>
    {
        int launches = 0;
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null,
            Executable = @"C:\Delvionics\MJCS.Delvionics.Companion.exe",
            ReadFirewall = (_, _) => state,
            AllowFirewall = _ => { launches++; return cancelled ? Task.FromException(new System.ComponentModel.Win32Exception()) : Task.CompletedTask; }
        });
        await fixture.Ready();
        await fixture.Application.AllowFirewallAsync();
        Assert.Equal(1, launches);
        Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), c => c.Text.Contains(expected));
    });

    /// <summary>Unsupported hosts never request elevation, and quitting during elevation cannot update a closed window.</summary>
    [Fact]
    public void FirewallGuardsAndShutdownAreSafe() => WinFormsTest.Run(async () =>
    {
        TaskCompletionSource helper = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using Fixture unsupported = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null, Executable = null,
            AllowFirewall = _ => throw new InvalidOperationException("Unsupported executable")
        });
        await unsupported.Ready();
        await unsupported.Application.AllowFirewallAsync();
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null,
            Executable = @"C:\Delvionics\MJCS.Delvionics.Companion.exe",
            ReadFirewall = (_, _) => FirewallState.Allowed, AllowFirewall = _ => helper.Task
        });
        await fixture.Ready();
        Task pending = fixture.Application.AllowFirewallAsync();
        fixture.Application.Quit();
        fixture.Application.Quit();
        helper.SetResult();
        await pending;
        await fixture.Application.AllowFirewallAsync();
        fixture.Application.Tick();
        fixture.Application.ShowWindow();
    });

    /// <summary>Certificate renewal refreshes the view on success and leaves the live identity intact on disk failure.</summary>
    [Fact]
    public void CertificateRenewalReportsFailureWithoutStoppingTheDashboard() => WinFormsTest.Run(async () =>
    {
        bool fail = false;
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null,
            RenewCertificate = _ => fail ? throw new IOException("locked identity") : true
        });
        await fixture.Ready();
        string fingerprint = fixture.Session.Certificate.Thumbprint;
        Assert.True(fixture.Application.RenewCertificate());
        fail = true;
        Assert.False(fixture.Application.RenewCertificate());
        Assert.Equal(fingerprint, fixture.Session.Certificate.Thumbprint);
        Assert.Equal(ServiceState.Running, fixture.Runtime.Status.Service);
        Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), c => c.Text.Contains("Could not renew"));
    });

    /// <summary>Failed rebinding and failed preference persistence produce different messages and preserve pairing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NetworkFailuresRemainActionable(bool saveFailure) => WinFormsTest.Run(async () =>
    {
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null,
            Rebind = (_, _) => Task.FromResult<string?>(saveFailure ? null : "Synthetic bind failure")
        });
        await fixture.Ready();
        if (saveFailure) System.IO.Directory.CreateDirectory(Path.Combine(fixture.Directory, "lan.json"));
        await fixture.Application.ApplyNetworkAsync(string.Empty);
        Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), c => c.Text.Contains(
            saveFailure ? "could not be saved" : "Synthetic bind failure"));
        Assert.Equal(ServiceState.Running, fixture.Runtime.Status.Service);
    });

    /// <summary>Automatic updates notify once, open only the validated release URL, and handle unavailable browsers.</summary>
    [Fact]
    public void AutomaticUpdatesAndBrowserErrorsAreVisible() => WinFormsTest.Run(async () =>
    {
        Uri? opened = null;
        bool browserFails = false;
        TestHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v999.0.0\"}")
        }));
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null, UpdatesHandler = handler,
            OpenBrowser = uri => { if (browserFails) throw new InvalidOperationException(); opened = uri; }
        });
        await fixture.Ready();
        fixture.Application.OpenRelease();
        Assert.Null(opened);
        fixture.Application.SetAutomaticUpdates(true);
        await WinFormsTest.WaitFor(() => WinFormsTest.Descendants(fixture.Application.Window).Any(c => c.Text.Contains("999.0.0")));
        fixture.Application.OpenRelease();
        Assert.Equal("https://github.com/MJCSStudios/Delvionics/releases/tag/v999.0.0", opened!.AbsoluteUri);
        browserFails = true;
        fixture.Application.OpenRelease();
        Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), c => c.Text.Contains("Could not open the browser"));
        fixture.Application.SetAutomaticUpdates(false);
        Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), c => c.Text == "Automatic checks are off.");
        System.IO.Directory.CreateDirectory(Path.Combine(fixture.Directory, "updates.json.tmp"));
        fixture.Application.SetAutomaticUpdates(true);
        Assert.Contains(WinFormsTest.Descendants(fixture.Application.Window), c => c.Text.Contains("Could not save the update preference"));
    });

    /// <summary>The real shell menu dispatches pairing, update and quit actions; minimizing keeps the dashboard running.</summary>
    [Fact]
    public void ShellMenuDispatchesActions() => WinFormsTest.Run(async () =>
    {
        TestHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        using Fixture fixture = new(new TrayApplicationServices
        {
            ShowTrayIcon = false, DiscoverProfile = () => null, UpdatesHandler = handler
        }, hidden: false, warning: "Synthetic startup warning");
        await fixture.Ready();
        Assert.True(fixture.Application.Window.Visible);
        fixture.Application.Menu.Items[0].PerformClick();
        fixture.Application.Menu.Items[1].PerformClick();
        Assert.True(fixture.Session.Pin.IsActive);
        fixture.Application.Menu.Items[2].PerformClick();
        await WinFormsTest.WaitFor(() => handler.Calls == 1);
        fixture.Application.ShowTrayHint();
        fixture.Application.ShowTrayHint();
        for (int tick = 0; tick < 5; tick++) fixture.Application.Tick();
        Assert.Equal(ServiceState.Running, fixture.Runtime.Status.Service);
        fixture.Application.Menu.Items[4].PerformClick();
        await WinFormsTest.WaitFor(() => fixture.Runtime.Status.Service == ServiceState.Stopped);
    });

    /// <summary>Real NotifyIcon callbacks open the window, offer rejected credentials and route update notifications.</summary>
    [Fact]
    public void TrayNotificationsDispatchTheAppropriateAction() => WinFormsTest.Run(async () =>
    {
        int prompts = 0;
        bool autoInstall = WindowsFormsSynchronizationContext.AutoInstall;
        WindowsFormsSynchronizationContext.AutoInstall = false;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            using Fixture fixture = new(new TrayApplicationServices
            {
                ShowTrayIcon = false, DiscoverProfile = () => null,
                CreateGameClient = _ => new TrackingGame { Reject = true },
                ShowPassphrase = (dialog, owner) =>
                {
                    Assert.NotNull(owner);
                    prompts++;
                    return DialogResult.Cancel;
                },
                UpdatesHandler = new TestHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v999.0.0\"}")
                }))
            }, "rejected");
            Assert.IsType<WindowsFormsSynchronizationContext>(SynchronizationContext.Current);
            await fixture.Ready();
            await WinFormsTest.WaitFor(() => fixture.Runtime.Status.Telemetry == TelemetryState.Rejected);
            fixture.Application.Tick();
            NotifyIcon icon = fixture.Application.Icon;
            System.Reflection.MethodInfo click = typeof(NotifyIcon).GetMethod("OnMouseClick",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            click.Invoke(icon, [new MouseEventArgs(MouseButtons.Right, 1, 0, 0, 0)]);
            Assert.False(fixture.Application.Window.Visible);
            click.Invoke(icon, [new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0)]);
            Assert.True(fixture.Application.Window.Visible);
            System.Reflection.MethodInfo balloon = typeof(NotifyIcon).GetMethod("OnBalloonTipClicked",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            balloon.Invoke(icon, null);
            Assert.Equal(1, prompts);
            fixture.Application.SetAutomaticUpdates(true);
            await WinFormsTest.WaitFor(() => WinFormsTest.Descendants(fixture.Application.Window).Any(c => c.Text.Contains("999.0.0")));
            balloon.Invoke(icon, null);
            balloon.Invoke(icon, null);
            Assert.Equal(1, prompts);
        }
        finally { WindowsFormsSynchronizationContext.AutoInstall = autoInstall; }
    });

    private sealed class Fixture : IDisposable
    {
        private readonly DirectoryInfo directory = System.IO.Directory.CreateTempSubdirectory("delvionics-tray-tests-");
        private readonly SingleInstance instance;
        private bool disposed;
        internal string Directory => directory.FullName;
        internal string InstanceName { get; } = @"Local\Delvionics.Tests." + Guid.NewGuid().ToString("N");
        internal PairingSession Session { get; } = new([IPAddress.Loopback]);
        internal CompanionRuntime Runtime { get; }
        internal TrayApplication Application { get; }

        internal Fixture(TrayApplicationServices services, string? configured = null, int port = 0, bool hidden = true, string? warning = null)
        {
            instance = SingleInstance.TryAcquire(InstanceName)!;
            Assert.NotNull(instance);
            Runtime = new CompanionRuntime(Session, new DeviceStore(), [IPAddress.Loopback], port);
            Application = new TrayApplication(Runtime, instance, hidden, configured, warning, Directory, string.Empty, services);
            Application.Window.Opacity = 0;
            Application.Window.ShowInTaskbar = false;
        }

        internal Task Ready() => WinFormsTest.WaitFor(() => Runtime.Status.Service == ServiceState.Running && Session.Pin.IsActive);
        internal void DisposeApplication()
        {
            if (disposed) return;
            disposed = true;
            Application.Dispose();
        }

        public void Dispose()
        {
            DisposeApplication();
            instance.Dispose();
            Session.Dispose();
            directory.Delete(true);
        }
    }

    private sealed class TrackingGame : IGameClient
    {
        internal bool Disposed { get; private set; }
        internal bool Reject { get; init; }
        public async IAsyncEnumerable<DeckState> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (Reject) throw new Grpc.Core.RpcException(new Grpc.Core.Status(Grpc.Core.StatusCode.Unauthenticated, "Synthetic refusal"));
            yield return new DeckState { Connected = true, Ship = "Synthetic ship" };
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        public Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken) =>
            Task.FromResult(new ActionResult(true, "Synthetic action"));
        public void Dispose() => Disposed = true;
    }

    private sealed class TestHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        internal int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return send(request, cancellationToken);
        }
    }
}
