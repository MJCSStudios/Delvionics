using MJCS.Delvionics.Companion.Compatibility;
using MJCS.Delvionics.Companion.Pairing;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace MJCS.Delvionics.Companion.Networking;

/// <summary>Retain the local HTTPS identity without writing an unprotected private key or modifying trust stores.</summary>
internal static class TlsIdentity
{
    private static readonly byte[] Purpose = "MJCS.Delvionics.TLS.v1"u8.ToArray();

    /// <summary>Server certificates from the local CA are replaced this long before they expire.</summary>
    internal static readonly TimeSpan RenewBefore = TimeSpan.FromDays(30);

    /// <summary>Use the same identity only while the configured address set and validity period still match.</summary>
    internal static X509Certificate2 Open(IEnumerable<IPAddress> addresses, string? directory) =>
        Open(addresses, directory, DateTimeOffset.UtcNow, out _);

    /// <summary>
    /// Prefer a server certificate from the local CA when one exists and covers every address. Otherwise use the
    /// built-in self-signed certificate. <paramref name="warning"/> explains a fallback so it is never silent.
    /// </summary>
    internal static X509Certificate2 Open(IEnumerable<IPAddress> addresses, string? directory, DateTimeOffset now, out string? warning)
    {
        warning = null;
        // Canonical SAN order keeps the same fingerprint across interface enumeration changes.
        IPAddress[] set = addresses.Distinct().OrderBy(item => item.ToString(), StringComparer.Ordinal).ToArray();
        SubjectAlternativeNameBuilder names = new();
        foreach (IPAddress address in set)
        {
            if (!PairingSession.IsPrivate(address))
                throw new ArgumentException("Choose a private IPv4 address or loopback.", nameof(addresses));
            names.AddIpAddress(address);
        }
        X509Extension san = names.Build();
        string? path = directory is null ? null : Path.Combine(directory, "tls.dpapi");

        X509Certificate2? authority = OperatingSystem.IsWindows() ? LocalAuthority.Load(directory) : null;
        try
        {
            if (authority is not null && OperatingSystem.IsWindows() && !LocalAuthority.Covers(authority, set, now, out warning))
            {
                authority.Dispose();
                authority = null;
            }

            if (OperatingSystem.IsWindows() && path is not null && File.Exists(path))
            {
                X509Certificate2 stored = Load(path);
                TimeSpan margin = authority is null ? TimeSpan.FromDays(1) : RenewBefore;
                bool fits = stored.HasPrivateKey && stored.NotBefore.ToUniversalTime() <= now.UtcDateTime &&
                    stored.NotAfter.ToUniversalTime() > (now + margin).UtcDateTime &&
                    stored.Extensions["2.5.29.17"] is X509Extension savedNames &&
                    savedNames.RawData.AsSpan().SequenceEqual(san.RawData);
                // The stored identity must also match the mode: self-signed without a CA, issued by this CA with one.
                bool sameMode = authority is null
                    ? stored.SubjectName.RawData.AsSpan().SequenceEqual(stored.IssuerName.RawData)
                    : OperatingSystem.IsWindows() && LocalAuthority.Issued(authority, stored);
                if (fits && sameMode)
                    return stored;
                stored.Dispose();
            }

            X509Certificate2 leaf = authority is not null && OperatingSystem.IsWindows()
                ? LocalAuthority.Issue(authority, san, now)
                : SelfSigned(san, now);
            if (!OperatingSystem.IsWindows())
                return leaf;

            // Schannel needs a temporary native key container. Avoid PersistKeySet so disposal cleans it up.
            using (leaf)
            {
                byte[] pfx = leaf.Export(X509ContentType.Pkcs12);
                try
                {
                    if (path is not null)
                        Save(path, pfx);
                    return X509CertificateLoader.LoadPkcs12(pfx, null);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(pfx);
                }
            }
        }
        finally
        {
            authority?.Dispose();
        }
    }

    private static X509Certificate2 SelfSigned(X509Extension san, DateTimeOffset now)
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new("CN=MJCS.Delvionics", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(san);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        return request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(365));
    }

    /// <summary>Fail closed if the certificate cannot be decrypted by the current account.</summary>
    [SupportedOSPlatform("windows")]
    private static X509Certificate2 Load(string path)
    {
        byte[] pfx = IdentityProtection.Unprotect(File.ReadAllBytes(path), Purpose, LegacyBranding.TlsPurpose);
        try
        {
            return X509CertificateLoader.LoadPkcs12(pfx, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }
    }

    /// <summary>Replace the prior identity only after the complete protected blob is on disk.</summary>
    [SupportedOSPlatform("windows")]
    private static void Save(string path, byte[] pfx)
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