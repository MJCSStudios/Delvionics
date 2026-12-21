using System.Net;

namespace MJCS.Delvionics.Companion.Networking;

/// <summary>Public description of the local certificate authority for display. Contains no key material.</summary>
/// <param name="Subject">Distinguished name shown on the phone.</param>
/// <param name="Fingerprint">SHA-256 of the CA certificate as colon-separated pairs, to compare on the phone.</param>
/// <param name="Addresses">The only IP addresses the CA may sign for.</param>
/// <param name="NotAfter">CA expiry.</param>
public sealed record AuthorityInfo(string Subject, string Fingerprint, IReadOnlyList<IPAddress> Addresses, DateTimeOffset NotAfter);
