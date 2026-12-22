using Microsoft.AspNetCore.Http;
using MJCS.Delvionics.Companion.Compatibility;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
using System.Net;
using System.Security.Cryptography;

namespace MJCS.Delvionics.Tests;

/// <summary>Product renaming preserves stored credentials, certificate fingerprints and older clients.</summary>
[Collection(DesktopCollection.Name)]
public sealed class BrandingMigrationTests
{
    /// <summary>Move the complete old directory and preserve both device credentials and the protected TLS/CA identity.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExistingInstallationKeepsPairingsAndIdentity(bool trusted) => InDirectory(root =>
    {
        string previous = Path.Combine(root, LegacyBranding.DirectoryName);
        Directory.CreateDirectory(previous);
        string fingerprint;
        using (PairingSession session = new([IPAddress.Loopback], previous))
        {
            if (trusted) session.CreateLocalAuthority();
            fingerprint = session.Certificate.Thumbprint;
        }
        Reprotect(Path.Combine(previous, "tls.dpapi"), "MJCS.Delvionics.TLS.v1"u8.ToArray(), LegacyBranding.TlsPurpose);
        if (trusted)
            Reprotect(Path.Combine(previous, "ca.dpapi"), "MJCS.Delvionics.CA.v1"u8.ToArray(), LegacyBranding.AuthorityPurpose);
        DeviceStore devices = new(previous);
        string secret = devices.Register("Existing phone");
        LanSettings.Save(previous, string.Empty);
        string current = CompanionStorage.Open(root);
        Assert.Equal(Path.Combine(root, "MJCS.Delvionics"), current);
        Assert.False(Directory.Exists(previous));
        Assert.Equal("Existing phone", new DeviceStore(current).Find(secret)!.Name);
        Assert.True(File.Exists(Path.Combine(current, "lan.json")));
        using PairingSession reopened = new([IPAddress.Loopback], current);
        Assert.Equal(fingerprint, reopened.Certificate.Thumbprint);
        Assert.Equal(trusted, reopened.UsesLocalAuthority);
        Assert.Equal(current, CompanionStorage.Open(root));
    });

    /// <summary>An existing current installation wins; old data is never merged into or written over it.</summary>
    [Fact]
    public void CurrentSettingsAreNeverOverwritten() => InDirectory(root =>
    {
        string current = Path.Combine(root, "MJCS.Delvionics");
        string previous = Path.Combine(root, LegacyBranding.DirectoryName);
        Directory.CreateDirectory(current);
        Directory.CreateDirectory(previous);
        File.WriteAllText(Path.Combine(current, "lan.json"), "current");
        File.WriteAllText(Path.Combine(previous, "lan.json"), "old");
        Assert.Equal(current, CompanionStorage.Open(root));
        Assert.Equal("current", File.ReadAllText(Path.Combine(current, "lan.json")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(previous, "lan.json")));
    });

    /// <summary>Both generations of the header and cookie authenticate against the same remembered-device registry.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ExistingBrowserCredentialsStillAuthenticate(bool oldHeader, bool oldCookie)
    {
        DeviceStore store = new();
        string secret = store.Register("Phone");
        DefaultHttpContext context = new();
        context.Request.Headers[oldHeader ? LegacyBranding.RequestHeader : "X-Delvionics"] = "1";
        context.Request.Headers.Cookie = (oldCookie ? LegacyBranding.DeviceCookie : DeviceEndpoints.Cookie) + "=" + secret;
        Assert.True(DeviceEndpoints.Authorize(context, store));
        Assert.Equal(store.Find(secret)!.Id, context.Items[DeviceEndpoints.Cookie]);
        context.Request.Headers.Remove(oldHeader ? LegacyBranding.RequestHeader : "X-Delvionics");
        Assert.False(DeviceEndpoints.Authorize(context, store));
    }

    /// <summary>A stale current cookie does not silently fall back to another credential in the legacy cookie.</summary>
    [Fact]
    public void InvalidCurrentCookieDoesNotDowngradeToLegacy()
    {
        DeviceStore store = new();
        string secret = store.Register("Phone");
        DefaultHttpContext context = new();
        context.Request.Headers["X-Delvionics"] = "1";
        context.Request.Headers.Cookie = DeviceEndpoints.Cookie + "=invalid; " + LegacyBranding.DeviceCookie + "=" + secret;
        Assert.False(DeviceEndpoints.Authorize(context, store));
    }

    /// <summary>An older process blocks the renamed instance, and the new process receives old activation/quit signals.</summary>
    [Fact]
    public void InstanceAliasPreventsConcurrentOldAndNewCopies() => WinFormsTest.Run(async () =>
    {
        string current = @"Local\Delvionics.Tests." + Guid.NewGuid().ToString("N");
        string previous = current + ".Previous";
        using (SingleInstance old = SingleInstance.TryAcquire(previous)!)
        {
            Assert.NotNull(old);
            await Task.Run(() =>
            {
                using SingleInstance? blocked = SingleInstance.TryAcquire(current, previous);
                Assert.Null(blocked);
            });
        }
        using SingleInstance instance = SingleInstance.TryAcquire(current, previous)!;
        Assert.NotNull(instance);
        using ManualResetEventSlim activated = new();
        using ManualResetEventSlim quit = new();
        using ManualResetEventSlim hidden = new();
        instance.OnActivation(activated.Set);
        instance.OnQuit(quit.Set);
        instance.OnHide(hidden.Set);
        Assert.True(SingleInstance.SignalHide(previous));
        Assert.True(hidden.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(SingleInstance.SignalExisting(previous));
        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(SingleInstance.SignalQuit(previous));
        Assert.True(quit.Wait(TimeSpan.FromSeconds(5)));
        await Task.Run(() =>
        {
            using SingleInstance? blocked = SingleInstance.TryAcquire(previous);
            Assert.Null(blocked);
        });
    });

    private static void Reprotect(string file, byte[] currentPurpose, byte[] oldPurpose)
    {
        byte[] pfx = ProtectedData.Unprotect(File.ReadAllBytes(file), currentPurpose, DataProtectionScope.CurrentUser);
        try { File.WriteAllBytes(file, ProtectedData.Protect(pfx, oldPurpose, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(pfx); }
    }

    private static void InDirectory(Action<string> body)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("delvionics-branding-tests-");
        try { body(directory.FullName); }
        finally { directory.Delete(true); }
    }
}
