using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SivayaanHMS.Data;
using SivayaanHMS.Api.Auth;

namespace SivayaanHMS.Api.Controllers;

/// <summary>
/// The waiting-room board — the OPD queue as a television in a public room
/// may show it: token codes, patient names and counts, and nothing else.
/// What may appear is decided in <see cref="WaitingDisplayService"/>, which
/// is also where the reasoning lives.
///
/// Two actions rather than one with a branch, so each one's rule can be read
/// on its own: the first needs a signed-in clinic user like every other
/// endpoint here, the second needs only the clinic's display key and is the
/// single anonymous route in this API that answers with a clinic's own data.
/// </summary>
[ApiController]
[Route("api/display")]
public class DisplayController(WaitingDisplayService display) : ControllerBase
{
    /// <summary>For the reception PC's second tab, on the session already signed in there.</summary>
    [FrontDesk]
    [HttpGet("board")]
    [Authorize]
    public async Task<ActionResult<DisplayBoard>> Board()
        => Ok(await display.BoardAsync());

    /// <summary>
    /// For a television with no session at all. An unknown key, a clinic that has
    /// the display switched off, and a key that has since been regenerated are all
    /// one answer — 404 — so this address tells a stranger nothing.
    ///
    /// Today only, and no date to ask with: a board is a live queue, and an
    /// address that could be walked backwards through the week would be a list of
    /// who attended this clinic, which is a different thing entirely.
    /// </summary>
    [HttpGet("board/public")]
    [AllowAnonymous]
    public async Task<ActionResult<DisplayBoard>> PublicBoard([FromQuery] string? key)
    {
        var board = await display.BoardForKeyAsync(key);
        return board is null ? NotFound() : Ok(board);
    }
}
