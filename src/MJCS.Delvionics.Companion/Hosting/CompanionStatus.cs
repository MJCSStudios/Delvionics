using MJCS.Delvionics.Companion.GameIntegration;
namespace MJCS.Delvionics.Companion.Hosting;

/// <summary>Point-in-time status for the tray and window. Contains no secrets.</summary>
public sealed record CompanionStatus(
	ServiceState Service, TelemetryState Telemetry, string? Error, int RememberedDevices, bool PinActive, DateTimeOffset? PinExpires,
	ActionReport? LastAction = null, string Ship = "")
{
	/// <summary>A one-line summary that fits a notification-area tooltip.</summary>
	public string Summary => Service switch
	{
		ServiceState.Failed => "Dashboard stopped",
		ServiceState.Starting => "Starting",
		ServiceState.Stopped => "Stopped",
		_ => Telemetry switch
		{
			TelemetryState.Connected => "Live",
			TelemetryState.Rejected => "Passphrase rejected",
			TelemetryState.NeedsPassphrase => "Running, telemetry off",
			_ => "Waiting for game"
		}
	};
}