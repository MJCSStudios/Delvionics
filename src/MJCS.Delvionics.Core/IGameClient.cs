namespace MJCS.Delvionics.Core;

/// <summary>PC-side game session boundary.</summary>
public interface IGameClient : IDisposable
{
	/// <summary>Open a new session and yield its samples until cancellation or disconnect.</summary>
	IAsyncEnumerable<DeckState> StreamAsync(CancellationToken cancellationToken);

	/// <summary>Request a single action without retrying.</summary>
	Task<ActionResult> TriggerAsync(string name, CancellationToken cancellationToken);
}