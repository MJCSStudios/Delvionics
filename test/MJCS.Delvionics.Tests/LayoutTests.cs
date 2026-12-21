using Microsoft.AspNetCore.Builder;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.Hosting;
using MJCS.Delvionics.Companion.Layouts;
using MJCS.Delvionics.Companion.Pairing;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

namespace MJCS.Delvionics.Tests;

/// <summary>Exercise persistence, authorization, version checks and import limits without a game.</summary>
public sealed class LayoutTests
{
    private static readonly DashboardTile Speed = new("widget", "speed", "Speed", "gauge", 1, 0);
    private static readonly DashboardTile Gear = new("action", "v_toggle_landing_system", "Gear", "gear", 2, 4);

    private static LayoutSnapshot Example(params DashboardTile[] tiles) =>
        new(0, new DashboardLayout(1, [new DashboardPage("Flight", "flight", tiles)]));

    /// <summary>Old devices start empty. Rename retains the layout, revocation and replacement erase it.</summary>
    [Fact]
    public void IsolatedAcrossDevicesAndRestart()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory();
        try
        {
            DeviceStore first = new(temp.FullName);
            string phone = first.Register("Phone");
            Guid id = first.Find(phone)!.Id;
            string tablet = first.Register("Tablet");
            Guid second = first.Find(tablet)!.Id;
            Assert.Null(first.ReadDashboard(id)!.Layout);
            Assert.Equal(1, first.WriteDashboard(id, Example(Speed with { Height = 0.5 }, Gear))!.Revision);
            Assert.True(first.Rename(id, "A"));
            DeviceStore restored = new(temp.FullName);
            Assert.Equal(Gear, restored.ReadDashboard(id)!.Layout!.Pages[0].Tiles[1]);
            Assert.Equal(0.5, restored.ReadDashboard(id)!.Layout!.Pages[0].Tiles[0].Height);
            Assert.Null(restored.ReadDashboard(second)!.Layout);
            Assert.Equal(1, restored.WriteDashboard(second, Example(Gear))!.Revision);
            restored.Register("Replacement", tablet);
            Assert.Null(restored.ReadDashboard(second));
            Assert.True(restored.Revoke(id));
            Assert.Null(restored.WriteDashboard(id, Example(Gear)));
            Assert.DoesNotContain(Gear.Key, File.ReadAllText(Path.Combine(temp.FullName, "devices.json")));
        }
        finally { temp.Delete(true); }
    }

    /// <summary>Only one writer may advance the currently loaded revision.</summary>
    [Fact]
    public void ConcurrentWriters()
    {
        DeviceStore store = new();
        Guid id = store.Find(store.Register("Test"))!.Id;
        int success = 0;
        Parallel.For(0, 10, _ =>
        {
            try
            {
                store.WriteDashboard(id, Example(Gear));
                Interlocked.Increment(ref success);
            }
            catch (LayoutConflictException) { }
        });
        Assert.Equal(1, success);
        Assert.Equal(2, store.WriteDashboard(id, Example(Speed) with { Revision = 1 })!.Revision);
    }

    /// <summary>Reject malformed tile geometry, arbitrary commands, control characters and invalid page counts.</summary>
    [Fact]
    public void ValidatesNestedRecords()
    {
        Assert.True(Example().Valid());
        Assert.True(Example(Speed, Gear).Valid());
        Assert.False(Example(Enumerable.Repeat(Speed, 49).ToArray()).Valid());
        Assert.False(new LayoutSnapshot(0, new DashboardLayout(1, [])).Valid());
        Assert.False(new LayoutSnapshot(0, new DashboardLayout(1, [null!])).Valid());
        Assert.False(new LayoutSnapshot(0, new DashboardLayout(2, Example().Layout!.Pages)).Valid());
        DashboardTile[] invalid = [null!, Gear with { Kind = "script" }, Gear with { Key = "v x" },
            Gear with { Height = 0 }, Gear with { Height = 2 }, Gear with { Width = 4 }, Gear with { Color = 5 }, Gear with { Label = " " },
            Gear with { Label = "Break\nline" }, Gear with { Icon = "<svg>" }, Gear with { Key = null! }];
        foreach (DashboardTile tile in invalid) Assert.False(Example(tile).Valid());
    }

    /// <summary>Only remembered browsers with the dashboard header may edit. Real Kestrel enforces the size limit.</summary>
    [Fact]
    public async Task LayoutApi()
    {
        IPAddress[] addresses = [IPAddress.Loopback];
        DeviceStore store = new();
        using PairingSession session = new(addresses);
        using DashboardTests.Fixture game = new();
        await using WebApplication app = CompanionHost.Build(game, session, addresses, 0, store);
        await app.StartAsync();
        try
        {
            Uri origin = new(Assert.Single(app.Urls));
            string[] parts = session.PairingCode(addresses[0], origin.Port).Split('#');
            using HttpClientHandler handler = new()
            {
                UseProxy = false,
                ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                    certificate?.GetCertHashString(HashAlgorithmName.SHA256) == parts[1]
            };
            using HttpClient client = new(handler) { BaseAddress = origin };
            LayoutSnapshot input = Example(Enumerable.Repeat(Gear, 48).ToArray());
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/layout")).StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parts[2]);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/layout", input)).StatusCode);
            client.DefaultRequestHeaders.Authorization = null;
            handler.CookieContainer.Add(origin, new Cookie(DeviceEndpoints.Cookie, store.Register("Phone"), "/"));
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/layout")).StatusCode);
            client.DefaultRequestHeaders.Add("X-Delvionics", "1");
            Assert.Equal(new LayoutSnapshot(0, null), await client.GetFromJsonAsync<LayoutSnapshot>("/layout"));
            using HttpResponseMessage first = await client.PostAsJsonAsync("/layout", input);
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.Equal(1, (await first.Content.ReadFromJsonAsync<LayoutSnapshot>())!.Revision);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/layout", input)).StatusCode);
            foreach (string json in new[] { "null", "{}", "{\"revision\":0,\"layout\":null}", "{\"id\":1}" })
            {
                using StringContent body = new(json, Encoding.UTF8, "application/json");
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/layout", body)).StatusCode);
            }
            client.DefaultRequestHeaders.ExpectContinue = true;
            using StringContent huge = new(new string(' ', 300000), Encoding.UTF8, "application/json");
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await client.PostAsync("/layout", huge)).StatusCode);
            Assert.Equal(48, (await client.GetFromJsonAsync<LayoutSnapshot>("/layout"))!.Layout!.Pages[0].Tiles.Length);
            Assert.Equal(0, game.Presses);
        }
        finally { await app.StopAsync(); }
    }
}