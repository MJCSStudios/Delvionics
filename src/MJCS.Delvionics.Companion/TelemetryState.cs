using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
namespace MJCS.Delvionics.Companion;

/// <summary>Game telemetry as seen by the desktop.</summary>
public enum TelemetryState
{
	/// <summary>No telemetry passphrase has been supplied. The dashboard can run without one.</summary>
	NeedsPassphrase = 0,
	/// <summary>Configured, waiting for the game or reconnecting.</summary>
	Waiting = 1,
	/// <summary>Receiving samples.</summary>
	Connected = 2,
	/// <summary>The game refused the passphrase. A new one is required.</summary>
	Rejected = 3
}