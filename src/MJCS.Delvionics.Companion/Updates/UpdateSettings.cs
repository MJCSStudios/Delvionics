namespace MJCS.Delvionics.Companion.Updates;

/// <summary>Persisted release notification preferences and last attempt.</summary>
internal sealed record UpdateSettings(bool Automatic, DateTimeOffset? LastAttempt);
