using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShareSmallBiz.Portal.Controllers;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Tests;

[TestClass]
public class ProfileResultsTests
{
    private static readonly DateOnly Today = new(2027, 3, 10);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private ShareSmallBizUserContext _context = null!;
    private ProfileResultsService _results = null!;

    [TestInitialize]
    public void Setup()
    {
        _connection.Open();
        _context = new(new DbContextOptionsBuilder<ShareSmallBizUserContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _context.Roles.AddRange(new IdentityRole("Business") { Id = "business" }, new IdentityRole("Pro User") { Id = "pro" });
        foreach (var id in new[] { "pat", "sam", "new" })
        {
            var user = TestHelper.CreateUser(id: id);
            user.UserName = user.DisplayName = id;
            _context.Users.Add(user);
        }
        _context.UserRoles.AddRange(
            new() { UserId = "pat", RoleId = "business" }, new() { UserId = "sam", RoleId = "business" }, new() { UserId = "sam", RoleId = "pro" });
        _context.SaveChanges();
        _results = new(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [TestMethod]
    public async Task Count_AddsUpByDayAndMonth()
    {
        foreach (var what in new[] { "view", "view", "call", "website", "social" })
            Assert.IsTrue(await _results.CountAsync("pat", what, Today));
        await _results.CountAsync("pat", "view", Today.AddDays(-29));
        await _results.CountAsync("pat", "view", Today.AddDays(-30));
        await _results.CountAsync("sam", "view", Today);

        var (recent, months) = await _results.GetAsync("pat", Today);
        Assert.AreEqual(new ResultTotals(3, 1, 1, 1), recent);
        CollectionAssert.AreEqual(new[] { new DateOnly(2027, 3, 1), new DateOnly(2027, 2, 1) }, months.Select(m => m.Month).ToArray());
        Assert.AreEqual(2, months[1].Totals.Views);
        Assert.AreEqual(Today.AddDays(-30), await _results.GetFirstDayAsync());

        var everyone = await _results.GetEveryoneAsync(Today);
        CollectionAssert.AreEqual(new[] { "pat", "sam" }, everyone.Select(m => m.Name).ToArray());
        Assert.IsTrue(everyone[1].IsPro);
    }

    [TestMethod]
    public async Task Count_IgnoresUnknownActionsAndPeopleWithoutAnApprovedAccount()
    {
        Assert.IsFalse(await _results.CountAsync("pat", "Views = 9", Today));
        Assert.IsFalse(await _results.CountAsync("nobody", "view", Today));
        Assert.IsFalse(await _results.CountAsync("new", "view", Today));
        Assert.IsNull(await _results.GetFirstDayAsync());
    }

    [TestMethod]
    public async Task DeletingAnAccount_DeletesItsCounts()
    {
        await _results.CountAsync("pat", "view", Today);
        await _context.UserRoles.Where(r => r.UserId == "pat").ExecuteDeleteAsync();
        await _context.Users.Where(u => u.Id == "pat").ExecuteDeleteAsync();
        Assert.AreEqual(0, await _context.ProfileDays.CountAsync());
    }

    [TestMethod]
    [DataRow("Mozilla/5.0 (compatible; Googlebot/2.1)", true)]
    [DataRow("", true)]
    [DataRow("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Safari/604.1", false)]
    public void Robots_AreRecognized(string browser, bool robot) => Assert.AreEqual(robot, ResultsController.IsRobot(browser));
}
