using MJCS.Delvionics.Core;
using Grpc.Core;
using Grpc.Net.Client;
using Sc.Game.Telemetry.V1;
using System.Runtime.CompilerServices;

namespace MJCS.Delvionics.Game;

/// <summary>
/// Authenticated client for the game-hosted service on the same PC.
/// A single stream owns the current allowlist. One user tap issues at most one RPC.
/// </summary>
public sealed class GameClient : IGameClient
{
    private readonly GrpcChannel channel;
    private readonly GameTelemetryService.GameTelemetryServiceClient service;
    private readonly string bearer;
    private volatile HashSet<string>? allowed;
    private int streaming;

    /// <summary>Connect on first use with a telemetry passphrase from the game's Comms settings.</summary>
    /// <exception cref="ArgumentException">The trimmed passphrase is not 1–128 printable ASCII characters.</exception>
    public GameClient(string passphrase) : this(passphrase, null) { }

    // Tests substitute an in-memory HTTP/2 peer. Production never sends the game secret off loopback.
    internal GameClient(string passphrase, HttpMessageHandler? handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passphrase);
        if (!IsValidPassphrase(passphrase))
            throw new ArgumentException("Expected 1–128 printable ASCII characters.", nameof(passphrase));
        string secret = passphrase.Trim();

        bearer = "Bearer " + secret;
        channel = GrpcChannel.ForAddress("http://127.0.0.1:2942", new GrpcChannelOptions
        {
            HttpHandler = handler ?? new SocketsHttpHandler
            {
                UseProxy = false,
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(5)
            },
            DisposeHttpClient = true,
            MaxReceiveMessageSize = 1024 * 1024,
            ThrowOperationCanceledOnCancellation = true
        });
        service = new GameTelemetryService.GameTelemetryServiceClient(channel);
    }

    /// <summary>Check the same rule the constructor enforces, so a desktop prompt can validate before connecting.</summary>
    /// <param name="passphrase">Candidate telemetry passphrase. Surrounding whitespace is ignored.</param>
    /// <returns>True when the trimmed value has 1–128 printable ASCII characters.</returns>
    public static bool IsValidPassphrase(string? passphrase)
    {
        string secret = passphrase?.Trim() ?? string.Empty;
        return secret.Length is > 0 and <= 128 && secret.All(character => character is >= ' ' and <= '~');
    }

    /// <summary>
    /// Fetch the action catalog, then yield complete samples. The owner decides whether to
    /// reconnect after an RPC error. A fresh stream also resets the tracked contract.
    /// </summary>
    public async IAsyncEnumerable<DeckState> StreamAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref streaming, 1) != 0)
            throw new InvalidOperationException("A game stream is already active.");

        try
        {
            ListTriggerableActionsResponse catalog = await service.ListTriggerableActionsAsync(
                new ListTriggerableActionsRequest(), Options(cancellationToken));
            HashSet<string> names = catalog.Actions.Select(action => action.ActionName)
                .Where(name => !string.IsNullOrWhiteSpace(name)).ToHashSet(StringComparer.Ordinal);
            string[] actions = names.Order(StringComparer.Ordinal).ToArray();
            TelemetryMapper mapper = new();
            using AsyncServerStreamingCall<TelemetryStreamResponse> stream = service.TelemetryStream(
                new TelemetryStreamRequest(), Options(cancellationToken, streamingCall: true));
            ulong? lastSequence = null;
            await foreach (TelemetryStreamResponse frame in stream.ResponseStream.ReadAllAsync(cancellationToken))
            {
                // A resent frame does not refresh the relay's freshness deadline.
                // Keep this per stream so reconnecting accepts the first sequence, including zero.
                FrameHeader header = frame.Header ?? throw new InvalidDataException("Expected a telemetry header.");
                if (lastSequence == header.Sequence) continue;
                DeckState sample = mapper.Map(frame, actions);
                lastSequence = header.Sequence;
                // Only a valid first sample enables actions. The externally visible array
                // is separate from the server-side allowlist.
                allowed = names;
                yield return sample;
            }
        }
        finally
        {
            allowed = null;
            Volatile.Write(ref streaming, 0);
        }
    }

    /// <summary>
    /// Send one exact, case-sensitive action. Failures are never retried. The game's explanation is kept in
    /// <see cref="ActionResult.Detail"/> for the PC and never echoed to browsers.
    /// </summary>
    public async Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (allowed?.Contains(name) != true)
            return new ActionResult(false, "Action unavailable in this session.");

        try
        {
            TriggerGameActionResponse response = await service.TriggerGameActionAsync(
                new TriggerGameActionRequest { ActionName = name }, Options(cancellationToken));
            ActionResult result = response.Status switch
            {
                TriggerGameActionStatus.Ok => new ActionResult(true, "Action accepted."),
                TriggerGameActionStatus.MapInactive => new ActionResult(false, "Action inactive in this seat or mode."),
                TriggerGameActionStatus.RateLimited => new ActionResult(false, "Action rate limited. Wait a moment."),
                TriggerGameActionStatus.UnknownAction => new ActionResult(false, "Unknown action."),
                TriggerGameActionStatus.Filtered => new ActionResult(false, "Action blocked by the game right now (menu, cutscene or incapacitated)."),
                TriggerGameActionStatus.HoldNotAllowed => new ActionResult(false, "Hold not allowed."),
                TriggerGameActionStatus.Failed => new ActionResult(false, "The game could not perform this action. See Last action on the PC."),
                TriggerGameActionStatus.Unspecified => new ActionResult(false, "The game returned no status. The game version may be newer than Delvionics."),
                _ => new ActionResult(false, $"Action rejected (game status {(int)response.Status}).")
            };
            // The game's own explanation stays on the PC. Browsers only see the fixed text above.
            string reason = Clean(response.Message);
            return result with { Detail = $"{response.Status} ({(int)response.Status}){(reason.Length > 0 ? ": " + reason : string.Empty)}" };
        }
        catch (RpcException exception)
        {
            return new ActionResult(false, $"Game RPC failed ({exception.StatusCode}).") { Detail = $"RPC {exception.StatusCode}" };
        }
    }

    /// <summary>Keep game-supplied text to one short printable line for the desktop window.</summary>
    internal static string Clean(string? text)
    {
        string value = new((text ?? string.Empty).Where(c => !char.IsControl(c) &&
            char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).Take(200).ToArray());
        return value.Trim();
    }

    private CallOptions Options(CancellationToken cancellationToken, bool streamingCall = false) =>
        new(new Metadata { { "authorization", bearer } },
            streamingCall ? null : DateTime.UtcNow.AddSeconds(5), cancellationToken);

    /// <summary>Close the loopback channel and cancel outstanding calls.</summary>
    public void Dispose()
    {
        allowed = null;
        channel.Dispose();
    }
}