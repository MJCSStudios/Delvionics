using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Core;
using System.Net;
using System.Security.Cryptography;

namespace MJCS.Delvionics.Companion.Hosting;

/// <summary>
/// Owns the ASP.NET Core host for the desktop app. The pairing session, TLS identity and device registry outlive
/// restarts, so entering a new telemetry passphrase does not invalidate paired browsers.
/// </summary>
public sealed class CompanionRuntime(PairingSession session, DeviceStore devices, IPAddress[] addresses, int port) : IAsyncDisposable
{
    // Internal awaits use ConfigureAwait(false) so a UI thread may block on disposal without deadlocking.
    private readonly SemaphoreSlim gate = new(1, 1);
    private bool disposed;
    private WebApplication? app;
    private IGameClient? game;
    private GameRelay? relay;
    private int boundPort;
    private volatile ServiceState service = ServiceState.Stopped;
    private volatile string? error;

    /// <summary>Shared pairing state for links, certificate and PIN.</summary>
    public PairingSession Session => session;

    /// <summary>Remembered browsers, managed from the desktop.</summary>
    public DeviceStore Devices => devices;

    /// <summary>Configured listener addresses, loopback first.</summary>
    public IReadOnlyList<IPAddress> Addresses => addresses;

    /// <summary>Current state for display. Cheap enough to poll once per second.</summary>
    public CompanionStatus Status
    {
        get
        {
            GameRelay? current = relay;
            TelemetryState telemetry = current is null || game is NoGameClient ? TelemetryState.NeedsPassphrase
                : current.Rejected ? TelemetryState.Rejected
                : current.State.Connected ? TelemetryState.Connected
                : TelemetryState.Waiting;
            return new CompanionStatus(service, telemetry, error, devices.List().Length, session.Pin.IsActive, session.Pin.Expires,
                current?.LastAction, current?.State.Ship ?? string.Empty);
        }
    }

    /// <summary>One entry per listener. Uses the bound port when the configured port was zero.</summary>
    public IReadOnlyList<PairingLink> Links()
    {
        string fingerprint = Format(session.Certificate.GetCertHashString(HashAlgorithmName.SHA256));
        return
        [
	        .. addresses.Select(address =>
	        {
		        string[] parts = session.PairingCode(address, boundPort != 0 ? boundPort : port).Split('#');
		        return new PairingLink(address, new Uri(parts[0] + "/"), fingerprint, $"{parts[0]}/#{parts[2]}");
	        })
        ];
    }

    /// <summary>Start, or restart with a different game client. Takes ownership of <paramref name="client"/>.</summary>
    /// <returns>Null on success, otherwise a message suitable for the operator.</returns>
    public async Task<string?> StartAsync(IGameClient client, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync().ConfigureAwait(false);
            game = client;
            service = ServiceState.Starting;
            error = null;
            await LaunchAsync(client, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception failure) when (Describe(failure) is { } message)
        {
            game?.Dispose();
            game = null;
            service = ServiceState.Failed;
            error = message;
            return message;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Listen on other addresses, keeping the game client and every pairing. Returns to the previous addresses on failure.
    /// Before the dashboard has started, this only changes where it will listen.
    /// </summary>
    /// <returns>Null on success, otherwise a message suitable for the operator.</returns>
    public async Task<string?> RebindAsync(IPAddress[] next)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return null;
            IPAddress[] previous = addresses;
            IGameClient? client = game;
            await StopHostAsync().ConfigureAwait(false);
            try
            {
                await MoveAsync(next, client).ConfigureAwait(false);
                return null;
            }
            catch (Exception failure) when (Describe(failure) is { } message)
            {
                try
                {
                    await MoveAsync(previous, client).ConfigureAwait(false);
                }
                catch (Exception second) when (Describe(second) is { } fatal)
                {
                    game?.Dispose();
                    game = null;
                    service = ServiceState.Failed;
                    error = fatal;
                }
                return message;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task MoveAsync(IPAddress[] target, IGameClient? client)
    {
        session.ChangeAddresses(target);
        addresses = target;
        if (client is null) return;
        service = ServiceState.Starting;
        error = null;
        await LaunchAsync(client, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task LaunchAsync(IGameClient client, CancellationToken cancellationToken)
    {
        WebApplication next = CompanionHost.Build(client, session, addresses, port, devices);
        try
        {
            await next.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await next.DisposeAsync().ConfigureAwait(false);
            throw;
        }
        app = next;
        relay = next.Services.GetRequiredService<GameRelay>();
        if (port == 0)
            boundPort = new Uri(next.Urls.First()).Port;
        service = ServiceState.Running;
    }

    /// <summary>Stop listening and dispose the game client. Remembered devices stay valid.</summary>
    public async Task StopAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopCoreAsync().ConfigureAwait(false);
            service = ServiceState.Stopped;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task StopCoreAsync()
    {
        await StopHostAsync().ConfigureAwait(false);
        game?.Dispose();
        game = null;
    }

    private async Task StopHostAsync()
    {
        WebApplication? current = app;
        app = null;
        relay = null;
        if (current is not null)
        {
            // Bound the wait so quitting never hangs on a slow browser connection.
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
            try
            {
                await current.StopAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            await current.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Translate expected startup failures into operator guidance without echoing secrets or raw exception text.</summary>
    public static string? Describe(Exception failure) => failure switch
    {
        System.Text.Json.JsonException => "Check devices.json and lan.json. Use a JSON object with an Adapter string.",
        CryptographicException => "Cannot open the local certificate. Check your Windows account and tls.dpapi.",
        ArgumentException => "Check --bind <private IPv4> and the telemetry passphrase (1–128 printable ASCII characters).",
        IOException => "Could not start HTTPS. Check the selected interface and whether port 7443 is free. Another program may be using it.",
        UnauthorizedAccessException => "Windows denied access to a Delvionics file. Check folder permissions.",
        _ => null
    };

    /// <summary>Group a hex digest into colon-separated byte pairs.</summary>
    public static string Format(string hex) => string.Join(':', Enumerable.Range(0, hex.Length / 2).Select(i => hex.Substring(i * 2, 2)));

    /// <summary>Stop the host. The caller disposes the pairing session.</summary>
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await StopAsync().ConfigureAwait(false);
    }
}