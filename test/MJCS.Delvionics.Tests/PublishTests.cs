using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using MJCS.Delvionics.Companion;
using System.Diagnostics;

namespace MJCS.Delvionics.Tests;

/// <summary>Publishing failure paths use a stub publisher and isolated configuration, never the installed app.</summary>
public sealed class PublishTests
{
    /// <summary>Failed publishing restores settings; failed restoration retains its recovery copy.</summary>
    [Fact]
    public async Task FailedPublishPreservesSettings()
    {
        ProcessStartInfo info = new("pwsh") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "-NoProfile", "-File", Path.Combine(AppContext.BaseDirectory, "publish.test.ps1"),
                     "-PublishScript", Path.Combine(AppContext.BaseDirectory, "publish-pc.ps1") })
            info.ArgumentList.Add(argument);
        using Process process = Process.Start(info)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(process.ExitCode == 0, await output + await error);
    }
}
