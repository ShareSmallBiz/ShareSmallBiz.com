using ShareSmallBiz.Portal.Data.Entities;

namespace ShareSmallBiz.Tests;

[TestClass]
public class PublicPhoneNumberTests
{
    [TestMethod]
    [DataRow("3163768028", "(316) 376-8028", "tel:+13163768028")]
    [DataRow(" (316) 376-8028 ", "(316) 376-8028", "tel:+13163768028")]
    [DataRow("+1 316.376.8028", "(316) 376-8028", "tel:+13163768028")]
    [DataRow("1-316-376-8028", "(316) 376-8028", "tel:+13163768028")]
    [DataRow("+44 20 7946 0958", "+442079460958", "tel:+442079460958")]
    [DataRow("376-8028", null, null)]
    [DataRow("0163768028", null, null)]
    [DataRow("316-376-8028 ext 5", null, null)]
    [DataRow("316+3768028", null, null)]
    [DataRow("javascript:alert(1)", null, null)]
    [DataRow("+", null, null)]
    [DataRow("", null, null)]
    [DataRow(null, null, null)]
    public void Clean_AndLink(string? text, string? shown, string? link)
    {
        Assert.AreEqual(shown, PublicPhoneNumber.Clean(text));
        Assert.AreEqual(link, PublicPhoneNumber.Link(text));
        Assert.AreEqual(shown, PublicPhoneNumber.Clean(shown), "Saving again changes nothing");
    }
}
