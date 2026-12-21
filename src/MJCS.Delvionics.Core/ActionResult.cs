namespace MJCS.Delvionics.Core;

/// <summary>Command acknowledgement independent of subsequent state updates.</summary>
public sealed record ActionResult(bool Success, string Message)
{
	/// <summary>
	/// PC-only diagnostic: the game's status name and its sanitized explanation. Shown in the desktop window,
	/// never serialized to a browser.
	/// </summary>
	[System.Text.Json.Serialization.JsonIgnore]
	public string? Detail { get; init; }
}