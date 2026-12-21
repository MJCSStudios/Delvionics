using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
namespace MJCS.Delvionics.Companion;

/// <summary>Browser enrollment requires a fresh PIN or QR session. No administration API is exposed.</summary>
internal static class DeviceEndpoints
{
    /// <summary>Name of the remembered-device cookie.</summary>
    internal const string Cookie = "__Host-MJCS.StarDeck";

    private static CookieOptions Options() => new()
    {
        Secure = true, HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/",
        MaxAge = DeviceStore.Lifetime, IsEssential = true
    };

    /// <summary>Reject ambient cookie requests without the dashboard header. Cross-origin requests cannot set it without CORS.</summary>
    internal static bool Authorize(HttpContext context, DeviceStore devices)
    {
        if (context.Request.Headers["X-StarDeck"] != "1") return false;
        DeviceInfo? device = devices.Find(context.Request.Cookies[Cookie]);
        if (device is null) return false;
        context.Items[Cookie] = device.Id;
        return true;
    }

    /// <summary>Remember this browser or delete its current authorization.</summary>
    internal static void Map(WebApplication app, PairingSession session, DeviceStore devices)
    {
        app.MapPost("/remember", (HttpContext context, Enrollment input) =>
        {
            if (!session.Authorizes(context.Request.Headers.Authorization.ToString()))
                return Results.Unauthorized();
            try
            {
                string secret = devices.Register(input.Name ?? "Browser", context.Request.Cookies[Cookie]);
                context.Response.Cookies.Append(Cookie, secret, Options());
                return Results.NoContent();
            }
            catch (InvalidOperationException)
            {
                return Results.Conflict();
            }
        });
        app.MapPost("/forget", (HttpContext context) =>
        {
            if (context.Items[Cookie] is not Guid id) return Results.Unauthorized();
            devices.Revoke(id);
            CookieOptions delete = Options();
            delete.MaxAge = null;
            context.Response.Cookies.Delete(Cookie, delete);
            return Results.NoContent();
        });
    }

    private sealed record Enrollment(string? Name);
}
