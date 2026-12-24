using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.FileProviders;
using MJCS.Delvionics.Companion.Compatibility;
using MJCS.Delvionics.Companion.Controllers;
using MJCS.Delvionics.Companion.Devices;
using MJCS.Delvionics.Companion.GameIntegration;
using MJCS.Delvionics.Companion.Layouts;
using MJCS.Delvionics.Companion.Networking;
using MJCS.Delvionics.Companion.Pairing;
using MJCS.Delvionics.Companion.Tray;
using MJCS.Delvionics.Core;
using System.Net;
using System.Windows.Forms;

namespace MJCS.Delvionics.Companion.Hosting;

/// <summary>Minimal HTTPS companion for a local Star Citizen installation, controlled from the Windows notification area.</summary>
public static class CompanionHost
{
    internal const int Port = 7443;

    /// <summary>
    /// Unauthenticated paths: the dashboard shell, the PIN exchange and the installable-app assets.
    /// Everything else, including telemetry and actions, requires a pairing credential.
    /// </summary>
    internal static readonly IReadOnlySet<string> PublicPaths = new HashSet<string>(StringComparer.Ordinal)
    {
        "/", "/pair", "/accessibility.js", "/accessibility.css", "/deck.css", "/render.js", "/connection.js", "/app.js", "/custom.js", "/sw.js", "/manifest.webmanifest",
        "/layouts.js", "/widgets.js", "/widgets.css", "/mfd.css", "/editor.js", "/editor.css", "/flight-tools.js",
        "/icons/icon-192.png", "/icons/icon-512.png", "/icons/maskable-512.png", "/icons/apple-touch-icon.png"
    };

    /// <summary>Starts the tray app. A second launch shows the running window instead of starting another server.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        CompanionOptions options = CompanionOptions.Parse(args);
        if (options.Quit)
        {
            // Only signal. Never start a server. Exit code 0 when a running copy was asked to quit.
            return SingleInstance.SignalQuit() ? 0 : 2;
        }
        if (options.Hide)
            return SingleInstance.SignalHide() ? 0 : 2;
        if (options.AllowFirewall)
        {
            // Elevated helper. Only the rule for this executable and port is touched. Never start a server as administrator.
            return FirewallAccess.Allow(Environment.ProcessPath, Port) ? 0 : 3;
        }
        using SingleInstance? instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            // Sign-in launches stay silent. A manual launch brings the existing window forward.
            if (!options.Hidden)
                SingleInstance.SignalExisting();
            return 0;
        }

        ApplicationConfiguration.Initialize();
        // Read the optional unattended credential once and remove it from this process environment.
        string? configured = Environment.GetEnvironmentVariable("DELVIONICS_PASSPHRASE")
            ?? Environment.GetEnvironmentVariable(LegacyBranding.PassphraseVariable);
        Environment.SetEnvironmentVariable(LegacyBranding.PassphraseVariable, null);
        Environment.SetEnvironmentVariable("DELVIONICS_PASSPHRASE", null);
        try
        {
            // Retain the existing device registry, network choice and protected certificate keys.
            string directory = CompanionStorage.Open(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            TrayLifecycleLog.Write(directory, $"startup hidden={options.Hidden}");
            string settings = LanSettings.Source(directory, AppContext.BaseDirectory);
            IPAddress[] addresses = LanSettings.Resolve(options.ListenerArgs, settings, out string? warning);
            // Null locks the network picker while --bind overrides it.
            string? network = options.ListenerArgs.Length == 0 ? LanSettings.Configured(settings) : null;
            DeviceStore devices = new(directory);
            using PairingSession session = new(addresses, directory);
            using TrayApplication tray = new(new CompanionRuntime(session, devices, addresses, Port), instance, options.Hidden, configured, warning,
                directory, network);
            Application.Run(tray);
            return 0;
        }
        catch (Exception error) when (CompanionRuntime.Describe(error) is string message)
        {
            MessageBox.Show(message, "MJCS Delvionics", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    /// <summary>Builds the same endpoints for production and for loopback integration tests.</summary>
    public static WebApplication Build(IGameClient game, PairingSession session, IPAddress[] addresses, int port, DeviceStore? registry = null)
    {
        DeviceStore devices = registry ?? new DeviceStore();
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(DeckController).Assembly.FullName,
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Configuration.Sources.Clear();
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 1024;
            // Each HTTP/1.1 tab holds one connection open for /events and may open another for actions.
            options.Limits.MaxConcurrentConnections = 32;
            foreach (IPAddress address in addresses)
            {
                if (!PairingSession.IsPrivate(address))
                    throw new ArgumentException("Use a private interface.", nameof(addresses));

                options.Listen(address, port, endpoint =>
                {
                    endpoint.Protocols = HttpProtocols.Http1AndHttp2;
                    // Select per handshake so a renewed or newly trusted certificate applies without a restart.
                    endpoint.UseHttps(new Microsoft.AspNetCore.Server.Kestrel.Https.HttpsConnectionAdapterOptions
                    {
                        ServerCertificateSelector = (_, _) => session.Certificate
                    });
                });
            }
        });
        builder.Services.AddControllersWithViews();
        builder.Services.AddSingleton(game);
        builder.Services.AddSingleton<GameRelay>();
        builder.Services.AddHostedService(services => services.GetRequiredService<GameRelay>());
        WebApplication app = builder.Build();

        // Authenticate before JSON binding so malformed unauthenticated requests reveal nothing.
        app.Use(async (context, next) =>
        {
            context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'; form-action 'none'";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.CacheControl = "no-store";
            if (!context.Request.IsHttps ||
                context.Connection.RemoteIpAddress is not IPAddress peer ||
                !PairingSession.IsPrivate(peer) ||
                (!PublicPaths.Contains(context.Request.Path.Value ?? string.Empty) &&
                 !session.Authorizes(context.Request.Headers.Authorization.ToString()) &&
                 !DeviceEndpoints.Authorize(context, devices)))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            await next(context);
        });

        // Serve the embedded dashboard so a single-file build needs nothing beside the executable.
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new ManifestEmbeddedFileProvider(typeof(CompanionHost).Assembly, "wwwroot")
        });
        // Require JSON, with no cross-origin access. Never embed a code in a request URL.
        app.MapPost("/pair", (string[] codes) =>
            codes.Length == 1 && session.Exchange(codes[0]) is string token
                ? Results.Ok(new { token }) : Results.Unauthorized());
        DeviceEndpoints.Map(app, session, devices);
        LayoutEndpoints.Map(app, devices);
        StateStream.Map(app, session, devices);
        app.MapControllers();
        return app;
    }
}
