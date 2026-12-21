using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
namespace MJCS.Delvionics.Companion;

/// <summary>Stands in for the game when no telemetry passphrase is known, so the dashboard still runs and pairs devices.</summary>
public sealed class NoGameClient : IGameClient
{
    /// <summary>Yields nothing. <see cref="GameRelay"/> never opens a session with this client.</summary>
    public async IAsyncEnumerable<DeckState> StreamAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        yield break;
    }

    /// <summary>Always refuses. Without telemetry there is nothing to send to.</summary>
    public Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(new ActionResult(false, "Game offline."));

    /// <inheritdoc />
    public void Dispose() { }
}
