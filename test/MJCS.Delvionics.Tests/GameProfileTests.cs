using MJCS.Delvionics.Companion.GameIntegration;
using System.Diagnostics;

namespace MJCS.Delvionics.Tests;

/// <summary>Profile discovery uses isolated installation trees and never reads an operator's live credentials.</summary>
public sealed class GameProfileTests
{
    /// <summary>Saved installations drive discovery, invalid choices preserve the saved path, and reset clears it.</summary>
    [Fact]
    public void SavesAndClearsCustomInstallation() => InDirectory(directory =>
    {
        string installation = Path.Combine(directory, "Custom StarCitizen");
        WriteProfile(Path.Combine(installation, "LIVE"), "0", "custom");
        GameProfile.SaveInstallation(directory, "  " + installation + "  ");
        Assert.Equal(installation, GameProfile.Installation(directory));
        Assert.Equal("custom", GameProfile.Discover(directory, () => null, Path.Combine(directory, "unused")));
        Assert.Throws<ArgumentException>(() => GameProfile.SaveInstallation(directory, "relative"));
        Assert.Throws<ArgumentException>(() => GameProfile.SaveInstallation(directory, Path.Combine(installation, "LIVE")));
        Assert.Equal(installation, GameProfile.Installation(directory));
        GameProfile.SaveInstallation(directory, " ");
        Assert.Null(GameProfile.Installation(directory));
        Assert.False(File.Exists(Path.Combine(directory, "game-path.txt")));
    });

    /// <summary>A running channel is authoritative, even when it has no usable passphrase.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ActiveChannelTakesPrecedenceWithoutFallingBack(bool usable) => InDirectory(directory =>
    {
        string active = Path.Combine(directory, "active");
        string installation = Path.Combine(directory, "installation");
        WriteProfile(Path.Combine(installation, "LIVE"), "1", "fallback");
        if (usable) WriteProfile(active, "1", "active");
        Assert.Equal(usable ? "active" : null, GameProfile.Discover(directory, () => active, installation));
    });

    /// <summary>Custom installations are trimmed and channels are searched in LIVE, PTU, EPTU order.</summary>
    [Fact]
    public void CustomInstallationAndChannelOrder() => InDirectory(directory =>
    {
        string custom = Path.Combine(directory, "Custom Star Citizen");
        File.WriteAllText(Path.Combine(directory, "game-path.txt"), "  " + custom + "\r\n");
        string live = WriteProfile(Path.Combine(custom, "LIVE"), "1", "live");
        string ptu = WriteProfile(Path.Combine(custom, "PTU"), "1", "ptu");
        WriteProfile(Path.Combine(custom, "EPTU"), "1", "eptu");
        Assert.Equal("live", GameProfile.Discover(directory, () => null, Path.Combine(directory, "unused")));
        File.Delete(live);
        Assert.Equal("ptu", GameProfile.Discover(directory, () => null, Path.Combine(directory, "unused")));
        File.Delete(ptu);
        Assert.Equal("eptu", GameProfile.Discover(directory, () => null, Path.Combine(directory, "unused")));
    });

    /// <summary>Missing or relative configuration retains the default installation.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative-installation")]
    public void InvalidCustomPathUsesDefault(string? configured) => InDirectory(directory =>
    {
        string installation = Path.Combine(directory, "default");
        WriteProfile(Path.Combine(installation, "LIVE"), "1", "default-value");
        if (configured is not null) File.WriteAllText(Path.Combine(directory, "game-path.txt"), configured);
        Assert.Equal("default-value", GameProfile.Discover(directory, () => null, installation));
    });

    /// <summary>An unreadable configuration fails quietly rather than selecting an unintended installation.</summary>
    [Fact]
    public void LockedConfigurationFailsClosed() => InDirectory(directory =>
    {
        string config = Path.Combine(directory, "game-path.txt");
        File.WriteAllText(config, directory);
        using FileStream locked = new(config, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Null(GameProfile.Discover(directory, () => null, directory));
    });

    /// <summary>Malformed, unsafe, oversized and invalid newer profiles fall back to an older valid client.</summary>
    [Theory]
    [InlineData("<broken")]
    [InlineData("<!DOCTYPE Attr><Attr name='GameTelemetryPassphrase' value='blocked'/>")]
    [InlineData("<Attr name='GameTelemetryPassphrase'/>")]
    [InlineData("<Attr name='GameTelemetryPassphrase' value=' '/>")]
    [InlineData("<Attr name='GameTelemetryPassphrase' value='é'/>")]
    [InlineData("<Attr name='Other' value='ignore'/>")]
    public void InvalidNewerProfileFallsBack(string xml) => InDirectory(directory =>
    {
        string older = WriteProfile(directory, "older", "kept");
        string newer = WriteProfile(directory, "newer", "replace");
        File.WriteAllText(newer, xml);
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-1));
        Assert.Equal("kept", GameProfile.ReadChannel(directory));
    });

    /// <summary>Locked and overlong values are ignored; absence never throws.</summary>
    [Fact]
    public void LockedAndOverlongProfilesFallBack() => InDirectory(directory =>
    {
        Assert.Null(GameProfile.ReadChannel(directory));
        Assert.Null(GameProfile.Discover(directory, () => null, directory));
        string older = WriteProfile(directory, "older", "kept");
        string newer = WriteProfile(directory, "newer", new string('x', 129));
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-1));
        Assert.Equal("kept", GameProfile.ReadChannel(directory));
        using FileStream locked = new(newer, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal("kept", GameProfile.ReadChannel(directory));
    });

    /// <summary>Profile attribute whitespace is trimmed and the maximum allowed length remains valid.</summary>
    [Fact]
    public void TrimsValuesAndAcceptsMaximumLength() => InDirectory(directory =>
    {
        WriteProfile(directory, "1", "  " + new string('x', 128) + "  ");
        Assert.Equal(new string('x', 128), GameProfile.ReadChannel(directory));
    });

    /// <summary>Equal timestamps have a deterministic client-path tiebreaker.</summary>
    [Fact]
    public void EqualTimestampsUseClientPathOrder() => InDirectory(directory =>
    {
        string first = WriteProfile(directory, "a", "first");
        string second = WriteProfile(directory, "b", "second");
        DateTime timestamp = DateTime.UtcNow.AddDays(-1);
        File.SetLastWriteTimeUtc(first, timestamp);
        File.SetLastWriteTimeUtc(second, timestamp);
        Assert.Equal("first", GameProfile.ReadChannel(directory));
    });

    /// <summary>The XML size limit prevents an oversized newer file from blocking a valid older profile.</summary>
    [Fact]
    public void OversizedXmlFallsBack() => InDirectory(directory =>
    {
        string older = WriteProfile(directory, "older", "kept");
        string newer = WriteProfile(directory, "newer", "replace");
        File.WriteAllText(newer, "<root>" + new string(' ', 4194304) + "</root>");
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-1));
        Assert.Equal("kept", GameProfile.ReadChannel(directory));
    });

    /// <summary>The public entry point finds a controlled process and reads only its synthetic profile.</summary>
    [Fact]
    public void PublicDiscoveryFindsTheRunningChannel() => InDirectory(directory =>
    {
        string active = Path.Combine(directory, "active");
        WriteProfile(active, "1", "synthetic-active-profile");
        using RunningProcess process = new(active, "StarCitizenDev");
        Assert.Equal("synthetic-active-profile", GameProfile.Discover(directory));
        Assert.False(process.Process.HasExited);
    });

    /// <summary>Both process names are searched, later starts win and older processes cannot replace the newest channel.</summary>
    [Fact]
    public void NewestReadableProcessWinsAndEveryHandleIsDisposed() => InDirectory(directory =>
    {
        using RunningProcess older = new(Path.Combine(directory, "older"), "profile-older");
        using RunningProcess newer = new(Path.Combine(directory, "newer"), "profile-newer");
        Assert.True(newer.Process.StartTime > older.Process.StartTime);
        List<string> names = [];
        Process first = Process.GetProcessById(newer.Process.Id);
        Process second = Process.GetProcessById(older.Process.Id);
        Microsoft.Win32.SafeHandles.SafeProcessHandle firstHandle = first.SafeHandle;
        Microsoft.Win32.SafeHandles.SafeProcessHandle secondHandle = second.SafeHandle;
        string? active = GameProfile.ActiveChannel(name =>
        {
            names.Add(name);
            return name == "StarCitizen" ? [first] : [second];
        });
        Assert.Equal(Path.Combine(directory, "newer"), active);
        Assert.Equal(new[] { "StarCitizen", "StarCitizenDev" }, names);
        Assert.True(firstHandle.IsClosed);
        Assert.True(secondHandle.IsClosed);
        Assert.False(older.Process.HasExited);
        Assert.False(newer.Process.HasExited);
    });

    /// <summary>An exited/unassociated process is ignored and does not prevent a later readable process from winning.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnavailableProcessDoesNotBlockDiscovery(bool includeReadable) => InDirectory(directory =>
    {
        using RunningProcess readable = new(Path.Combine(directory, "readable"), "profile-readable");
        Process unavailable = new();
        Assert.Equal(includeReadable ? Path.Combine(directory, "readable") : null,
            GameProfile.ActiveChannel(name => name == "StarCitizen" ? [unavailable]
                : includeReadable ? [Process.GetProcessById(readable.Process.Id)] : []));
        Assert.False(readable.Process.HasExited);
    });

    /// <summary>No running game is a normal outcome, and both supported names are still queried.</summary>
    [Fact]
    public void NoRunningProcessReturnsNoChannel()
    {
        List<string> names = [];
        Assert.Null(GameProfile.ActiveChannel(name => { names.Add(name); return []; }));
        Assert.Equal(new[] { "StarCitizen", "StarCitizenDev" }, names);
    }

    /// <summary>A directory that disappears or becomes inaccessible during enumeration fails quietly.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnavailableClientDirectoryReturnsNoCredential(bool denied) => InDirectory(directory =>
    {
        WriteProfile(directory, "1", "must-not-be-returned");
        Assert.Null(GameProfile.ReadChannel(directory, path =>
        {
            Assert.Equal(Path.Combine(directory, "USER", "Client"), path);
            throw (denied ? new UnauthorizedAccessException() : new DirectoryNotFoundException());
        }));
    });

    /// <summary>Only the requested telemetry attribute is accepted; control characters fail validation.</summary>
    [Theory]
    [InlineData("<root><!-- ignored --><Attr name='Other'/><Attr name='GameTelemetryPassphrase' value='accepted'/></root>", "accepted")]
    [InlineData("<Attr name='GameTelemetryPassphrase' value='invalid&#x7f;'/>", null)]
    public void ElementSelectionAndAsciiBounds(string xml, string? expected) => InDirectory(directory =>
    {
        string file = WriteProfile(directory, "1", "replace");
        File.WriteAllText(file, xml);
        Assert.Equal(expected, GameProfile.ReadChannel(directory));
    });

    /// <summary>A renamed local command interpreter supplies process metadata without launching the game or accessing its files.</summary>
    private sealed class RunningProcess : IDisposable
    {
        internal Process Process { get; }

        internal RunningProcess(string channel, string name)
        {
            string bin = Path.Combine(channel, "Bin64");
            Directory.CreateDirectory(bin);
            string executable = Path.Combine(bin, name + ".exe");
            File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"), executable);
            Process = System.Diagnostics.Process.Start(new ProcessStartInfo(executable)
            {
                Arguments = "/d /q /k", UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            })!;
            try
            {
                Assert.True(SpinWait.SpinUntil(() =>
                {
                    Process.Refresh();
                    try { return Process.MainModule?.FileName is not null; }
                    catch (System.ComponentModel.Win32Exception) { return false; }
                }, TimeSpan.FromSeconds(5)), "The isolated metadata process did not finish loading.");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (!Process.HasExited)
            {
                Process.Kill();
                Assert.True(Process.WaitForExit(5000), "The isolated metadata process did not exit.");
            }
            Process.Dispose();
        }
    }

    private static string WriteProfile(string channel, string client, string value)
    {
        string folder = Path.Combine(channel, "USER", "Client", client, "Profiles", "default");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "attributes.xml");
        File.WriteAllText(path, "<Attr name='GameTelemetryPassphrase' value='" + value + "'/>");
        return path;
    }

    private static void InDirectory(Action<string> body)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("delvionics-profile-tests-");
        try { body(directory.FullName); }
        finally
        {
            // Windows can briefly retain the executable mapping after WaitForExit.
            // Retry only cleanup of this test's temporary directory; persistent failures still fail the test.
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    directory.Delete(true);
                    break;
                }
                catch (Exception error) when (attempt < 20 && error is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(100);
                }
            }
        }
    }
}
