using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Net;

namespace MJCS.Delvionics.Companion;

/// <summary>Address details for connecting a browser.</summary>
/// <param name="Address">Listener address.</param>
/// <param name="BaseAddress">HTTPS address to type or bookmark. Contains no secret.</param>
/// <param name="Fingerprint">Certificate SHA-256 as colon-separated pairs, matching browser certificate viewers.</param>
/// <param name="PrivateLink">Base address plus the session token fragment. Shown only as a QR code.</param>
public sealed record PairingLink(IPAddress Address, Uri BaseAddress, string Fingerprint, string PrivateLink)
{
	/// <summary>Phones and tablets need a LAN address. Loopback works only on this PC.</summary>
	public bool IsLan => !IPAddress.IsLoopback(Address);
}