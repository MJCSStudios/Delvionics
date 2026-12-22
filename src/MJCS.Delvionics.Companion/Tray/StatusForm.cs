using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Companion.Tray.Controls;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Tray;

/// <summary>
/// Local desktop administration in three sections: overview with pairing, paired devices, and settings.
/// Nothing here is reachable from the network. All positions are 96-DPI units, scaled by <see cref="Arrange"/>.
/// </summary>
internal sealed class StatusForm : Form
{
    private const int DesignWidth = 490, DesignHeight = 776, HeaderHeight = 52, PageTop = 121, FooterHeight = 120;

    private readonly float? textScaleOverride;

    /// <summary>Scale text and its layout together, reserving vertical scrolling on small displays.</summary>
    internal float LayoutScale => Math.Min(DeviceDpi / 96f * (textScaleOverride ?? Theme.TextScale),
        Screen.FromControl(this).WorkingArea.Width / (float)DesignWidth);

    private readonly CompanionRuntime runtime;
    private readonly Func<string, bool> confirm;
    private readonly Func<DeviceInfo, string?> askName;
    private readonly Func<string?> askSavePath;
    private readonly Func<IReadOnlyList<LanAdapter>> findAdapters;

    private readonly Dictionary<Control, Rectangle> layout = [];
    private readonly ToolTip tips = new() { AutoPopDelay = 20000 };
    private readonly ContextMenuStrip addressMenu = new();
    private readonly DesktopCard tabStrip = new() { AccessibleRole = AccessibleRole.PageTabList, AccessibleName = "Sections" };
    private readonly DeckButton[] tabs;
    private readonly DeckPage[] pages;
    private readonly DeckPage overview = new(), devices = new(), settings = new(), firewallPage = new(), certificatePage = new();
    private readonly TextView message = new(size: 15, color: Theme.Muted, align: StringAlignment.Center, wrap: true) { AnnounceChanges = true, AccessibleRole = AccessibleRole.Alert };

    private readonly DesktopCard banner = new();
    private readonly Artwork bannerIcon;
    private readonly TextView bannerText = new(size: 21, strong: true) { AnnounceChanges = true, AccessibleRole = AccessibleRole.Alert };
    private readonly DeckButton passphraseButton = new("Passphrase…", size: 15) { AccessibleName = "Enter telemetry passphrase", Visible = false };
    private string bannerSymbol = "wait";
    private readonly Artwork craft;
    private bool live;
    private bool failed;
    private readonly TextView shipValue = new(size: 21, strong: true);

    private readonly DeckButton addressButton = new("Browser address", style: DeckButtonStyle.Link, size: 15);
    private readonly TextView urlValue = new(size: 20);
    private readonly DeckButton copyButton = new("Copy", "copy");
    private readonly QrView qrButton = new();
    private readonly TextView qrNote = new(size: 15, color: Theme.Muted, align: StringAlignment.Center);
    private readonly TextView pinValue = new(size: 40, strong: true, align: StringAlignment.Center);
    private readonly TextView pinNote = new(size: 15, color: Theme.Muted, align: StringAlignment.Center);
    private readonly DeckButton newCodeButton = new("Generate new code", "refresh");

    private readonly DeckPage deviceList = new() { AccessibleName = "Paired devices" };
    private readonly TextView noDevices = new("No paired devices yet. Scan the QR code or enter the pairing code on your phone.", 15, color: Theme.Muted,
        align: StringAlignment.Center, wrap: true);
    private readonly DeckButton revokeAllButton = new("Revoke all devices", "trash", size: 16);
    private readonly List<(DeviceInfo Device, TextView Seen, Artwork Dot)> deviceRows = [];

    private readonly DeckToggle startupBox = new("Start with Windows");
    private readonly DeckToggle automaticUpdates = new("Check daily for updates");
    private readonly DeckButton checkUpdates = new("Check for updates");
    private readonly DeckButton viewRelease = new("View release") { Enabled = false };
    private readonly TextView updateNote = new("Automatic checks are off. No check has been made.", 15, color: Theme.Muted, wrap: true);
    private bool syncingUpdates;
    private readonly TextView startupNote = new(size: 15, color: Theme.Muted, wrap: true);
    private readonly DeckCombo networkBox = new() { AccessibleName = "Network" };
    private readonly DeckButton networkButton = new("Apply");
    private readonly TextView networkNote = new(size: 15, color: Theme.Muted, wrap: true);
    private readonly DeckButton firewallRow = new("Firewall", "shield", DeckButtonStyle.Row);
    private readonly DeckButton firewallButton = new("Allow through Windows Firewall…", "shield");
    private readonly TextView firewallNote = new(size: 15, wrap: true);

    private readonly TextView certStatus = new(size: 15, wrap: true);
    private readonly TextBox fingerprintBox = FingerprintBox("Certificate SHA-256 fingerprint");
    private readonly TextView authorityLabel = new("CA certificate SHA-256 (compare on the phone after installing)", 15, color: Theme.Muted, wrap: true);
    private readonly TextBox authorityBox = FingerprintBox("CA certificate SHA-256 fingerprint");
    private readonly DeckButton createCaButton = new("Create trusted certificate…", size: 15);
    private readonly DeckButton saveCaButton = new("Save CA certificate…", size: 15);
    private readonly DeckButton builtinButton = new("Use built-in certificate", size: 15);

    private string?[] networkNames = [];
    private string? network = string.Empty;
    private bool networkBusy;
    private IReadOnlyList<PairingLink> links = [];
    private int linkIndex = -1;
    private string? pin;
    private string deviceSignature = string.Empty;
    private ActionReport? reported;
    private bool syncingStartup;
    private bool allowClose;
    private bool qrShown;

    /// <summary>Windows is ending the session, so the companion must stop.</summary>
    internal event EventHandler? QuitRequested;

    /// <summary>The operator asked to supply a telemetry passphrase.</summary>
    internal event EventHandler? PassphraseRequested;
    /// <summary>The operator wants to choose a custom Star Citizen installation.</summary>
    internal event EventHandler? GameInstallationRequested;

    /// <summary>The operator asked to start the dashboard again after a failure.</summary>
    internal event EventHandler? RetryRequested;

    /// <summary>The operator toggled sign-in startup. The argument is the requested state.</summary>
    internal event EventHandler<bool>? StartupToggled;

    /// <summary>The operator requested public release metadata from GitHub.</summary>
    internal event EventHandler? UpdateCheckRequested;

    /// <summary>The operator opted into or out of background checks.</summary>
    internal event EventHandler<bool>? AutomaticUpdatesToggled;

    /// <summary>The operator asked to view the validated release in a browser.</summary>
    internal event EventHandler? ViewReleaseRequested;

    /// <summary>The operator asked to add the Windows Firewall rule.</summary>
    internal event EventHandler? FirewallRequested;

    /// <summary>The operator chose a network. The argument is the adapter name, or empty for this PC only.</summary>
    internal event EventHandler<string>? NetworkChosen;

    /// <summary>Raised when the user closes the window. The app keeps running in the tray.</summary>
    internal event EventHandler? HiddenToTray;

    /// <summary>Create the window. Tests inject confirmation and naming callbacks instead of modal dialogs.</summary>
    internal StatusForm(CompanionRuntime runtime, Func<string, bool>? confirm = null, Func<DeviceInfo, string?>? askName = null,
        Func<string?>? askSavePath = null, Func<IReadOnlyList<LanAdapter>>? findAdapters = null, float? textScale = null)
    {
        textScaleOverride = textScale;
        this.findAdapters = findAdapters ?? LanSettings.Available;
        this.askSavePath = askSavePath ?? AskSavePath;
        this.runtime = runtime;
        this.confirm = confirm ?? (prompt => MessageBox.Show(this, prompt, "MJCS Delvionics", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes);
        this.askName = askName ?? (device => RenameForm.Ask(this, DeviceLabels.Name(device)));

        Text = "Delvionics";
        Icon = Theme.AppIcon();
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        DeckMenuRenderer.Style(addressMenu);
        bannerIcon = new Artwork((g, box) => Draw.Icon(g, bannerSymbol, RectangleF.Inflate(box, -2, -2), bannerText.ForeColor, 1.8f));
        craft = new Artwork((g, box) => Draw.Craft(g, box, live));

        DeckButton minimize = new("Minimize", "minimize", DeckButtonStyle.Chrome);
        DeckButton close = new("Close", "close", DeckButtonStyle.Chrome);
        minimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
        close.Click += (_, _) => Close();

        pages = [overview, devices, settings, firewallPage, certificatePage];
        tabs = [.. new[] { "Overview", "Paired devices", "Settings" }.Select(name => new DeckButton(name, style: DeckButtonStyle.Tab, size: 16))];
        Place(this, tabStrip, 12, 61, 466, 46);
        int[] edges = [0, 154, 334, 466];
        for (int i = 0; i < tabs.Length; i++)
        {
            DeckPage page = pages[i];
            tabs[i].Click += (_, _) => Open(page);
            Place(tabStrip, tabs[i], edges[i], 0, edges[i + 1] - edges[i], 46);
        }
        foreach (DeckPage page in pages)
            Place(this, page, 0, PageTop, DesignWidth, DesignHeight - PageTop - FooterHeight);
        Place(this, message, 18, DesignHeight - FooterHeight, 454, 48);
        DeckButton hide = new("Hide to tray", "tray", size: 16);
        hide.Click += (_, _) => Hide();
        Place(this, hide, 18, DesignHeight - 68, 454, 48);
        // Last, so the keyboard reaches the content first.
        Place(this, minimize, 396, 8, 38, 36);
        Place(this, close, 444, 8, 38, 36);

        BuildOverview();
        BuildDevices();
        BuildSettings();
        Open(overview);

        SetNetwork(network);
        SetFirewall(FirewallState.Checking);
        LoadLinks();
        RefreshCertificate();
        RefreshDevices(force: true);
        RefreshStatus(runtime.Status);
        Arrange();
    }

    private void BuildOverview()
    {
        Place(overview, banner, 16, 12, 440, 72);
        Place(banner, bannerIcon, 18, 17, 38, 38);
        Place(banner, passphraseButton, 308, 17, 118, 38);
        Place(banner, bannerText, 72, 10, 354, 52);

        DesktopCard ship = new() { Divider = 170 };
        Place(overview, ship, 16, 98, 440, 94);
        Place(ship, craft, 18, 18, 134, 60);
        Place(ship, new TextView("Ship", 16, color: Theme.Muted), 190, 14, 232, 24);
        Place(ship, shipValue, 190, 40, 238, 34);

        DesktopCard address = new();
        Place(overview, address, 16, 206, 440, 80);
        Place(address, addressButton, 16, 8, 320, 28);
        Place(address, urlValue, 18, 36, 304, 32);
        Place(address, copyButton, 332, 20, 94, 40);

        DesktopCard pairing = new() { Divider = 208, DividerMargin = 20 };
        Place(overview, pairing, 16, 300, 440, 224);
        Place(pairing, qrButton, 22, 20, 166, 166);
        Place(pairing, qrNote, 10, 194, 190, 24);
        Place(pairing, new TextView("Pairing code", 16, color: Theme.Muted), 226, 18, 198, 24);
        Place(pairing, pinValue, 220, 46, 210, 58);
        Place(pairing, newCodeButton, 224, 118, 202, 46);
        Place(pairing, pinNote, 220, 178, 210, 24);

        passphraseButton.Click += (_, _) => (failed ? RetryRequested : PassphraseRequested)?.Invoke(this, EventArgs.Empty);
        addressButton.Click += (_, _) => addressMenu.Show(addressButton, 0, addressButton.Height);
        copyButton.Click += (_, _) => CopyAddress();
        qrButton.Click += (_, _) => SetQrVisible(!qrShown);
        newCodeButton.Click += (_, _) => IssueCode();
        tips.SetToolTip(qrButton, "This private code pairs and remembers a browser. Keep it out of screenshots and streams.");
        tips.SetToolTip(pinValue, "Works once, for five minutes or five attempts.");
    }

    private void BuildDevices()
    {
        Place(devices, noDevices, 60, 190, 370, 60);
        Place(devices, deviceList, 0, 4, 472, 466);
        Place(devices, revokeAllButton, 24, 484, 424, 48);
        revokeAllButton.Click += (_, _) => RevokeAll();
    }

    private void BuildSettings()
    {
        DesktopCard startup = new("Startup");
        Place(settings, startup, 16, 8, 440, 140);
        Place(startup, startupBox, 20, 48, 400, 36);
        Place(startup, startupNote, 20, 86, 400, 46);

        DesktopCard connection = new("Network");
        Place(settings, connection, 16, 158, 440, 158);
        Place(connection, networkBox, 20, 52, 304, 40);
        Place(connection, networkButton, 334, 51, 92, 42);
        Place(connection, networkNote, 20, 99, 400, 48);

        DesktopCard advanced = new("Advanced");
        Place(settings, advanced, 16, 328, 440, 299);
        DeckButton certificates = new("HTTPS certificates", "ribbon", DeckButtonStyle.Row);
        DeckButton passphrase = new("Telemetry passphrase", "key", DeckButtonStyle.Row);
        DeckButton licences = new("Licences and notices", "document", DeckButtonStyle.Row);
        DeckButton installation = new("Star Citizen installation", "document", DeckButtonStyle.Row);
        DeckButton[] rows = [firewallRow, certificates, passphrase, installation, licences];
        for (int i = 0; i < rows.Length; i++)
            Place(advanced, rows[i], 12, 49 + i * 49, 416, 45);
        firewallRow.Click += (_, _) => Open(firewallPage);
        certificates.Click += (_, _) => Open(certificatePage);
        passphrase.Click += (_, _) => PassphraseRequested?.Invoke(this, EventArgs.Empty);
        installation.Click += (_, _) => GameInstallationRequested?.Invoke(this, EventArgs.Empty);
        licences.Click += (_, _) => LicenseForm.Open();

        DesktopCard updates = new("About & updates");
        Place(settings, updates, 16, 639, 440, 302);
        Place(updates, new TextView("Delvionics " + AppVersion.Display, 17, true), 20, 48, 400, 28);
        Place(updates, automaticUpdates, 20, 82, 400, 36);
        Place(updates, new TextView("Optional checks contact GitHub with your IP address and app version. No game data or credentials are sent.",
            15, color: Theme.Muted, wrap: true), 20, 124, 400, 64);
        Place(updates, updateNote, 20, 194, 400, 48);
        Place(updates, checkUpdates, 20, 250, 194, 40);
        Place(updates, viewRelease, 224, 250, 196, 40);
        checkUpdates.Click += (_, _) => UpdateCheckRequested?.Invoke(this, EventArgs.Empty);
        viewRelease.Click += (_, _) => ViewReleaseRequested?.Invoke(this, EventArgs.Empty);
        automaticUpdates.CheckedChanged += (_, _) =>
        {
            if (!syncingUpdates) AutomaticUpdatesToggled?.Invoke(this, automaticUpdates.Checked);
        };

        AddBack(firewallPage);
        DesktopCard firewall = new("Firewall");
        Place(firewallPage, firewall, 16, 52, 458, 224);
        Place(firewall, firewallNote, 20, 56, 418, 96);
        Place(firewall, firewallButton, 20, 160, 418, 46);

        AddBack(certificatePage);
        DesktopCard current = new("Certificate in use");
        Place(certificatePage, current, 16, 52, 440, 258);
        Place(current, certStatus, 20, 52, 400, 80);
        Place(current, new TextView("SHA-256. Compare with the phone's browser before pairing. If it differs, stop.", 15, color: Theme.Muted, wrap: true),
            20, 136, 400, 48);
        Place(current, fingerprintBox, 20, 190, 400, 58);
        DesktopCard trusted = new("Trusted certificate (optional)");
        Place(certificatePage, trusted, 16, 322, 440, 554);
        Place(trusted, new TextView("Phones install the dashboard as an app and use it offline only when they trust its certificate. Delvionics can create its own " +
            "certificate authority (CA), limited to this PC's addresses. It cannot vouch for any other website. Delvionics never changes trust settings itself.",
            15, color: Theme.Muted, wrap: true), 20, 52, 400, 120);
        Place(trusted, createCaButton, 20, 184, 400, 40);
        Place(trusted, saveCaButton, 20, 232, 400, 40);
        Place(trusted, builtinButton, 20, 280, 400, 40);
        Place(trusted, authorityLabel, 20, 330, 400, 44);
        Place(trusted, authorityBox, 20, 380, 400, 58);
        Place(trusted, new TextView("Create new CA… once, then Save CA certificate… and transfer the .crt file to your phone. " +
            "It contains only the public certificate. Never copy ca.dpapi. Follow the steps below.",
            15, color: Theme.Muted, wrap: true), 20, 450, 400, 92);

        // Platform guidance stays inside the scrolling certificate page.
        DesktopCard android = new("Android • Certificate & PWA setup");
        Place(certificatePage, android, 16, 888, 440, 414);
        Place(android, new TextView("1. Open Settings → Security & privacy → More security settings → Encryption & credentials → " +
            "Install a certificate → CA certificate. Choose the saved .crt file and confirm with your screen lock. " +
            "Menu names vary; search Settings for ‘CA certificate’. Android may show a network monitoring notice.\n\n" +
            "2. Open Trusted credentials → User → the Delvionics CA. Compare its SHA-256 fingerprint with the CA fingerprint above. " +
            "If they differ, remove it and stop.\n\n" +
            "3. Reopen the PC's LAN address in Chrome or Edge. Once HTTPS is trusted, use the browser menu → Install app " +
            "or Add to Home screen. Open Delvionics and pair if prompted.",
            15, color: Theme.Text, wrap: true), 20, 52, 400, 350);

        DesktopCard ios = new("iPhone / iPad • Certificate & PWA setup");
        Place(certificatePage, ios, 16, 1314, 440, 544);
        Place(ios, new TextView("1. Transfer the saved .crt file to your iPhone or iPad (for example, via AirDrop or Mail). " +
            "Open it to download the certificate profile.\n\n" +
            "2. Open Settings → Profile Downloaded, or General → VPN & Device Management. Select the Delvionics profile, " +
            "review its certificate details, then tap Install and enter your passcode. Compare its SHA-256 fingerprint, where shown, " +
            "with the CA fingerprint above. Stop if it differs.\n\n" +
            "3. Open Settings → General → About → Certificate Trust Settings. Under Enable Full Trust for Root Certificates, " +
            "turn on the Delvionics CA and confirm. Installing the profile alone does not enable HTTPS trust.\n\n" +
            "4. Open the PC's LAN address in Safari. Once HTTPS is trusted, tap Share → Add to Home Screen → Add " +
            "(enable Open as Web App if offered). Open Delvionics from the Home Screen and pair there.",
            15, color: Theme.Text, wrap: true), 20, 52, 400, 480);

        DesktopCard cleanup = new("Replacing or removing the certificate");
        Place(certificatePage, cleanup, 16, 1870, 440, 244);
        Place(cleanup, new TextView("Keep the PC on the same LAN address. If you create a new CA, remove the old certificate from each phone " +
            "and repeat these steps. Android: Trusted credentials → User → the Delvionics CA → Remove. " +
            "iOS: General → VPN & Device Management → the Delvionics profile → Remove Profile. " +
            "Remove it when you stop using Delvionics too. If HTTPS still shows a warning, check the CA and PC address before installing the app.",
            15, color: Theme.Text, wrap: true), 20, 52, 400, 180);
        // A little room below the last card when scrolled to the end.
        Place(certificatePage, new TextView(), 16, 2114, 10, 14);

        networkBox.DropDown += (_, _) => RefreshNetworks();
        networkBox.SelectedIndexChanged += (_, _) => UpdateNetworkButton();
        networkButton.Click += (_, _) => ApplyNetwork();
        firewallButton.Click += (_, _) => FirewallRequested?.Invoke(this, EventArgs.Empty);
        startupBox.CheckedChanged += (_, _) =>
        {
            if (!syncingStartup) StartupToggled?.Invoke(this, startupBox.Checked);
        };
        createCaButton.Click += (_, _) => CreateTrustedCertificate();
        saveCaButton.Click += (_, _) => SaveAuthority();
        builtinButton.Click += (_, _) => UseBuiltInCertificate();
    }

    private void AddBack(DeckPage page)
    {
        DeckButton back = new("Settings", "left", DeckButtonStyle.Link, 16) { AccessibleName = "Back to settings" };
        back.Click += (_, _) => Open(settings);
        Place(page, back, 16, 8, 130, 36);
    }

    /// <summary>Show one section and mark its tab. Detail pages belong to Settings.</summary>
    private void Open(DeckPage page)
    {
        foreach (DeckPage other in pages) other.Visible = other == page;
        for (int i = 0; i < tabs.Length; i++)
            tabs[i].Selected = pages[i] == page || i == 2 && Array.IndexOf(pages, page) > 2;
        // A private code must not stay uncovered behind another section.
        if (page != overview && qrShown) SetQrVisible(false);
    }

    /// <summary>Open a section by position, for tests.</summary>
    internal void OpenPage(int index) => Open(pages[index]);

    /// <summary>Add a control at a position given in 96-DPI units.</summary>
    private void Place(Control parent, Control child, int x, int y, int width, int height)
    {
        layout[child] = new Rectangle(x, y, width, height);
        parent.Controls.Add(child);
    }

    /// <summary>Apply the layout at the current monitor scale. Short screens get a shorter window whose pages scroll.</summary>
    private void Arrange()
    {
        float s = Draw.Scale(this);
        int Px(float value) => (int)Math.Round(value * s);
        int height = Math.Min(Px(DesignHeight), Screen.FromControl(this).WorkingArea.Height);
        int missing = Px(DesignHeight) - height;
        SuspendLayout();
        ClientSize = new Size(Px(DesignWidth), height);
        networkBox.ItemHeight = Px(34);
        networkBox.DropDownWidth = Px(424);
        fingerprintBox.Font = authorityBox.Font = new Font("Consolas", 15 * s, GraphicsUnit.Pixel);
        foreach ((Control control, Rectangle box) in layout)
        {
            Rectangle bounds = Rectangle.FromLTRB(Px(box.Left), Px(box.Top), Px(box.Right), Px(box.Bottom));
            if (control.Parent == this)
            {
                if (control is DeckPage) bounds.Height -= missing;
                else if (box.Top > DesignHeight / 2) bounds.Y -= missing;
            }
            else if (control.Parent is DeckPage page)
            {
                bounds.Offset(page.AutoScrollPosition);
            }
            control.Bounds = bounds;
        }
        ResumeLayout(true);
        Invalidate(true);
    }

    /// <inheritdoc />
    protected override CreateParams CreateParams
    {
        get
        {
            // Keep taskbar minimize, the system menu and a shadow without the standard title bar.
            CreateParams value = base.CreateParams;
            value.Style |= 0x20000 | 0x80000;
            value.ClassStyle |= 0x20000;
            return value;
        }
    }

    /// <inheritdoc />
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Draw.RoundWindow(Handle, Theme.Rule);
        Arrange();
    }

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Arrange();
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        float s = Draw.Scale(this);
        Draw.Mark(e.Graphics, new RectangleF(16 * s, 9 * s, 34 * s, 34 * s));
        Draw.Wordmark(e.Graphics, 64 * s, 18.5f * s, 15 * s);
        using Pen rule = new(Theme.Line, s);
        e.Graphics.DrawLine(rule, 0, (PageTop - 2) * s, Width, (PageTop - 2) * s);
    }

    /// <inheritdoc />
    protected override void WndProc(ref Message m)
    {
        const int nonClientDoubleClick = 0x00A3, systemCommand = 0x0112, maximize = 0xF030;
        // The custom header supports dragging, but this fixed-size window must never maximize.
        if (m.Msg == nonClientDoubleClick ||
            m.Msg == systemCommand && (m.WParam.ToInt64() & 0xFFF0) == maximize)
        {
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
        if (m.Msg is 0x001A or 0x0015 or 0x031A)
        {
            Theme.RefreshSystemSettings();
            ApplySystemAppearance(this);
            Arrange();
        }
        const int hitTest = 0x0084, client = 1, caption = 2;
        // The title area drags the window. Its buttons are separate controls and never get here.
        if (m.Msg == hitTest && m.Result == client)
        {
            long point = m.LParam.ToInt64();
            Point at = PointToClient(new Point((short)(point & 0xFFFF), (short)((point >> 16) & 0xFFFF)));
            if (at.Y < HeaderHeight * Draw.Scale(this)) m.Result = caption;
        }
    }

    /// <summary>Refresh custom surfaces when Windows changes contrast, colors or text size.</summary>
    private static void ApplySystemAppearance(Control parent)
    {
        parent.BackColor = parent is TextBox or ComboBox ? Theme.Field : parent is DesktopCard ? Theme.Panel : Theme.Background;
        parent.ForeColor = Theme.Text;
        if (parent is DesktopCard card) card.Tint(Theme.Panel, Theme.Line);
        foreach (Control child in parent.Controls) ApplySystemAppearance(child);
        parent.Invalidate();
    }

    /// <summary>Whether the firewall button can be used.</summary>
    internal bool CanAllowFirewall => firewallButton.Enabled;

    /// <summary>Describe the firewall state and offer the button only when a rule is missing.</summary>
    internal void SetFirewall(FirewallState state)
    {
        firewallButton.Enabled = state is FirewallState.NotAllowed or FirewallState.Blocked;
        firewallRow.Detail = state switch
        {
            FirewallState.NotAllowed => "Not allowed yet",
            FirewallState.Blocked => "Blocked",
            FirewallState.PublicNetwork => "Public network",
            _ => string.Empty
        };
        (firewallNote.Text, firewallNote.ForeColor) = state switch
        {
            FirewallState.Checking => ("Checking Windows Firewall…", Theme.Muted),
            FirewallState.Allowed => ("Windows Firewall allows Delvionics on private networks.", Theme.Muted),
            FirewallState.PublicNetwork => ("The firewall rule is in place, but Windows treats your network as Public. Set it to Private in " +
                "Windows Settings → Network & internet, and only for a network you trust.", Theme.Warning),
            FirewallState.Blocked => ("An existing firewall rule blocks Delvionics. Review it in Windows Firewall with Advanced Security. Delvionics will not disable it.", Theme.Warning),
            FirewallState.NotAllowed => ("Phones may not connect until Delvionics is allowed. Opens TCP 7443 for this app only, to devices on your private network. " +
                "Windows will ask for administrator permission.", Theme.Muted),
            _ => ("Firewall status is not available for this copy.", Theme.Muted)
        };
    }

    /// <summary>Networks on offer, in display order.</summary>
    internal ComboBox NetworkChoices => networkBox;

    /// <summary>Show the network in use. Null means a command-line address overrides the choice.</summary>
    internal void SetNetwork(string? current, bool busy = false)
    {
        network = current;
        networkBusy = busy;
        networkBox.SelectedIndex = -1;
        RefreshNetworks();
        networkBox.Enabled = current is not null && !busy;
        networkNote.Text = current is null ? "Set by --bind for this run. Start Delvionics without it to choose a network."
            : busy ? "Changing network…"
            : current.Length == 0 ? "Phones and tablets cannot connect yet. Choose a network, then select Apply."
            : "Devices on this network can open the pairing page. Use only a network you trust.";
        networkNote.ForeColor = current is { Length: 0 } && !busy ? Theme.Warning : Theme.Muted;
    }

    /// <summary>Request the selected network. Does nothing when it is already in use.</summary>
    internal void ApplyNetwork()
    {
        if (networkButton.Enabled && SelectedNetwork() is { } name) NetworkChosen?.Invoke(this, name);
    }

    /// <summary>List connected adapters again, keeping the selection. Runs each time the list opens.</summary>
    private void RefreshNetworks()
    {
        string? selected = SelectedNetwork() ?? network;
        List<(string? Name, string Label)> rows = [];
        if (network is null) rows.Add((null, "Set on the command line"));
        rows.Add((string.Empty, "This PC only"));
        foreach (LanAdapter adapter in findAdapters())
            rows.Add((adapter.Name, $"{adapter.Name}  ·  {string.Join(", ", adapter.Addresses)}{(adapter.HasRouter ? string.Empty : "  (no router, often virtual)")}"));
        // Keep a configured adapter visible while it is unplugged.
        if (!string.IsNullOrEmpty(network) && !rows.Any(row => string.Equals(row.Name, network, StringComparison.OrdinalIgnoreCase)))
            rows.Add((network, $"{network}  ·  not connected"));
        networkNames = rows.Select(row => row.Name).ToArray();
        networkBox.BeginUpdate();
        networkBox.Items.Clear();
        networkBox.Items.AddRange(rows.Select(row => (object)row.Label).ToArray());
        networkBox.SelectedIndex = Math.Max(0, Array.FindIndex(networkNames, name => string.Equals(name, selected, StringComparison.OrdinalIgnoreCase)));
        networkBox.EndUpdate();
        UpdateNetworkButton();
    }

    private string? SelectedNetwork() =>
        networkBox.SelectedIndex >= 0 && networkBox.SelectedIndex < networkNames.Length ? networkNames[networkBox.SelectedIndex] : null;

    private void UpdateNetworkButton() =>
        networkButton.Enabled = !networkBusy && network is not null && SelectedNetwork() is { } name &&
            !string.Equals(name, network, StringComparison.OrdinalIgnoreCase);

    /// <summary>Current address in use for copying and display.</summary>
    internal string AddressText => Current()?.BaseAddress.ToString() ?? string.Empty;

    /// <summary>Fingerprint shown to the operator.</summary>
    internal string FingerprintText => fingerprintBox.Text;

    /// <summary>Displayed pairing code without spacing, or a placeholder.</summary>
    internal string PinText => pinValue.Text.Replace(" ", string.Empty, StringComparison.Ordinal);

    /// <summary>Ship name shown on the overview.</summary>
    internal string ShipText => shipValue.Text;

    /// <summary>Connection banner text.</summary>
    internal string BannerText => bannerText.Text;

    /// <summary>Remembered browsers on display, in order.</summary>
    internal IReadOnlyList<DeviceInfo> DeviceRows => [.. deviceRows.Select(row => row.Device)];

    /// <summary>Whether the private QR code is currently visible.</summary>
    internal bool QrVisible => qrShown;

    /// <summary>Allow the next close to exit instead of hiding to the tray.</summary>
    internal void AllowClose() => allowClose = true;

    /// <summary>Rebuild the address list after the listener port is known.</summary>
    internal void LoadLinks(bool preferLan = false)
    {
        System.Net.IPAddress? previous = preferLan ? null : Current()?.Address;
        links = runtime.Links();
        List<PairingLink> all = [.. links];
        int preferred = previous is null ? -1 : all.FindIndex(link => link.Address.Equals(previous));
        if (preferred < 0) preferred = all.FindIndex(link => link.IsLan);
        linkIndex = all.Count == 0 ? -1 : Math.Max(0, preferred);
        addressMenu.Items.Clear();
        for (int i = 0; i < all.Count; i++)
        {
            int index = i;
            addressMenu.Items.Add(new ToolStripMenuItem($"{all[i].Address}  {(all[i].IsLan ? "(LAN)" : "(this PC only)")}", null, (_, _) =>
            {
                linkIndex = index;
                ShowLink();
            }) { Padding = new Padding(0, 4, 0, 4) });
        }
        ShowLink();
    }

    /// <summary>Show which certificate is in use and enable the matching actions.</summary>
    internal void RefreshCertificate()
    {
        PairingSession session = runtime.Session;
        AuthorityInfo? authority = session.CanUseLocalAuthority ? session.Authority() : null;
        bool trusted = session.UsesLocalAuthority;
        string until = session.Certificate.NotAfter.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture);
        if (!session.CanUseLocalAuthority)
            (certStatus.Text, certStatus.ForeColor) = ("Not available for this session.", Theme.Muted);
        else if (session.CertificateWarning is { } warning)
            (certStatus.Text, certStatus.ForeColor) = (warning, Theme.Warning);
        else if (trusted && authority is not null)
            (certStatus.Text, certStatus.ForeColor) = ($"Using a certificate from the Delvionics CA, renewed automatically. Current one valid until {until}. " +
                $"The CA covers {string.Join(", ", authority.Addresses)} until {authority.NotAfter.LocalDateTime:yyyy-MM-dd}.", Theme.Accent);
        else
            (certStatus.Text, certStatus.ForeColor) = ("Using the built-in self-signed certificate. Browsers show a warning and cannot install the app.", Theme.Muted);
        authorityBox.Text = authority?.Fingerprint ?? string.Empty;
        authorityBox.Visible = authorityLabel.Visible = authority is not null;
        createCaButton.Enabled = session.CanUseLocalAuthority;
        createCaButton.Text = authority is null ? "Create trusted certificate…" : "Create new CA…";
        saveCaButton.Enabled = authority is not null;
        builtinButton.Enabled = authority is not null;
    }

    /// <summary>Create a restricted CA after confirmation and switch to a certificate it issued. Returns true on success.</summary>
    internal bool CreateTrustedCertificate()
    {
        PairingSession session = runtime.Session;
        if (!session.CanUseLocalAuthority) return false;
        string covered = string.Join(", ", runtime.Addresses);
        string replace = session.Authority() is null ? string.Empty : " This replaces the current Delvionics CA. Phones must install the new one.";
        if (!confirm($"Create a Delvionics certificate authority limited to {covered}?{replace} " +
                "Browsers will see a new certificate fingerprint. Phones show a warning until the CA certificate is installed on them."))
            return false;
        try
        {
            session.CreateLocalAuthority();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            SetMessage("Could not create the certificate authority. Check access to the Delvionics folder.", Theme.Danger);
            return false;
        }
        LoadLinks();
        RefreshCertificate();
        SetMessage("Trusted certificate created. Select Save CA certificate… and install it on the phone.", Theme.Accent);
        return true;
    }

    /// <summary>Write the CA's public certificate to a file chosen by the operator. Returns the path, or null.</summary>
    internal string? SaveAuthority()
    {
        string? pem = runtime.Session.AuthorityPem();
        if (pem is null) return null;
        string? path = askSavePath();
        if (path is null) return null;
        try
        {
            File.WriteAllText(path, pem);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetMessage("Could not save the CA certificate there. Choose another folder.", Theme.Danger);
            return null;
        }
        SetMessage($"Saved {Path.GetFileName(path)}. Copy it to the phone and install it as a CA certificate.", Theme.Accent);
        return path;
    }

    /// <summary>Delete the CA after confirmation and return to the built-in self-signed certificate.</summary>
    internal bool UseBuiltInCertificate()
    {
        PairingSession session = runtime.Session;
        if (session.Authority() is null) return false;
        if (!confirm("Delete the Delvionics certificate authority and return to the built-in self-signed certificate? " +
                "Browsers will show a certificate warning again. Remove the CA from each phone under Trusted credentials → User."))
            return false;
        try
        {
            session.RemoveLocalAuthority();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            SetMessage("Could not remove the certificate authority. Check access to the Delvionics folder.", Theme.Danger);
            return false;
        }
        LoadLinks();
        RefreshCertificate();
        SetMessage("Using the built-in certificate again. Remove the Delvionics CA from your phones.", Theme.Accent);
        return true;
    }

    private string? AskSavePath()
    {
        using SaveFileDialog dialog = new()
        {
            Title = "Save Delvionics CA certificate",
            FileName = "MJCS-Delvionics-CA.crt",
            Filter = "Certificate (*.crt)|*.crt",
            DefaultExt = "crt",
            OverwritePrompt = true
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    /// <summary>Show a code issued elsewhere, for example at startup.</summary>
    internal void ShowPin(string code)
    {
        pin = code;
        RefreshStatus(runtime.Status);
    }

    /// <summary>Invalidate the current code and show a new one. Existing tabs stay paired.</summary>
    internal void IssueCode()
    {
        Open(overview);
        ShowPin(runtime.Session.Pin.Issue());
    }

    /// <summary>Update the overview from a snapshot. Called about once per second while visible.</summary>
    internal void RefreshStatus(CompanionStatus status)
    {
        bool connected = status is { Service: ServiceState.Running, Telemetry: TelemetryState.Connected };
        (string text, string symbol, Color ink) = status.Service switch
        {
            ServiceState.Failed => ("Dashboard stopped", "alert", Theme.Danger),
            ServiceState.Starting => ("Starting…", "wait", Theme.Muted),
            ServiceState.Stopped => ("Dashboard not started", "alert", Theme.Warning),
            _ => status.Telemetry switch
            {
                TelemetryState.NeedsPassphrase => ("Running, telemetry off", "check", Theme.Muted),
                TelemetryState.Rejected => ("Passphrase rejected", "alert", Theme.Danger),
                TelemetryState.Connected => ("Connected to Star Citizen", "check", Theme.Live),
                _ => ("Waiting for Star Citizen", "wait", Theme.Warning)
            }
        };
        if (bannerText.Text != text || bannerText.ForeColor != ink)
        {
            (bannerText.Text, bannerText.ForeColor, bannerSymbol) = (text, ink, symbol);
            banner.Tint(Blend(ink, 0.2f), Blend(ink, 0.6f));
        }
        failed = status.Service == ServiceState.Failed;
        // The dashboard runs without telemetry, so the passphrase is an offer. After a failure the same button starts it again.
        bool askPassphrase = failed || status.Service == ServiceState.Running && status.Telemetry is TelemetryState.NeedsPassphrase or TelemetryState.Rejected;
        passphraseButton.Text = failed ? "Try again" : "Passphrase…";
        passphraseButton.AccessibleName = failed ? "Start the dashboard again" : "Enter telemetry passphrase";
        Rectangle textBox = new(72, 10, askPassphrase ? 232 : 354, 52);
        passphraseButton.Visible = askPassphrase;
        if (layout[bannerText] != textBox)
        {
            layout[bannerText] = textBox;
            Arrange();
        }

        // The name comes from the game. Drop characters that could disguise or reorder text.
        string ship = connected ? new string([.. status.Ship.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format)]).Trim() : string.Empty;
        shipValue.Text = ship.Length != 0 ? ship : connected ? "No ship entered" : "Not connected";
        shipValue.ForeColor = ship.Length != 0 ? Theme.Text : Theme.Muted;
        if (live != (ship.Length != 0))
        {
            live = !live;
            craft.Invalidate();
        }

        if (status.Error is not null)
        {
            SetMessage(status.Error, Theme.Danger);
        }
        else if (status.LastAction is { } action && action != reported)
        {
            reported = action;
            SetMessage($"{action.At:T}  {action.Name} {(action.Success ? "accepted" : "refused")}{(action.Detail is null ? string.Empty : ": " + action.Detail)}",
                action.Success ? Theme.Muted : Theme.Warning);
        }

        bool active = pin is not null && status.PinActive;
        pinValue.Text = active ? $"{pin![..3]} {pin[3..]}" : "––– –––";
        pinValue.ForeColor = active ? Theme.Text : Theme.Muted;
        TimeSpan left = active && status.PinExpires is { } expires && expires > DateTimeOffset.UtcNow ? expires - DateTimeOffset.UtcNow : TimeSpan.Zero;
        pinNote.Text = active ? $"Expires in {left:mm\\:ss}" : pin is null ? "No code yet" : "Code used or expired";
        newCodeButton.Enabled = status.Service == ServiceState.Running;
    }

    /// <summary>Show a status line above Hide to tray.</summary>
    internal void SetMessage(string text, Color color)
    {
        if (message.Text == text && message.ForeColor == color) return;
        message.Text = text;
        message.ForeColor = color;
        tips.SetToolTip(message, text);
    }

    /// <summary>Bring the version and update controls into view from the tray menu.</summary>
    internal void OpenUpdates()
    {
        Open(settings);
        settings.AutoScrollPosition = new Point(0, 639);
    }

    /// <summary>Show release-check state without re-triggering the opt-in event.</summary>
    internal void SetUpdates(bool automatic, string note, bool available, bool busy = false)
    {
        syncingUpdates = true;
        automaticUpdates.Checked = automatic;
        syncingUpdates = false;
        updateNote.Text = note;
        checkUpdates.Enabled = !busy;
        viewRelease.Enabled = available && !busy;
    }

    /// <summary>Reflect the registry state without raising <see cref="StartupToggled"/>.</summary>
    internal void SetStartup(bool enabled, bool available, string note)
    {
        syncingStartup = true;
        startupBox.Checked = enabled;
        startupBox.Enabled = available;
        startupNote.Text = note;
        syncingStartup = false;
    }

    /// <summary>Rebuild the device cards only when the devices or names changed. Last-seen times update in place.</summary>
    internal void RefreshDevices(bool force = false)
    {
        DeviceInfo[] list = runtime.Devices.List();
        // Registry order follows activity. Sort by pairing date so cards do not move under the pointer.
        Array.Sort(list, (a, b) => b.Created != a.Created ? b.Created.CompareTo(a.Created) : a.Id.CompareTo(b.Id));
        string signature = string.Join('|', list.Select(device => $"{device.Id}:{device.Name}"));
        if (force || signature != deviceSignature)
        {
            deviceSignature = signature;
            BuildCards(list);
        }
        DateTimeOffset now = DateTimeOffset.UtcNow;
        for (int i = 0; i < list.Length; i++)
        {
            (_, TextView seen, Artwork dot) = deviceRows[i];
            deviceRows[i] = (list[i], seen, dot);
            string text = "Last seen: " + DeviceLabels.Ago(list[i].LastSeen, now);
            if (seen.Text == text) continue;
            seen.Text = text;
            dot.Invalidate();
        }
    }

    private void BuildCards(DeviceInfo[] list)
    {
        deviceList.SuspendLayout();
        foreach (Control old in deviceList.Controls.Cast<Control>().ToArray())
        {
            foreach (Control child in old.Controls) layout.Remove(child);
            layout.Remove(old);
            old.Dispose();
        }
        deviceRows.Clear();
        for (int i = 0; i < list.Length; i++)
        {
            DeviceInfo device = list[i];
            int row = i;
            string name = DeviceLabels.Name(device);
            (string kind, string icon) = DeviceLabels.Kind(name);
            DesktopCard card = new() { Divider = 80, AccessibleName = name };
            TextView title = new(name, 17, true);
            TextView seen = new(size: 15);
            Artwork dot = new((g, box) =>
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using SolidBrush brush = new(DeviceLabels.IsRecent(deviceRows[row].Device.LastSeen, DateTimeOffset.UtcNow) ? Theme.Live : Theme.Muted);
                g.FillEllipse(brush, RectangleF.Inflate(box, -1, -1));
            });
            DeckButton rename = new("Rename", size: 15) { AccessibleName = "Rename " + name };
            DeckButton revoke = new("Revoke", "trash", size: 15) { AccessibleName = "Revoke " + name };
            Guid id = device.Id;
            // Both rebuild the cards, so let the click finish before its button is disposed.
            rename.Click += (_, _) => BeginInvoke(() => RenameDevice(id));
            revoke.Click += (_, _) => BeginInvoke(() => RevokeDevice(id));
            tips.SetToolTip(title, $"{name}\nID {DeviceLabels.ShortId(device)}\nPaired {Local(device.Created)}\nExpires {Local(device.Expires)}");
            Place(deviceList, card, 16, 12 + i * 154, 440, 142);
            Place(card, new Artwork((g, box) => Draw.Icon(g, icon, box, Theme.Text, 1.3f)), 19, 29, 44, 44);
            Place(card, title, 96, 11, 328, 28);
            Place(card, new TextView($"{kind} · {DeviceLabels.ShortId(device)}", 15, color: Theme.Muted), 96, 39, 328, 24);
            Place(card, dot, 97, 73, 12, 12);
            Place(card, seen, 118, 66, 306, 26);
            Place(card, rename, 224, 100, 92, 34);
            Place(card, revoke, 324, 100, 100, 34);
            deviceRows.Add((device, seen, dot));
        }
        deviceList.ResumeLayout();
        deviceList.Visible = list.Length != 0;
        noDevices.Visible = list.Length == 0;
        revokeAllButton.Enabled = list.Length != 0;
        Arrange();
    }

    /// <summary>Rename a browser by its stable ID. Returns true when the registry changed.</summary>
    internal bool RenameDevice(Guid id)
    {
        if (Find(id) is not { } device) return false;
        string? name = askName(device);
        if (name is null) return false;
        if (!DeviceLabels.IsValidName(name))
        {
            SetMessage("Use up to 40 letters, numbers, spaces or ._()-", Theme.Warning);
            return false;
        }
        bool? changed = Guard(() => runtime.Devices.Rename(device.Id, name));
        if (changed is not null) SetMessage(changed.Value ? "Name updated." : "This browser is no longer remembered.", changed.Value ? Theme.Accent : Theme.Warning);
        RefreshDevices(force: true);
        return changed == true;
    }

    /// <summary>Revoke a browser after confirmation, using its stable ID rather than its position.</summary>
    internal bool RevokeDevice(Guid id)
    {
        if (Find(id) is not { } device) return false;
        if (!confirm($"Revoke access for {DeviceLabels.Display(device)}? This deletes its layout. It must pair again.")) return false;
        bool? revoked = Guard(() => runtime.Devices.Revoke(device.Id));
        if (revoked is not null) SetMessage(revoked.Value ? "Access revoked. This browser must pair again." : "This browser is no longer remembered.", Theme.Accent);
        RefreshDevices(force: true);
        return revoked == true;
    }

    /// <summary>Revoke every remembered browser after confirmation. Temporary tabs are unaffected.</summary>
    internal bool RevokeAll()
    {
        if (runtime.Devices.List().Length == 0) return false;
        if (!confirm("Revoke access for all remembered browsers? This deletes their layouts. Each must pair again. " +
                "Temporary tabs and the current QR link stay valid until Delvionics quits.")) return false;
        bool? done = Guard(() =>
        {
            runtime.Devices.RevokeAll();
            return true;
        });
        if (done == true) SetMessage("All remembered browsers must pair again.", Theme.Accent);
        RefreshDevices(force: true);
        return done == true;
    }

    private DeviceInfo? Find(Guid id) => runtime.Devices.List().FirstOrDefault(device => device.Id == id);

    /// <summary>Show or cover the private QR code. Loopback addresses never get one.</summary>
    internal void SetQrVisible(bool visible)
    {
        PairingLink? link = Current();
        visible &= link?.IsLan == true;
        Image? code = null;
        if (visible && link is not null)
        {
            using MemoryStream stream = new(PairingQr.Png(link.PrivateLink, 8));
            using Image decoded = Image.FromStream(stream);
            // Copy so the bitmap no longer depends on the stream.
            code = new Bitmap(decoded);
        }
        qrButton.Set(code);
        qrShown = visible;
        qrButton.Enabled = link?.IsLan == true;
        qrNote.Text = link?.IsLan == true ? visible ? "Scan to pair" : "Private, click to show" : "See Settings → Network";
    }

    /// <inheritdoc />
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        // Never leave a private QR code on screen after the window is hidden.
        if (!Visible && qrShown) SetQrVisible(false);
        if (Visible)
        {
            RefreshCertificate();
            RefreshDevices(force: true);
            RefreshStatus(runtime.Status);
        }
    }

    /// <inheritdoc />
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            // Closing the window keeps the dashboard running. Quit is explicit.
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (!allowClose && e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
            QuitRequested?.Invoke(this, EventArgs.Empty);
        base.OnFormClosing(e);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tips.Dispose();
            addressMenu.Dispose();
        }
        base.Dispose(disposing);
    }

    private PairingLink? Current() => linkIndex >= 0 && linkIndex < links.Count ? links[linkIndex] : null;

    private void ShowLink()
    {
        PairingLink? link = Current();
        urlValue.Text = AddressText.TrimEnd('/');
        addressButton.Text = (link is { IsLan: false } ? "Browser address (this PC only)" : "Browser address") + (links.Count > 1 ? "  ▾" : string.Empty);
        addressButton.Enabled = links.Count > 1;
        tips.SetToolTip(addressButton, links.Count > 1 ? "Choose another address" : string.Empty);
        fingerprintBox.Text = link?.Fingerprint ?? string.Empty;
        SetQrVisible(false);
    }

    private void CopyAddress()
    {
        if (AddressText.Length == 0) return;
        try
        {
            // Only the base address is copied. The private token never reaches the clipboard.
            Clipboard.SetText(AddressText);
            SetMessage("Address copied. It contains no pairing secret.", Theme.Muted);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            SetMessage("The clipboard is busy. Try again.", Theme.Warning);
        }
    }

    private bool? Guard(Func<bool> change)
    {
        try
        {
            return change();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SetMessage("Could not update the device list. Check file permissions and try again.", Theme.Danger);
            return null;
        }
    }

    private static string Local(DateTimeOffset value) => value.LocalDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);

    private static Color Blend(Color ink, float amount) => SystemInformation.HighContrast ? (amount < 0.5f ? Theme.Panel : Theme.Line) : Color.FromArgb(
        (int)(Theme.Background.R + (ink.R - Theme.Background.R) * amount),
        (int)(Theme.Background.G + (ink.G - Theme.Background.G) * amount),
        (int)(Theme.Background.B + (ink.B - Theme.Background.B) * amount));

    private static TextBox FingerprintBox(string name) => new()
    {
        ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text, AccessibleName = name
    };
}
