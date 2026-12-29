using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Models;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Tests;

[TestClass]
public class PostPermissionTests
{
    private SqliteConnection _connection = null!;
    private ShareSmallBizUserContext _context = null!;
    private DiscussionProvider _posts = null!;
    private int _postId;
    private readonly HttpContextAccessor _http = new();

    [TestInitialize]
    public async Task Setup()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new ShareSmallBizUserContext(
            new DbContextOptionsBuilder<ShareSmallBizUserContext>().UseSqlite(_connection).Options);
        _context.Database.Migrate();
        foreach (var id in new[] { "author", "other", "admin" })
        {
            var user = TestHelper.CreateUser(id: id, email: $"{id}@test.com");
            user.Slug = id;
            _context.Users.Add(user);
        }
        _context.Keywords.Add(new Keyword { Name = "Marketing", Description = "d" });
        await _context.SaveChangesAsync();

        var users = new UserManager<ShareSmallBizUser>(new UserStore<ShareSmallBizUser>(_context),
            Options.Create(new IdentityOptions()), new PasswordHasher<ShareSmallBizUser>(), [], [],
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!,
            TestHelper.CreateLogger<UserManager<ShareSmallBizUser>>());
        _posts = new DiscussionProvider(_context, TestHelper.CreateLogger<DiscussionProvider>(), users, _http);
        _postId = (await _posts.CreateDiscussionAsync(Model(0), As("author")))!.Id;
        _context.ChangeTracker.Clear();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static DiscussionModel Model(int id, string title = "First") =>
        new() { Id = id, Title = title, Content = "c", Description = "d", Tags = ["Marketing"] };

    private static ClaimsPrincipal As(string id) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Role, id == "admin" ? "Admin" : "User")], "test"));

    private Task<Post> SavedAsync() => _context.Posts.AsNoTracking().Include(p => p.PostCategories).SingleAsync();

    private async Task<bool> CanOpenAsync(string? id)
    {
        _http.HttpContext = new DefaultHttpContext { User = id == null ? new ClaimsPrincipal(new ClaimsIdentity()) : As(id) };
        return await _posts.GetPostByIdAsync(_postId) != null;
    }

    [TestMethod]
    public async Task HiddenPost_IsSeenOnlyByItsAuthorAndAdmins()
    {
        Assert.IsTrue(await CanOpenAsync(null));

        var hidden = Model(_postId);
        hidden.IsPublic = false;
        Assert.IsTrue(await _posts.UpdatePostAsync(hidden, As("author")));

        Assert.IsFalse(await CanOpenAsync(null));
        Assert.IsFalse(await CanOpenAsync("other"));
        Assert.IsFalse(await _posts.DiscussionCommentPostAsync(_postId, "hi", As("other")));
        Assert.IsTrue(await CanOpenAsync("admin"));
        Assert.IsTrue(await CanOpenAsync("author"));
        _http.HttpContext = new DefaultHttpContext { User = As("author") };
        Assert.AreEqual(1, (await _posts.GetAllUserDiscussionsAsync()).Count);
    }

    [TestMethod]
    public async Task OtherMembers_CannotChangeOrDeleteAPost()
    {
        Assert.IsFalse(await _posts.UpdatePostAsync(Model(_postId, "Changed"), As("other")));
        Assert.IsFalse(await _posts.DeleteDiscussionAsync(_postId, As("other")));

        Assert.AreEqual("First", (await SavedAsync()).Title);
    }

    [TestMethod]
    public async Task Author_CanChangeAndDelete_ButNotGiveThePostAway()
    {
        var changed = Model(_postId, "Changed");
        changed.Creator = new UserModel { Id = "other" };
        changed.CreatedID = "other";

        Assert.IsTrue(await _posts.UpdatePostAsync(changed, As("author")));
        var saved = await SavedAsync();
        Assert.AreEqual("Changed", saved.Title);
        Assert.AreEqual("author", saved.AuthorId);

        Assert.IsTrue(await _posts.DeleteDiscussionAsync(_postId, As("author")));
        Assert.AreEqual(0, await _context.Posts.CountAsync());
    }

    [TestMethod]
    public async Task AdminEdit_KeepsTheAuthor_UnlessAnotherIsPicked()
    {
        Assert.IsTrue(await _posts.UpdatePostAsync(Model(_postId, "Fixed typo"), As("admin")));
        Assert.AreEqual("author", (await SavedAsync()).AuthorId);

        _context.ChangeTracker.Clear();
        var moved = Model(_postId);
        moved.Creator = new UserModel { Id = "other" };
        Assert.IsTrue(await _posts.UpdatePostAsync(moved, As("admin")));
        Assert.AreEqual("other", (await SavedAsync()).AuthorId);
    }

    [TestMethod]
    public async Task NewPost_KeepsTags_AndOnlyAdminsCanPostForSomeoneElse()
    {
        Assert.AreEqual("Marketing", (await SavedAsync()).PostCategories.Single().Name);

        var forOther = Model(0);
        forOther.CreatedID = "other";
        var byMember = await _posts.CreateDiscussionAsync(forOther, As("author"));
        var byAdmin = await _posts.CreateDiscussionAsync(forOther, As("admin"));

        Assert.AreEqual("author", (await _context.Posts.FindAsync(byMember!.Id))!.AuthorId);
        Assert.AreEqual("other", (await _context.Posts.FindAsync(byAdmin!.Id))!.AuthorId);
    }

    [TestMethod]
    public async Task DeletingAPost_KeepsItsUploadsInTheLibrary()
    {
        _context.Media.Add(new Portal.Data.Entities.Media 
        {
            FileName = "a.png", Url = "a", ContentType = "image/png", Description = "", StorageMetadata = "",
            Attribution = "", UserId = "author", PostId = _postId
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        Assert.IsTrue(await _posts.DeleteDiscussionAsync(_postId, As("admin")));

        Assert.IsNull((await _context.Media.AsNoTracking().SingleAsync()).PostId);
    }

    [TestMethod]
    public void GeneratedPasswords_AlwaysMeetTheRules()
    {
        for (var i = 0; i < 500; i++)
        {
            var password = ShareSmallBizUserManager.GeneratePassword();
            Assert.IsTrue(password.Length == 16 && password.Any(char.IsLower) && password.Any(char.IsUpper)
                && password.Any(char.IsDigit) && password.Any(c => !char.IsLetterOrDigit(c)));
        }
    }
}
