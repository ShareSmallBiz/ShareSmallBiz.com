using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Models;

namespace ShareSmallBiz.Tests;

[TestClass]
public class SocialSitesTests
{
    [TestMethod]
    [DataRow("YouTube", "@mybakery", "https://www.youtube.com/@mybakery")]
    [DataRow("YouTube", " youtube.com/@mybakery ", "https://www.youtube.com/@mybakery")]
    [DataRow("YouTube", "http://m.youtube.com/@mybakery/videos?view=0", "https://www.youtube.com/@mybakery")]
    [DataRow("YouTube", "https://www.youtube.com/channel/UCabc123", "https://www.youtube.com/channel/UCabc123")]
    [DataRow("YouTube", "https://www.youtube.com/c/MyBakery", "https://www.youtube.com/c/MyBakery")]
    [DataRow("YouTube", "https://www.youtube.com/watch?v=dQw4w9WgXcQ", null)]
    [DataRow("YouTube", "https://youtu.be/dQw4w9WgXcQ", null)]
    [DataRow("YouTube", "https://www.youtube.com/", null)]
    [DataRow("YouTube", "https://www.youtube.com/channel/", null)]
    [DataRow("YouTube", "https://youtube.com.evil.example/@mybakery", null)]
    [DataRow("YouTube", "https://notyoutube.com/@mybakery", null)]
    [DataRow("YouTube", "https://youtube.com@evil.example/@mybakery", null)]
    [DataRow("YouTube", "javascript:alert(1)//youtube.com/@a", null)]
    [DataRow("YouTube", "My Bakery", null)]
    [DataRow("YouTube", "", null)]
    [DataRow("YouTube", null, null)]
    [DataRow("LinkedIn", "https://www.linkedin.com/in/someone/", "https://www.linkedin.com/in/someone/")]
    [DataRow("LinkedIn", "https://example.com/in/someone", null)]
    [DataRow("Facebook", "facebook.com/profile.php?id=42", "https://facebook.com/profile.php?id=42")]
    [DataRow("Instagram", "@mybakery", "https://www.instagram.com/mybakery")]
    [DataRow("MySpace", "https://myspace.com/tom", null)]
    public void Clean_KeepsOnlyRealAddressesOnThatSite(string site, string? text, string? expected) =>
        Assert.AreEqual(expected, SocialSites.Clean(site, text));

    [TestMethod]
    public void UserModel_ShowsYouTubeFirstAndLeavesOutBadLinks()
    {
        var user = new ShareSmallBizUser
        {
            SocialLinks =
            [
                new() { Platform = "LinkedIn", Url = "https://www.linkedin.com/in/someone" },
                new() { Platform = "Facebook", Url = "BuyAccounts.example" },
                new() { Platform = "YouTube", Url = "https://www.youtube.com/@mybakery" },
            ]
        };
        CollectionAssert.AreEqual(new[] { "YouTube", "LinkedIn" }, new UserModel(user).SocialLinks.Select(l => l.Site.Name).ToArray());
    }
}
