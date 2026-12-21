using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.ComponentModel;
using System.Diagnostics;
using System.Xml;

namespace MJCS.Delvionics.Companion;

/// <summary>Read only the telemetry attribute from the default game profile, newest client first.</summary>
public static class GameProfile
{
    /// <summary>Prefer the running game, then a custom installation, then the standard installation.</summary>
    public static string? Discover(string directory)
    {
        string? active = ActiveChannel();
        if (active is not null)
            return ReadChannel(active);

        string config = Path.Combine(directory, "game-path.txt");
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Roberts Space Industries", "StarCitizen");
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

    private static string? ActiveChannel()
    {
        DateTime latest = DateTime.MinValue;
        string? channel = null;
        foreach (string name in new[] { "StarCitizen", "StarCitizenDev" })
        foreach (Process process in Process.GetProcessesByName(name))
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
    public static string? ReadChannel(string channel)
    {
        try
        {
            string clients = Path.Combine(channel, "USER", "Client");
            if (!Directory.Exists(clients)) return null;
            IEnumerable<string> files = Directory.GetDirectories(clients)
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
