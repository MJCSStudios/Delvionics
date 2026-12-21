using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using MJCS.Delvionics.Companion;
using System.Net;
using System.Text.Json;

namespace MJCS.Delvionics.Tests;

/// <summary>Test settings independently of the installed network hardware.</summary>
public sealed class LanSettingsTests
{
    /// <summary>Missing, disabled and unavailable adapters must not widen the listener scope.</summary>
    [Fact]
    public void ConfigAndOverride()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        string path = Path.Combine(folder.FullName, "lan.json");
        try
        {
            Assert.Equal(IPAddress.Loopback, Assert.Single(LanSettings.Resolve([], folder.FullName)));
            foreach (string name in new[] { "", Guid.NewGuid().ToString() })
            {
                File.WriteAllText(path, JsonSerializer.Serialize(new LanSettings(name)));
                Assert.Equal(IPAddress.Loopback, Assert.Single(LanSettings.Resolve([], folder.FullName)));
            }
            File.WriteAllText(path, "{broken");
            Assert.Throws<JsonException>(() => LanSettings.Resolve([], folder.FullName));
            Assert.Equal(IPAddress.Parse("10.1.2.3"), Assert.Single(
                LanSettings.Resolve(["--bind", "10.1.2.3"], folder.FullName)));
        }
        finally
        {
            File.Delete(path);
            folder.Delete();
        }
    }

    /// <summary>A choice saved from the window wins over the file beside the executable, including this PC only.</summary>
    [Fact]
    public void SavedChoiceWins()
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory();
        try
        {
            string saved = Path.Combine(root.FullName, "saved"), beside = Path.Combine(root.FullName, "beside");
            Assert.Equal(string.Empty, LanSettings.Configured(LanSettings.Source(saved, beside)));
            LanSettings.Save(beside, "Beside");
            Assert.Equal("Beside", LanSettings.Configured(LanSettings.Source(saved, beside)));
            LanSettings.Save(saved, "Wi-Fi 2");
            Assert.Equal("Wi-Fi 2", LanSettings.Configured(LanSettings.Source(saved, beside)));
            LanSettings.Save(saved, string.Empty);
            Assert.Equal(string.Empty, LanSettings.Configured(LanSettings.Source(saved, beside)));
            Assert.Single(Directory.GetFiles(saved));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Only connected adapters with private addresses are offered, and each resolves to what is shown.</summary>
    [Fact]
    public void OffersOnlyPrivateAdapters() => Assert.All(LanSettings.Available(), adapter =>
    {
        Assert.All(adapter.Addresses, address => Assert.True(PairingSession.IsPrivate(address) && !IPAddress.IsLoopback(address)));
        Assert.Equal(adapter.Addresses.Prepend(IPAddress.Loopback), LanSettings.Addresses(adapter.Name));
    });

    /// <summary>Optional local settings may select an adapter; a clean installation stays on loopback.</summary>
    [Fact]
    public void InstalledAdapter()
    {
        string directory = AppContext.BaseDirectory;
        bool hasLocalSettings = File.Exists(Path.Combine(directory, "lan.json"));
        IPAddress[] listeners = LanSettings.Resolve([], directory);
        Assert.Contains(IPAddress.Loopback, listeners);
        if (!hasLocalSettings) Assert.Equal(IPAddress.Loopback, Assert.Single(listeners));
        Assert.All(listeners, address => Assert.True(PairingSession.IsPrivate(address)));
        if (Environment.GetEnvironmentVariable("DELVIONICS_TEST_LAN") is string expected)
            Assert.Equal(new[] { IPAddress.Loopback, IPAddress.Parse(expected) }, listeners);
    }
}
