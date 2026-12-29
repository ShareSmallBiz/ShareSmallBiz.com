using System.Security.Claims;
using ShareSmallBiz.Portal.Controllers;

namespace ShareSmallBiz.Tests;

[TestClass]
public class GuideTests
{
    [TestMethod]
    [DataRow("", "")]
    [DataRow("User", "_Member")]
    [DataRow("Business", "_Business")]
    [DataRow("Pro User", "_Pro")]
    [DataRow("Admin", "_Admin")]
    [DataRow("Admin,Business,User", "_Member,_Business,_Admin")]
    [DataRow("Something else", "")]
    public void People_get_only_the_sections_for_their_levels(string roles, string views)
    {
        var claims = roles.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(r => new Claim(ClaimTypes.Role, r));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        Assert.AreEqual(views, string.Join(",", GuideController.LevelsFor(user).Select(level => level.View)));
    }
}
