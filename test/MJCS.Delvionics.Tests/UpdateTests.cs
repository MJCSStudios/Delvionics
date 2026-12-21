using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using MJCS.Delvionics.Companion;
using System.Net;
using System.Text;
using System.Text.Json;

namespace MJCS.Delvionics.Tests;

/// <summary>Release checks use synthetic HTTP responses, never the public GitHub service.</summary>
public sealed class UpdateTests
{
    /// <summary>Validate release metadata and failure handling without external requests.</summary>
    [Theory]
    [InlineData("v0.2.0", false, false, true)]
    [InlineData("0.10.0", false, false, true)]
    [InlineData("v0.1.0", false, false, false)]
    [InlineData("v0.0.9", false, false, false)]
    [InlineData("v0.2.0-beta.1", false, false, false)]
    [InlineData("v0.2.0", true, false, false)]
    [InlineData("v0.2.0", false, true, false)]
    [InlineData("https://example.com/evil", false, false, false)]
    [InlineData("v99999999999999999.0.0", false, false, false)]
    public void OnlyNewStableVersionsOfferFixedRepositoryLinks(string tag, bool draft, bool prerelease, bool offered)
    {
        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(new { tag_name = tag, draft, prerelease, html_url = "https://example.com/evil" }));
        UpdateResult result = ReleaseUpdates.Parse(json.RootElement, new Version(0, 1, 0));
        Assert.Equal(offered, result.Release is not null);
        if (offered) Assert.StartsWith("https://github.com/MJCSStudios/Delvionics/releases/tag/", result.Release!.AbsoluteUri);
    }

    /// <summary>Check bounded responses and persisted update preferences with an isolated fixture.</summary>
    [Fact]
    public async Task OptInAndDailyThrottlePersistAcrossRestarts()
    {
        Version current = AppVersion.Current;
        string body = JsonSerializer.Serialize(new
        {
            tag_name = $"v{current.Major}.{current.Minor}.{current.Build + 1}",
            draft = false,
            prerelease = false
        });
        using Fixture fixture = new(HttpStatusCode.OK, body);
        ReleaseUpdates updates = new(fixture.Client, fixture.Directory);
        Assert.False(updates.Automatic);
        await updates.CheckAsync(false);
        Assert.Equal(0, fixture.Handler.Calls);
        updates.SetAutomatic(true);
        Assert.True(updates.IsDue(DateTimeOffset.UtcNow));
        Assert.NotNull((await updates.CheckAsync(false)).Release);
        Assert.Equal(1, fixture.Handler.Calls);
        ReleaseUpdates restarted = new(fixture.Client, fixture.Directory);
        Assert.True(restarted.Automatic);
        Assert.False(restarted.IsDue(DateTimeOffset.UtcNow));
        await restarted.CheckAsync(false);
        Assert.Equal(1, fixture.Handler.Calls);
        await restarted.CheckAsync(true);
        Assert.Equal(2, fixture.Handler.Calls);
        Assert.True(restarted.IsDue(DateTimeOffset.UtcNow.AddDays(2)));
    }

    /// <summary>Validate release metadata and failure handling without external requests.</summary>
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "", "No stable release")]
    [InlineData(HttpStatusCode.Forbidden, "", "limiting")]
    [InlineData(HttpStatusCode.TooManyRequests, "", "limiting")]
    [InlineData(HttpStatusCode.OK, "not json", "Could not check")]
    [InlineData(HttpStatusCode.InternalServerError, "", "Could not check")]
    public async Task MissingReleaseAndFailuresAreNonfatal(HttpStatusCode status, string body, string expected)
    {
        using Fixture fixture = new(status, body);
        UpdateResult result = await new ReleaseUpdates(fixture.Client, fixture.Directory).CheckAsync(true);
        Assert.Null(result.Release);
        Assert.Contains(expected, result.Message);
    }

    /// <summary>Check bounded responses and persisted update preferences with an isolated fixture.</summary>
    [Fact]
    public async Task OversizedMetadataIsRejected()
    {
        using Fixture fixture = new(HttpStatusCode.OK, new string('x', 65537));
        Assert.Null((await new ReleaseUpdates(fixture.Client, fixture.Directory).CheckAsync(true)).Release);
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Directory = Path.Combine(Path.GetTempPath(), "delvionics-updates-test-" + Guid.NewGuid());
        internal readonly Handler Handler;
        internal readonly HttpClient Client;
        internal Fixture(HttpStatusCode status, string body)
        {
            Handler = new(status, body);
            Client = new(Handler);
        }
        public void Dispose()
        {
            Client.Dispose();
            if (System.IO.Directory.Exists(Directory)) System.IO.Directory.Delete(Directory, true);
        }
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal("https://api.github.com/repos/MJCSStudios/Delvionics/releases/latest", request.RequestUri!.AbsoluteUri);
            Assert.Null(request.Headers.Authorization);
            Assert.StartsWith("Delvionics/", request.Headers.UserAgent.ToString());
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
