namespace MJCS.Delvionics.Companion.Tray.Controls;

/// <summary>How a <see cref="DeckButton"/> is painted.</summary>
internal enum DeckButtonStyle
{
    /// <summary>Accent outline.</summary>
    Outline,
    /// <summary>One segment of the tab strip.</summary>
    Tab,
    /// <summary>Full-width row with an icon and a chevron.</summary>
    Row,
    /// <summary>Icon only, for the title bar.</summary>
    Chrome,
    /// <summary>Plain text and icon without a border.</summary>
    Link
}
