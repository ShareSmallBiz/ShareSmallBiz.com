using System.Security.Claims;
using Microsoft.AspNetCore.RateLimiting;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Portal.Controllers;

public sealed record ResultsPage(string? Name, bool CanSee, ResultTotals Recent, List<MonthResults> Months, DateOnly? Since);

/// <summary>Shows Pro members how often their listing is used, and takes the counts from the pages.</summary>
[Route("Results")]
public class ResultsController(ProfileResultsService results, ShareSmallBizUserManager userManager) : Controller
{
    /// <summary>The signed-in member's results. Admins can open anyone's.</summary>
    [HttpGet("")]
    [Authorize]
    public async Task<IActionResult> Index(string? userId = null)
    {
        var isAdmin = User.IsInRole("Admin");
        var user = userId != null && isAdmin ? await userManager.FindByIdAsync(userId) : await userManager.GetUserAsync(User);
        if (user == null)
            return NotFound();

        Response.Headers.CacheControl = "no-store";
        var canSee = isAdmin || User.IsInRole("Pro User");
        var (recent, months) = canSee ? await results.GetAsync(user.Id, ProfileResultsService.Today) : (new(0, 0, 0, 0), []);
        return View(new ResultsPage(userId != null && isAdmin ? user.DisplayName : null, canSee, recent, months, await results.GetFirstDayAsync()));
    }

    /// <summary>A page saying that a profile was opened or one of its links used. It keeps nothing about the visitor.</summary>
    [HttpPost("Count")]
    [IgnoreAntiforgeryToken]
    [EnableRateLimiting("count")]
    public async Task<IActionResult> Count([FromForm] string? id, [FromForm] string? what)
    {
        // Other sites and robots don't count, and neither do the member or our team
        if (Request.Headers["Sec-Fetch-Site"] == "same-origin" && !IsRobot(Request.Headers.UserAgent.ToString())
            && id != null && what != null && !User.IsInRole("Admin") && User.FindFirstValue(ClaimTypes.NameIdentifier) != id)
            await results.CountAsync(id, what, ProfileResultsService.Today);
        return NoContent();
    }

    public static bool IsRobot(string browser) => browser.Length == 0
        || new[] { "bot", "crawl", "spider", "slurp", "headless", "lighthouse", "facebookexternalhit" }
            .Any(word => browser.Contains(word, StringComparison.OrdinalIgnoreCase));
}
