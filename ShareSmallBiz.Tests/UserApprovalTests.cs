using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Tests;

[TestClass]
public class UserApprovalTests
{
    [TestMethod]
    public async Task AwaitingApproval_ReturnsOnlyConfirmedUnlockedUsersWithoutPostingRole_NewestFirst()
    {
        // Real SQLite, because the in-memory provider accepts queries SQLite rejects.
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var context = new ShareSmallBizUserContext(
            new DbContextOptionsBuilder<ShareSmallBizUserContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();

        var older = NewUser("older", 1);
        var newer = NewUser("newer", 2);
        var unconfirmed = NewUser("unconfirmed", 3);
        unconfirmed.EmailConfirmed = false;
        var locked = NewUser("locked", 4);
        locked.LockoutEnabled = true;
        locked.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
        var approved = NewUser("approved", 5);
        context.Users.AddRange(older, newer, unconfirmed, locked, approved);

        var role = new IdentityRole("User") { NormalizedName = "USER" };
        context.Roles.Add(role);
        context.UserRoles.Add(new IdentityUserRole<string> { UserId = approved.Id, RoleId = role.Id });

        // Business on its own does not allow posting, so this user still needs review.
        var businessOnly = NewUser("businessOnly", 6);
        var business = new IdentityRole("Business") { NormalizedName = "BUSINESS" };
        context.Users.Add(businessOnly);
        context.Roles.Add(business);
        context.UserRoles.Add(new IdentityUserRole<string> { UserId = businessOnly.Id, RoleId = business.Id });
        await context.SaveChangesAsync();

        using var store = new UserStore<ShareSmallBizUser>(context);
        using var manager = new ShareSmallBizUserManager(
            store, Options.Create(new IdentityOptions()), new PasswordHasher<ShareSmallBizUser>(), [], [],
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!,
            TestHelper.CreateLogger<ShareSmallBizUserManager>(), context, null!);

        var result = await manager.GetUsersAwaitingApprovalAsync();

        CollectionAssert.AreEqual(new[] { "businessOnly", "newer", "older" }, result.Select(u => u.Id).ToArray());
    }

    private static ShareSmallBizUser NewUser(string id, int day)
    {
        var user = TestHelper.CreateUser(id: id, email: $"{id}@test.com");
        user.SignedUpDate = new DateTime(2026, 12, day);
        user.LastModified = new DateTime(2027, 1, 31 - day); // A later change must not affect the order
        return user;
    }
}
