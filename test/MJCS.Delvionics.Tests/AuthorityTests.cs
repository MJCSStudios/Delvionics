using Microsoft.AspNetCore.Builder;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Companion.Tray;
using System.Net;
using System.Runtime.ExceptionServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace MJCS.Delvionics.Tests;

/// <summary>The optional local CA: restricted, persisted with DPAPI, renewed, swappable live and never silently bypassed.</summary>
[SupportedOSPlatform("windows")]
[Collection(DesktopCollection.Name)]
public sealed class AuthorityTests
{
    private static readonly IPAddress Lan = IPAddress.Parse("192.168.1.17");

    /// <summary>The CA is a constrained, path-length-zero signing authority and the server certificate chains to it.</summary>
    [Fact]
    public void CreatesRestrictedAuthority() => InTemp(directory =>
    {
        using PairingSession session = new([IPAddress.Loopback, Lan], directory);
        Assert.False(session.UsesLocalAuthority);
        Assert.Null(session.Authority());
        string selfSigned = session.Certificate.Thumbprint;

        session.CreateLocalAuthority();
        Assert.True(session.UsesLocalAuthority);
        Assert.NotEqual(selfSigned, session.Certificate.Thumbprint);
        AuthorityInfo info = Assert.IsType<AuthorityInfo>(session.Authority());
        Assert.Equal([IPAddress.Loopback, Lan], info.Addresses.OrderBy(a => a.ToString()).ToArray());
        Assert.Matches("^([0-9A-F]{2}:){31}[0-9A-F]{2}$", info.Fingerprint);

        using X509Certificate2 authority = Authority(session);
        X509BasicConstraintsExtension basic = Assert.IsType<X509BasicConstraintsExtension>(authority.Extensions["2.5.29.19"]);
        Assert.True(basic.CertificateAuthority && basic.HasPathLengthConstraint && basic.PathLengthConstraint == 0 && basic.Critical);
        Assert.True(authority.Extensions["2.5.29.30"]!.Critical);
        (IPAddress[] addresses, string[] names) = LocalAuthority.Permitted(authority);
        Assert.Equal(2, addresses.Length);
        Assert.Equal([LocalAuthority.ReservedName], names);
        Assert.False(authority.HasPrivateKey, "the exported CA certificate carries no private key");

        X509Certificate2 leaf = session.Certificate;
        Assert.True(leaf.HasPrivateKey);
        Assert.True(Chains(authority, leaf));
        Assert.True(leaf.NotAfter - leaf.NotBefore <= TimeSpan.FromDays(398));
        Assert.Contains(leaf.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single().EnhancedKeyUsages.Cast<Oid>(), oid => oid.Value == "1.3.6.1.5.5.7.3.1");

        // The PEM export is the public certificate only.
        string pem = session.AuthorityPem()!;
        Assert.StartsWith("-----BEGIN CERTIFICATE-----", pem);
        Assert.DoesNotContain("PRIVATE KEY", pem);

        // A restart reuses both the CA and the issued certificate, so phones see a stable fingerprint.
        string thumbprint = leaf.Thumbprint;
        using PairingSession restarted = new([Lan, IPAddress.Loopback], directory);
        Assert.Equal(thumbprint, restarted.Certificate.Thumbprint);
        Assert.Equal(info.Fingerprint, restarted.Authority()!.Fingerprint);
    });

    /// <summary>Windows chain validation enforces the encoded constraints: other IPs and any real host name are refused.</summary>
    [Fact]
    public void ConstraintsRejectOtherNames() => InTemp(directory =>
    {
        using PairingSession session = new([IPAddress.Loopback, Lan], directory);
        session.CreateLocalAuthority();
        using X509Certificate2 authority = LocalAuthority.Load(directory)!;
        foreach (Action<SubjectAlternativeNameBuilder> name in new Action<SubjectAlternativeNameBuilder>[]
                 {
                     names => names.AddIpAddress(IPAddress.Parse("192.168.1.18")),
                     names => names.AddIpAddress(IPAddress.Parse("8.8.8.8")),
                     names => names.AddDnsName("example.com"),
                     names => names.AddDnsName("bank.example")
                 })
        {
            SubjectAlternativeNameBuilder builder = new();
            name(builder);
            using X509Certificate2 forged = LocalAuthority.Issue(authority, builder.Build(), DateTimeOffset.UtcNow);
            Assert.False(Chains(authority, forged), "a certificate outside the constraints must not validate");
        }
        SubjectAlternativeNameBuilder allowed = new();
        allowed.AddIpAddress(Lan);
        using X509Certificate2 good = LocalAuthority.Issue(authority, allowed.Build(), DateTimeOffset.UtcNow);
        Assert.True(Chains(authority, good));
    });

    /// <summary>An address outside the CA falls back to self-signed with a visible warning and keeps the CA for later.</summary>
    [Fact]
    public void UncoveredAddressFallsBackVisibly() => InTemp(directory =>
    {
        using (PairingSession session = new([IPAddress.Loopback, Lan], directory))
            session.CreateLocalAuthority();

        IPAddress moved = IPAddress.Parse("192.168.1.30");
        using PairingSession other = new([IPAddress.Loopback, moved], directory);
        Assert.False(other.UsesLocalAuthority);
        Assert.Contains("192.168.1.30", other.CertificateWarning);
        Assert.NotNull(other.Authority());

        // Back on the covered address, the CA-issued certificate returns.
        using PairingSession back = new([IPAddress.Loopback, Lan], directory);
        Assert.True(back.UsesLocalAuthority);
        Assert.Null(back.CertificateWarning);
    });

    /// <summary>Renewal replaces an expiring certificate from the same CA. Removing the CA returns to self-signed.</summary>
    [Fact]
    public void RenewsAndRemoves() => InTemp(directory =>
    {
        using PairingSession session = new([IPAddress.Loopback], directory);
        session.CreateLocalAuthority();
        string first = session.Certificate.Thumbprint;
        Assert.False(session.Renew(DateTimeOffset.UtcNow));
        Assert.Equal(first, session.Certificate.Thumbprint);
        Assert.True(session.Renew(DateTimeOffset.UtcNow.AddDays(380)));
        Assert.NotEqual(first, session.Certificate.Thumbprint);
        using (X509Certificate2 authority = LocalAuthority.Load(directory)!)
            Assert.Equal(authority.Subject, session.Certificate.Issuer);

        session.RemoveLocalAuthority();
        Assert.False(session.UsesLocalAuthority);
        Assert.Null(session.Authority());
        Assert.False(File.Exists(Path.Combine(directory, LocalAuthority.FileName)));
    });

    /// <summary>A running server presents the new certificate to new connections without a restart.</summary>
    [Fact]
    public async Task LiveServerSwitchesCertificate()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            using PairingSession session = new([IPAddress.Loopback], directory);
            using DashboardTests.Fixture game = new();
            await using WebApplication app = CompanionHost.Build(game, session, [IPAddress.Loopback], 0);
            await app.StartAsync();
            Uri origin = new(app.Urls.First());
            Assert.Equal(session.Certificate.Thumbprint, await Presented(origin));

            session.CreateLocalAuthority();
            using X509Certificate2 authority = LocalAuthority.Load(directory)!;
            string presented = await Presented(origin, authority);
            Assert.Equal(session.Certificate.Thumbprint, presented);
            await app.StopAsync();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>The window creates, saves and removes the CA through confirmations, and the saved file has no key.</summary>
    [Fact]
    public void WindowManagesTrustedCertificate() => InTemp(directory =>
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                using PairingSession session = new([IPAddress.Loopback, Lan], directory);
                CompanionRuntime runtime = new(session, new DeviceStore(), [IPAddress.Loopback, Lan], 7443);
                bool allow = false;
                string file = Path.Combine(directory, "export.crt");
                using StatusForm form = new(runtime, _ => allow, _ => null, () => file);
                string before = form.FingerprintText;
                Assert.False(form.CreateTrustedCertificate());
                Assert.Null(form.SaveAuthority());
                allow = true;
                Assert.True(form.CreateTrustedCertificate());
                Assert.NotEqual(before, form.FingerprintText);
                Assert.Equal(file, form.SaveAuthority());
                string pem = File.ReadAllText(file);
                Assert.DoesNotContain("PRIVATE", pem);
                using X509Certificate2 exported = X509Certificate2.CreateFromPem(pem);
                Assert.Equal(session.Authority()!.Fingerprint, CompanionRuntime.Format(exported.GetCertHashString(HashAlgorithmName.SHA256)));
                Assert.True(form.UseBuiltInCertificate());
                Assert.False(session.UsesLocalAuthority);
                Assert.False(form.UseBuiltInCertificate());
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    });

    private static X509Certificate2 Authority(PairingSession session) => X509Certificate2.CreateFromPem(session.AuthorityPem()!);

    private static bool Chains(X509Certificate2 authority, X509Certificate2 leaf)
    {
        using X509Certificate2 root = X509CertificateLoader.LoadCertificate(authority.RawData);
        using X509Chain chain = new();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        return chain.Build(leaf);
    }

    /// <summary>Connect once and return the thumbprint the server presented. With a CA, also require a valid chain to it.</summary>
    private static async Task<string> Presented(Uri origin, X509Certificate2? authority = null)
    {
        string? seen = null;
        using HttpClientHandler handler = new()
        {
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
            {
                if (certificate is null) return false;
                seen = certificate.Thumbprint;
                return authority is null || Chains(authority, certificate);
            }
        };
        using HttpClient client = new(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(5) };
        using HttpResponseMessage response = await client.GetAsync("/");
        response.EnsureSuccessStatusCode();
        return Assert.IsType<string>(seen);
    }

    private static void InTemp(Action<string> body)
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            body(directory);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}