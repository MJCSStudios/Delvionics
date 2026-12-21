using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace MJCS.Delvionics.Companion;

/// <summary>Desktop metadata. Neither a secret nor a token fingerprint is displayed.</summary>
public sealed record DeviceInfo(Guid Id, string Name, DateTimeOffset Created, DateTimeOffset LastSeen, DateTimeOffset Expires)
{
    // Keeping layout and credential together makes revocation and expiry a single atomic commit.
    [System.Text.Json.Serialization.JsonInclude]
    internal LayoutSnapshot Dashboard { get; init; } = new(0, null);
}

/// <summary>Small per-user registry of hashed, independently revocable browser credentials.</summary>
public sealed class DeviceStore
{
    /// <summary>Cookie and server use the same fixed lifetime.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(365);
    private readonly Lock gate = new();
    private readonly string? file;
    private readonly TimeProvider clock;
    private Dictionary<string, DeviceInfo> entries;
    private DateTimeOffset nextSave;

    /// <summary>Use an isolated in-memory registry when no directory is supplied.</summary>
    public DeviceStore(string? directory = null, TimeProvider? time = null)
    {
        clock = time ?? TimeProvider.System;
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
            file = Path.Combine(directory, "devices.json");
        }
        entries = File.Exists(file)
            ? JsonSerializer.Deserialize<Dictionary<string, DeviceInfo>>(File.ReadAllBytes(file))
                ?? throw new InvalidDataException("Empty device registry.")
            : [];
        nextSave = clock.GetUtcNow().AddMinutes(10);
    }

    /// <summary>Remove terminal control characters and restrict labels to 40 readable characters.</summary>
    private static string Label(string value)
    {
        string name = new(value.Where(c => char.IsLetterOrDigit(c) || " ._()-".Contains(c)).Take(40).ToArray());
        return string.IsNullOrWhiteSpace(name) ? "Browser" : name.Trim();
    }

    private static string Digest(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(value)));

    /// <summary>Issue an opaque browser credential. Store only its digest and metadata.</summary>
    public string Register(string name, string? replacing = null)
    {
        lock (gate)
        {
            DateTimeOffset now = clock.GetUtcNow();
            Dictionary<string, DeviceInfo> next = Active();
            if (replacing?.Length == 43) next.Remove(Digest(replacing));
            if (next.Count >= 100) throw new InvalidOperationException("Remove unused devices before pairing more.");
            string secret = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            next.Add(Digest(secret), new DeviceInfo(Guid.NewGuid(), Label(name), now, now, now + Lifetime));
            Commit(next);
            return secret;
        }
    }

    /// <summary>Recheck each request so a desktop revocation takes effect on the next poll.</summary>
    public DeviceInfo? Find(string? secret)
    {
        if (secret?.Length != 43) return null;
        lock (gate)
        {
            string digest = Digest(secret);
            DateTimeOffset now = clock.GetUtcNow();
            if (!entries.TryGetValue(digest, out DeviceInfo? device) || device.Expires <= now) return null;
            if (now - device.LastSeen >= TimeSpan.FromSeconds(10))
                entries[digest] = device = device with { LastSeen = now };
            // Keep telemetry polling off the disk. Checkpoint activity at most once per ten minutes.
            if (now >= nextSave) Commit(Active());
            return device;
        }
    }

    private Dictionary<string, DeviceInfo> Active() =>
        entries.Where(pair => pair.Value.Expires > clock.GetUtcNow()).ToDictionary();

    /// <summary>Return an immutable snapshot ordered by recent use.</summary>
    public DeviceInfo[] List()
    {
        lock (gate) return Active().Values.OrderByDescending(device => device.LastSeen).ToArray();
    }

    /// <summary>Change a desktop label without changing the credential.</summary>
    public bool Rename(Guid id, string name) => Change(id, Label(name));

    /// <summary>Forget one device by its stable public identifier.</summary>
    public bool Revoke(Guid id) => Change(id, null);

    private bool Change(Guid id, string? name)
    {
        lock (gate)
        {
            Dictionary<string, DeviceInfo> next = Active();
            string? key = next.FirstOrDefault(pair => pair.Value.Id == id).Key;
            if (key is null) return false;
            if (name is null) next.Remove(key);
            else next[key] = next[key] with { Name = name };
            Commit(next);
            return true;
        }
    }

    /// <summary>Invalidate every remembered credential, leaving temporary sessions untouched.</summary>
    public void RevokeAll()
    {
        lock (gate) Commit([]);
    }

    /// <summary>Look up the remembered device again under the registry lock to guard against revocation.</summary>
    internal LayoutSnapshot? ReadDashboard(Guid id)
    {
        lock (gate)
            return entries.Values.FirstOrDefault(device => device.Id == id && device.Expires > clock.GetUtcNow())?.Dashboard;
    }

    /// <summary>Validate and commit one revision, preventing stale tabs from overwriting newer layouts.</summary>
    internal LayoutSnapshot? WriteDashboard(Guid id, LayoutSnapshot request)
    {
        if (!request.Valid()) throw new ArgumentException("Invalid dashboard layout.", nameof(request));
        lock (gate)
        {
            Dictionary<string, DeviceInfo> next = Active();
            string? key = next.FirstOrDefault(pair => pair.Value.Id == id).Key;
            if (key is null) return null;
            DeviceInfo device = next[key];
            if (device.Dashboard.Revision != request.Revision)
                throw new LayoutConflictException();
            LayoutSnapshot saved = request with { Revision = checked(request.Revision + 1) };
            next[key] = device with { Dashboard = saved };
            Commit(next);
            return saved;
        }
    }

    private void Commit(Dictionary<string, DeviceInfo> next)
    {
        // Publish changes only after replacing the file successfully.
        if (file is not null)
        {
            string temp = file + ".new";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(next));
            File.Move(temp, file, true);
        }
        entries = next;
        nextSave = clock.GetUtcNow().AddMinutes(10);
    }
}

