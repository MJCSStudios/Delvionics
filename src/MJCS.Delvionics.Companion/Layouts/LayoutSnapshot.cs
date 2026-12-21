namespace MJCS.Delvionics.Companion.Layouts;

/// <summary>A revision belongs to the remembered browser and is never part of a portable export.</summary>
internal sealed record LayoutSnapshot(int Revision, DashboardLayout? Layout)
{
    /// <summary>Validate every nested record, including explicit nulls from untrusted JSON files.</summary>
    internal bool Valid() => Revision is >= 0 and < int.MaxValue &&
        Layout is { Version: 1, Pages.Length: >= 1 and <= 10 } &&
        Layout.Pages.All(page => page is not null && Text(page.Name, 20) && Identifier(page.Icon) &&
            page.Tiles is { Length: <= 48 } && page.Tiles.All(ValidTile));

    private static bool ValidTile(DashboardTile? tile) =>
        tile is { Kind: "action" or "widget", Width: >= 1 and <= 3, Color: >= 0 and <= 4, Height: 0.5 or 1 } &&
        Text(tile.Label, 32) && Identifier(tile.Icon) && Identifier(tile.Key, true);

    private static bool Identifier(string? value, bool key = false) =>
        value is { Length: > 0 } && value.Length <= (key ? 128 : 32) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' || (key && c is '.' or ':'));

    private static bool Text(string? value, int limit) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl);
}