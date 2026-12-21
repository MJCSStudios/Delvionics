using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace MJCS.Delvionics.Companion;

/// <summary>
/// Reversible per-user sign-in entry under HKCU\…\Run. No administrator rights, scheduled task or service is used.
/// Removing the value restores the previous behaviour completely.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class StartupRegistration(string keyPath = StartupRegistration.RunKey, string valueName = StartupRegistration.DefaultValue)
{
    /// <summary>Standard per-user Run key read by Windows Explorer at sign-in.</summary>
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Registry value name for this application.</summary>
    public const string DefaultValue = "MJCS.Delvionics";

    /// <summary>Quote the path so spaces are safe and start hidden in the notification area.</summary>
    public static string Command(string executable) => $"\"{executable}\" {CompanionOptions.HiddenSwitch}";

    /// <summary>Only the published apphost can be registered. A dotnet.exe host would need extra arguments.</summary>
    public static bool CanRegister(string? executable) =>
        executable is not null && Path.IsPathFullyQualified(executable) &&
        Path.GetFileName(executable).Equals("MJCS.Delvionics.Companion.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>The currently registered command, or null when sign-in startup is off.</summary>
    public string? Current()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath);
        return key?.GetValue(valueName) as string;
    }

    /// <summary>True when an entry exists, even if it points at an older copy of the app.</summary>
    public bool IsEnabled() => Current() is not null;

    /// <summary>True when the entry starts exactly this executable.</summary>
    public bool PointsTo(string executable) => string.Equals(Current(), Command(executable), StringComparison.OrdinalIgnoreCase);

    /// <summary>Start this executable hidden at the next sign-in. Replaces an entry for an older location.</summary>
    public void Enable(string executable)
    {
        if (!CanRegister(executable))
            throw new ArgumentException("Run the published MJCS.Delvionics.Companion.exe to enable startup.", nameof(executable));
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
        key.SetValue(valueName, Command(executable), RegistryValueKind.String);
    }

    /// <summary>Remove the entry. Does nothing if it is already absent.</summary>
    public void Disable()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }
}
