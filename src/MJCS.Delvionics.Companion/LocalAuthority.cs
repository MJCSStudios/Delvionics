using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Formats.Asn1;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace MJCS.Delvionics.Companion;

/// <summary>Public description of the local certificate authority for display. Contains no key material.</summary>
/// <param name="Subject">Distinguished name shown on the phone.</param>
/// <param name="Fingerprint">SHA-256 of the CA certificate as colon-separated pairs, to compare on the phone.</param>
/// <param name="Addresses">The only IP addresses the CA may sign for.</param>
/// <param name="NotAfter">CA expiry.</param>
public sealed record AuthorityInfo(string Subject, string Fingerprint, IReadOnlyList<IPAddress> Addresses, DateTimeOffset NotAfter);

/// <summary>
/// A per-PC certificate authority restricted by critical X.509 name constraints to Delvionics's own listener addresses
/// and the reserved name <see cref="ReservedName"/>. It cannot vouch for any public website, so trusting it on a phone
/// only lets that phone trust this PC's dashboard. The private key is stored with Windows DPAPI for the current user,
/// like the existing TLS identity. Nothing is ever added to a Windows or phone trust store by Delvionics.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class LocalAuthority
{
    /// <summary>Encrypted CA certificate and key beside tls.dpapi.</summary>
    internal const string FileName = "ca.dpapi";

    /// <summary>
    /// A DNS name under the reserved .invalid TLD. Listing a permitted DNS subtree stops the CA from signing for
    /// any real host name. Without it, an IP-only constraint would leave DNS names unrestricted.
    /// </summary>
    internal const string ReservedName = "stardeck.invalid";

    /// <summary>CA lifetime. Changing the PC address before then needs a new CA.</summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromDays(3650);

    /// <summary>Server certificate lifetime. Kept within the 398-day limit browsers apply to public certificates.</summary>
    internal static readonly TimeSpan LeafLifetime = TimeSpan.FromDays(397);

    private static readonly byte[] Purpose = "MJCS.StarDeck.CA.v1"u8.ToArray();
    private const string NameConstraintsOid = "2.5.29.30";

    /// <summary>Create a new CA for exactly these addresses, replacing any previous one.</summary>
    internal static void Create(IReadOnlyCollection<IPAddress> addresses, string directory, DateTimeOffset now)
    {
        if (addresses.Count == 0 || addresses.Any(address => !PairingSession.IsPrivate(address)))
            throw new ArgumentException("A local CA can only cover private IPv4 addresses and loopback.", nameof(addresses));

        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        // A neutral, dated name. No user, machine or account details are embedded.
        CertificateRequest request = new($"CN=MJCS Delvionics Local CA {now.UtcDateTime:yyyy-MM-dd}, O=MJCS Delvionics", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(NameConstraints(addresses));
        using X509Certificate2 authority = request.CreateSelfSigned(now.AddMinutes(-5), now + Lifetime);
        byte[] pfx = authority.Export(X509ContentType.Pkcs12);
        try
        {
            Protect(Path.Combine(directory, FileName), pfx);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }
    }

    /// <summary>Load the CA with its signing key, or null when the built-in self-signed mode is active.</summary>
    /// <exception cref="CryptographicException">The file exists but this Windows account cannot decrypt it.</exception>
    internal static X509Certificate2? Load(string? directory)
    {
        string? path = directory is null ? null : Path.Combine(directory, FileName);
        if (path is null || !File.Exists(path)) return null;
        byte[] pfx = ProtectedData.Unprotect(File.ReadAllBytes(path), Purpose, DataProtectionScope.CurrentUser);
        try
        {
            // The CA key only signs in memory. It never needs a persisted Windows key container.
            return X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.EphemeralKeySet);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }
    }

    /// <summary>Delete the CA. The next open falls back to the built-in self-signed certificate.</summary>
    internal static void Remove(string directory) => File.Delete(Path.Combine(directory, FileName));

    /// <summary>Describe a CA for the window.</summary>
    internal static AuthorityInfo Describe(X509Certificate2 authority) => new(
        authority.Subject,
        CompanionRuntime.Format(authority.GetCertHashString(HashAlgorithmName.SHA256)),
        Permitted(authority).Addresses,
        new DateTimeOffset(authority.NotAfter.ToUniversalTime(), TimeSpan.Zero));

    /// <summary>The public CA certificate in PEM form for installing on a phone. Never includes the private key.</summary>
    internal static string Pem(X509Certificate2 authority) => PemEncoding.WriteString("CERTIFICATE", authority.RawData) + "\n";

    /// <summary>True when the CA is valid long enough and its constraints permit every listener address.</summary>
    internal static bool Covers(X509Certificate2 authority, IEnumerable<IPAddress> addresses, DateTimeOffset now, out string? problem)
    {
        problem = null;
        if (authority.NotAfter.ToUniversalTime() <= (now + TimeSpan.FromDays(30)).UtcDateTime)
        {
            problem = "The Delvionics certificate authority has expired or expires within 30 days. Create a new one and install it on each phone.";
            return false;
        }
        HashSet<IPAddress> permitted = [.. Permitted(authority).Addresses];
        IPAddress[] missing = addresses.Where(address => !permitted.Contains(address)).ToArray();
        if (missing.Length > 0)
        {
            problem = $"The Delvionics certificate authority does not cover {string.Join(", ", missing.Select(item => item.ToString()))}. " +
                "Using the built-in certificate. Create a new trusted certificate after fixing the PC address.";
            return false;
        }
        return true;
    }

    /// <summary>Issue a server certificate for the given SAN, signed by the CA. The result carries its own private key.</summary>
    internal static X509Certificate2 Issue(X509Certificate2 authority, X509Extension san, DateTimeOffset now)
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new("CN=MJCS.Delvionics", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(san);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(authority, true, false));
        DateTimeOffset notAfter = now + LeafLifetime;
        DateTimeOffset authorityEnd = new(authority.NotAfter.ToUniversalTime(), TimeSpan.Zero);
        if (notAfter > authorityEnd) notAfter = authorityEnd.AddMinutes(-1);
        byte[] serial = RandomNumberGenerator.GetBytes(16);
        serial[0] &= 0x7F;
        using X509Certificate2 signed = request.Create(authority, now.AddMinutes(-5), notAfter, serial);
        return signed.CopyWithPrivateKey(key);
    }

    /// <summary>True when <paramref name="leaf"/> chains to exactly this CA. Revocation does not apply to a private CA.</summary>
    internal static bool Issued(X509Certificate2 authority, X509Certificate2 leaf)
    {
        using X509Chain chain = new();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(authority);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = DateTime.Now;
        return chain.Build(leaf);
    }

    /// <summary>Encode critical NameConstraints that permit each address as a /32 and the reserved DNS name.</summary>
    internal static X509Extension NameConstraints(IEnumerable<IPAddress> addresses)
    {
        AsnWriter writer = new(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
        {
            foreach (IPAddress address in addresses.Distinct().OrderBy(item => item.ToString(), StringComparer.Ordinal))
            {
                // GeneralSubtree { base: iPAddress [7] address || mask }
                using (writer.PushSequence())
                    writer.WriteOctetString([.. address.GetAddressBytes(), 255, 255, 255, 255], new Asn1Tag(TagClass.ContextSpecific, 7));
            }
            using (writer.PushSequence())
                writer.WriteCharacterString(UniversalTagNumber.IA5String, ReservedName, new Asn1Tag(TagClass.ContextSpecific, 2));
        }
        return new X509Extension(NameConstraintsOid, writer.Encode(), critical: true);
    }

    /// <summary>Decode the permitted IPv4 hosts and DNS names from a CA's NameConstraints extension.</summary>
    internal static (IPAddress[] Addresses, string[] Names) Permitted(X509Certificate2 authority)
    {
        if (authority.Extensions[NameConstraintsOid] is not X509Extension extension)
            return ([], []);
        List<IPAddress> addresses = [];
        List<string> names = [];
        AsnReader root = new AsnReader(extension.RawData, AsnEncodingRules.DER).ReadSequence();
        if (!root.HasData || root.PeekTag() != new Asn1Tag(TagClass.ContextSpecific, 0, true))
            return ([], []);
        AsnReader subtrees = root.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true));
        while (subtrees.HasData)
        {
            AsnReader subtree = subtrees.ReadSequence();
            Asn1Tag tag = subtree.PeekTag();
            if (tag == new Asn1Tag(TagClass.ContextSpecific, 7))
            {
                byte[] value = subtree.ReadOctetString(tag);
                // Only exact IPv4 hosts (/32) are reported as covered.
                if (value.Length == 8 && value.AsSpan(4).SequenceEqual(new byte[] { 255, 255, 255, 255 }))
                    addresses.Add(new IPAddress(value.AsSpan(0, 4)));
            }
            else if (tag == new Asn1Tag(TagClass.ContextSpecific, 2))
            {
                names.Add(Encoding.ASCII.GetString(subtree.ReadOctetString(tag)));
            }
            else
            {
                subtree.ReadEncodedValue();
            }
        }
        return ([.. addresses], [.. names]);
    }

    private static void Protect(string path, byte[] pfx)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temporary, ProtectedData.Protect(pfx, Purpose, DataProtectionScope.CurrentUser));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
