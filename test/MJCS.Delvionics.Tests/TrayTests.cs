using Grpc.Core;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Companion.Tray;
using MJCS.Delvionics.Companion.Tray.Controls;
using MJCS.Delvionics.Core;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace MJCS.Delvionics.Tests;

/// <summary>Desktop runtime lifecycle over real loopback HTTPS, and the status window driven without user input.</summary>
[Collection(DesktopCollection.Name)]
public sealed class TrayTests
{
    /// <summary>Start, restart with a rejected passphrase and stop, keeping the same pairing token throughout.</summary>
    [Fact]
    public async Task RuntimeRestartsWithoutInvalidatingPairing()
    {
        using PairingSession session = new([IPAddress.Loopback]);
        CompanionRuntime runtime = new(session, new DeviceStore(), [IPAddress.Loopback], 0);
        await using (runtime)
        {
            Assert.Equal(ServiceState.Stopped, runtime.Status.Service);
            Assert.Equal(TelemetryState.NeedsPassphrase, runtime.Status.Telemetry);
            Assert.Equal("Stopped", runtime.Status.Summary);

            // The dashboard runs and answers paired browsers before any passphrase is known.
            Assert.Null(await runtime.StartAsync(new NoGameClient()));
            Assert.Equal(ServiceState.Running, runtime.Status.Service);
            Assert.Equal(TelemetryState.NeedsPassphrase, runtime.Status.Telemetry);
            Assert.Equal("Running, telemetry off", runtime.Status.Summary);
            PairingLink idle = Assert.Single(runtime.Links());
            string before = idle.PrivateLink.Split('#')[1];
            Assert.False((await State(idle, before)).Connected);

            Assert.Null(await runtime.StartAsync(new DashboardTests.Fixture()));
            Assert.Equal(ServiceState.Running, runtime.Status.Service);
            await WaitFor(() => runtime.Status.Telemetry == TelemetryState.Connected);
            Assert.Equal("Live", runtime.Status.Summary);

            PairingLink link = Assert.Single(runtime.Links());
            Assert.False(link.IsLan);
            Assert.DoesNotContain("#", link.BaseAddress.ToString());
            string token = link.PrivateLink.Split('#')[1];
            Assert.Equal(before, token);
            Assert.Equal(CompanionRuntime.Format(session.Certificate.GetCertHashString(HashAlgorithmName.SHA256)), link.Fingerprint);
            Assert.Matches("^([0-9A-F]{2}:){31}[0-9A-F]{2}$", link.Fingerprint);
            Assert.True((await State(link, token)).Connected);

            // Restart as if the operator entered a new passphrase. The game refuses it.
            Assert.Null(await runtime.StartAsync(new RejectingGame()));
            await WaitFor(() => runtime.Status.Telemetry == TelemetryState.Rejected);
            Assert.Equal("Passphrase rejected", runtime.Status.Summary);
            PairingLink after = Assert.Single(runtime.Links());
            Assert.Equal(token, after.PrivateLink.Split('#')[1]);
            Assert.False((await State(after, token)).Connected);

            await runtime.StopAsync();
            Assert.Equal(ServiceState.Stopped, runtime.Status.Service);
            await Assert.ThrowsAnyAsync<HttpRequestException>(() => State(after, token));
        }
    }

    /// <summary>Changing network moves the listener and certificate but keeps the game client and pairing token.</summary>
    [Fact]
    public async Task RuntimeChangesNetworkWithoutInvalidatingPairing()
    {
        IPAddress other = IPAddress.Parse("127.0.0.2");
        using PairingSession session = new([IPAddress.Loopback]);
        await using CompanionRuntime runtime = new(session, new DeviceStore(), [IPAddress.Loopback], 0);
        // Before the passphrase is known, only the addresses change.
        Assert.Null(await runtime.RebindAsync([other]));
        Assert.Equal(ServiceState.Stopped, runtime.Status.Service);
        Assert.Null(await runtime.RebindAsync([IPAddress.Loopback]));

        Assert.Null(await runtime.StartAsync(new DashboardTests.Fixture()));
        await WaitFor(() => runtime.Status.Telemetry == TelemetryState.Connected);
        PairingLink before = Assert.Single(runtime.Links());
        string token = before.PrivateLink.Split('#')[1];

        Assert.Null(await runtime.RebindAsync([other]));
        PairingLink after = Assert.Single(runtime.Links());
        Assert.Equal(other, after.Address);
        Assert.NotEqual(before.Fingerprint, after.Fingerprint);
        await WaitFor(() => runtime.Status.Telemetry == TelemetryState.Connected);
        Assert.True((await State(after, token)).Connected);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => State(before, token));
    }

    /// <summary>An address that cannot be used leaves the dashboard running where it was.</summary>
    [Fact]
    public async Task FailedNetworkChangeRollsBack()
    {
        using PairingSession session = new([IPAddress.Loopback]);
        await using CompanionRuntime runtime = new(session, new DeviceStore(), [IPAddress.Loopback], 0);
        Assert.Null(await runtime.StartAsync(new DashboardTests.Fixture()));
        Assert.NotNull(await runtime.RebindAsync([IPAddress.Parse("8.8.8.8")]));
        Assert.Equal(ServiceState.Running, runtime.Status.Service);
        PairingLink link = Assert.Single(runtime.Links());
        Assert.Equal(IPAddress.Loopback, link.Address);
        await WaitFor(() => runtime.Status.Telemetry == TelemetryState.Connected);
        Assert.True((await State(link, link.PrivateLink.Split('#')[1])).Connected);
    }

    /// <summary>The picker lists adapters, asks only for a real change, and locks while --bind applies.</summary>
    [Fact]
    public void WindowPicksNetwork() => Sta(() =>
    {
        LanAdapter[] adapters = [new("Wi-Fi", [IPAddress.Parse("192.168.1.17")], true), new("vEthernet", [IPAddress.Parse("172.28.0.1")], false)];
        using PairingSession session = new([IPAddress.Loopback]);
        using StatusForm form = new(new CompanionRuntime(session, new DeviceStore(), [IPAddress.Loopback], 7443), findAdapters: () => adapters);
        List<string> chosen = [];
        form.NetworkChosen += (_, name) => chosen.Add(name);
        Assert.Equal(3, form.NetworkChoices.Items.Count);
        Assert.Equal(0, form.NetworkChoices.SelectedIndex);
        form.ApplyNetwork();
        Assert.Empty(chosen);
        form.NetworkChoices.SelectedIndex = 1;
        Assert.Contains("192.168.1.17", form.NetworkChoices.Text);
        form.ApplyNetwork();
        Assert.Equal("Wi-Fi", Assert.Single(chosen));

        form.SetNetwork("Wi-Fi");
        Assert.Equal(1, form.NetworkChoices.SelectedIndex);
        form.NetworkChoices.SelectedIndex = 0;
        form.ApplyNetwork();
        Assert.Equal(["Wi-Fi", ""], chosen);

        form.SetNetwork("Unplugged");
        Assert.Contains("not connected", form.NetworkChoices.Text);
        form.SetNetwork(null);
        Assert.False(form.NetworkChoices.Enabled);
        form.ApplyNetwork();
        Assert.Equal(2, chosen.Count);
    });

    /// <summary>A busy port reports operator guidance and leaves the runtime restartable.</summary>
    [Fact]
    public async Task BusyPortFailsWithGuidance()
    {
        using TcpListener blocker = new(IPAddress.Loopback, 0);
        blocker.Start();
        int port = ((IPEndPoint)blocker.LocalEndpoint).Port;
        using PairingSession session = new([IPAddress.Loopback]);
        await using CompanionRuntime runtime = new(session, new DeviceStore(), [IPAddress.Loopback], port);
        string? failure = await runtime.StartAsync(new DashboardTests.Fixture());
        Assert.Contains("port 7443", failure);
        Assert.Equal(ServiceState.Failed, runtime.Status.Service);
        Assert.Equal(failure, runtime.Status.Error);
        Assert.Equal("Dashboard stopped", runtime.Status.Summary);
        blocker.Stop();
        Assert.Null(await runtime.StartAsync(new DashboardTests.Fixture()));
        Assert.Equal(ServiceState.Running, runtime.Status.Service);
        Assert.Null(runtime.Status.Error);
    }

    /// <summary>Unexpected exception types are not translated, so real bugs are not hidden behind generic text.</summary>
    [Fact]
    public void DescribesOnlyExpectedFailures()
    {
        Assert.NotNull(CompanionRuntime.Describe(new IOException()));
        Assert.NotNull(CompanionRuntime.Describe(new CryptographicException()));
        Assert.NotNull(CompanionRuntime.Describe(new System.Text.Json.JsonException()));
        Assert.Null(CompanionRuntime.Describe(new InvalidOperationException("secret detail")));
        Assert.Equal("AB:CD:EF", CompanionRuntime.Format("ABCDEF"));
    }

    /// <summary>The window shows the LAN address and fingerprint, and the QR code only for LAN and on request.</summary>
    [Fact]
    public void WindowShowsLanAddressAndPrivateQr() => Sta(() =>
    {
        IPAddress lan = IPAddress.Parse("192.168.1.17");
        using PairingSession session = new([IPAddress.Loopback, lan]);
        CompanionRuntime runtime = new(session, new DeviceStore(), [IPAddress.Loopback, lan], 7443);
        using StatusForm form = new(runtime);
        Assert.Equal("https://192.168.1.17:7443/", form.AddressText);
        Assert.Equal(CompanionRuntime.Format(session.Certificate.GetCertHashString(HashAlgorithmName.SHA256)), form.FingerprintText);
        Assert.False(form.QrVisible);
        form.SetQrVisible(true);
        Assert.True(form.QrVisible);
        form.SetQrVisible(false);
        Assert.False(form.QrVisible);

        using PairingSession local = new([IPAddress.Loopback]);
        using StatusForm loopback = new(new CompanionRuntime(local, new DeviceStore(), [IPAddress.Loopback], 7443));
        Assert.Equal("https://127.0.0.1:7443/", loopback.AddressText);
        loopback.SetQrVisible(true);
        Assert.False(loopback.QrVisible);
    });

    /// <summary>The PIN display follows the code's real state: shown when issued, cleared once redeemed.</summary>
    [Fact]
    public void WindowTracksPinState() => Sta(() =>
    {
        using PairingSession session = new([IPAddress.Loopback]);
        CompanionRuntime runtime = new(session, new DeviceStore(), [IPAddress.Loopback], 7443);
        using StatusForm form = new(runtime);
        Assert.DoesNotMatch("[0-9]", form.PinText);
        form.IssueCode();
        string pin = form.PinText;
        Assert.Matches("^[0-9]{6}$", pin);
        Assert.True(runtime.Status.PinActive);
        Assert.NotNull(session.Exchange(pin));
        form.RefreshStatus(runtime.Status);
        Assert.DoesNotMatch("[0-9]", form.PinText);
        Assert.False(runtime.Status.PinActive);
    });

    /// <summary>Rename, revoke one and revoke all by stable ID, with declined prompts and invalid names leaving data intact.</summary>
    [Fact]
    public void WindowManagesRememberedBrowsers() => Sta(() =>
    {
        DeviceStore store = new();
        string secret = store.Register("Bedroom");
        store.Register("Tablet");
        store.Register("Tablet");
        bool allow = false;
        string? name = null;
        using PairingSession session = new([IPAddress.Loopback]);
        CompanionRuntime runtime = new(session, store, [IPAddress.Loopback], 7443);
        using StatusForm form = new(runtime, _ => allow, _ => name);
        form.CreateControl();
        Assert.Equal(3, form.DeviceRows.Count);
        Assert.DoesNotContain(Texts(form), text => text.Contains(secret, StringComparison.Ordinal));

        Guid bedroom = form.DeviceRows.Single(device => device.Name == "Bedroom").Id;
        Assert.False(form.RenameDevice(bedroom));
        name = "bad\u0007name";
        Assert.False(form.RenameDevice(bedroom));
        name = new string('x', 41);
        Assert.False(form.RenameDevice(bedroom));
        name = "  Flight tablet ";
        Assert.True(form.RenameDevice(bedroom));
        Assert.Equal("Flight tablet", store.List().Single(device => device.Id == bedroom).Name);
        Assert.Contains("Flight tablet", Texts(form));

        Assert.False(form.RevokeDevice(bedroom));
        Assert.Equal(3, store.List().Length);
        allow = true;
        Assert.True(form.RevokeDevice(bedroom));
        Assert.DoesNotContain(store.List(), device => device.Id == bedroom);
        Assert.Equal(2, form.DeviceRows.Count);
        Assert.False(form.RevokeDevice(bedroom));

        allow = false;
        Assert.False(form.RevokeAll());
        Assert.Equal(2, store.List().Length);
        allow = true;
        Assert.True(form.RevokeAll());
        Assert.Empty(store.List());
        Assert.Empty(form.DeviceRows);
        Assert.False(form.RevokeAll());
    });

    /// <summary>Persistence failures must not claim that rename or access revocation succeeded.</summary>
    [Fact]
    public void DeviceWriteFailuresRemainVisible() => Sta(() =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            DeviceStore store = new(folder.FullName);
            string secret = store.Register("Tablet");
            Guid id = Assert.Single(store.List()).Id;
            using PairingSession session = new([IPAddress.Loopback]);
            using StatusForm form = new(new CompanionRuntime(session, store, [IPAddress.Loopback], 7443), _ => true, _ => "New name");
            using FileStream locked = new(Path.Combine(folder.FullName, "devices.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.False(form.RenameDevice(id));
            Assert.Contains(Texts(form), text => text.StartsWith("Could not update the device list.", StringComparison.Ordinal));
            Assert.Equal("Tablet", Assert.Single(store.List()).Name);
            Assert.False(form.RevokeDevice(id));
            Assert.Contains(Texts(form), text => text.StartsWith("Could not update the device list.", StringComparison.Ordinal));
            Assert.NotNull(store.Find(secret));
            Assert.False(form.RevokeAll());
            Assert.Contains(Texts(form), text => text.StartsWith("Could not update the device list.", StringComparison.Ordinal));
            Assert.Single(store.List());
        }
        finally { folder.Delete(recursive: true); }
    });

    /// <summary>Readable body text must fit its allotted space across the scrolling settings pages.</summary>
    [Fact]
    public void WrappedTrayTextFitsItsLayout() => Sta(() =>
    {
        using PairingSession session = new([IPAddress.Loopback]);
        using StatusForm form = new(new CompanionRuntime(session, new DeviceStore(), [IPAddress.Loopback], 7443));
        form.SetStartup(false, true, "Starts in the notification area when you sign in to Windows.");
        Check(form);

        static void Check(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is TextView { Wrap: true } text && text.Text.Length != 0)
                {
                    System.Drawing.Size needed = text.GetPreferredSize(new System.Drawing.Size(text.Width, int.MaxValue));
                    Assert.True(needed.Height <= text.Height,
                        $"Text needs {needed.Height}px but has {text.Height}px: {text.Text}");
                }
                Check(child);
            }
        }
    });

    /// <summary>Selected tabs expose their state to assistive technology and support accessible activation.</summary>
    [Fact]
    public void TrayTabsAndStaticTextExposeAccessibleState() => Sta(() =>
    {
        using PairingSession session = new([IPAddress.Loopback]);
        using StatusForm form = new(new CompanionRuntime(session, new DeviceStore(), [IPAddress.Loopback], 7443));
        form.Show();
        try
        {
            Control strip = form.Controls.Cast<Control>().Single(control => control.AccessibleRole == AccessibleRole.PageTabList);
            Control[] tabs = strip.Controls.Cast<Control>().OrderBy(control => control.Left).ToArray();
            Assert.Equal(AccessibleRole.PageTab, tabs[0].AccessibilityObject.Role);
            Assert.True(tabs[0].AccessibilityObject.State.HasFlag(AccessibleStates.Selected));
            tabs[1].AccessibilityObject.DoDefaultAction();
            Assert.True(tabs[1].AccessibilityObject.State.HasFlag(AccessibleStates.Selected));
            Assert.False(tabs[0].AccessibilityObject.State.HasFlag(AccessibleStates.Selected));
            System.Reflection.MethodInfo keyDown = typeof(DeckButton).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            keyDown.Invoke(tabs[1], [new KeyEventArgs(Keys.Right)]);
            Assert.True(tabs[2].AccessibilityObject.State.HasFlag(AccessibleStates.Selected));
            keyDown.Invoke(tabs[2], [new KeyEventArgs(Keys.Home)]);
            Assert.True(tabs[0].AccessibilityObject.State.HasFlag(AccessibleStates.Selected));
            using TextView label = new("Before");
            Assert.Equal("Before", label.AccessibilityObject.Name);
            label.Text = "After";
            Assert.Equal("After", label.AccessibilityObject.Name);
        }
        finally { form.AllowClose(); form.Close(); }
    });

    /// <summary>Text enlargement scales both bounds and fonts so wrapped instructions stay readable.</summary>
    [Theory]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void EnlargedTrayTextFitsItsLayout(float scale) => Sta(() =>
    {
        using PairingSession session = new([IPAddress.Loopback]);
        using StatusForm form = new(new CompanionRuntime(session, new DeviceStore(), [IPAddress.Loopback], 7443), textScale: scale);
        Check(form);
        static void Check(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is TextView { Wrap: true } text && text.Text.Length != 0)
                    Assert.True(text.GetPreferredSize(new System.Drawing.Size(text.Width, int.MaxValue)).Height <= text.Height, text.Text);
                Check(child);
            }
        }
    });

    /// <summary>The overview names the ship only while connected, and strips characters that could disguise text.</summary>
    [Fact]
    public void WindowShowsConnectionAndShip() => Sta(() =>
    {
        using PairingSession session = new([IPAddress.Loopback]);
        using StatusForm form = new(new CompanionRuntime(session, new DeviceStore(), [IPAddress.Loopback], 7443));
        Assert.Equal("Dashboard not started", form.BannerText);
        CompanionStatus live = new(ServiceState.Running, TelemetryState.Connected, null, 0, false, null, null, "Aegis\u202E Avenger Titan");
        form.RefreshStatus(live);
        Assert.Equal("Connected to Star Citizen", form.BannerText);
        Assert.Equal("Aegis Avenger Titan", form.ShipText);
        form.RefreshStatus(live with { Ship = "" });
        Assert.Equal("No ship entered", form.ShipText);
        form.RefreshStatus(live with { Telemetry = TelemetryState.NeedsPassphrase });
        Assert.Equal("Running, telemetry off", form.BannerText);
        form.RefreshStatus(live with { Telemetry = TelemetryState.Waiting });
        Assert.Equal("Waiting for Star Citizen", form.BannerText);
        Assert.Equal("Not connected", form.ShipText);
        form.RefreshStatus(live with { Service = ServiceState.Failed });
        Assert.Equal("Dashboard stopped", form.BannerText);
    });

    /// <summary>Leaving the overview covers the private QR code.</summary>
    [Fact]
    public void QrIsCoveredWhenLeavingOverview() => Sta(() =>
    {
        IPAddress lan = IPAddress.Parse("192.168.1.17");
        using PairingSession session = new([IPAddress.Loopback, lan]);
        using StatusForm form = new(new CompanionRuntime(session, new DeviceStore(), [IPAddress.Loopback, lan], 7443));
        form.SetQrVisible(true);
        Assert.True(form.QrVisible);
        form.OpenPage(2);
        Assert.False(form.QrVisible);
    });

    /// <summary>Relative times and device kinds use plain words.</summary>
    [Fact]
    public void DescribesDevices()
    {
        DateTimeOffset now = new(DateTime.Today.AddHours(20));
        Assert.Equal("Now", DeviceLabels.Ago(now.AddSeconds(-20), now));
        Assert.Equal("1 minute ago", DeviceLabels.Ago(now.AddSeconds(-61), now));
        Assert.Equal("12 minutes ago", DeviceLabels.Ago(now.AddMinutes(-12), now));
        Assert.Equal("3 hours ago", DeviceLabels.Ago(now.AddHours(-3), now));
        Assert.Equal("Yesterday", DeviceLabels.Ago(now.AddHours(-24), now));
        Assert.Equal("5 days ago", DeviceLabels.Ago(now.AddDays(-5), now));
        Assert.Equal("Phone", DeviceLabels.Kind("Pixel 9").Kind);
        Assert.Equal("Tablet", DeviceLabels.Kind("Galaxy Tab").Kind);
        Assert.Equal("Browser", DeviceLabels.Kind("Desktop browser").Kind);
    }

    private static IEnumerable<string> Texts(Control root) =>
        root.Controls.Cast<Control>().SelectMany(control => Texts(control).Append(control.Text).Append(control.AccessibleName ?? string.Empty));

    /// <summary>Browser-supplied names cannot inject control or bidirectional characters into the desktop list.</summary>
    [Fact]
    public void LabelsAreSanitized()
    {
        DeviceInfo device = new(Guid.Parse("0123456789abcdef0123456789abcdef"), "Ta\u202Eb\u0007let", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        Assert.Equal("Tablet", DeviceLabels.Name(device));
        Assert.Equal("Tablet  [01234567]", DeviceLabels.Display(device));
        Assert.True(DeviceLabels.IsValidName("Flight tablet (2)"));
        Assert.False(DeviceLabels.IsValidName("   "));
        Assert.False(DeviceLabels.IsValidName("semi;colon"));
        Assert.False(DeviceLabels.IsValidName(new string('a', 41)));
    }

    /// <summary>PIN metadata exposes expiry without revealing the digits.</summary>
    [Fact]
    public void PinReportsExpiry()
    {
        PairingPin pin = new(TimeProvider.System);
        Assert.Null(pin.Expires);
        Assert.False(pin.IsActive);
        string code = pin.Issue();
        Assert.True(pin.IsActive);
        Assert.InRange(pin.Expires!.Value - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(4.9), TimeSpan.FromMinutes(5));
        Assert.True(pin.Redeem(code));
        Assert.False(pin.IsActive);
    }

    private static async Task<DeckState> State(PairingLink link, string token)
    {
        using HttpClientHandler handler = new()
        {
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate is not null && CompanionRuntime.Format(certificate.GetCertHashString(HashAlgorithmName.SHA256)) == link.Fingerprint
        };
        using HttpClient client = new(handler) { BaseAddress = link.BaseAddress, Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        DeckState? state = await client.GetFromJsonAsync<DeckState>("/state");
        return Assert.IsType<DeckState>(state);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(8));
        while (!condition())
            await Task.Delay(50, timeout.Token);
    }

    /// <summary>WinForms controls require a single-threaded apartment.</summary>
    private static void Sta(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                body();
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    /// <summary>Behaves like a game that refuses the telemetry passphrase.</summary>
    private sealed class RejectingGame : IGameClient
    {
        public async IAsyncEnumerable<DeckState> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw new RpcException(new Status(StatusCode.Unauthenticated, "Synthetic refusal"));
#pragma warning disable CS0162 // Required to make this an async iterator.
            yield break;
#pragma warning restore CS0162
        }

        public Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken) =>
            Task.FromResult(new ActionResult(false, "Rejected"));

        public void Dispose() { }
    }
}