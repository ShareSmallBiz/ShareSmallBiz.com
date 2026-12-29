using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using System.Security.Claims;

namespace ShareSmallBiz.Portal.Infrastructure.Services;

public class CommentProvider(
    ShareSmallBizUserContext context,
    ILogger<CommentProvider> logger,
    UserManager<ShareSmallBizUser> userManager,
    IHttpContextAccessor httpContextAccessor)
{
    public async Task<bool> AddCommentAsync(int postId, string content, ClaimsPrincipal userPrincipal)
    {
        var user = await userManager.GetUserAsync(userPrincipal);
        if (user == null)
        {
            logger.LogWarning("No logged-in user found. Aborting comment creation.");
            return false;
        }

        var post = await context.Posts.FindAsync(postId);
        if (post == null || !DiscussionProvider.CanSee(post, userPrincipal))
        {
            logger.LogWarning("Post with ID {PostId} not found.", postId);
            return false;
        }

        var postComment = new PostComment
        {
            PostId = postId,
            Content = content,
            CreatedDate = DateTime.UtcNow,
            Author = new(user)
        };

        context.PostComments.Add(postComment);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> UpdateCommentAsync(int commentId, string updatedContent, ClaimsPrincipal userPrincipal)
    {
        var user = await userManager.GetUserAsync(userPrincipal);
        if (user == null)
        {
            logger.LogWarning("No logged-in user found. Aborting comment update.");
            return false;
        }

        var comment = await context.PostComments.FindAsync(commentId);
        if (comment == null)
        {
            logger.LogWarning("Comment with ID {CommentId} not found.", commentId);
            return false;
        }

        if (comment.Author.Id != user.Id)
        {
            logger.LogWarning("User {UserId} attempted to update a comment they do not own.", user.Id);
            return false;
        }

        comment.Content = updatedContent;
        comment.ModifiedDate = DateTime.UtcNow;

        context.PostComments.Update(comment);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteCommentAsync(int commentId, ClaimsPrincipal userPrincipal)
    {
        var user = await userManager.GetUserAsync(userPrincipal);
        if (user == null)
        {
            logger.LogWarning("No logged-in user found. Aborting comment deletion.");
            return false;
        }

        var comment = await context.PostComments.FindAsync(commentId);
        if (comment == null)
        {
            logger.LogWarning("Comment with ID {CommentId} not found.", commentId);
            return false;
        }

        if (comment.Author.Id != user.Id)
        {
            logger.LogWarning("User {UserId} attempted to delete a comment they do not own.", user.Id);
            return false;
        }

        context.PostComments.Remove(comment);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<List<PostComment>> GetCommentsForPostAsync(int postId)
    {
        var post = await context.Posts.FindAsync(postId);
        if (post == null || !DiscussionProvider.CanSee(post, httpContextAccessor.HttpContext?.User))
            return [];

        return await context.PostComments
            .Where(c => c.PostId == postId)
            .Include(c => c.Author)
            .OrderByDescending(c => c.CreatedDate)
            .ToListAsync();
    }

    public async Task<PostCommentModel?> GetCommentByIdAsync(int commentId)
    {
        var comment = await context.PostComments
            .Include(c => c.Author)
            .Include(c => c.Likes)
            .Include(c => c.Post)
            .FirstOrDefaultAsync(c => c.Id == commentId);

        return comment?.Post is null || !DiscussionProvider.CanSee(comment.Post, httpContextAccessor.HttpContext?.User) ? null : new PostCommentModel(comment);
    }

    /// <summary>
    /// Toggles like on a comment. If already liked, removes the like (unlike). If not liked, adds a like.
    /// </summary>
    /// <param name="commentId">The ID of the comment to like/unlike</param>
    /// <param name="userId">The ID of the user liking the comment</param>
    /// <returns>True if successful, false if comment not found</returns>
    public async Task<bool> LikeCommentAsync(int commentId, string userId)
    {
        try
        {
            var comment = await context.PostComments.FindAsync(commentId);
            if (comment == null)
            {
                logger.LogWarning("Comment with ID {CommentId} not found.", commentId);
                return false;
            }

            // Check if user already likes this comment
            var existingLike = await context.PostCommentLikes
                .FirstOrDefaultAsync(pcl => pcl.PostCommentId == commentId && pcl.CreatedID == userId);

            if (existingLike != null)
            {
                // Unlike: Remove the like
                context.PostCommentLikes.Remove(existingLike);
                logger.LogInformation("User {UserId} unliked comment {CommentId}.", userId, commentId);
            }
            else
            {
                // Like: Add new like
                var like = new PostCommentLike
                {
                    PostCommentId = commentId,
                    CreatedID = userId,
                    CreatedDate = DateTime.UtcNow
                };
                context.PostCommentLikes.Add(like);
                logger.LogInformation("User {UserId} liked comment {CommentId}.", userId, commentId);
            }

            await context.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error toggling like for comment {CommentId} by user {UserId}", commentId, userId);
            throw;
        }
    }
}
