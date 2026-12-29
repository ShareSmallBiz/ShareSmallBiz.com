using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace ShareSmallBiz.Portal.Controllers;

/// <summary>
/// The member guide. Each level has its own section, and people are only sent the sections for levels they hold.
/// </summary>
[Authorize]
[Route("Guide")]
public class GuideController : Controller
{
    /// <summary>A level's role name, its heading and the view that holds its section.</summary>
    public sealed record Level(string Role, string Title, string View)
    {
        public string Anchor => View.TrimStart('_').ToLowerInvariant();
    }

    private static readonly Level[] Levels =
    [
        new("User", "Member", "_Member"),
        new("Business", "Business", "_Business"),
        new("Pro User", "Pro", "_Pro"),
        new("Admin", "Admin", "_Admin"),
    ];

    public static IReadOnlyList<Level> LevelsFor(ClaimsPrincipal user) =>
        [.. Levels.Where(level => user.IsInRole(level.Role))];

    [HttpGet("")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Index() => View(LevelsFor(User));
}
