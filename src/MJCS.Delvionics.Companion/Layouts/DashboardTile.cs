namespace MJCS.Delvionics.Companion.Layouts;

/// <summary>One presentation choice. Imported action names still require live game authorization.</summary>
internal sealed record DashboardTile(string Kind, string Key, string Label, string Icon, int Width, int Color, double Height = 1);