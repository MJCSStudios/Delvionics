using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using MJCS.Delvionics.Companion;
namespace MJCS.Delvionics.Tests;

/// <summary>Firewall decisions and the rule's scope. Nothing here changes the firewall.</summary>
public sealed class FirewallTests
{
    private const string Exe = @"C:\Games\MJCS.Delvionics.Companion.exe";
    private static readonly FirewallRule Good = new(true, true, true, 6, "7443", Exe, 2);

    /// <summary>Only an enabled inbound rule for this executable, port and private networks counts.</summary>
    [Fact]
    public void MatchesOnlyRelevantRules()
    {
        Assert.Equal(FirewallState.Allowed, FirewallAccess.Evaluate([Good], Exe, 7443));
        Assert.Equal(FirewallState.Allowed, FirewallAccess.Evaluate([Good with { Ports = "80, 7000-8000" }], Exe.ToUpperInvariant(), 7443));
        Assert.Equal(FirewallState.Allowed, FirewallAccess.Evaluate([Good with { Protocol = 256, Ports = null }], Exe, 7443));
        foreach (FirewallRule other in new[]
        {
            Good with { Enabled = false }, Good with { Inbound = false }, Good with { Protocol = 17 }, Good with { Ports = "443" },
            Good with { Application = @"C:\Other\MJCS.Delvionics.Companion.exe" }, Good with { Application = null }, Good with { Profiles = 4 }
        })
            Assert.Equal(FirewallState.NotAllowed, FirewallAccess.Evaluate([other], Exe, 7443));
    }

    /// <summary>A dismissed Windows prompt leaves a block rule, which wins over an allow rule.</summary>
    [Fact]
    public void BlockWins()
    {
        FirewallRule block = Good with { Allow = false, Ports = "*" };
        Assert.Equal(FirewallState.Blocked, FirewallAccess.Evaluate([Good, block], Exe, 7443));
        Assert.Equal(FirewallState.Allowed, FirewallAccess.Evaluate([Good, block with { Enabled = false }], Exe, 7443));
    }

    /// <summary>Broad blocks, including a colliding rule name, are preserved instead of disabled or removed.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(int.MaxValue)]
    public void PrivateExceptionNeverOverridesBlocks(int profiles)
    {
        FirewallRule block = Good with { Allow = false, Protocol = 256, Ports = "*", Profiles = profiles };
        FirewallRule publicAllow = Good with { Profiles = 4 };
        List<object> added = [];
        Assert.False(FirewallAccess.AddPrivateException([block, publicAllow], Exe, 7443, added.Add));
        Assert.Empty(added);
        Assert.True(block.Enabled);
        Assert.Equal(profiles, block.Profiles);
        Assert.Equal("*", block.Ports);
    }

    /// <summary>Adding access creates only the app's TCP port on private networks and leaves Public blocks intact.</summary>
    [Fact]
    public void PrivateExceptionAddsOnlyNarrowRule()
    {
        FirewallRule publicBlock = Good with { Allow = false, Profiles = 4, Ports = "*" };
        List<object> added = [];
        Assert.True(FirewallAccess.AddPrivateException([publicBlock], Exe, 7443, added.Add));
        Assert.Equal(Good, FirewallAccess.Describe(Assert.Single(added)));
        Assert.True(FirewallAccess.AddPrivateException([Good], Exe, 7443, added.Add));
        Assert.Single(added);
        Assert.True(publicBlock.Enabled);
    }

    /// <summary>Windows accepts the rule's values. The rule is created in memory and never added.</summary>
    [Fact]
    public void RuleIsNarrow()
    {
        dynamic rule = FirewallAccess.NewRule(Exe, 7443);
        Assert.Equal(Good, (FirewallRule)FirewallAccess.Describe(rule));
        Assert.Equal("LocalSubnet", (string)rule.RemoteAddresses, ignoreCase: true);
    }

    /// <summary>Reading the installed rules works without administrator rights. Other executables are refused.</summary>
    [Fact]
    public void ReadsInstalledRules()
    {
        string unused = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "MJCS.Delvionics.Companion.exe");
        Assert.Equal(FirewallState.NotAllowed, FirewallAccess.Read(unused, 7443));
        Assert.Equal(FirewallState.Unknown, FirewallAccess.Read(@"C:\Program Files\dotnet\dotnet.exe", 7443));
        Assert.False(FirewallAccess.Allow(@"C:\Program Files\dotnet\dotnet.exe", 7443));
    }

    /// <summary>The helper switch is separate from listener arguments.</summary>
    [Fact]
    public void ParsesHelperSwitch()
    {
        CompanionOptions options = CompanionOptions.Parse([CompanionOptions.FirewallSwitch]);
        Assert.True(options.AllowFirewall);
        Assert.Empty(options.ListenerArgs);
        Assert.False(CompanionOptions.Parse(["--hidden"]).AllowFirewall);
    }
}
