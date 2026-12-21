namespace MJCS.Delvionics.Companion.Networking;

/// <summary>Whether phones can reach this executable through Windows Firewall.</summary>
public enum FirewallState
{
    /// <summary>Not read yet, or a change is in progress.</summary>
    Checking,
    /// <summary>The rules could not be read, or this is not the published executable.</summary>
    Unknown,
    /// <summary>No rule allows this executable.</summary>
    NotAllowed,
    /// <summary>A rule blocks this executable. Block rules win over allow rules.</summary>
    Blocked,
    /// <summary>Allowed on private networks.</summary>
    Allowed,
    /// <summary>Allowed on private networks, but no connected network is private.</summary>
    PublicNetwork
}
