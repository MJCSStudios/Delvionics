using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging.Abstractions;
using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Core;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace MJCS.Delvionics.Tests;

/// <summary>Verifies interface restrictions, live-state lifetime and command boundaries without a game.</summary>
public sealed class CompanionTests
{
    /// <summary>The listener accepts only private IPv4 addresses and loopback.</summary>
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.0.99", true)]
    [InlineData("10.4.10.38", true)]
    [InlineData("172.16.0.5", true)]
    [InlineData("172.31.255.2", true)]
    [InlineData("172.15.255.2", false)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.169.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::", false)]
    [InlineData("8.8.8.8", false)]
    public void RestrictNetworkScope(string text, bool allowed)
    {
        IPAddress address = IPAddress.Parse(text);
        Assert.Equal(allowed, PairingSession.IsPrivate(address));
        if (allowed)
            Assert.Equal(address, Assert.Single(PairingSession.Listeners(["--bind", text])));
        else
            Assert.Throws<ArgumentException>(() => PairingSession.Listeners(["--bind", text]));
    }

    /// <summary>A malformed selector must fail closed instead of silently listening everywhere.</summary>
    [Fact]
    public void RejectUnknownSwitches()
    {
        Assert.Throws<ArgumentException>(() => PairingSession.Listeners(["--bind"]));
        Assert.Throws<ArgumentException>(() => PairingSession.Listeners(["--host", "127.0.0.1"]));
        Assert.Throws<ArgumentException>(() => PairingSession.Listeners(["--bind", "not-an-interface"]));
    }

    /// <summary>Frames never trigger gameplay. Missing, wrong-case and stale actions cannot pass.</summary>
    [Fact]
    public async Task OnlyCurrentActionsReachGame()
    {
        using TestGame game = new();
        using GameRelay relay = new(game, NullLogger<GameRelay>.Instance);
        Assert.False((await relay.SendAsync(new("v_lights"), default)).Success);
        await relay.StartAsync(default);
        try
        {
            await game.Connected.Task.WaitAsync(TimeSpan.FromSeconds(4));
            Assert.True(relay.State.Connected);
            Assert.Equal("connected", relay.ConnectionState);
            Assert.False((await relay.SendAsync(new("V_LIGHTS"), default)).Success);
            Assert.False((await relay.SendAsync(new("v_unknown"), default)).Success);
            Assert.False((await relay.SendAsync(new(null!), default)).Success);
            Assert.False((await relay.SendAsync(new("v_lights"), new CancellationToken(true))).Success);
            Assert.Empty(game.Inputs);

            Task<ActionResult> first = relay.SendAsync(new("v_lights"), default);
            Assert.False((await relay.SendAsync(new("v_lights"), default)).Success);
            game.Release.TrySetResult();
            Assert.True((await first).Success);
            Assert.Equal("v_lights", Assert.Single(game.Inputs));
            Assert.Equal("v_lights", relay.LastAction?.Name);
            Assert.True(relay.LastAction?.Success);
            Assert.Equal("PC-only detail", relay.LastAction?.Detail);
        }
        finally
        {
            await relay.StopAsync(default);
        }
        Assert.False(relay.State.Connected);
        Assert.Equal("waiting", relay.ConnectionState);
        Assert.Empty(relay.State.Actions);
        Assert.False((await relay.SendAsync(new("v_lights"), default)).Success);
        Assert.Single(game.Inputs);
    }

    /// <summary>Authentication failures stop the worker rather than resending the same bad credential.</summary>
    [Fact]
    public async Task RejectedPassphraseStopsReconnect()
    {
        using TestGame game = new() { FirstFailure = StatusCode.Unauthenticated };
        using GameRelay relay = new(game, NullLogger<GameRelay>.Instance);
        await relay.StartAsync(default);
        try
        {
            await relay.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(4));
            Assert.Equal(1, game.StreamAttempts);
            Assert.False(relay.State.Connected);
            Assert.Equal("rejected", relay.ConnectionState);
        }
        finally
        {
            await relay.StopAsync(default);
        }
    }

    /// <summary>Transient connection errors retry only the stream and never replay commands.</summary>
    [Fact]
    public async Task TransientFailureReconnectsWithoutActions()
    {
        using TestGame game = new() { FirstFailure = StatusCode.Unavailable };
        using GameRelay relay = new(game, NullLogger<GameRelay>.Instance);
        await relay.StartAsync(default);
        try
        {
            await game.Connected.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(2, game.StreamAttempts);
            Assert.True(relay.State.Connected);
            Assert.Empty(game.Inputs);
        }
        finally
        {
            await relay.StopAsync(default);
        }
    }

    /// <summary>A real loopback TLS request verifies the pinned certificate and authenticated endpoints.</summary>
    [Fact]
    public async Task LoopbackRequiresCurrentPairing()
    {
        IPAddress[] addresses = PairingSession.Listeners([]);
        Assert.Equal(IPAddress.Loopback, Assert.Single(addresses));
        using PairingSession session = new(addresses);
        using PairingSession replacement = new(addresses);
        using TestGame game = new();
        await using WebApplication app = CompanionHost.Build(game, session, addresses, 0);
        await app.StartAsync();
        try
        {
            Uri origin = new(Assert.Single(app.Urls));
            string[] code = session.PairingCode(addresses[0], origin.Port).Split('#');
            Assert.Equal(origin, new Uri(code[0]));
            Assert.False(replacement.Authorizes("Bearer " + code[2]));
            Assert.False(session.Authorizes("Bearer " + code[2] + ", Bearer bad"));
            using HttpClientHandler handler = new()
            {
                UseProxy = false,
                AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                    certificate?.GetCertHashString(HashAlgorithmName.SHA256) == code[1]
            };
            using HttpClient client = new(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(5) };
            using HttpResponseMessage denied = await client.GetAsync("/state");
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            using HttpResponseMessage deniedDiagnostics = await client.GetAsync("/diagnostics");
            Assert.Equal(HttpStatusCode.Unauthorized, deniedDiagnostics.StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");
            using HttpResponseMessage refused = await client.PostAsJsonAsync("/action", new ActionRequest("v_lights"));
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.Empty(game.Inputs);

            await game.Connected.Task.WaitAsync(TimeSpan.FromSeconds(4));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", code[2]);
            using HttpResponseMessage current = await client.GetAsync("/state");
            Assert.True(current.Headers.CacheControl?.NoStore);
            DeckState? snapshot = await current.Content.ReadFromJsonAsync<DeckState>();
            Assert.True(snapshot?.Connected);
            using HttpResponseMessage diagnostics = await client.GetAsync("/diagnostics");
            Assert.True(diagnostics.Headers.CacheControl?.NoStore);
            using System.Text.Json.JsonDocument diagnosticData = System.Text.Json.JsonDocument.Parse(await diagnostics.Content.ReadAsStringAsync());
            Assert.Equal(2, diagnosticData.RootElement.EnumerateObject().Count());
            Assert.Equal("connected", diagnosticData.RootElement.GetProperty("telemetry").GetString());
            Assert.Equal(1, diagnosticData.RootElement.GetProperty("availableActions").GetInt32());
            game.Release.TrySetResult();
            using HttpResponseMessage accepted = await client.PostAsJsonAsync("/action", new ActionRequest("v_lights"));
            Assert.DoesNotContain("PC-only detail", await accepted.Content.ReadAsStringAsync());
            ActionResult? result = await accepted.Content.ReadFromJsonAsync<ActionResult>();
            Assert.True(result?.Success);
            Assert.Equal("v_lights", Assert.Single(game.Inputs));
        }
        finally
        {
            await app.StopAsync();
        }
    }

    /// <summary>A companion without a game passphrase explains that telemetry is disabled.</summary>
    [Fact]
    public void DiagnosticsIdentifyMissingPassphrase()
    {
        using NoGameClient game = new();
        using GameRelay relay = new(game, NullLogger<GameRelay>.Instance);
        Assert.Equal("needs-passphrase", relay.ConnectionState);
    }

    /// <summary>Simulates a stream and one in-flight command without introducing timing sleeps.</summary>
    private sealed class TestGame : IGameClient
    {
        internal TaskCompletionSource Connected { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<string> Inputs { get; } = [];
        internal StatusCode? FirstFailure { get; init; }
        internal int StreamAttempts { get; private set; }

        public async IAsyncEnumerable<DeckState> StreamAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (++StreamAttempts == 1 && FirstFailure is StatusCode code)
                throw new RpcException(new Status(code, "Synthetic stream failure"));

            yield return new DeckState { Connected = true, Actions = ["v_lights"] };
            Connected.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        public async Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken)
        {
            Inputs.Add(name);
            await Release.Task.WaitAsync(cancellationToken);
            return new(true, "accepted") { Detail = "PC-only detail" };
        }

        public void Dispose() { }
    }
}

