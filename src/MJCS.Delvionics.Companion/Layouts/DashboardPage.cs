namespace MJCS.Delvionics.Companion.Layouts;

/// <summary>Page order determines the order of the navigation bar.</summary>
internal sealed record DashboardPage(string Name, string Icon, DashboardTile[] Tiles);
