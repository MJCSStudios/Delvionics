using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MJCS.Delvionics.Companion;

/// <summary>Serve a single named LAN adapter alongside PC loopback.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LanSettings(string? Adapter)
{
    /// <summary>An explicit bind overrides the file next to the executable.</summary>
    public static IPAddress[] Resolve(string[] args, string directory) => Resolve(args, directory, out _);

    /// <summary>Resolve listeners and report a configured adapter that has no usable address, for display in the tray.</summary>
    public static IPAddress[] Resolve(string[] args, string directory, out string? warning)
    {
        warning = null;
        string path = Path.Combine(directory, "lan.json");
        if (args.Length != 0 || !File.Exists(path))
            return PairingSession.Listeners(args);

        string name = Configured(directory);
        // Resolve again at each launch to accommodate DHCP changes.
        IPAddress[] addresses = Addresses(name);
        if (name.Length != 0 && addresses.Length == 1)
            warning = $"No private IPv4 address on adapter \"{name}\". Serving this PC only.";
        return addresses;
    }

    /// <summary>The folder whose lan.json applies: a choice saved from the window wins over the file beside the executable.</summary>
    public static string Source(string saved, string beside) => File.Exists(Path.Combine(saved, "lan.json")) ? saved : beside;

    /// <summary>The adapter name in a folder's lan.json, or empty for this PC only.</summary>
    public static string Configured(string directory)
    {
        string path = Path.Combine(directory, "lan.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<LanSettings>(File.ReadAllText(path))?.Adapter?.Trim() ?? string.Empty : string.Empty;
    }

    /// <summary>Remember an adapter, or empty for this PC only. The file is replaced only once fully written.</summary>
    public static void Save(string directory, string adapter)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "lan.json");
        string temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new LanSettings(adapter)));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Connected adapters with a private IPv4 address. Those with a router come first, since virtual adapters rarely have one.</summary>
    public static IReadOnlyList<LanAdapter> Available() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(item => item.OperationalStatus == OperationalStatus.Up && item.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(item => new LanAdapter(item.Name, Addresses(item.Name).Where(address => !IPAddress.IsLoopback(address)).ToArray(),
            item.GetIPProperties().GatewayAddresses.Any(gateway => !gateway.Address.Equals(IPAddress.Any))))
        .Where(item => item.Addresses.Count > 0)
        .OrderByDescending(item => item.HasRouter).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>Loopback plus the private IPv4 addresses of the named adapter, if it is connected.</summary>
    public static IPAddress[] Addresses(string name)
    {
        if (name.Length == 0)
            return [IPAddress.Loopback];
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(item => item.OperationalStatus == OperationalStatus.Up &&
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
            .SelectMany(item => item.GetIPProperties().UnicastAddresses)
            .Select(entry => entry.Address)
            .Where(address => PairingSession.IsPrivate(address) && !IPAddress.IsLoopback(address))
            .Prepend(IPAddress.Loopback).Distinct().ToArray();
    }
}

/// <summary>A network the operator can choose in the window.</summary>
/// <param name="Name">Windows adapter name, as stored in lan.json.</param>
/// <param name="Addresses">Private IPv4 addresses.</param>
/// <param name="HasRouter">Whether the adapter has a default gateway.</param>
public sealed record LanAdapter(string Name, IReadOnlyList<IPAddress> Addresses, bool HasRouter);
