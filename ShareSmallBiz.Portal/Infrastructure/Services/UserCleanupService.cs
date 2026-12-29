using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;

namespace ShareSmallBiz.Portal.Infrastructure.Services;

/// <summary>Finds and deletes accounts that were never used. Accounts with a role or any content are never deleted here.</summary>
public class UserCleanupService(ShareSmallBizUserContext context, ILogger<UserCleanupService> logger)
{
    public const int UnconfirmedDays = 30;

    /// <summary>Gets unused accounts that did not confirm their email within <see cref="UnconfirmedDays"/> days.</summary>
    public async Task<List<ShareSmallBizUser>> GetNeverConfirmedAsync()
    {
        var cutoff = DateTime.UtcNow.AddDays(-UnconfirmedDays);

        // Older accounts have no sign-up date, but they are at least as old as their last change.
        return await Unused(context.Users)
            .Where(u => !u.EmailConfirmed && (u.SignedUpDate ?? u.LastModified) < cutoff)
            .OrderByDescending(u => u.SignedUpDate ?? u.LastModified)
            .AsNoTracking()
            .ToListAsync();
    }

    /// <summary>Splits the chosen accounts into those that can be deleted together and those that must stay.</summary>
    public async Task<(List<ShareSmallBizUser> Delete, List<ShareSmallBizUser> Keep)> CheckAsync(IReadOnlyCollection<string> userIds)
    {
        var chosen = await context.Users.Where(u => userIds.Contains(u.Id)).OrderBy(u => u.UserName).AsNoTracking().ToListAsync();
        var unusedIds = await Unused(context.Users.Where(u => userIds.Contains(u.Id))).Select(u => u.Id).ToListAsync();
        var unused = unusedIds.ToHashSet();
        return (chosen.Where(u => unused.Contains(u.Id)).ToList(), chosen.Where(u => !unused.Contains(u.Id)).ToList());
    }

    /// <summary>
    /// Deletes the chosen accounts, checking each again first. With <paramref name="onlyUnconfirmed"/>, anyone who
    /// confirmed their email in the meantime stays.
    /// </summary>
    public async Task<int> DeleteAsync(IReadOnlyCollection<string> userIds, bool onlyUnconfirmed, string? admin)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();

        var ids = await Unused(context.Users.Where(u => userIds.Contains(u.Id)))
            .Where(u => !onlyUnconfirmed || !u.EmailConfirmed)
            .Select(u => u.Id)
            .ToListAsync();

        await DeleteLinksAsync(context, ids);
        await context.Users.Where(u => ids.Contains(u.Id)).ExecuteDeleteAsync();
        await transaction.CommitAsync();

        logger.LogWarning("Admin {Admin} deleted {Count} unused accounts: {UserIds}", admin, ids.Count, string.Join(", ", ids));
        return ids.Count;
    }

    /// <summary>Deletes what doesn't go away with an account by itself, and would stop the database from deleting it.</summary>
    internal static async Task DeleteLinksAsync(ShareSmallBizUserContext context, List<string> ids)
    {
        await context.SocialLinks.Where(s => ids.Contains(s.UserId)).ExecuteDeleteAsync();
        await context.UserFollows.Where(f => ids.Contains(f.FollowerId) || ids.Contains(f.FollowingId)).ExecuteDeleteAsync();
        await context.PostCommentLikes.Where(l => ids.Contains(l.CreatedID!)).ExecuteDeleteAsync();
        await context.Notifications.Where(n => ids.Contains(n.ActorId!)).ExecuteDeleteAsync();
    }

    private IQueryable<ShareSmallBizUser> Unused(IQueryable<ShareSmallBizUser> users) => users.Where(u =>
        !context.UserRoles.Any(r => r.UserId == u.Id)
        && !context.Posts.Any(p => p.AuthorId == u.Id || p.TargetId == u.Id)
        && !context.PostComments.Any(c => c.Author.Id == u.Id)
        && !context.Media.Any(m => m.UserId == u.Id)
        && !context.DirectMessages.Any(d => d.SenderId == u.Id || d.RecipientId == u.Id)
        && !context.Events.Any(e => e.OrganizerId == u.Id));
}
