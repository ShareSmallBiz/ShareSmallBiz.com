using ShareSmallBiz.Portal.Infrastructure.Extensions;

namespace ShareSmallBiz.Tests;

[TestClass]
public class JwtSecretValidationTests
{
    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("too-short-secret")]
    [DataRow(IdentityExtensions.PlaceholderJwtSecret)]
    public void InvalidSecrets_FailStartup(string? secret)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => IdentityExtensions.ValidateJwtSecret(secret));
    }

    [TestMethod]
    public void UniqueSecret_IsAccepted()
    {
        var secret = Convert.ToBase64String(Guid.NewGuid().ToByteArray()) + Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        Assert.AreEqual(secret, IdentityExtensions.ValidateJwtSecret(secret));
    }
}
