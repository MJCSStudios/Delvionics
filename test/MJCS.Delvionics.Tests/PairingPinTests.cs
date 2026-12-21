using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Pairing;
using System.Net;

namespace MJCS.Delvionics.Tests;

/// <summary>Check short-lived pairing and offline game profile discovery.</summary>
public sealed class PairingPinTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Bound guesses across all callers and reject stale or already redeemed codes.</summary>
    [Fact]
    public void LockoutAndExpiry()
    {
        Clock clock = new();
        PairingPin pin = new(clock);
        string code = pin.Issue();
        Assert.Matches("^[0-9]{6}$", code);
        for (int i = 0; i < 5; i++) Assert.False(pin.Redeem("000000"));
        Assert.False(pin.Redeem(code));
        code = pin.Issue();
        clock.Now = clock.Now.AddMinutes(5);
        Assert.False(pin.Redeem(code));
        code = pin.Issue();
        Assert.Single(Enumerable.Range(0, 10).AsParallel().Where(_ => pin.Redeem(code)));
    }

    /// <summary>Six digits never work as the actual API bearer credential.</summary>
    [Fact]
    public void ExchangeOnlyOnce()
    {
        using PairingSession session = new([IPAddress.Loopback]);
        string pin = session.Pin.Issue();
        Assert.False(session.Authorizes("Bearer " + pin));
        Assert.True(session.Authorizes("Bearer " + session.Exchange(pin)));
        Assert.Null(session.Exchange(pin));
    }

    /// <summary>Use synthetic XML to check field selection, escaping, ordering and safe fallback.</summary>
    [Fact]
    public void ProfileSelection()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory();
        try
        {
            string client = Path.Combine(temp.FullName, "USER", "Client");
            Assert.Null(GameProfile.ReadChannel(temp.FullName));
            string first = Path.Combine(Directory.CreateDirectory(Path.Combine(client, "1", "Profiles", "default")).FullName, "attributes.xml");
            string second = Path.Combine(Directory.CreateDirectory(Path.Combine(client, "2", "Profiles", "default")).FullName, "attributes.xml");
            File.WriteAllText(first, "<Attr name='Other' value='skip'/>");
            Assert.Null(GameProfile.ReadChannel(temp.FullName));
            File.WriteAllText(first, "<Attr name='GameTelemetryPassphrase' value='a&amp;b'/>");
            File.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddDays(-1));
            File.WriteAllText(second, "<Attr name='GameTelemetryPassphrase' value='new'/>");
            Assert.Equal("new", GameProfile.ReadChannel(temp.FullName));
            File.WriteAllText(second, "<!DOCTYPE Attr><Attr name='GameTelemetryPassphrase' value='invalid'/>");
            Assert.Equal("a&b", GameProfile.ReadChannel(temp.FullName));
        }
        finally
        {
            temp.Delete(true);
        }
    }

    /// <summary>Optional local verification reports only whether a usable value was found.</summary>
    [Fact]
    public void LocalProfileAvailable()
    {
        if (Environment.GetEnvironmentVariable("DELVIONICS_CHECK_PROFILE") == "1")
            Assert.True(GameProfile.Discover(AppContext.BaseDirectory) is not null);
    }
}
