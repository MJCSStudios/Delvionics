using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using MJCS.Delvionics.Companion;
using System.Net;
using System.Security.Cryptography;

namespace MJCS.Delvionics.Tests;

/// <summary>Exercise the real Windows account protection in an isolated temporary folder.</summary>
public sealed class TlsTests
{
    /// <summary>Changing address order keeps the key, changing the address set renews it.</summary>
    [Fact]
    public void RestartsKeepIdentityUntilAddressesChange()
    {
        if (!OperatingSystem.IsWindows()) return;
        DirectoryInfo directory = Directory.CreateTempSubdirectory();
        string file = Path.Combine(directory.FullName, "tls.dpapi");
        try
        {
            IPAddress lan = IPAddress.Parse("192.168.1.17");
            string fingerprint;
            using (PairingSession first = new([IPAddress.Loopback, lan], directory.FullName))
            {
                fingerprint = first.Certificate.GetCertHashString(HashAlgorithmName.SHA256);
                Assert.True(File.Exists(file));
            }
            using (PairingSession next = new([lan, IPAddress.Loopback], directory.FullName))
            {
                Assert.Equal(fingerprint, next.Certificate.GetCertHashString(HashAlgorithmName.SHA256));
                Assert.True(next.Certificate.HasPrivateKey);
            }
            using PairingSession changed = new([IPAddress.Loopback], directory.FullName);
            Assert.NotEqual(fingerprint, changed.Certificate.GetCertHashString(HashAlgorithmName.SHA256));
        }
        finally
        {
            File.Delete(file);
            directory.Delete();
        }
    }

    /// <summary>An unreadable encrypted identity must not silently replace the trusted certificate.</summary>
    [Fact]
    public void CorruptIdentityFailsClosed()
    {
        if (!OperatingSystem.IsWindows()) return;
        DirectoryInfo directory = Directory.CreateTempSubdirectory();
        string file = Path.Combine(directory.FullName, "tls.dpapi");
        try
        {
            byte[] invalid = [1, 2, 3];
            File.WriteAllBytes(file, invalid);
            Assert.ThrowsAny<CryptographicException>(() => new PairingSession([IPAddress.Loopback], directory.FullName));
            Assert.Equal(invalid, File.ReadAllBytes(file));
        }
        finally
        {
            File.Delete(file);
            directory.Delete();
        }
    }
}
