using ShareSmallBiz.Portal.Controllers;
using ShareSmallBiz.Portal.Infrastructure.Models;

namespace ShareSmallBiz.Tests;

[TestClass]
public class DocumentStartTests
{
    [TestMethod]
    public void For_FillsInPublicDetailsAndACodeForTheProfile()
    {
        var start = DocumentStart.For(new UserModel
        {
            UserName = "pat", DisplayName = "Pat's Bakery", PublicPhone = "(316) 555-0100", WebsiteUrl = "https://www.pats.example.com/shop",
            BusinessType = "Food and drink", Bio = "We bake bread"
        }, "https://example.com", isPro: true, chatHubUrl: null);

        Assert.AreEqual("Pat's Bakery", start.Name);
        Assert.AreEqual("pats.example.com", start.Website);
        Assert.AreEqual("example.com/profiles/pat", start.ProfileAddress);
        Assert.IsNull(start.Logo);
        Assert.AreEqual("Food and drink. We bake bread", start.About);
        var code = Convert.FromBase64String(start.ProfileQrCode["data:image/png;base64,".Length..]);
        CollectionAssert.AreEqual("PNG"u8.ToArray(), code[1..4]);
    }

    [TestMethod]
    public void For_NeverStartsWithAnEmailAddressAsTheName() =>
        Assert.AreEqual(string.Empty, DocumentStart.For(
            new UserModel { UserName = "pat@example.com", DisplayName = "pat@example.com" }, "https://example.com", false, null).Name);
}
