using Microsoft.AspNetCore.Http.Features;
using MJCS.Delvionics.Companion.Devices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MJCS.Delvionics.Companion.Layouts;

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

