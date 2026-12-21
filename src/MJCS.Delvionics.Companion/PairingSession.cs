using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Net;

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace MJCS.Delvionics.Companion;

/// <summary>Owns the TLS handle and a separate process-lifetime pairing secret.</summary>
public sealed class PairingSession : IDisposable
{
    private readonly string token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
    private readonly byte[] expected;
    private IPAddress[] addresses;
    private readonly string? directory;
    private readonly Lock gate = new();
    // Replaced certificates stay alive until disposal so in-flight handshakes never see a disposed key.
    private readonly List<X509Certificate2> retired = [];
    private volatile X509Certificate2 certificate;

    /// <summary>Use an isolated certificate by default, or persist it for the current Windows user.</summary>
    public PairingSession(IEnumerable<IPAddress> addresses, string? directory = null)
    {
        expected = Encoding.ASCII.GetBytes("Bearer " + token);
        this.addresses = addresses.ToArray();
        this.directory = directory;
        certificate = TlsIdentity.Open(this.addresses, directory, DateTimeOffset.UtcNow, out string? warning);
        CertificateWarning = warning;
    }

    /// <summary>
    /// The current server certificate. Kestrel reads it for every new TLS handshake, so a replacement applies to
    /// new connections without restarting. No system trust-store changes are made.
    /// </summary>
    public X509Certificate2 Certificate => certificate;

    /// <summary>Why the local CA is not in use although it exists, or null.</summary>
    public string? CertificateWarning { get; private set; }

    /// <summary>True when the current certificate was issued by the Delvionics local CA rather than self-signed.</summary>
    public bool UsesLocalAuthority =>
        !certificate.SubjectName.RawData.AsSpan().SequenceEqual(certificate.IssuerName.RawData);

    /// <summary>Whether local CA management is possible: Windows with a persistent profile folder.</summary>
    public bool CanUseLocalAuthority => directory is not null && OperatingSystem.IsWindows();

    /// <summary>Describe the local CA, or null when none exists.</summary>
    public AuthorityInfo? Authority()
    {
        if (!CanUseLocalAuthority || !OperatingSystem.IsWindows()) return null;
        using X509Certificate2? authority = LocalAuthority.Load(directory);
        return authority is null ? null : LocalAuthority.Describe(authority);
    }

    /// <summary>Create a new local CA for the current addresses and switch to a server certificate issued by it.</summary>
    /// <exception cref="InvalidOperationException">No persistent folder, or not Windows.</exception>
    public void CreateLocalAuthority()
    {
        if (!CanUseLocalAuthority || !OperatingSystem.IsWindows())
            throw new InvalidOperationException("A local certificate authority needs a Windows profile folder.");
        lock (gate)
        {
            LocalAuthority.Create(addresses, directory!, DateTimeOffset.UtcNow);
            Reopen();
        }
    }

    /// <summary>Delete the local CA and return to the built-in self-signed certificate.</summary>
    public void RemoveLocalAuthority()
    {
        if (!CanUseLocalAuthority || !OperatingSystem.IsWindows()) return;
        lock (gate)
        {
            LocalAuthority.Remove(directory!);
            Reopen();
        }
    }

    /// <summary>The CA's public certificate in PEM form, for installing on a phone, or null when none exists.</summary>
    public string? AuthorityPem()
    {
        if (!CanUseLocalAuthority || !OperatingSystem.IsWindows()) return null;
        using X509Certificate2? authority = LocalAuthority.Load(directory);
        return authority is null ? null : LocalAuthority.Pem(authority);
    }

    /// <summary>Renew an expiring CA-issued certificate while running. Returns true when the certificate changed.</summary>
    public bool Renew() => Renew(DateTimeOffset.UtcNow);

    internal bool Renew(DateTimeOffset now)
    {
        lock (gate)
        {
            X509Certificate2 next = TlsIdentity.Open(addresses, directory, now, out string? warning);
            CertificateWarning = warning;
            if (next.RawData.AsSpan().SequenceEqual(certificate.RawData))
            {
                next.Dispose();
                return false;
            }
            Swap(next);
            return true;
        }
    }

    /// <summary>Switch to a certificate for other listener addresses. The pairing secret and PIN stay valid.</summary>
    internal void ChangeAddresses(IPAddress[] next)
    {
        lock (gate)
        {
            IPAddress[] previous = addresses;
            addresses = next;
            try
            {
                Reopen();
            }
            catch
            {
                addresses = previous;
                throw;
            }
        }
    }

    private void Reopen()
    {
        X509Certificate2 next = TlsIdentity.Open(addresses, directory, DateTimeOffset.UtcNow, out string? warning);
        CertificateWarning = warning;
        Swap(next);
    }

    private void Swap(X509Certificate2 next)
    {
        retired.Add(certificate);
        certificate = next;
    }

    /// <summary>Formats the secret for out-of-band transfer to the browser.</summary>
    public string PairingCode(IPAddress address, int port) =>
        $"https://{address}:{port}#{Certificate.GetCertHashString(HashAlgorithmName.SHA256)}#{token}";

    /// <summary>Temporary console challenge, independent of the game credential.</summary>
    public PairingPin Pin { get; } = new(TimeProvider.System);

    /// <summary>Exchange a valid one-time PIN for the browser credential.</summary>
    public string? Exchange(string? code) => Pin.Redeem(code) ? token : null;

    /// <summary>Checks one exact bearer header without accepting duplicate header values.</summary>
    public bool Authorizes(string? header) =>
        header?.Length == expected.Length &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(header), expected);

    /// <summary>Allows only IPv4 loopback and RFC 1918 addresses, never wildcard binds.</summary>
    public static bool IsPrivate(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetwork &&
        address.GetAddressBytes() is [127 or 10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..];

    /// <summary>Defaults to this PC. A LAN listener requires an explicit private IPv4 address.</summary>
    public static IPAddress[] Listeners(string[] args)
    {
        if (args.Length == 0)
            return [IPAddress.Loopback];

        if (args is ["--bind", string ip] && IPAddress.TryParse(ip, out IPAddress? address) && IsPrivate(address))
            return [address];

        throw new ArgumentException("Usage: MJCS.Delvionics.Companion [--bind <private IPv4 address>]");
    }

    /// <summary>Releases the current TLS handle and temporary Windows key container.</summary>
    public void Dispose()
    {
        certificate.Dispose();
        foreach (X509Certificate2 old in retired) old.Dispose();
    }
}




