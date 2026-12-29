using ShareSmallBiz.Portal.Data.Entities;

namespace ShareSmallBiz.Portal.Data;

/// <summary>
/// Decides whose profile other people may see: accounts an admin gave a role, and did not lock.
/// </summary>
public static class UserVisibilityExtensions
{
    /// <summary>
    /// True when an admin locked the account. Admin locks last 100 years; the few minutes after too many
    /// wrong passwords don't count, or anyone could hide a member by guessing their password.
    /// </summary>
    public static bool IsBlocked(this ShareSmallBizUser user) =>
        user.LockoutEnabled && user.LockoutEnd > DateTimeOffset.UtcNow.AddYears(1);

    /// <summary>Gets the users whose profile may be shown.</summary>
    public static async Task<IQueryable<ShareSmallBizUser>> GetApprovedUsersAsync(this ShareSmallBizUserContext context)
    {
        // SQLite cannot compare DateTimeOffset values, so locks are checked in memory.
        var locked = await context.Users.AsNoTracking().Where(u => u.LockoutEnd != null).ToListAsync();
        var blockedIds = locked.Where(u => u.IsBlocked()).Select(u => u.Id).ToList();

        return context.Users.Where(u =>
            context.UserRoles.Any(ur => ur.UserId == u.Id) && !blockedIds.Contains(u.Id));
    }
}
