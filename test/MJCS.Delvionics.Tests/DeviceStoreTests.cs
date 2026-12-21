using Microsoft.AspNetCore.Builder;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Pairing;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace MJCS.Delvionics.Tests;

/// <summary>Check persisted access against independent local hosts without game credentials.</summary>
public sealed class DeviceStoreTests
{
    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Server-side expiration and replacement work independently of browser cookie policy.</summary>
    [Fact]
    public void ExpiryAndReplacement()
    {
        Clock clock = new();
        DeviceStore store = new(time: clock);
        string old = store.Register("Phone");
        string tablet = store.Register("Tablet");
        string current = store.Register("Current", old);
        Assert.Null(store.Find(old));
        Assert.NotNull(store.Find(tablet));
        Assert.True(store.Revoke(store.Find(current)!.Id));
        Assert.Null(store.Find(current));
        clock.Now = clock.Now.AddHours(1);
        Assert.Equal(clock.Now, store.Find(tablet)!.LastSeen);
        clock.Now = clock.Now.Add(DeviceStore.Lifetime);
        Assert.Null(store.Find(tablet));
        Assert.Empty(store.List());
    }

    /// <summary>Persist only hashes. Reject missing anti-CSRF headers and replay after desktop revocation.</summary>
    [Fact]
    public async Task SurvivesHostRestartUntilDesktopRevocation()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory();
        try
        {
            IPAddress[] addresses = [IPAddress.Loopback];
            CookieContainer cookies = new();
            for (int pass = 0; pass < 2; pass++)
            {
                DeviceStore devices = new(temp.FullName);
                using PairingSession session = new(addresses, temp.FullName);
                using DashboardTests.Fixture game = new();
                await using WebApplication app = CompanionHost.Build(game, session, addresses, 0, devices);
                await app.StartAsync();
                try
                {
                    Uri origin = new(Assert.Single(app.Urls));
                    string[] parts = session.PairingCode(addresses[0], origin.Port).Split('#');
                    using HttpClientHandler handler = new()
                    {
                        UseProxy = false, CookieContainer = cookies,
                        ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                            certificate?.GetCertHashString(HashAlgorithmName.SHA256) == parts[1]
                    };
                    using HttpClient client = new(handler) { BaseAddress = origin };
                    if (pass == 0)
                    {
                        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parts[2]);
                        using HttpResponseMessage created = await client.PostAsJsonAsync("/remember", new { name = "Phone" });
                        Assert.Equal(HttpStatusCode.NoContent, created.StatusCode);
                        Cookie cookie = Assert.Single(cookies.GetCookies(origin).Cast<Cookie>());
                        Assert.True(cookie.HttpOnly && cookie.Secure);
                        string saved = File.ReadAllText(Path.Combine(temp.FullName, "devices.json"));
                        Assert.DoesNotContain(cookie.Value, saved);
                        Assert.DoesNotContain(parts[2], saved);
                        Assert.True(devices.Rename(Assert.Single(devices.List()).Id, "Renamed"));
                    }
                    else
                    {
                        Assert.Equal("Renamed", Assert.Single(devices.List()).Name);
                        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/state")).StatusCode);
                        client.DefaultRequestHeaders.Add("X-Delvionics", "1");
                        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/state")).StatusCode);
                        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/remember", new {name="Copy"})).StatusCode);
                        devices.RevokeAll();
                        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/state")).StatusCode);
                        Assert.Empty(new DeviceStore(temp.FullName).List());
                    }
                }
                finally { await app.StopAsync(); }
            }
        }
        finally { temp.Delete(true); }
    }
}