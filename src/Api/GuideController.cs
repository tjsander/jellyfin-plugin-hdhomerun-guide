using Jellyfin.Plugin.HdHomeRunGuide.Guide;
using Jellyfin.Plugin.HdHomeRunGuide.Tasks;
using MediaBrowser.Model.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.HdHomeRunGuide.Api;

/// <summary>
/// Admin-only endpoints for the plugin's settings page.
/// </summary>
[ApiController]
[Route("HdHomeRunGuide")]
[Authorize(Policy = "RequiresElevation")]
public class GuideController : ControllerBase
{
    private readonly ITaskManager _taskManager;

    public GuideController(ITaskManager taskManager)
    {
        _taskManager = taskManager;
    }

    /// <summary>Gets the result of the most recent guide refresh.</summary>
    [HttpGet("Status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<GuideStatus> GetStatus()
        => Plugin.Instance?.Status ?? new GuideStatus();

    /// <summary>Queues a guide refresh now.</summary>
    [HttpPost("Refresh")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult Refresh()
    {
        _taskManager.QueueScheduledTask<RefreshHdHomeRunGuideTask>();
        return NoContent();
    }
}
