namespace MJCS.Delvionics.Companion.Hosting;

/// <summary>Bounded, best-effort lifecycle diagnostics containing no credentials or raw arguments.</summary>
internal static class TrayLifecycleLog
{
    private static readonly object gate = new();

    internal static void Write(string directory, string message)
    {
        try
        {
            lock (gate)
            {
                // The first startup entry precedes creation of the other per-user settings.
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "tray-lifecycle.log");
                if (File.Exists(path) && new FileInfo(path).Length > 64 * 1024)
                    File.Move(path, path + ".previous", overwrite: true);
                File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O} pid={Environment.ProcessId} {message}{Environment.NewLine}");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Diagnostics must never prevent startup, hiding, or shutdown.
        }
    }
}
