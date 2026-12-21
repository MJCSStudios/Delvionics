using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using Grpc.Core;

namespace MJCS.Delvionics.Companion;

/// <summary>Shares one live game connection across devices and forwards individual player requests.</summary>
public sealed class GameRelay(IGameClient game, ILogger<GameRelay> logger) : BackgroundService
{
    private volatile DeckState state = new();
    private volatile bool rejected;
    private volatile ActionReport? lastAction;
    private TaskCompletionSource changed = NewSignal();
    private int busy;

    /// <summary>Latest complete sample, reset to offline on disconnect or timeout.</summary>
    public DeckState State => state;

    /// <summary>
    /// Completes when <see cref="State"/> is next replaced. Read this before <see cref="State"/> so a change
    /// between the two reads is never missed. Browser streams wait on it instead of polling.
    /// </summary>
    public Task NextChange => Volatile.Read(ref changed).Task;

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Replace the shared sample and wake every waiting stream once.</summary>
    private void Publish(DeckState next)
    {
        state = next;
        Interlocked.Exchange(ref changed, NewSignal()).TrySetResult();
    }

    /// <summary>The most recent action that reached the game, for the desktop window. Null before the first one.</summary>
    public ActionReport? LastAction => lastAction;

    /// <summary>True after the game explicitly refused the passphrase. The worker stops until restarted.</summary>
    public bool Rejected => rejected;

    /// <summary>Sanitized connection status for paired browsers; never includes credentials or raw errors.</summary>
    public string ConnectionState => game is NoGameClient ? "needs-passphrase" :
        rejected ? "rejected" : state.Connected ? "connected" : "waiting";

    /// <summary>Reconnects with bounded backoff. Never retries an action or stores a history.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Telemetry is off. Stay offline without retrying until the host restarts with a real client.
        if (game is NoGameClient) return;
        int seconds = 1;
        while (!stoppingToken.IsCancellationRequested)
        {
            using CancellationTokenSource session = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            try
            {
                session.CancelAfter(TimeSpan.FromSeconds(10));
                await foreach (DeckState sample in game.StreamAsync(session.Token))
                {
                    session.Token.ThrowIfCancellationRequested();
                    if (!state.Connected && sample.Connected)
                        logger.LogInformation("Game telemetry connected.");

                    Publish(sample);
                    seconds = 1;
                    // A silent stream must not keep stale buttons enabled indefinitely.
                    session.CancelAfter(TimeSpan.FromSeconds(5));
                }
            }
            catch (RpcException error) when (error.StatusCode == StatusCode.Unauthenticated)
            {
                // Surface the refusal to the desktop tray. Resending the same credential cannot succeed.
                rejected = true;
                logger.LogWarning("Game rejected the telemetry passphrase. Restart with the current phrase.");
                return;
            }
            catch (Exception error) when (error is RpcException or OperationCanceledException
                                           or InvalidDataException or HttpRequestException)
            {
                // Raw RPC errors can contain metadata. Only log the connection state.
            }
            finally
            {
                Publish(new DeckState());
            }

            if (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Game telemetry offline. Reconnecting in {Seconds}s.", seconds);
                await Task.Delay(TimeSpan.FromSeconds(seconds), stoppingToken);
                seconds = Math.Min(30, seconds * 2);
            }
        }
    }

    /// <summary>Accepts only exact game-advertised names. Rejects concurrent input instead of queuing it.</summary>
    public async Task<ActionResult> SendAsync(ActionRequest request, CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
            return new(false, "Another action is in progress.");

        try
        {
            DeckState snapshot = state;
            if (!snapshot.Connected)
                return new(false, "Game offline.");
            if (string.IsNullOrWhiteSpace(request.Name) ||
                !snapshot.Actions.Contains(request.Name, StringComparer.Ordinal))
                return new(false, "Action unavailable.");

            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            timeout.Token.ThrowIfCancellationRequested();
            ActionResult result = await game.TriggerAsync(request.Name, timeout.Token);
            lastAction = new ActionReport(DateTimeOffset.Now, request.Name, result.Success, result.Message, result.Detail);
            return result;
        }
        catch (Exception error) when (error is OperationCanceledException or RpcException or HttpRequestException)
        {
            lastAction = new ActionReport(DateTimeOffset.Now, request.Name ?? string.Empty, false, "No confirmation within two seconds.", error.GetType().Name);
            return new(false, "No confirmation. Check the game before pressing again.");
        }
        finally
        {
            Volatile.Write(ref busy, 0);
        }
    }
}

/// <summary>Desktop-only record of one forwarded action, including the game's sanitized explanation.</summary>
/// <param name="At">Local time the result arrived.</param>
/// <param name="Name">Action name sent to the game.</param>
/// <param name="Success">Whether the game accepted it.</param>
/// <param name="Message">The text the browser was shown.</param>
/// <param name="Detail">Game status and reason, or the failure type. Never sent to browsers.</param>
public sealed record ActionReport(DateTimeOffset At, string Name, bool Success, string Message, string? Detail);
