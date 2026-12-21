namespace MJCS.Delvionics.Companion.Networking;

/// <summary>The parts of a Windows Firewall rule that decide access.</summary>
internal sealed record FirewallRule(bool Enabled, bool Inbound, bool Allow, int Protocol, string? Ports, string? Application, int Profiles);
