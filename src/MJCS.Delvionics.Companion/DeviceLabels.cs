using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using System.Globalization;

namespace MJCS.Delvionics.Companion;

/// <summary>Desktop presentation and validation rules for remembered browser names.</summary>
public static class DeviceLabels
{
    /// <summary>Maximum label length, matching <see cref="DeviceStore"/>.</summary>
    public const int MaxLength = 40;

    private const string Punctuation = " ._()-";

    /// <summary>
    /// Treat browser-supplied names as untrusted text. Strip control and format characters and append a short
    /// public ID so browsers with the same name can be told apart. No secret or token digest is shown.
    /// </summary>
    public static string Display(DeviceInfo device) => $"{Name(device)}  [{ShortId(device)}]";

    /// <summary>The sanitized name alone.</summary>
    public static string Name(DeviceInfo device) =>
        new(device.Name.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray());

    /// <summary>First eight hex digits of the public registry identifier.</summary>
    public static string ShortId(DeviceInfo device) => device.Id.ToString("N")[..8];

    /// <summary>Guess the kind of device from its label alone. Anything unclear is shown as a browser.</summary>
    internal static (string Kind, string Icon) Kind(string name)
    {
        bool Has(params string[] words) => words.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));
        return Has("tablet", "ipad", "galaxy tab", "pixel tab") ? ("Tablet", "tablet")
            : Has("phone", "pixel", "galaxy", "android", "mobile") ? ("Phone", "phone")
            : ("Browser", "laptop");
    }

    /// <summary>Whether the browser was active within the last minute.</summary>
    internal static bool IsRecent(DateTimeOffset seen, DateTimeOffset now) => now - seen < TimeSpan.FromMinutes(1);

    /// <summary>Describe an activity time relative to now.</summary>
    internal static string Ago(DateTimeOffset seen, DateTimeOffset now)
    {
        TimeSpan age = now - seen;
        int days = (now.ToLocalTime().Date - seen.ToLocalTime().Date).Days;
        static string Count(int value, string unit) => $"{value} {unit}{(value == 1 ? string.Empty : "s")} ago";
        return IsRecent(seen, now) ? "Now"
            : age < TimeSpan.FromHours(1) ? Count((int)age.TotalMinutes, "minute")
            : days == 0 || age < TimeSpan.FromHours(6) ? Count((int)age.TotalHours, "hour")
            : days == 1 ? "Yesterday"
            : days < 30 ? Count(days, "day")
            : seen.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>Accept up to 40 letters, digits, spaces and ._()- with at least one visible character.</summary>
    public static bool IsValidName(string? name)
    {
        string value = name?.Trim() ?? string.Empty;
        return value.Length is > 0 and <= MaxLength && value.All(c => char.IsLetterOrDigit(c) || Punctuation.Contains(c));
    }
}
