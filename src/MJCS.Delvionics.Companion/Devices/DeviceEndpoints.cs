using MJCS.Delvionics.Companion.Compatibility;
using MJCS.Delvionics.Companion.Pairing;

namespace MJCS.Delvionics.Companion.Devices;

/// <summary>Browser enrollment requires a fresh PIN or QR session. No administration API is exposed.</summary>
internal static class DeviceEndpoints
{
    /// <summary>Name of the remembered-device cookie.</summary>
    internal const string Cookie = "__Host-MJCS.Delvionics";

    /// <summary>Read the remembered credential with current-cookie precedence, including when that value is invalid.</summary>
    internal static string? Credential(HttpContext context) =>
        context.Request.Cookies[Cookie] ?? context.Request.Cookies[LegacyBranding.DeviceCookie];

    private static CookieOptions Options() => new()
    {
        Secure = true, HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/",
        MaxAge = DeviceStore.Lifetime, IsEssential = true
    };

    /// <summary>Reject ambient cookie requests without the dashboard header. Cross-origin requests cannot set it without CORS.</summary>
    internal static bool Authorize(HttpContext context, DeviceStore devices)
    {
        if (context.Request.Headers["X-Delvionics"] != "1" && context.Request.Headers[LegacyBranding.RequestHeader] != "1") return false;
        DeviceInfo? device = devices.Find(Credential(context));
        if (device is null) return false;
        context.Items[Cookie] = device.Id;
        return true;
    }

    /// <summary>Remember this browser or delete its current authorization.</summary>
    internal static void Map(WebApplication app, PairingSession session, DeviceStore devices)
    {
        app.MapPost("/remember", (HttpContext context, DeviceEnrollment input) =>
        {
            if (!session.Authorizes(context.Request.Headers.Authorization.ToString()))
                return Results.Unauthorized();
            try
            {
                string secret = devices.Register(input.Name ?? "Browser", Credential(context));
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
            context.Response.Cookies.Delete(LegacyBranding.DeviceCookie, delete);
            return Results.NoContent();
        });
    }
}