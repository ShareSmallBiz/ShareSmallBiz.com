using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Tests;

[TestClass]
public class UserManagementTests
{
    private SqliteConnection _connection = null!;
    private ShareSmallBizUserContext _context = null!;
    private readonly IdentityRole _role = new("User") { NormalizedName = "USER" };

    [TestInitialize]
    public void Setup()
    {
        // Real SQLite built by the migrations, so foreign keys behave as they do on the server.
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new ShareSmallBizUserContext(
            new DbContextOptionsBuilder<ShareSmallBizUserContext>().UseSqlite(_connection).Options);
        _context.Database.Migrate();
        _context.Roles.Add(_role);
        _context.SaveChanges();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private ShareSmallBizUser Add(string id, bool confirmed = false, int ageDays = 60, bool hasRole = false)
    {
        var user = TestHelper.CreateUser(id: id, email: $"{id}@test.com");
        user.Slug = id;
        user.EmailConfirmed = confirmed;
        user.SignedUpDate = DateTime.UtcNow.AddDays(-ageDays);
        _context.Users.Add(user);
        if (hasRole)
            _context.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = _role.Id });
        _context.SaveChanges();
        return user;
    }

    private UserCleanupService Cleaner() => new(_context, TestHelper.CreateLogger<UserCleanupService>());

    [TestMethod]
    public async Task NeverConfirmed_ListsOnlyOldUnusedAccounts()
    {
        Add("old");
        Add("recent", ageDays: 5);
        Add("confirmed", confirmed: true);
        Add("member", hasRole: true);
        var author = Add("author");
        _context.Posts.Add(TestHelper.CreatePost(author));

        // Joined before the sign-up date was saved
        var legacy = Add("legacy");
        legacy.SignedUpDate = null;
        legacy.LastModified = default;
        await _context.SaveChangesAsync();

        var ids = (await Cleaner().GetNeverConfirmedAsync()).Select(u => u.Id).ToList();
        CollectionAssert.AreEquivalent(new[] { "old", "legacy" }, ids);
    }

    [TestMethod]
    public async Task Delete_KeepsAccountsWithRoleOrContent_AndRemovesLinksAndFollows()
    {
        var spam = Add("spam", confirmed: true);
        var member = Add("member", confirmed: true, hasRole: true);
        var author = Add("author", confirmed: true);
        var commenter = Add("commenter", confirmed: true);
        var post = TestHelper.CreatePost(author);
        _context.Posts.Add(post);
        _context.PostComments.Add(new PostComment { Content = "hi", Post = post, Author = commenter });
        _context.SocialLinks.Add(new SocialLink { UserId = spam.Id, Platform = "x", Url = "https://example.com" });
        _context.UserFollows.Add(new UserFollow { FollowerId = spam.Id, FollowingId = member.Id });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        string[] chosen = ["spam", "member", "author", "commenter"];
        var (delete, keep) = await Cleaner().CheckAsync(chosen);
        CollectionAssert.AreEqual(new[] { "spam" }, delete.Select(u => u.Id).ToArray());
        Assert.HasCount(3, keep);

        Assert.AreEqual(1, await Cleaner().DeleteAsync(chosen, onlyUnconfirmed: false, "admin"));
        Assert.AreEqual(3, await _context.Users.CountAsync());
        Assert.AreEqual(0, await _context.SocialLinks.CountAsync());
        Assert.AreEqual(0, await _context.UserFollows.CountAsync());
        Assert.AreEqual(1, await _context.PostComments.CountAsync());
    }

    [TestMethod]
    public async Task Delete_FromNeverConfirmedList_KeepsSomeoneWhoJustConfirmed()
    {
        Add("still-waiting");
        Add("just-confirmed", confirmed: true);

        Assert.AreEqual(1, await Cleaner().DeleteAsync(["still-waiting", "just-confirmed"], onlyUnconfirmed: true, "admin"));
        Assert.AreEqual("just-confirmed", (await _context.Users.AsNoTracking().SingleAsync()).Id);
    }

    private ShareSmallBizUserManager Manager() => new(
        new Microsoft.AspNetCore.Identity.EntityFrameworkCore.UserStore<ShareSmallBizUser>(_context),
        Microsoft.Extensions.Options.Options.Create(new IdentityOptions()), new PasswordHasher<ShareSmallBizUser>(), [], [],
        new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!,
        TestHelper.CreateLogger<ShareSmallBizUserManager>(), _context, null!);

    [TestMethod]
    public async Task DeletingOneUser_WorksWithSocialLinksAndFollows()
    {
        var user = Add("linked", confirmed: true, hasRole: true);
        var other = Add("other", confirmed: true);
        _context.SocialLinks.Add(new SocialLink { UserId = user.Id, Platform = "x", Url = "https://example.com" });
        _context.UserFollows.Add(new UserFollow { FollowerId = other.Id, FollowingId = user.Id });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await Manager().DeleteAsync((await _context.Users.FindAsync("linked"))!);

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("other", (await _context.Users.AsNoTracking().SingleAsync()).Id);
    }

    [TestMethod]
    public async Task DeletingOneUser_WithComments_ExplainsAndChangesNothing()
    {
        var user = Add("commenter", confirmed: true);
        var post = TestHelper.CreatePost(Add("author", confirmed: true));
        _context.PostComments.Add(new PostComment { Content = "hi", Post = post, Author = user });
        _context.SocialLinks.Add(new SocialLink { UserId = user.Id, Platform = "x", Url = "https://example.com" });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await Manager().DeleteAsync((await _context.Users.FindAsync("commenter"))!);

        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(result.Errors.Single().Description, "Lock it instead");
        Assert.AreEqual(2, await _context.Users.CountAsync());
        Assert.AreEqual(1, await _context.SocialLinks.CountAsync());
    }

    [TestMethod]
    public async Task ApprovedUsers_LeavesOutUnapprovedAndAdminLocked_ButNotWrongPasswordLockout()
    {
        Add("waiting", confirmed: true);
        Add("member", confirmed: true, hasRole: true);
        var mistyped = Add("mistyped", confirmed: true, hasRole: true);
        mistyped.LockoutEnabled = true;
        mistyped.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(5);
        var blocked = Add("blocked", confirmed: true, hasRole: true);
        blocked.LockoutEnabled = true;
        blocked.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
        await _context.SaveChangesAsync();

        var ids = await (await _context.GetApprovedUsersAsync()).Select(u => u.Id).ToListAsync();
        CollectionAssert.AreEquivalent(new[] { "member", "mistyped" }, ids);

        var found = await new SearchService(_context, TestHelper.CreateLogger<SearchService>()).SearchAsync("test.com", "profiles");
        CollectionAssert.AreEquivalent(new[] { "member", "mistyped" }, found.Profiles.Select(p => p.Id).ToList());
    }

    [TestMethod]
    public async Task Search_FindsADiscussionThatHasComments()
    {
        var author = Add("author", confirmed: true, hasRole: true);
        var post = TestHelper.CreatePost(author, title: "Sidewalk sale");
        _context.PostComments.Add(new PostComment { Content = "hi", Post = post, Author = author });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var found = await new SearchService(_context, TestHelper.CreateLogger<SearchService>()).SearchAsync("sidewalk");
        Assert.HasCount(1, found.Discussions);
    }

    [TestMethod]
    [DataRow("""{"success":true,"action":"signup","hostname":"sharesmallbiz.com"}""", true)]
    [DataRow("""{"success":true,"action":"login","hostname":"sharesmallbiz.com"}""", false)]
    [DataRow("""{"success":true,"hostname":"sharesmallbiz.com"}""", false)]
    [DataRow("""{"success":true,"action":"signup","hostname":"evil.example"}""", false)]
    [DataRow("""{"success":false,"error-codes":["timeout-or-duplicate"]}""", false)]
    [DataRow("not json", false)]
    [DataRow(null, false)]
    public async Task Turnstile_AcceptsOnlyAGenuineSignUp(string? reply, bool expected)
    {
        var handler = new FakeHandler(reply);
        var service = CreateTurnstile(handler, "site", "secret");

        Assert.IsTrue(service.IsEnabled);
        Assert.AreEqual(expected, await service.VerifyAsync("token", TurnstileService.SignUpAction));
        Assert.AreEqual(1, handler.Calls);
    }

    [TestMethod]
    public async Task Turnstile_RefusesAMissingTokenWithoutAsking_AndIsOffWithoutBothKeys()
    {
        var handler = new FakeHandler("{}");
        Assert.IsFalse(await CreateTurnstile(handler, "site", "secret").VerifyAsync(null, TurnstileService.SignUpAction));
        Assert.AreEqual(0, handler.Calls);
        Assert.IsFalse(CreateTurnstile(handler, "site", "").IsEnabled);
        Assert.IsFalse(CreateTurnstile(handler, "", "secret").IsEnabled);
    }

    private static TurnstileService CreateTurnstile(HttpMessageHandler handler, string siteKey, string secret)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Turnstile:SiteKey"] = siteKey,
            ["Turnstile:SecretKey"] = secret,
            ["Turnstile:Hostnames"] = "sharesmallbiz.com, www.sharesmallbiz.com"
        }).Build();
        var environment = new Mock<IWebHostEnvironment>();
        environment.Setup(e => e.EnvironmentName).Returns("Production");
        return new TurnstileService(new HttpClient(handler), configuration, environment.Object, TestHelper.CreateLogger<TurnstileService>());
    }

    /// <summary>Answers with the given text, or fails like a broken connection when it is null.</summary>
    private sealed class FakeHandler(string? reply) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return reply is null
                ? throw new HttpRequestException("offline")
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, "application/json") });
        }
    }
}
