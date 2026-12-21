namespace MJCS.Delvionics.Companion.Updates;

/// <summary>A release notification containing only a validated project release link.</summary>
internal sealed record UpdateResult(Version? Version, Uri? Release, string Message);
