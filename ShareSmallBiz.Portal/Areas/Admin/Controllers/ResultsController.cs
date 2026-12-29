using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Portal.Areas.Admin.Controllers;

/// <summary>How often each member's listing was used in the last 30 days.</summary>
public class ResultsController(
    ShareSmallBizUserContext context, ShareSmallBizUserManager userManager, RoleManager<IdentityRole> roleManager,
    ProfileResultsService results) : AdminBaseController(context, userManager, roleManager)
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewData["Since"] = await results.GetFirstDayAsync();
        return View(await results.GetEveryoneAsync(ProfileResultsService.Today));
    }
}
