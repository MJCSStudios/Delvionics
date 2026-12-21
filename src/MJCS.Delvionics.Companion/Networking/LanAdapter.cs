using System.Net;

namespace MJCS.Delvionics.Companion.Networking;

/// <summary>A network the operator can choose in the window.</summary>
/// <param name="Name">Windows adapter name, as stored in lan.json.</param>
/// <param name="Addresses">Private IPv4 addresses.</param>
/// <param name="HasRouter">Whether the adapter has a default gateway.</param>
public sealed record LanAdapter(string Name, IReadOnlyList<IPAddress> Addresses, bool HasRouter);
