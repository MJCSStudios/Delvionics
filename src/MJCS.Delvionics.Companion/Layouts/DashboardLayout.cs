namespace MJCS.Delvionics.Companion.Layouts;

/// <summary>Portable format without credentials, device identifiers or telemetry.</summary>
internal sealed record DashboardLayout(int Version, DashboardPage[] Pages);
