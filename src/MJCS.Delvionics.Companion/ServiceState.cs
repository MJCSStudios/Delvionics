using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
namespace MJCS.Delvionics.Companion;

/// <summary>Whether the HTTPS dashboard is listening.</summary>
public enum ServiceState
{
	/// <summary>Not started, or stopped after quit.</summary>
	Stopped = 0,
	/// <summary>Binding listeners.</summary>
	Starting = 1,
	/// <summary>Serving the dashboard.</summary>
	Running = 2,
	/// <summary>The last start failed. See <see cref="CompanionStatus.Error"/>.</summary>
	Failed = 3
}