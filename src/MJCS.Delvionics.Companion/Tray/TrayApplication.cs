using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Tray.Controls;
using MJCS.Delvionics.Companion.Updates;
using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Security;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>
/// Notification-area host. Owns the tray icon, the status window and the telemetry passphrase flow,
/// and stops the web host cleanly on quit or Windows sign-out.
/// </summary>
internal sealed class TrayApplication : ApplicationContext
{
    private readonly CompanionRuntime runtime;
    private readonly TrayApplicationServices services;
    private readonly SynchronizationContext ui;
    private readonly NotifyIcon icon;
    private readonly ContextMenuStrip menu = new();
    private readonly StatusForm form;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    private readonly string? executable;
    private readonly bool hidden;
    private TelemetryState lastTelemetry = TelemetryState.NeedsPassphrase;
    private readonly string settingsDirectory;
    private string? network;
    private bool prompting;
    private int clientRevision;
    private bool balloonOffersPassphrase;
    private bool balloonOffersUpdate;
    private bool quitting;
    private bool disposed;
    private bool trayHintShown;
    private bool pinIssued;
    private int ticks;
    private readonly HttpClient updatesHttp;
    private readonly CancellationTokenSource updateLifetime = new();
    private readonly ReleaseUpdates updates;
    private Uri? releaseLink;
    private bool checkingUpdates;
    private string updateMessage = "Automatic checks are off. No check has been made.";

    internal TrayApplication(CompanionRuntime runtime, SingleInstance instance, bool hidden, string? configured, string? warning,
        string settingsDirectory, string? network, TrayApplicationServices? services = null)
    {
        this.services = services ?? new TrayApplicationServices();
        executable = this.services.Executable;
        updatesHttp = new HttpClient(this.services.UpdatesHandler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        this.settingsDirectory = settingsDirectory;
        updates = new ReleaseUpdates(updatesHttp, settingsDirectory);
        this.network = network;
        this.runtime = runtime;
        this.hidden = hidden;
        // Install the WinForms context before any await so continuations return to the UI thread.
        if (SynchronizationContext.Current is not WindowsFormsSynchronizationContext)
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        ui = SynchronizationContext.Current!;

        form = new StatusForm(runtime);
        // Create the handle now so a hidden start still receives Windows sign-out notifications.
        _ = form.Handle;
        form.QuitRequested += (_, _) => Quit();
        form.PassphraseRequested += (_, _) => _ = PromptPassphraseAsync(null);
        form.GameInstallationRequested += (_, _) => _ = ChooseGameInstallationAsync();
        form.RetryRequested += (_, _) => _ = InitializeAsync(configured);
        form.StartupToggled += (_, enable) => SetStartup(enable);
        form.HiddenToTray += (_, _) =>
        {
            // StatusForm cancels user closes before raising the standard FormClosing event.
            TrayLifecycleLog.Write(settingsDirectory, "close reason=UserClosing");
            TrayLifecycleLog.Write(settingsDirectory, "hide source=window-close");
            ShowTrayHint();
        };
        form.FormClosing += (_, e) => TrayLifecycleLog.Write(settingsDirectory, $"close reason={e.CloseReason}");
        form.FirewallRequested += (_, _) => _ = AllowFirewallAsync();
        form.NetworkChosen += (_, name) => _ = ApplyNetworkAsync(name);
        form.UpdateCheckRequested += (_, _) => _ = CheckUpdatesAsync(true);
        form.AutomaticUpdatesToggled += (_, enabled) => SetAutomaticUpdates(enabled);
        form.ViewReleaseRequested += (_, _) => OpenRelease();
        form.SetUpdates(updates.Automatic, updates.Automatic ? "Daily update checks are enabled." : updateMessage, false);
        form.SetNetwork(network);
        if (warning is not null)
            form.SetMessage(warning, Theme.Warning);

        DeckMenuRenderer.Style(menu);
        ToolStripMenuItem quit = new("Quit Delvionics", null, (_, _) => Quit());
        ToolStripMenuItem open = new("Open Delvionics", null, (_, _) => ShowWindow("tray-menu")) { Font = new System.Drawing.Font(menu.Font, System.Drawing.FontStyle.Bold) };
        ToolStripMenuItem update = new("Check for updates…", null, (_, _) => { ShowWindow("updates-menu"); form.OpenUpdates(); _ = CheckUpdatesAsync(true); });
        ToolStripMenuItem code = new("New pairing code", null, (_, _) =>
        {
            ShowWindow("pairing-menu");
            if (runtime.Status.Service == ServiceState.Running) form.IssueCode();
        });
        foreach (ToolStripMenuItem item in new[] { open, code, update, quit }) item.Padding = new Padding(6, 5, 6, 5);
        menu.Items.AddRange([open, code, update, new ToolStripSeparator { Margin = new Padding(0, 4, 0, 4) }, quit]);

        icon = new NotifyIcon
        {
            Icon = Theme.AppIcon(SystemInformation.SmallIconSize),
            Text = "MJCS Delvionics: starting",
            ContextMenuStrip = menu,
            Visible = this.services.ShowTrayIcon
        };
        icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowWindow("tray-click");
        };
        icon.BalloonTipClicked += (_, _) =>
        {
            ShowWindow("balloon-click");
            if (balloonOffersUpdate) { form.OpenUpdates(); balloonOffersUpdate = false; }
            if (balloonOffersPassphrase && runtime.Status.Telemetry is TelemetryState.NeedsPassphrase or TelemetryState.Rejected)
                _ = PromptPassphraseAsync(null);
        };

        instance.OnActivation(() => ui.Post(_ => ShowWindow("activation"), null));
        instance.OnHide(() => ui.Post(_ => HideWindow(), null));
        instance.OnQuit(() => ui.Post(_ => Quit(), null));
        timer.Tick += (_, _) => Tick();
        timer.Start();
        SyncStartup();
        ui.Post(_ => _ = InitializeAsync(configured), null);
    }

    /// <summary>The window owned by this application context.</summary>
    internal StatusForm Window => form;

    /// <summary>Owned shell controls; exposed internally for desktop integration verification.</summary>
    internal NotifyIcon Icon => icon;
    internal ContextMenuStrip Menu => menu;

    /// <summary>Display a shell notification only when the notification-area icon is enabled.</summary>
    private void ShowBalloonTip(int timeout, string title, string message, ToolTipIcon kind)
    {
        if (services.ShowTrayIcon) icon.ShowBalloonTip(timeout, title, message, kind);
    }

    /// <summary>Prefer the environment value, then the game profile. Without either, run with telemetry off.</summary>
    private async Task InitializeAsync(string? configured)
    {
        int revision = clientRevision;
        if (!hidden) ShowWindow("startup");
        string? notice = null;
        if (configured is not null)
        {
            if (GameClient.IsValidPassphrase(configured))
            {
                await StartAsync(services.CreateGameClient(configured));
                return;
            }
            notice = "DELVIONICS_PASSPHRASE is not 1–128 printable ASCII characters. Ignoring it.";
        }

        // Profile discovery touches the disk and process list. Keep it off the UI thread.
        string? profile = await Task.Run(services.DiscoverProfile);
        // A user may have connected a different client while startup was reading the old installation.
        if (quitting || revision != clientRevision) return;
        if (profile is not null)
        {
            await StartAsync(services.CreateGameClient(profile), notice);
            return;
        }
        // The window offers the passphrase whenever the operator wants game data. Never block on a dialog here.
        await StartAsync(new NoGameClient(), notice);
        if (hidden && !quitting && runtime.Status.Service == ServiceState.Running)
        {
            balloonOffersPassphrase = true;
            ShowBalloonTip(10000, "MJCS Delvionics", "Running without game telemetry. Click here to enter the passphrase.", ToolTipIcon.Info);
        }
    }

    /// <summary>Save the installation override and immediately retry telemetry discovery.</summary>
    internal async Task ChooseGameInstallationAsync()
    {
        if (prompting || quitting) return;
        prompting = true;
        try
        {
            using GameInstallationForm dialog = new(AppContext.BaseDirectory);
            if (services.ShowGameInstallation(dialog, form) != DialogResult.OK) return;
            string? profile = await Task.Run(services.DiscoverProfile);
            if (quitting) return;
            if (profile is not null)
                await StartAsync(services.CreateGameClient(profile), "Installation saved. Connecting to game telemetry…");
            else
                form.SetMessage("Installation saved. No telemetry passphrase found. Enable telemetry in the game, then use Telemetry passphrase → Read game profile again.", Theme.Warning);
        }
        finally
        {
            prompting = false;
        }
    }

    /// <summary>Show the masked prompt. Retry re-reads the game profile, Cancel changes nothing.</summary>
    internal async Task PromptPassphraseAsync(string? reason)
    {
        if (prompting || quitting) return;
        prompting = true;
        try
        {
            using PassphraseForm dialog = new(reason ?? (runtime.Status.Telemetry == TelemetryState.Rejected
                ? "The game rejected the current telemetry passphrase. It may have been regenerated."
                : null));
            while (true)
            {
                DialogResult result = services.ShowPassphrase(dialog, form.Visible ? form : null);
                if (result == DialogResult.OK)
                {
                    await StartAsync(services.CreateGameClient(dialog.TakePassphrase()));
                    return;
                }
                if (result != DialogResult.Retry) return;
                string? profile = await Task.Run(services.DiscoverProfile);
                if (profile is not null)
                {
                    await StartAsync(services.CreateGameClient(profile));
                    return;
                }
                dialog.ShowError("Still no usable passphrase in the game profile. Enable telemetry in the game, or paste it here.");
            }
        }
        finally
        {
            prompting = false;
        }
    }

    /// <summary>(Re)start the dashboard with a new game client. Pairing links and saved browsers stay valid.</summary>
    internal async Task StartAsync(IGameClient client, string? notice = null)
    {
        if (quitting)
        {
            client.Dispose();
            return;
        }
        clientRevision++;
        form.SetMessage("Starting the dashboard…", Theme.Muted);
        string? failure = await runtime.StartAsync(client);
        if (quitting) return;
        if (failure is not null)
        {
            form.SetMessage(failure, Theme.Danger);
            balloonOffersPassphrase = false;
            if (!form.Visible) ShowBalloonTip(10000, "MJCS Delvionics", failure, ToolTipIcon.Error);
            return;
        }
        form.SetMessage(notice ?? "Before pairing, compare the certificate fingerprint under Settings → HTTPS certificates.",
            notice is null ? Theme.Muted : Theme.Warning);
        form.LoadLinks();
        if (!pinIssued)
        {
            pinIssued = true;
            form.IssueCode();
        }
        Tick();
    }

    /// <summary>Read the firewall rules off the UI thread. Reading needs no administrator rights.</summary>
    private async Task RefreshFirewallAsync()
    {
        FirewallState state = await Task.Run(() => services.ReadFirewall(executable, CompanionHost.Port));
        if (!quitting) form.SetFirewall(state);
    }

    /// <summary>Run this executable once as administrator to add the rule. Windows asks for permission first.</summary>
    internal async Task AllowFirewallAsync()
    {
        if (quitting || !StartupRegistration.CanRegister(executable)) return;
        form.SetFirewall(FirewallState.Checking);
        bool cancelled = false;
        try
        {
            await services.AllowFirewall(executable!);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            cancelled = true;
        }
        // Trust the rules themselves rather than the helper's exit code.
        FirewallState state = await Task.Run(() => services.ReadFirewall(executable, CompanionHost.Port));
        if (quitting) return;
        form.SetFirewall(state);
        if (state is FirewallState.Allowed or FirewallState.PublicNetwork)
            form.SetMessage("Windows Firewall now allows Delvionics on private networks.", Theme.Accent);
        else
            form.SetMessage(cancelled ? "Permission was not given. The firewall was not changed."
                : "Windows did not accept the firewall rule. Security software or a company policy may manage it.", Theme.Warning);
    }

    /// <summary>Move the dashboard to the chosen adapter without a restart, then remember it. Empty means this PC only.</summary>
    internal async Task ApplyNetworkAsync(string name)
    {
        if (quitting) return;
        System.Net.IPAddress[] next = LanSettings.Addresses(name);
        if (name.Length != 0 && next.Length == 1)
        {
            form.SetMessage($"\"{name}\" has no private IPv4 address right now. Nothing was changed.", Theme.Warning);
            form.SetNetwork(network);
            return;
        }
        form.SetNetwork(name, busy: true);
        string? failure = null;
        try
        {
            failure = await services.Rebind(runtime, next);
            if (quitting) return;
            if (failure is null)
            {
                network = name;
                LanSettings.Save(settingsDirectory, name);
                form.SetMessage(name.Length == 0 ? "Only this PC can open the dashboard now."
                    : "Network changed. If Windows Firewall asks, allow private networks. Check the fingerprint again on each phone.", Theme.Accent);
            }
            else
            {
                form.SetMessage(failure, Theme.Danger);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            form.SetMessage("The network was changed, but the choice could not be saved. It lasts until Delvionics quits.", Theme.Warning);
        }
        finally
        {
            if (!quitting)
            {
                form.SetNetwork(network);
                form.LoadLinks(preferLan: failure is null);
                form.RefreshCertificate();
            }
        }
    }

    internal void Tick()
    {
        if (quitting) return;
        CompanionStatus status = runtime.Status;
        string tip = "MJCS Delvionics: " + status.Summary;
        icon.Text = tip.Length > 127 ? tip[..127] : tip;
        if (status.Telemetry == TelemetryState.Rejected && lastTelemetry != TelemetryState.Rejected)
        {
            balloonOffersPassphrase = true;
            ShowBalloonTip(10000, "MJCS Delvionics", "The game rejected the telemetry passphrase. Click to enter the current one.", ToolTipIcon.Warning);
        }
        lastTelemetry = status.Telemetry;
        // Hourly: renew a CA-issued certificate before it expires. New connections pick it up immediately.
        if (ticks % 3600 == 0 && RenewCertificate()) form.LoadLinks();
        if (ticks % 60 == 0 && updates.IsDue(DateTimeOffset.UtcNow)) _ = CheckUpdatesAsync(false);
        if (!form.Visible)
        {
            ticks++;
            return;
        }
        form.RefreshStatus(status);
        // Last-seen times change slowly. Avoid rebuilding the list every second.
        if (++ticks % 5 == 0) form.RefreshDevices();
    }

    internal bool RenewCertificate()
    {
        try
        {
            if (!services.RenewCertificate(runtime.Session)) return false;
            form.RefreshCertificate();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            form.SetMessage("Could not renew the trusted certificate. The current one stays in use.", Theme.Warning);
            return false;
        }
    }

    /// <summary>Check on explicit request or after opt-in; failures never interrupt telemetry.</summary>
    internal async Task CheckUpdatesAsync(bool manual)
    {
        if (quitting || checkingUpdates) return;
        checkingUpdates = true;
        form.SetUpdates(updates.Automatic, "Checking GitHub…", false, true);
        try
        {
            UpdateResult result = await updates.CheckAsync(manual, updateLifetime.Token);
            if (quitting) return;
            releaseLink = result.Release;
            updateMessage = result.Message;
            form.SetUpdates(updates.Automatic, updateMessage, releaseLink is not null);
            if (manual) form.SetMessage(updateMessage, Theme.Muted);
            else if (releaseLink is not null)
            {
                balloonOffersPassphrase = false;
                balloonOffersUpdate = true;
                ShowBalloonTip(8000, "Delvionics update available", result.Message, ToolTipIcon.Info);
            }
        }
        finally { checkingUpdates = false; }
    }

    internal void SetAutomaticUpdates(bool enabled)
    {
        try
        {
            updates.SetAutomatic(enabled);
            updateMessage = enabled ? "Daily update checks are enabled." : "Automatic checks are off.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            updateMessage = "Could not save the update preference.";
        }
        form.SetUpdates(updates.Automatic, updateMessage, releaseLink is not null, checkingUpdates);
        if (enabled && updates.Automatic && !checkingUpdates) _ = CheckUpdatesAsync(false);
    }

    internal void OpenRelease()
    {
        if (releaseLink is null) return;
        try { services.OpenBrowser(releaseLink); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        { form.SetMessage("Could not open the browser. Visit the project's GitHub Releases page.", Theme.Warning); }
    }

    internal void ShowWindow(string source = "user")
    {
        if (quitting) return;
        TrayLifecycleLog.Write(settingsDirectory, $"show source={source}");
        form.Show();
        if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
        form.Activate();
        form.BringToFront();
        _ = RefreshFirewallAsync();
    }

    /// <summary>Hide the window while leaving HTTPS and game connections running.</summary>
    internal void HideWindow()
    {
        if (quitting) return;
        TrayLifecycleLog.Write(settingsDirectory, "hide source=command");
        form.Hide();
        ShowTrayHint();
    }

    internal void ShowTrayHint()
    {
        if (trayHintShown) return;
        trayHintShown = true;
        balloonOffersPassphrase = false;
        ShowBalloonTip(5000, "MJCS Delvionics is still running", "Phones stay connected. Right-click the tray icon to quit.", ToolTipIcon.Info);
    }

    /// <summary>Toggle the per-user Run entry and re-read it so the UI shows the real registry state.</summary>
    internal void SetStartup(bool enable)
    {
        try
        {
            if (enable) services.EnableStartup(executable!);
            else services.DisableStartup();
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException or ArgumentException)
        {
            services.ShowStartupError(form.Visible ? form : null, "Windows did not allow the sign-in setting to change. " +
                (error is ArgumentException ? error.Message : "Check your account permissions."));
        }
        SyncStartup();
    }

    internal void SyncStartup()
    {
        bool enabled;
        try
        {
            enabled = services.StartupEnabled();
        }
        catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException)
        {
            enabled = false;
        }
        bool available = StartupRegistration.CanRegister(executable);
        string note = !available && !enabled
            ? "Available when running the published MJCS.Delvionics.Companion.exe."
            : enabled && available && !services.StartupPointsTo(executable!)
                ? "The current entry starts a copy in another folder. Clear and re-check to use this copy."
                : enabled ? "Starts hidden at sign-in. Clear to remove the entry." : "Off. Nothing is added to Windows startup.";
        form.SetStartup(enabled, available || enabled, note);
    }

    /// <summary>Stop the server and leave the message loop. Saved browsers persist. Temporary links end.</summary>
    internal async void Quit()
    {
        if (quitting) return;
        quitting = true;
        TrayLifecycleLog.Write(settingsDirectory, "quit");
        timer.Stop();
        updateLifetime.Cancel();
        icon.Visible = false;
        form.AllowClose();
        // Post the close so a Windows sign-out that started inside FormClosing is not re-entered.
        ui.Post(_ => form.Close(), null);
        try
        {
            await runtime.DisposeAsync();
        }
        finally
        {
            ExitThread();
        }
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposed) return;
        disposed = true;
        if (disposing)
        {
            TrayLifecycleLog.Write(settingsDirectory, "dispose");
            if (!quitting)
            {
                quitting = true;
                // Fallback when the loop ends without Quit. Run off the UI context to avoid a deadlock.
                Task.Run(async () => await runtime.DisposeAsync()).Wait(TimeSpan.FromSeconds(6));
            }
            updateLifetime.Cancel();
            updateLifetime.Dispose();
            updatesHttp.Dispose();
            timer.Dispose();
            icon.Dispose();
            menu.Dispose();
            form.Dispose();
        }
        base.Dispose(disposing);
    }
}
