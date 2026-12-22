using System.ComponentModel;
using System.Diagnostics;
using System.Xml;

namespace MJCS.Delvionics.Companion.GameIntegration;

/// <summary>Read only the telemetry attribute from the default game profile, newest client first.</summary>
public static class GameProfile
{
    /// <summary>Read the optional custom installation root without exposing profile contents.</summary>
    public static string? Installation(string directory)
    {
        try
        {
            string file = Path.Combine(directory, "game-path.txt");
            return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Save a StarCitizen root containing a supported channel, or clear the override.</summary>
    public static void SaveInstallation(string directory, string path)
    {
        string root = path.Trim();
        string file = Path.Combine(directory, "game-path.txt");
        if (root.Length == 0)
        {
            File.Delete(file);
            return;
        }
        if (!Path.IsPathFullyQualified(root) ||
            !new[] { "LIVE", "PTU", "EPTU" }.Any(channel => Directory.Exists(Path.Combine(root, channel))))
            throw new ArgumentException("Choose the StarCitizen folder containing LIVE, PTU or EPTU.", nameof(path));
        File.WriteAllText(file, Path.GetFullPath(root));
    }

    /// <summary>Prefer the running game, then a custom installation, then the standard installation.</summary>
    public static string? Discover(string directory) => Discover(directory, ActiveChannel,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Roberts Space Industries", "StarCitizen"));

    /// <summary>Resolve a profile with explicit process discovery and installation defaults.</summary>
    internal static string? Discover(string directory, Func<string?> activeChannel, string defaultRoot)
    {
        string? active = activeChannel();
        if (active is not null)
            return ReadChannel(active);

        string config = Path.Combine(directory, "game-path.txt");
        string root = defaultRoot;
        if (File.Exists(config))
        {
            try
            {
                string custom = File.ReadAllText(config).Trim();
                if (Path.IsPathFullyQualified(custom))
                    root = custom;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        foreach (string channel in new[] { "LIVE", "PTU", "EPTU" })
        {
            string? value = ReadChannel(Path.Combine(root, channel));
            if (value is not null)
                return value;
        }
        return null;
    }

    private static string? ActiveChannel() => ActiveChannel(Process.GetProcessesByName);

    /// <summary>Select the newest readable game process, disposing every process handle acquired by discovery.</summary>
    internal static string? ActiveChannel(Func<string, Process[]> getProcesses)
    {
        DateTime latest = DateTime.MinValue;
        string? channel = null;
        foreach (string name in new[] { "StarCitizen", "StarCitizenDev" })
        foreach (Process process in getProcesses(name))
        {
            using (process)
            {
                try
                {
                    DateTime start = process.StartTime;
                    if (start > latest && process.MainModule?.FileName is string file)
                    {
                        channel = Directory.GetParent(file)?.Parent?.FullName;
                        latest = start;
                    }
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // A protected or exiting game may not expose its executable path.
                }
            }
        }
        return channel;
    }

    /// <summary>Ignore unavailable files and invalid XML without logging potentially sensitive contents.</summary>
    public static string? ReadChannel(string channel) => ReadChannel(channel, Directory.GetDirectories);

    /// <summary>Keep directory enumeration replaceable so transient filesystem failures can be verified without changing ACLs.</summary>
    internal static string? ReadChannel(string channel, Func<string, string[]> getDirectories)
    {
        try
        {
            string clients = Path.Combine(channel, "USER", "Client");
            if (!Directory.Exists(clients)) return null;
            IEnumerable<string> files = getDirectories(clients)
                .Select(client => Path.Combine(client, "Profiles", "default", "attributes.xml"))
                .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).ThenBy(path => path);
            foreach (string file in files)
            {
                try
                {
                    using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using XmlReader xml = XmlReader.Create(stream, new XmlReaderSettings
                    {
                        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4194304
                    });
                    while (xml.Read())
                    {
                        if (xml.NodeType != XmlNodeType.Element || xml.Name != "Attr" ||
                            xml.GetAttribute("name") != "GameTelemetryPassphrase")
                            continue;
                        string? value = xml.GetAttribute("value")?.Trim();
                        if (value is { Length: > 0 and <= 128 } && value.All(c => c is >= ' ' and <= '~'))
                            return value;
                        break;
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException)
                {
                    // The game may be rewriting a profile. Try another client.
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return null;
    }
}
