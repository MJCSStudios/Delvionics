using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;

namespace MJCS.Delvionics.Companion;

/// <summary>A revision belongs to the remembered browser and is never part of a portable export.</summary>
internal sealed record LayoutSnapshot(int Revision, DashboardLayout? Layout)
{
    /// <summary>Validate every nested record, including explicit nulls from untrusted JSON files.</summary>
    internal bool Valid() => Revision is >= 0 and < int.MaxValue &&
        Layout is { Version: 1, Pages.Length: >= 1 and <= 10 } &&
        Layout.Pages.All(page => page is not null && Text(page.Name, 20) && Identifier(page.Icon) &&
            page.Tiles is { Length: <= 48 } && page.Tiles.All(ValidTile));

    private static bool ValidTile(DashboardTile? tile) =>
        tile is { Kind: "action" or "widget", Width: >= 1 and <= 3, Color: >= 0 and <= 4 } &&
        Text(tile.Label, 32) && Identifier(tile.Icon) && Identifier(tile.Key, true);

    private static bool Identifier(string? value, bool key = false) =>
        value is { Length: > 0 } && value.Length <= (key ? 128 : 32) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' || (key && c is '.' or ':'));

    private static bool Text(string? value, int limit) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl);
}

/// <summary>Portable format without credentials, device identifiers or telemetry.</summary>
internal sealed record DashboardLayout(int Version, DashboardPage[] Pages);

/// <summary>Page order determines the order of the navigation bar.</summary>
internal sealed record DashboardPage(string Name, string Icon, DashboardTile[] Tiles);

/// <summary>One presentation choice. Imported action names still require live game authorization.</summary>
internal sealed record DashboardTile(string Kind, string Key, string Label, string Icon, int Width, int Color);

/// <summary>Another tab saved after this editor loaded.</summary>
internal sealed class LayoutConflictException : Exception;

/// <summary>Serve only the layout owned by a remembered-device cookie validated by the host.</summary>
internal static class LayoutEndpoints
{
    private const int Limit = 256 * 1024;
    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 10
    };

    internal static void Map(WebApplication app, DeviceStore devices)
    {
        app.MapGet("/layout", (HttpContext context) =>
            context.Items[DeviceEndpoints.Cookie] is Guid id && devices.ReadDashboard(id) is LayoutSnapshot saved
                ? Results.Json(saved) : Results.Unauthorized());
        Func<HttpContext, Task<IResult>> handler = context => Save(context, devices);
        app.MapPost("/layout", handler);
    }

    private static async Task<IResult> Save(HttpContext context, DeviceStore devices)
    {
        // A session bearer may read telemetry but cannot identify an individual device.
        if (context.Items[DeviceEndpoints.Cookie] is not Guid id) return Results.Unauthorized();
        if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        if (context.Request.ContentLength > Limit) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        // Raise the small global Kestrel limit only for authenticated layout writes, including chunked bodies.
        IHttpMaxRequestBodySizeFeature? limit = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = Limit;
        try
        {
            LayoutSnapshot? input = await JsonSerializer.DeserializeAsync<LayoutSnapshot>(
                context.Request.Body, Strict, context.RequestAborted);
            if (input is null) return Results.BadRequest();
            LayoutSnapshot? saved = devices.WriteDashboard(id, input);
            return saved is null ? Results.Unauthorized() : Results.Json(saved);
        }
        catch (JsonException) { return Results.BadRequest(); }
        catch (ArgumentException) { return Results.BadRequest(); }
        catch (LayoutConflictException) { return Results.Conflict(); }
        catch (BadHttpRequestException error) { return Results.StatusCode(error.StatusCode); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}

