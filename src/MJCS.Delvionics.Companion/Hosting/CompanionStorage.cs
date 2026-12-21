using MJCS.Delvionics.Companion.Compatibility;

namespace MJCS.Delvionics.Companion.Hosting;

/// <summary>Resolve per-user settings, moving the complete historical directory once without merging or overwriting data.</summary>
internal static class CompanionStorage
{
    internal static string Open(string localApplicationData)
    {
        string current = Path.Combine(localApplicationData, "MJCS.Delvionics");
        string previous = Path.Combine(localApplicationData, LegacyBranding.DirectoryName);
        if (!Directory.Exists(current) && Directory.Exists(previous))
            Directory.Move(previous, current);
        return current;
    }
}