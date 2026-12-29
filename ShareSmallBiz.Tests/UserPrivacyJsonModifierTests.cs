using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ShareSmallBiz.Portal.Data.Enums;
using ShareSmallBiz.Portal.Infrastructure.Extensions;
using ShareSmallBiz.Portal.Infrastructure.Models;
using ShareSmallBiz.Portal.Infrastructure.Utilities;

namespace ShareSmallBiz.Tests;

[TestClass]
public class UserPrivacyJsonModifierTests
{
    private const string OwnerId = "owner-1";

    private static UserModel CreateUser() => new()
    {
        Id = OwnerId,
        Email = "owner@example.com",
        UserName = "owner",
        DisplayName = "Owner",
        Roles = ["Business"],
        LoginCount = 7,
        LastLogin = new DateTime(2026, 1, 1),
    };

    private static JsonSerializerOptions CreateOptions(ClaimsPrincipal? principal)
    {
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = principal ?? new ClaimsPrincipal(new ClaimsIdentity()) }
        };
        return new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
                .WithAddedModifier(UserPrivacyJsonModifier.Create(accessor))
        };
    }

    private static ClaimsPrincipal Principal(string userId, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    }

    private static JsonElement Serialize<T>(T value, ClaimsPrincipal? principal) =>
        JsonDocument.Parse(JsonSerializer.Serialize(value, CreateOptions(principal))).RootElement;

    [TestMethod]
    [DataRow(ProfileVisibility.Public, true, true)]
    [DataRow(ProfileVisibility.Authenticated, false, true)]
    [DataRow(ProfileVisibility.Connections, false, false)]
    [DataRow(ProfileVisibility.Private, false, false)]
    public void ProfileDetails_FollowTheVisibilitySetting(ProfileVisibility visibility, bool signedOut, bool member)
    {
        var user = CreateUser();
        user.Bio = "bio";
        user.ProfileVisibility = visibility;

        Assert.AreEqual(signedOut, Serialize(user, null).TryGetProperty("bio", out _));
        Assert.AreEqual(member, Serialize(user, Principal("other", "User")).TryGetProperty("bio", out _));
        Assert.IsTrue(Serialize(user, Principal(OwnerId, "User")).TryGetProperty("bio", out _));
        Assert.IsTrue(Serialize(user, Principal("boss", "Admin")).TryGetProperty("bio", out _));

        user.ViewerHasAccess = true;
        Assert.IsTrue(Serialize(user, Principal("other", "User")).TryGetProperty("bio", out _));
    }

    [TestMethod]
    public void HiddenViewCount_IsWrittenOnlyForTheOwnerAndAdmins()
    {
        var user = CreateUser();
        Assert.IsTrue(Serialize(user, null).TryGetProperty("profileViewCount", out _));

        user.ShowProfileViewCount = false;
        Assert.IsFalse(Serialize(user, Principal("other", "User")).TryGetProperty("profileViewCount", out _));
        Assert.IsTrue(Serialize(user, Principal(OwnerId, "User")).TryGetProperty("profileViewCount", out _));
    }

    [TestMethod]
    public void EmailUsedAsName_IsHiddenFromOthers_ButNotFromOwner()
    {
        var user = CreateUser();
        user.UserName = user.DisplayName = "owner@example.com";

        var publicJson = Serialize(user, null);
        Assert.AreEqual("Member", publicJson.GetProperty("userName").GetString());
        Assert.IsFalse(publicJson.GetRawText().Contains("owner@example.com"));
        Assert.AreEqual("owner@example.com", Serialize(user, Principal(OwnerId)).GetProperty("userName").GetString());
        Assert.AreEqual("Member", user.PublicName);
        Assert.AreEqual("/profiles", user.PublicProfilePath);
    }

    private static void AssertPrivateHidden(JsonElement user)
    {
        foreach (var name in new[] { "email", "roles", "isLockedOut", "isEmailConfirmed", "lastLogin", "loginCount" })
            Assert.IsFalse(user.TryGetProperty(name, out _), $"'{name}' should be hidden");
        Assert.AreEqual("Owner", user.GetProperty("displayName").GetString());
    }

    [TestMethod]
    public void Anonymous_DoesNotSeePrivateFields()
    {
        AssertPrivateHidden(Serialize(CreateUser(), principal: null));
    }

    [TestMethod]
    public void OtherUser_DoesNotSeePrivateFields()
    {
        AssertPrivateHidden(Serialize(CreateUser(), Principal("someone-else")));
    }

    [TestMethod]
    public void Owner_SeesOwnPrivateFields()
    {
        var json = Serialize(CreateUser(), Principal(OwnerId));
        Assert.AreEqual("owner@example.com", json.GetProperty("email").GetString());
        Assert.AreEqual(7, json.GetProperty("loginCount").GetInt32());
    }

    [TestMethod]
    public void Admin_SeesPrivateFields()
    {
        var json = Serialize(CreateUser(), Principal("admin-1", "Admin"));
        Assert.AreEqual("owner@example.com", json.GetProperty("email").GetString());
    }

    [TestMethod]
    public void NestedCreatorOnDiscussion_IsScrubbed()
    {
        var discussion = new DiscussionModel { Title = "Hello", Creator = CreateUser() };
        AssertPrivateHidden(Serialize(discussion, principal: null).GetProperty("creator"));
    }

    [TestMethod]
    public void DerivedProfileModel_IsScrubbed()
    {
        AssertPrivateHidden(Serialize(new ProfileModel(CreateUser()), principal: null));
    }

    [TestMethod]
    public void MvcJsonOptions_FromAppRegistration_ScrubPrivateFields()
    {
        // Uses the app's real MVC registration, i.e. the options controllers serialize with
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddMvcServices();
        using var provider = services.BuildServiceProvider();

        var accessor = provider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext();
        var options = provider.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;

        var json = JsonDocument.Parse(JsonSerializer.Serialize(CreateUser(), options)).RootElement;
        AssertPrivateHidden(json);
    }

    [TestMethod]
    public void FormOnlyFields_AreNeverSerialized()
    {
        var json = Serialize(CreateUser(), Principal(OwnerId));
        Assert.IsFalse(json.TryGetProperty("profilePictureFile", out _));
        Assert.IsFalse(json.TryGetProperty("profilePictureOption", out _));
        Assert.IsFalse(json.TryGetProperty("profilePicturePreview", out _));
    }
}

[TestClass]
public class UserModelDisplayTests
{
    [TestMethod]
    [DataRow("https://example.com/", "https://example.com/")]
    [DataRow("Wichitasewer.com", "https://wichitasewer.com/")]
    [DataRow("javascript://example.com/%0aalert(1)", null)]
    [DataRow("javascript:alert(1)", null)]
    [DataRow("", null)]
    public void WebsiteLink_AllowsOnlyWebAddresses(string url, string? expected) =>
        Assert.AreEqual(expected, new UserModel { WebsiteUrl = url }.WebsiteLink);

    [TestMethod]
    [DataRow("JonathanRoper", "JR")]
    [DataRow("wichitasewer", "W")]
    [DataRow("someone@example.com", "M")]
    [DataRow("", "M")]
    public void Initials_NeverExposeAnEmail(string name, string expected) =>
        Assert.AreEqual(expected, new UserModel { DisplayName = name }.Initials);
}
