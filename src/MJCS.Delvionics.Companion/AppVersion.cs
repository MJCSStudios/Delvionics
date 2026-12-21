using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Reflection;

namespace MJCS.Delvionics.Companion;

/// <summary>Release version shared by the desktop UI and update requests.</summary>
internal static class AppVersion
{
    internal static string Display => typeof(AppVersion).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.1.0";

    internal static Version Current => Version.Parse(Display.Split('-')[0]);
}
