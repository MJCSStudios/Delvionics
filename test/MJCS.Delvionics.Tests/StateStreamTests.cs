using Microsoft.AspNetCore.Builder;
using MJCS.Delvionics.Companion.Compatibility;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Core;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;

namespace MJCS.Delvionics.Tests;

/// <summary>GET /events pushes changed samples over real loopback HTTPS and ends on revocation or shutdown.</summary>
public sealed class StateStreamTests
{
    /// <summary>Unauthenticated streams are refused. Paired streams get the current state, then only real changes.</summary>
    [Fact]
    public async Task PushesOnlyChangedSamples()
    {
        await using Host host = await Host.StartAsync();
        using (HttpResponseMessage denied = await host.Http.GetAsync("/events"))
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        using HttpRequestMessage request = new(HttpMethod.Get, "/events");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.Token);
        using HttpResponseMessage response = await host.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync());

        // The stream opens with the current (offline) snapshot, so the page never waits for the next sample.
        Assert.False((await NextEvent(reader)).GetProperty("connected").GetBoolean());

        await host.Game.Samples.Writer.WriteAsync(Sample(248));
        JsonElement live = await NextEvent(reader);
        Assert.True(live.GetProperty("connected").GetBoolean());
        Assert.Equal(248, live.GetProperty("speed").GetDouble());
        Assert.Equal("v_lights", live.GetProperty("actions")[0].GetString());

        // A repeated identical sample is not sent. The next event is the real change.
        await host.Game.Samples.Writer.WriteAsync(Sample(248));
        await Task.Delay(300);
        await host.Game.Samples.Writer.WriteAsync(Sample(250));
        Assert.Equal(250, (await NextEvent(reader)).GetProperty("speed").GetDouble());
    }

    /// <summary>Current and historical credentials survive periodic revalidation until the desktop revokes them.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task RevocationClosesStream(bool oldHeader, bool oldCookie)
    {
        await using Host host = await Host.StartAsync();
        string secret = host.Devices.Register("Tablet");
        using HttpRequestMessage request = new(HttpMethod.Get, "/events");
        request.Headers.Add("Cookie", $"{(oldCookie ? LegacyBranding.DeviceCookie : DeviceEndpoints.Cookie)}={secret}");
        request.Headers.Add(oldHeader ? LegacyBranding.RequestHeader : "X-Delvionics", "1");
        using HttpResponseMessage response = await host.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync());
        await NextEvent(reader);

        // Cross at least one credential recheck before publishing a distinct sample.
        // A legacy cookie that authenticates only once would already have closed this response.
        await Task.Delay(StateStream.Recheck + StateStream.MinimumInterval * 2);
        await host.Game.Samples.Writer.WriteAsync(Sample(248));
        Assert.Equal(248, (await NextEvent(reader)).GetProperty("speed").GetDouble());
        Assert.Single(host.Devices.List());
        Assert.True(host.Devices.Revoke(Assert.Single(host.Devices.List()).Id));
        Stopwatch timer = Stopwatch.StartNew();
        Assert.True(await EndOfStream(reader));
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(4), timer.Elapsed.ToString());
    }

    /// <summary>Revalidation cannot downgrade to a second, still-valid historical cookie after the current credential is revoked.</summary>
    [Fact]
    public async Task CurrentCookieRetainsPrecedenceDuringRevalidation()
    {
        await using Host host = await Host.StartAsync();
        string current = host.Devices.Register("Current tablet");
        string previous = host.Devices.Register("Historical tablet");
        using HttpRequestMessage request = new(HttpMethod.Get, "/events");
        request.Headers.Add("Cookie", $"{DeviceEndpoints.Cookie}={current}; {LegacyBranding.DeviceCookie}={previous}");
        request.Headers.Add("X-Delvionics", "1");
        using HttpResponseMessage response = await host.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync());
        await NextEvent(reader);
        Assert.True(host.Devices.Revoke(host.Devices.Find(current)!.Id));
        Assert.NotNull(host.Devices.Find(previous));
        Assert.True(await EndOfStream(reader));
    }

    /// <summary>Quitting the companion ends open streams instead of waiting for browsers to disconnect.</summary>
    [Fact]
    public async Task ShutdownEndsStream()
    {
        Host host = await Host.StartAsync();
        using HttpRequestMessage request = new(HttpMethod.Get, "/events");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.Token);
        using HttpResponseMessage response = await host.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync());
        await NextEvent(reader);

        Stopwatch timer = Stopwatch.StartNew();
        await host.DisposeAsync();
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(3), timer.Elapsed.ToString());
        Assert.True(await EndOfStream(reader));
    }

    private static DeckState Sample(double speed) => new() { Connected = true, Speed = speed, Ship = "Test vessel", Actions = ["v_lights"] };

    /// <summary>Read one Server-Sent Event, skipping comments and retry hints, and return its JSON data.</summary>
    private static async Task<JsonElement> NextEvent(StreamReader reader)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        string data = string.Empty;
        while (true)
        {
            string? line = await reader.ReadLineAsync(timeout.Token);
            Assert.NotNull(line);
            if (line.StartsWith("data: ", StringComparison.Ordinal))
                data += line[6..];
            else if (line.Length == 0 && data.Length > 0)
                return JsonDocument.Parse(data).RootElement.Clone();
        }
    }

    private static async Task<bool> EndOfStream(StreamReader reader)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        try
        {
            while (await reader.ReadLineAsync(timeout.Token) is not null)
            {
            }
            return true;
        }
        catch (IOException)
        {
            // An aborted HTTP/1.1 response surfaces as an I/O error. That also ends the stream.
            return true;
        }
    }

    /// <summary>Loopback HTTPS companion with a game whose samples the test controls.</summary>
    private sealed class Host : IAsyncDisposable
    {
        private readonly PairingSession session;
        private readonly WebApplication app;
        private readonly HttpClientHandler handler;
        private bool disposed;

        private Host(PairingSession session, WebApplication app, ScriptedGame game, DeviceStore devices)
        {
            this.session = session;
            this.app = app;
            Game = game;
            Devices = devices;
            Uri origin = new(app.Urls.First());
            string[] parts = session.PairingCode(IPAddress.Loopback, origin.Port).Split('#');
            Token = parts[2];
            handler = new HttpClientHandler
            {
                UseProxy = false,
                UseCookies = false,
                ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                    certificate?.GetCertHashString(HashAlgorithmName.SHA256) == parts[1]
            };
            Http = new HttpClient(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(30) };
        }

        internal HttpClient Http { get; }
        internal ScriptedGame Game { get; }
        internal DeviceStore Devices { get; }
        internal string Token { get; }

        internal static async Task<Host> StartAsync()
        {
            PairingSession session = new([IPAddress.Loopback]);
            ScriptedGame game = new();
            DeviceStore devices = new();
            WebApplication app = CompanionHost.Build(game, session, [IPAddress.Loopback], 0, devices);
            await app.StartAsync();
            return new Host(session, app, game, devices);
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return;
            disposed = true;
            await app.StopAsync();
            await app.DisposeAsync();
            Http.Dispose();
            handler.Dispose();
            session.Dispose();
        }
    }

    /// <summary>Yields exactly the samples the test writes. Never ends on its own.</summary>
    private sealed class ScriptedGame : IGameClient
    {
        internal Channel<DeckState> Samples { get; } = Channel.CreateUnbounded<DeckState>();

        public async IAsyncEnumerable<DeckState> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            while (true)
                yield return await Samples.Reader.ReadAsync(cancellationToken);
        }

        public Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken) =>
            Task.FromResult(new ActionResult(true, "Sent"));

        public void Dispose() { }
    }
}