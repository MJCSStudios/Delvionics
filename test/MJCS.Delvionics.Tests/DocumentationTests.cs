using Microsoft.AspNetCore.Builder;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Companion.Tray;
using MJCS.Delvionics.Companion.Tray.Controls;
using MJCS.Delvionics.Core;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace MJCS.Delvionics.Tests;

/// <summary>Opt-in documentation images rendered from isolated fixtures, without real devices or game data.</summary>
[Collection(DesktopCollection.Name)]
public sealed class DocumentationTests
{
    /// <summary>Generate phone, tablet and tray mockups only when a documentation output folder is requested.</summary>
    [Fact]
    public async Task RenderDocumentationMockups()
    {
        string? output = Environment.GetEnvironmentVariable("DELVIONICS_SCREENSHOTS");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output);
        using PairingSession session = new([IPAddress.Loopback]);
        using MockGame game = new();
        await using WebApplication app = CompanionHost.Build(game, session, [IPAddress.Loopback], 0);
        await app.StartAsync();
        try
        {
            string[] parts = session.PairingCode(IPAddress.Loopback, 7443).Split('#');
            string url = Assert.Single(app.Urls) + "/#" + parts[2];
            ProcessStartInfo info = new("node") { UseShellExecute = false, RedirectStandardError = true };
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "screenshots.cjs"));
            info.Environment["TEST_URL"] = url;
            using Process process = Process.Start(info)!;
            Task<string> error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
            Assert.True(process.ExitCode == 0, await error);
            ExceptionDispatchInfo? failure = null;
            Thread thread = new(() =>
            {
                try
                {
                    using StatusForm form = new(new CompanionRuntime(session, new DeviceStore(), [IPAddress.Loopback], 7443));

                    form.SetMessage("Documentation mockup • simulated data", Theme.Muted);
                    form.SetUpdates(false, "Automatic checks are off. No check has been made.", false);
                    form.Show();
                    form.RefreshStatus(new CompanionStatus(ServiceState.Running, TelemetryState.Connected, null, 0, false, null, null, "Demo ship"));
                    ReplaceExampleAddress(form);
                    Application.DoEvents();
                    using Bitmap image = new(form.Width, form.Height);
                    form.DrawToBitmap(image, new Rectangle(0, 0, form.Width, form.Height));
                    image.Save(Path.Combine(output, "tray.png"));
                    form.OpenUpdates();
                    Application.DoEvents();
                    using Bitmap settings = new(form.Width, form.Height);
                    form.DrawToBitmap(settings, new Rectangle(0, 0, form.Width, form.Height));
                    settings.Save(Path.Combine(output, "tray-updates.png"));
                    form.AllowClose();
                    form.Close();
                }
                catch (Exception exception) { failure = ExceptionDispatchInfo.Capture(exception); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            failure?.Throw();
        }
        finally { await app.StopAsync(); }
    }

    private static void ReplaceExampleAddress(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is TextView && child.Text.StartsWith("https://", StringComparison.Ordinal))
                child.Text = "https://192.0.2.10:7443";
            ReplaceExampleAddress(child);
        }
    }

    private sealed class MockGame : IGameClient
    {
        public async IAsyncEnumerable<DeckState> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            DeckState sample = new()
            {
                Connected = true, GameState = "In game", Pilot = "Demo pilot", Ship = "Demo ship",
                Mission = "Demonstration flight", Location = "Stanton", MasterMode = "SCM", OperatorMode = "Flight",
                Shields = 83, Fuel = 76, QuantumFuel = 92, Hull = 98, Lights = true, Gear = false, Vtol = false, Doors = false,
                Speed = 248, Fps = 72, Altitude = 8014, RadarAltitude = 425, VerticalSpeed = 12, Density = 0.8, Heading = 330,
                BoostOutput = 34, BoostReserve = 89,
                Actions = ["v_lights", "v_toggle_landing_system", "v_toggle_vtol", "v_toggle_all_doors", "v_invoke_ping"],
                Uec = 123456, Health = 100, Oxygen = 99, Hunger = 83, Thirst = 91, Locomotion = "Seated", CrewRole = "Pilot"
            };
            while (!cancellationToken.IsCancellationRequested)
            {
                yield return sample;
                await Task.Delay(500, cancellationToken);
            }
        }
        public Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken) =>
            Task.FromResult(new ActionResult(true, "Demonstration only"));
        public void Dispose() { }
    }
}