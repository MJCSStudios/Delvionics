using Microsoft.AspNetCore.Builder;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Core;
using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace MJCS.Delvionics.Tests;

/// <summary>Exercise compiled MVC views with an isolated game fixture on random loopback HTTPS.</summary>
public sealed class DashboardTests
{
    /// <summary>Public markup and assets work before pairing and contain no telemetry or credentials.</summary>
    [Fact]
    public async Task DashboardServesOnlyPublicAssets()
    {
        using PairingSession session = new([IPAddress.Loopback]);
        using Fixture game = new();
        await using WebApplication app = CompanionHost.Build(game, session, [IPAddress.Loopback], 0);
        await app.StartAsync();
        try
        {
            Uri origin = new(Assert.Single(app.Urls));
            string[] parts = session.PairingCode(IPAddress.Loopback, origin.Port).Split('#');
            using HttpClientHandler handler = new()
            {
                UseProxy = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                    cert?.GetCertHashString(HashAlgorithmName.SHA256) == parts[1]
            };
            using HttpClient http = new(handler) { BaseAddress = origin };
            using HttpResponseMessage page = await http.GetAsync("/");
            page.EnsureSuccessStatusCode();
            string html = await page.Content.ReadAsStringAsync();
            Assert.Contains("MJCS Delvionics", html);
            Assert.DoesNotContain(parts[2], html);
            Assert.DoesNotContain("PrivatePilot", html);
            Assert.Contains("frame-ancestors 'none'", Assert.Single(page.Headers.GetValues("Content-Security-Policy")));
            foreach (string asset in new[] { "render.js", "connection.js", "deck.css", "widgets.js", "widgets.css", "mfd.css", "layouts.js", "editor.js", "editor.css" })
            {
                Assert.Contains(asset, html);
                Assert.NotEmpty(await http.GetStringAsync(asset));
            }

            // Real Edge checks are opt-in; regular builds already compile TypeScript with Node.js.
            if (Environment.GetEnvironmentVariable("DELVIONICS_BROWSER_TEST") == "1")
            {
                ProcessStartInfo info = new("node") { UseShellExecute = false, RedirectStandardError = true };
                info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "browser.cjs"));
                info.Environment["TEST_PIN"] = session.Pin.Issue();
                info.Environment["TEST_URL"] = PairingQrTests.Decode($"{origin}#{parts[2]}");
                using Process browser = Process.Start(info)!;
                await browser.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
                Assert.True(browser.ExitCode == 0, await browser.StandardError.ReadToEndAsync());
                // One light tap per viewport, plus one tap of the Custom tab button on the phone viewport.
                Assert.Equal(3, game.Presses);
            }
        }
        finally
        {
            await app.StopAsync();
        }
    }

    internal sealed class Fixture : IGameClient
    {
        internal int Presses;
        public async IAsyncEnumerable<DeckState> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            DeckState sample = new()
            {
                Connected = true, GameState = "In game", Pilot = "PrivatePilot", Ship = "Test vessel",
                Mission = "<img src=x onerror=alert(1)>", Location = "Stanton / Daymar",
                Shields = 83, Fuel = 21, Hull = 12, Lights = true, Speed = 248, Fps = 72,
                Altitude = 8014, Heading = 330, Actions = ["v_lights"],
                Uec = 1234567, Locomotion = "Seated", CrewRole = "Pilot", Seat = "Pilot seat", Jurisdiction = "<b>Hurston</b>",
                Armistice = false, Health = 22, Oxygen = 97, Hunger = 60, Thirst = 10, HeartRate = 88, BodyTemperature = 36.6,
                Intoxication = 0, Gravity = 0.16, Pressure = 0, OutsideTemperature = -180, Radiation = 0.5, Breathable = false,
                PowerPlants = true, PowerEngines = true, PowerWeapons = false, PowerShieldGenerators = true,
                PowerLamp = "ok", WeaponsLamp = "off", ShieldsLamp = "major"
            };
            while (!cancellationToken.IsCancellationRequested)
            {
                yield return sample;
                await Task.Delay(500, cancellationToken);
            }
        }

        public Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken)
        {
            Assert.Equal("v_lights", name);
            Interlocked.Increment(ref Presses);
            return Task.FromResult(new ActionResult(true, "Sent"));
        }

        public void Dispose() { }
    }
}