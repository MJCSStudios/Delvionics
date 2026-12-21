namespace MJCS.Delvionics.Companion.GameIntegration;

/// <summary>Desktop-only record of one forwarded action, including the game's sanitized explanation.</summary>
/// <param name="At">Local time the result arrived.</param>
/// <param name="Name">Action name sent to the game.</param>
/// <param name="Success">Whether the game accepted it.</param>
/// <param name="Message">The text the browser was shown.</param>
/// <param name="Detail">Game status and reason, or the failure type. Never sent to browsers.</param>
public sealed record ActionReport(DateTimeOffset At, string Name, bool Success, string Message, string? Detail);
