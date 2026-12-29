using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Portal.Areas.Admin.Controllers;

public class RoleManagerController(
    ShareSmallBizUserContext _context,
    ShareSmallBizUserManager _userManager,
    RoleManager<IdentityRole> _roleManager) : AdminBaseController(_context, _userManager, _roleManager)
{
    public async Task<IActionResult> Index()
    {
        var roles = await _roleManager.Roles.ToListAsync();
        return View(roles);
    }
    [HttpPost]
    public async Task<IActionResult> AddRole(string roleName)
    {
        var result = await _roleManager.CreateAsync(new IdentityRole((roleName ?? string.Empty).Trim()));
        if (result.Succeeded)
            TempData["SuccessMessage"] = "Role added.";
        else
            TempData["ErrorMessage"] = string.Join(" ", result.Errors.Select(e => e.Description));
        return RedirectToAction("Index");
    }
}
