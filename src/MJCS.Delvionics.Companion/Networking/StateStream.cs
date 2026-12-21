using Microsoft.AspNetCore.Http.Features;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Pairing;
using System.Text.Json;

namespace MJCS.Delvionics.Companion.Networking;

/// <summary>
/// Push telemetry to a paired browser over one long-lived HTTPS response in Server-Sent Events format.
/// The browser reads it with fetch() so the same Authorization and X-Delvionics headers apply as for /state.
/// No token ever appears in a URL, and no client library is needed.
/// </summary>
internal static class StateStream
{
    /// <summary>Coalesce the game's ~20 Hz samples to at most ten browser updates per second.</summary>
    internal static readonly TimeSpan MinimumInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Comment line sent while nothing changes, so clients and proxies can detect a dead connection.</summary>
    internal static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(15);

    /// <summary>How often a remembered-device credential is re-validated, so desktop revocation ends the stream.</summary>
    internal static readonly TimeSpan Recheck = TimeSpan.FromSeconds(1);

    private static readonly byte[] DataPrefix = "data: "u8.ToArray();
    private static readonly byte[] EventEnd = "\n\n"u8.ToArray();
    private static readonly byte[] Heartbeat = ": keepalive\n\n"u8.ToArray();

    /// <summary>Map GET /events. The authentication middleware has already accepted the request.</summary>
    internal static void Map(WebApplication app, PairingSession session, DeviceStore devices) =>
        app.MapGet("/events", (HttpContext context, GameRelay relay, IHostApplicationLifetime lifetime) =>
            RunAsync(context, relay, session, devices, lifetime.ApplicationStopping));

    private static async Task RunAsync(HttpContext context, GameRelay relay, PairingSession session, DeviceStore devices, CancellationToken stopping)
    {
        // End the response when the browser leaves or the companion quits, so shutdown never waits on open tabs.
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping);
        CancellationToken token = linked.Token;
        string bearer = context.Request.Headers.Authorization.ToString();
        string? cookie = context.Request.Cookies[DeviceEndpoints.Cookie];

        context.Response.ContentType = "text/event-stream";
        context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        Stream body = context.Response.Body;
        byte[]? last = null;
        DateTimeOffset lastWrite = DateTimeOffset.UtcNow;
        DateTimeOffset lastCheck = lastWrite;
        try
        {
            // Ask EventSource-compatible clients to wait two seconds before reconnecting.
            await body.WriteAsync("retry: 2000\n\n"u8.ToArray(), token);
            await body.FlushAsync(token);
            while (!token.IsCancellationRequested)
            {
                // Take the signal before reading the state so a change in between is not lost.
                Task next = relay.NextChange;
                DateTimeOffset now = DateTimeOffset.UtcNow;
                if (now - lastCheck >= Recheck)
                {
                    if (!session.Authorizes(bearer) && devices.Find(cookie) is null)
                        return;
                    lastCheck = now;
                }

                byte[] json = JsonSerializer.SerializeToUtf8Bytes(relay.State, JsonSerializerOptions.Web);
                if (last is null || !json.AsSpan().SequenceEqual(last))
                {
                    // Identical samples are skipped. Only real changes cost bandwidth and battery.
                    await body.WriteAsync(DataPrefix, token);
                    await body.WriteAsync(json, token);
                    await body.WriteAsync(EventEnd, token);
                    await body.FlushAsync(token);
                    last = json;
                    lastWrite = now;
                    await Task.Delay(MinimumInterval, token);
                    continue;
                }
                if (now - lastWrite >= KeepAlive)
                {
                    await body.WriteAsync(Heartbeat, token);
                    await body.FlushAsync(token);
                    lastWrite = now;
                }
                try
                {
                    // Wake on the next sample, or after Recheck to re-validate the credential and send heartbeats.
                    await next.WaitAsync(Recheck, token);
                }
                catch (TimeoutException)
                {
                }
            }
        }
        catch (Exception error) when (error is OperationCanceledException or IOException)
        {
            // The browser disconnected or the companion is stopping. Nothing to report.
        }
    }
}