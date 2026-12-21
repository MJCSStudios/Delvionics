using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using MJCS.Delvionics.Companion;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;

namespace MJCS.Delvionics.Tests;

/// <summary>Installable-app assets are public and cache-safe, while credentials and telemetry stay protected.</summary>
public sealed class PwaTests
{
    /// <summary>Serve the manifest, icons, worker and script before pairing, with correct types and dimensions.</summary>
    [Fact]
    public async Task ManifestIconsAndWorkerArePublic()
    {
        using PairingSession session = new([IPAddress.Loopback]);
        using DashboardTests.Fixture game = new();
        await using WebApplication app = CompanionHost.Build(game, session, [IPAddress.Loopback], 0);
        await app.StartAsync();
        try
        {
            using HttpClient http = Client(session, new Uri(Assert.Single(app.Urls)), out HttpClientHandler handler);
            using (handler)
            {
                string html = await http.GetStringAsync("/");
                foreach (string reference in new[] { "/manifest.webmanifest", "/app.js", "/flight-tools.js", "/icons/apple-touch-icon.png", "theme-color" })
                    Assert.Contains(reference, html);

                using HttpResponseMessage manifestResponse = await http.GetAsync("/manifest.webmanifest");
                manifestResponse.EnsureSuccessStatusCode();
                Assert.Equal("application/manifest+json", manifestResponse.Content.Headers.ContentType?.MediaType);
                using JsonDocument manifest = JsonDocument.Parse(await manifestResponse.Content.ReadAsStringAsync());
                JsonElement root = manifest.RootElement;
                Assert.Equal("standalone", root.GetProperty("display").GetString());
                Assert.Equal("/", root.GetProperty("start_url").GetString());
                Assert.Equal("/", root.GetProperty("scope").GetString());
                List<string> purposes = [];
                foreach (JsonElement icon in root.GetProperty("icons").EnumerateArray())
                {
                    string src = icon.GetProperty("src").GetString()!;
                    int size = int.Parse(icon.GetProperty("sizes").GetString()!.Split('x')[0]);
                    purposes.Add(icon.GetProperty("purpose").GetString()!);
                    Assert.Equal((size, size), await PngSize(http, src));
                }
                Assert.Contains("maskable", purposes);
                Assert.Contains("any", purposes);
                Assert.Equal((180, 180), await PngSize(http, "/icons/apple-touch-icon.png"));

                using HttpResponseMessage worker = await http.GetAsync("/sw.js");
                worker.EnsureSuccessStatusCode();
                Assert.Equal("text/javascript", worker.Content.Headers.ContentType?.MediaType);
                Assert.True(worker.Headers.CacheControl?.NoStore);
                string script = await worker.Content.ReadAsStringAsync();
                // Every shell entry is a public path. Nothing that requires a credential is listed.
                foreach (string path in System.Text.RegularExpressions.Regex.Matches(script, "'(/[^']*)'").Select(match => match.Groups[1].Value)
                             .Where(path => path is not "/sw.js"))
                    Assert.Contains(path, CompanionHost.PublicPaths);
                foreach (string secret in new[] { "'/diagnostics'", "'/layout'", "'/state'", "'/events'", "'/action'", "'/pair'", "'/remember'", "'/forget'" })
                    Assert.DoesNotContain(secret, script);

                // Public assets must not open protected endpoints or other files.
                foreach (string path in new[] { "/diagnostics", "/state", "/events", "/icons/", "/icons/other.png", "/manifest.json", "/sw.js.map" })
                {
                    using HttpResponseMessage denied = await http.GetAsync(path);
                    Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
                }
            }
        }
        finally
        {
            await app.StopAsync();
        }
    }

    /// <summary>Run the service worker and wake lock unit tests in Node when it is installed. No npm packages are needed.</summary>
    [Fact]
    public async Task ScriptsBehaveInNode()
    {
        string? node = FindNode();
        if (node is null) return;
        string web = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        ProcessStartInfo info = new(node) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "pwa.test.cjs"));
        info.ArgumentList.Add(web);
        using Process process = Process.Start(info)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(process.ExitCode == 0, await output + await error);
        Assert.Contains("pwa tests passed", await output);
    }

    internal static string? FindNode() =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)
            .Select(folder => Path.Combine(folder.Trim('"'), "node.exe"))
            .FirstOrDefault(File.Exists);

    private static HttpClient Client(PairingSession session, Uri origin, out HttpClientHandler handler)
    {
        string fingerprint = session.Certificate.GetCertHashString(HashAlgorithmName.SHA256);
        handler = new HttpClientHandler
        {
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate?.GetCertHashString(HashAlgorithmName.SHA256) == fingerprint
        };
        return new HttpClient(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(5) };
    }

    private static async Task<(int Width, int Height)> PngSize(HttpClient http, string path)
    {
        using HttpResponseMessage response = await http.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        byte[] png = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(png, 12, 4));
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
    }
}
