using ShareSmallBiz.Portal.Infrastructure.Models;
using ShareSmallBiz.Portal.Infrastructure.Utilities;
using System.Text.Json;

namespace ShareSmallBiz.Tests;

[TestClass]
public class ShareTagsTests
{
    private const string Site = "https://example.com";

    [TestMethod]
    public void Summary_IsOneShortLineOfPlainText()
    {
        Assert.AreEqual("Pat & Sons bake bread", ShareTags.Summary("<style>h1{}</style><h1>Pat &amp; Sons</h1>\n<p>bake   bread</p>"));
        Assert.IsNull(ShareTags.Summary("<p> </p>"));
        Assert.IsNull(ShareTags.Summary(null));
        Assert.IsNull(ShareTags.Summary("."));

        var cut = ShareTags.Summary(string.Join(" ", Enumerable.Repeat("bread,", 60)))!;
        Assert.IsTrue(cut.Length <= 160 && cut.EndsWith("bread…"), cut);
        Assert.AreEqual(160, ShareTags.Summary(new string('a', 500))!.Length);
    }

    [TestMethod]
    [DataRow("/Media/Thumbnail/29", "https://example.com/Media/Thumbnail/29?size=lg")]
    [DataRow("/Media/29", "https://example.com/Media/Thumbnail/29?size=lg")]
    [DataRow("/images/profiles/a.jpg", "https://example.com/images/profiles/a.jpg")]
    [DataRow("https://cdn.example.net/a.jpg", "https://cdn.example.net/a.jpg")]
    [DataRow("https://sharesmallbiz.com/", null)]
    [DataRow("//cdn.example.net/a.jpg", null)]
    [DataRow("/img/logo.svg", null)]
    [DataRow("data:image/png;base64,AAAA", null)]
    [DataRow(null, null)]
    public void Picture_IsAFullAddressPreviewsCanShow(string? address, string? expected) =>
        Assert.AreEqual(expected, ShareTags.Picture(address, Site));

    [TestMethod]
    public void Profile_DescribesABusiness()
    {
        var profile = new UserModel
        {
            DisplayName = "Pat's </script> Bakery", City = "Wichita, KS", BusinessType = "Food and drink",
            Bio = "We bake bread.", PublicPhone = "(316) 555-0100", WebsiteUrl = "pats.example.com"
        };
        Assert.AreEqual("Pat's </script> Bakery - Food and drink in Wichita, KS", ShareTags.ProfileTitle(profile));
        Assert.AreEqual("We bake bread.", ShareTags.ProfileDescription(profile));
        profile.MetaDescription = "Fresh bread daily.";
        Assert.AreEqual("Fresh bread daily.", ShareTags.ProfileDescription(profile));

        var json = ShareTags.ProfileData(profile, $"{Site}/profiles/pat", Site);
        Assert.IsFalse(json.Contains('<'));
        var data = JsonDocument.Parse(json).RootElement;
        Assert.AreEqual("LocalBusiness", data.GetProperty("@type").GetString());
        Assert.AreEqual("KS", data.GetProperty("address").GetProperty("addressRegion").GetString());
        Assert.AreEqual("(316) 555-0100", data.GetProperty("telephone").GetString());
        Assert.IsFalse(data.TryGetProperty("image", out _));
    }

    [TestMethod]
    public void Profile_NeverShowsAnEmailAddress()
    {
        var profile = new UserModel { DisplayName = "pat@example.com" };
        var all = ShareTags.ProfileTitle(profile) + ShareTags.ProfileDescription(profile) + ShareTags.ProfileData(profile, Site, Site);
        Assert.IsFalse(all.Contains("pat@"), all);
    }
}
