using MJCS.Delvionics.Companion.Layouts;
namespace MJCS.Delvionics.Companion.Devices;

/// <summary>Desktop metadata. Neither a secret nor a token fingerprint is displayed.</summary>
public sealed record DeviceInfo(Guid Id, string Name, DateTimeOffset Created, DateTimeOffset LastSeen, DateTimeOffset Expires)
{
    // Keeping layout and credential together makes revocation and expiry a single atomic commit.
    [System.Text.Json.Serialization.JsonInclude]
    internal LayoutSnapshot Dashboard { get; init; } = new(0, null);
}
