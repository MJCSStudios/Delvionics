using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using Microsoft.AspNetCore.Mvc;
using ActionResult = MJCS.Delvionics.Core.ActionResult;

namespace MJCS.Delvionics.Companion;

/// <summary>Renders the public dashboard shell and supplies the paired browser endpoints.</summary>
[ApiController]
public sealed class DeckController(GameRelay relay) : Controller
{
    /// <summary>Serve only markup. No telemetry or secret is embedded in HTML.</summary>
    [HttpGet("/")]
    public IActionResult Index() => View();

    /// <summary>Get the most recent complete snapshot without blocking the game stream.</summary>
    [HttpGet("/state")]
    public DeckState State() => relay.State;

    /// <summary>Forward one authenticated request. Do not retry on missing acknowledgement.</summary>
    [HttpPost("/action")]
    public Task<ActionResult> Press([FromBody] ActionRequest request, CancellationToken cancellationToken) =>
        relay.SendAsync(request, cancellationToken);
}
