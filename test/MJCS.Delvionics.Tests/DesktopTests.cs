using Microsoft.Win32;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Game;
using System.Runtime.Versioning;

namespace MJCS.Delvionics.Tests;

/// <summary>Command line, single-instance and sign-in startup behaviour of the tray app, without touching the real Run key.</summary>
[SupportedOSPlatform("windows")]
public sealed class DesktopTests
{
    /// <summary>The startup entry survives a first launch before any settings files exist.</summary>
    [Fact]
    public void LifecycleLogCreatesFreshSettingsDirectory()
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory("delvionics-first-start-");
        try
        {
            string directory = CompanionStorage.Open(root.FullName);
            Assert.False(Directory.Exists(directory));
            TrayLifecycleLog.Write(directory, "startup hidden=True");
            Assert.Contains("startup hidden=True", File.ReadAllText(Path.Combine(directory, "tray-lifecycle.log")));
        }
        finally { root.Delete(true); }
    }

    /// <summary>Lifecycle diagnostics retain bounded history and tolerate unavailable storage.</summary>
    [Fact]
    public void LifecycleLogRotatesAndToleratesWriteFailure()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("delvionics-lifecycle-");
        try
        {
            string path = Path.Combine(directory.FullName, "tray-lifecycle.log");
            File.WriteAllText(path, new string('x', 65537));
            TrayLifecycleLog.Write(directory.FullName, "startup hidden=True");
            Assert.Equal(65537, new FileInfo(path + ".previous").Length);
            Assert.Contains("startup hidden=True", File.ReadAllText(path));
            Assert.Contains($"pid={Environment.ProcessId}", File.ReadAllText(path));
            using FileStream locked = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            TrayLifecycleLog.Write(directory.FullName, "hide source=command");
        }
        finally { directory.Delete(true); }
    }

    /// <summary>The hide helper never activates or quits an instance and reports absent listeners.</summary>
    [Fact]
    public void HideSignalReachesOnlyRunningInstance()
    {
        CompanionOptions options = CompanionOptions.Parse(["--HIDE", "--bind", "127.0.0.1"]);
        Assert.True(options.Hide);
        Assert.False(options.Hidden);
        Assert.False(options.Quit);
        Assert.Equal(["--bind", "127.0.0.1"], options.ListenerArgs);
        string name = @"Local\Delvionics.Hide.Tests." + Guid.NewGuid().ToString("N");
        Assert.False(SingleInstance.SignalHide(name));
        using (SingleInstance running = SingleInstance.TryAcquire(name)!)
        {
            using ManualResetEventSlim hidden = new();
            using ManualResetEventSlim shown = new();
            using ManualResetEventSlim quit = new();
            running.OnHide(hidden.Set);
            running.OnActivation(shown.Set);
            running.OnQuit(quit.Set);
            Assert.True(SingleInstance.SignalHide(name));
            Assert.True(hidden.Wait(TimeSpan.FromSeconds(5)));
            Assert.False(shown.IsSet);
            Assert.False(quit.IsSet);
        }
        // Unregister(null) releases the registered wait's handle asynchronously.
        Assert.True(SpinWait.SpinUntil(() => !SingleInstance.SignalHide(name), TimeSpan.FromSeconds(5)),
            "The hide event must disappear after registered-wait cleanup completes.");
    }

    /// <summary>The tray switch is removed before listener validation so --bind keeps its strict rules.</summary>
    [Fact]
    public void ParsesHiddenSwitch()
    {
        CompanionOptions plain = CompanionOptions.Parse([]);
        Assert.False(plain.Hidden);
        Assert.Empty(plain.ListenerArgs);

        CompanionOptions hidden = CompanionOptions.Parse(["--HIDDEN", "--bind", "10.1.2.3"]);
        Assert.True(hidden.Hidden);
        Assert.Equal(["--bind", "10.1.2.3"], hidden.ListenerArgs);
        Assert.Single(PairingSession.Listeners(hidden.ListenerArgs));

        // Unknown switches still fail closed after the tray switch is removed.
        Assert.Throws<ArgumentException>(() => PairingSession.Listeners(CompanionOptions.Parse(["--hidden", "--host", "x"]).ListenerArgs));
    }

    /// <summary>A second launch cannot claim the instance, can wake the first, and can claim it after the first exits.</summary>
    [Fact]
    public void SingleInstanceSignalsAndReleases()
    {
        string name = @"Local\MJCS.Delvionics.Tests." + Guid.NewGuid().ToString("N");
        Assert.False(SingleInstance.SignalExisting(name));
        using (SingleInstance first = Assert.IsType<SingleInstance>(SingleInstance.TryAcquire(name)))
        {
            using ManualResetEventSlim shown = new();
            first.OnActivation(shown.Set);
            Assert.True(SingleInstance.SignalExisting(name));
            Assert.True(shown.Wait(TimeSpan.FromSeconds(5)));
        }
        using SingleInstance? next = SingleInstance.TryAcquire(name);
        Assert.NotNull(next);
    }

    /// <summary>--quit is parsed separately and reaches only a running instance.</summary>
    [Fact]
    public void QuitSignalReachesRunningInstance()
    {
        CompanionOptions options = CompanionOptions.Parse(["--quit", "--bind", "10.1.2.3"]);
        Assert.True(options.Quit);
        Assert.False(options.Hidden);
        Assert.Equal(["--bind", "10.1.2.3"], options.ListenerArgs);

        string name = @"Local\MJCS.Delvionics.Tests." + Guid.NewGuid().ToString("N");
        Assert.False(SingleInstance.SignalQuit(name));
        using SingleInstance running = Assert.IsType<SingleInstance>(SingleInstance.TryAcquire(name));
        using ManualResetEventSlim quit = new();
        using ManualResetEventSlim shown = new();
        running.OnQuit(quit.Set);
        running.OnActivation(shown.Set);
        Assert.True(SingleInstance.SignalQuit(name));
        Assert.True(quit.Wait(TimeSpan.FromSeconds(5)));
        Assert.False(shown.IsSet, "quit must not be mistaken for show");
    }

    /// <summary>A duplicate launch on another thread is refused, which is how a second process behaves.</summary>
    [Fact]
    public void SingleInstanceIsExclusiveAcrossThreads()
    {
        string name = @"Local\MJCS.Delvionics.Tests." + Guid.NewGuid().ToString("N");
        using SingleInstance? owner = SingleInstance.TryAcquire(name);
        Assert.NotNull(owner);
        SingleInstance? other = null;
        Thread thread = new(() => other = SingleInstance.TryAcquire(name));
        thread.Start();
        thread.Join();
        Assert.Null(other);
    }

    /// <summary>Enable, replace and disable a sign-in entry in an isolated HKCU test key.</summary>
    [Fact]
    public void StartupEntryIsReversible()
    {
        string key = @"Software\MJCS.Delvionics.Tests\" + Guid.NewGuid().ToString("N");
        string exe = Path.Combine(Path.GetTempPath(), "Star Deck", "MJCS.Delvionics.Companion.exe");
        string moved = Path.Combine(Path.GetTempPath(), "Other", "MJCS.Delvionics.Companion.exe");
        StartupRegistration startup = new(key, "MJCS.Delvionics");
        try
        {
            Assert.False(startup.IsEnabled());
            startup.Disable();
            startup.Enable(exe);
            Assert.True(startup.IsEnabled());
            Assert.True(startup.PointsTo(exe));
            // Quoted path survives spaces and launches hidden.
            Assert.Equal($"\"{exe}\" --hidden", startup.Current());
            Assert.False(startup.PointsTo(moved));
            startup.Enable(moved);
            Assert.True(startup.PointsTo(moved));
            startup.Disable();
            Assert.False(startup.IsEnabled());
            Assert.Null(startup.Current());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\MJCS.Delvionics.Tests", throwOnMissingSubKey: false);
        }
    }

    /// <summary>Only a fully qualified path to the published apphost can be registered.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("MJCS.Delvionics.Companion.exe", false)]
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe", false)]
    [InlineData(@"C:\Apps\Delvionics\MJCS.Delvionics.Companion.exe", true)]
    [InlineData(@"C:\Apps\Delvionics\mjcs.delvionics.companion.EXE", true)]
    public void OnlyRegistersTheApphost(string? path, bool allowed)
    {
        Assert.Equal(allowed, StartupRegistration.CanRegister(path));
        if (!allowed)
            Assert.Throws<ArgumentException>(() => new StartupRegistration(@"Software\MJCS.Delvionics.Tests\never").Enable(path!));
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\MJCS.Delvionics.Tests", throwOnMissingSubKey: false);
    }

    /// <summary>The GUI prompt and the game client accept the same passphrases.</summary>
    [Theory]
    [InlineData("phrase", true)]
    [InlineData("  padded  ", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    [InlineData("tab\there", false)]
    [InlineData("é", false)]
    public void PassphraseRuleMatchesClient(string? phrase, bool valid)
    {
        Assert.Equal(valid, GameClient.IsValidPassphrase(phrase));
        Assert.True(GameClient.IsValidPassphrase(new string('x', 128)));
        Assert.False(GameClient.IsValidPassphrase(new string('x', 129)));
    }
}
