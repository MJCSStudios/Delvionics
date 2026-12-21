using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MJCS.Delvionics.Companion;

/// <summary>Optional release notifications. Never downloads or executes release assets.</summary>
internal sealed class ReleaseUpdates(HttpClient client, string directory)
{
    private static readonly Uri Endpoint = new("https://api.github.com/repos/MJCSStudios/Delvionics/releases/latest");
    private readonly string path = Path.Combine(directory, "updates.json");
    private Settings settings = Load(Path.Combine(directory, "updates.json"));

    internal bool Automatic => settings.Automatic;

    /// <summary>Persist explicit opt-in without storing credentials or game data.</summary>
    internal void SetAutomatic(bool enabled)
    {
        Settings next = settings with { Automatic = enabled };
        Save(next);
        settings = next;
    }

    /// <summary>Throttle background attempts, including failures, to once per day.</summary>
    internal bool IsDue(DateTimeOffset now) => Automatic &&
        (settings.LastAttempt is null || now - settings.LastAttempt.Value >= TimeSpan.FromDays(1));

    /// <summary>Read bounded public metadata from the fixed repository with normal HTTPS validation.</summary>
    internal async Task<UpdateResult> CheckAsync(bool manual, CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (!manual && !IsDue(now)) return new(null, null, "Automatic checks are off or not due yet.");
        settings = settings with { LastAttempt = now };
        try
        {
            Save(settings);
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using HttpRequestMessage request = new(HttpMethod.Get, Endpoint);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Delvionics", AppVersion.Display));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.NotFound) return new(null, null, "No stable release is published yet.");
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                return new(null, null, "GitHub is limiting requests. Try again later.");
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > 65536) throw new InvalidDataException();
            await response.Content.LoadIntoBufferAsync(65536, timeout.Token);
            using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            return Parse(document.RootElement, AppVersion.Current);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or JsonException or OperationCanceledException)
        {
            return new(null, null, "Could not check for updates. Your dashboard keeps working.");
        }
    }

    /// <summary>Accept stable semantic tags only; never navigate to a URL supplied in release metadata.</summary>
    internal static UpdateResult Parse(JsonElement release, Version current)
    {
        if (release.ValueKind != JsonValueKind.Object ||
            !release.TryGetProperty("draft", out JsonElement draft) || draft.ValueKind != JsonValueKind.False ||
            !release.TryGetProperty("prerelease", out JsonElement prerelease) || prerelease.ValueKind != JsonValueKind.False ||
            !release.TryGetProperty("tag_name", out JsonElement tag) || tag.ValueKind != JsonValueKind.String)
            return new(null, null, "No stable release is available.");
        string name = tag.GetString()!;
        if (name.Length > 64 || !Regex.IsMatch(name, @"^v?(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$", RegexOptions.CultureInvariant) ||
            !Version.TryParse(name.TrimStart('v'), out Version? version))
            return new(null, null, "Release version was not recognized.");
        return version > current
            ? new(version, new Uri("https://github.com/MJCSStudios/Delvionics/releases/tag/" + Uri.EscapeDataString(name)),
                $"Version {version} is available. View the release to download it.")
            : new(null, null, $"You're up to date ({AppVersion.Display}).");
    }

    private static Settings Load(string path)
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length <= 4096)
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new(false, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return new(false, null);
    }

    private void Save(Settings value)
    {
        Directory.CreateDirectory(directory);
        string temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(value));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private sealed record Settings(bool Automatic, DateTimeOffset? LastAttempt);
}

/// <summary>A release notification containing only a validated project release link.</summary>
internal sealed record UpdateResult(Version? Version, Uri? Release, string Message);
