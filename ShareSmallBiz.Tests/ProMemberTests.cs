using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Data.Enums;
using ShareSmallBiz.Portal.Infrastructure.Models;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Tests;

[TestClass]
public class ProMemberTests
{
    // Real SQLite, because the in-memory provider accepts queries SQLite rejects.
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private ShareSmallBizUserContext _context = null!;
    private UserProvider _provider = null!;

    [TestInitialize]
    public void Setup()
    {
        _connection.Open();
        _context = new(new DbContextOptionsBuilder<ShareSmallBizUserContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _context.Roles.AddRange(new IdentityRole("Business") { Id = "business" }, new IdentityRole("Pro User") { Id = "pro" });
        _context.SaveChanges();
        _provider = new(_context, null!, null!, TestHelper.CreateLogger<UserProvider>());
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Add(string id, string[] roles, Action<ShareSmallBizUser>? change = null)
    {
        var user = TestHelper.CreateUser(id: id, email: $"{id}@test.com");
        user.UserName = user.DisplayName = id;
        user.Bio = "We bake bread.";
        change?.Invoke(user);
        _context.Users.Add(user);
        _context.UserRoles.AddRange(roles.Select(r => new IdentityUserRole<string> { UserId = id, RoleId = r }));
        _context.SaveChanges();
    }

    private async Task<string?> PickAsync(int day) =>
        (await _provider.GetProMemberOfTheDayAsync(new DateOnly(2027, 1, 1).AddDays(day)))?.Id;

    [TestMethod]
    public async Task ProfileAddress_SurvivesADisplayNameChangeAndCannotBeTakenOver()
    {
        Add("wichitasewer", ["business"], u => u.DisplayName = "Wichita Sewer & Drain");
        Add("copycat", ["business"], u => u.DisplayName = "wichitasewer");
        Add("mail", ["business"], u => { u.UserName = "me@test.com"; u.DisplayName = "Pat Lee"; });

        var byUsername = await _provider.GetUserByUsernameAsync("WichitaSewer");
        Assert.AreEqual("wichitasewer", byUsername?.Id);
        Assert.AreEqual("wichitasewer", byUsername?.ProfileAddress);
        Assert.AreEqual("wichitasewer", (await _provider.GetUserByUsernameAsync("Wichita Sewer & Drain"))?.Id);
        Assert.AreEqual("Pat%20Lee", (await _provider.GetUserByUsernameAsync("Pat Lee"))?.ProfileAddress);

        Assert.IsNotNull(await _provider.CheckCustomProfileUrlAsync("copycat", "WichitaSewer"));
        Assert.IsNotNull(await _provider.CheckCustomProfileUrlAsync("copycat", "has space"));
        Assert.IsNull(await _provider.CheckCustomProfileUrlAsync("copycat", "copy-cat"));
        Assert.IsNull(await _provider.CheckCustomProfileUrlAsync("copycat", ""));
    }

    [TestMethod]
    public async Task MemberOfTheDay_GivesEveryoneATurnAndStaysPutAllDay()
    {
        foreach (var id in new[] { "a", "b", "c" })
            Add(id, ["business", "pro"]);

        var week = new List<string?>();
        for (var day = 0; day < 6; day++)
            week.Add(await PickAsync(day));

        CollectionAssert.AreEquivalent(new[] { "a", "b", "c" }, week.Take(3).ToArray());
        CollectionAssert.AreEqual(week.Take(3).ToArray(), week.Skip(3).ToArray());
        Assert.AreEqual(await PickAsync(1), await PickAsync(1));
    }

    [TestMethod]
    public async Task MemberOfTheDay_SkipsAnyoneTheHomePageShouldNotShow()
    {
        Add("notPro", ["business"]);
        Add("notListed", ["pro"]);
        Add("noBio", ["business", "pro"], u => u.Bio = " ");
        Add("membersOnly", ["business", "pro"], u => u.ProfileVisibility = ProfileVisibility.Authenticated);
        Add("emailName", ["business", "pro"], u => u.DisplayName = u.Email!);
        Add("locked", ["business", "pro"], u => { u.LockoutEnabled = true; u.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100); });
        Assert.IsNull(await PickAsync(0));

        Add("good", ["business", "pro"]);
        var picked = await _provider.GetProMemberOfTheDayAsync(new DateOnly(2027, 1, 1));
        Assert.AreEqual("good", picked?.Id);
        Assert.IsTrue(picked!.IsPro);
    }

    [TestMethod]
    public void Directory_PutsProFirstOnlyWithABio()
    {
        UserModel[] members =
        [
            new() { DisplayName = "emptyPro", IsPro = true, Bio = " " },
            new() { DisplayName = "empty" },
            new() { DisplayName = "Regular", Bio = "Hello" },
            new() { DisplayName = "pro", IsPro = true, Bio = "Hello" },
            new() { DisplayName = "also", Bio = "Hello" },
        ];
        CollectionAssert.AreEqual(new[] { "pro", "also", "Regular", "empty", "emptyPro" },
            UserModel.InDirectoryOrder(members).Select(m => m.DisplayName).ToArray());
    }

    [TestMethod]
    public async Task Profile_ShowsProOnlyForProMembers()
    {
        Add("proMember", ["pro"]);
        Add("regular", ["business"]);
        Assert.IsTrue((await _provider.GetUserByUsernameAsync("proMember"))!.IsPro);
        Assert.IsFalse((await _provider.GetUserByUsernameAsync("regular"))!.IsPro);
    }
}
