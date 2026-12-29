using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace ShareSmallBiz.Portal.Infrastructure.Services;

public class DiscussionProvider(
    ShareSmallBizUserContext context,
    ILogger<DiscussionProvider> logger,
    UserManager<ShareSmallBizUser> userManager,
     IHttpContextAccessor httpContextAccessor)
{
    public static string GenerateSlug(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "UNKNOWN";
        }

        // Normalize the string
        string normalized = title.Normalize(NormalizationForm.FormD);

        // Remove diacritic marks (accents)
        var sb = new StringBuilder();
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }
        string cleaned = sb.ToString().Normalize(NormalizationForm.FormC);

        // Convert to lowercase
        cleaned = cleaned.ToLowerInvariant();

        // Replace spaces with dashes
        cleaned = Regex.Replace(cleaned, @"\s+", "-");

        // Remove invalid URL characters
        cleaned = Regex.Replace(cleaned, @"[^a-z0-9\-]", string.Empty);

        // Trim dashes from start and end
        cleaned = cleaned.Trim('-');

        if (string.IsNullOrEmpty(cleaned))
        {
            cleaned = "unknown";
        }
        return cleaned;
    }

    public static string StringToHtml(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }
        return input.Replace("\r\n", "<br/>").Replace("\n", "<br/>");
    }


    /// <summary>
    /// Allows a logged-in user to comment on a discussion.
    /// </summary>
    /// <param name="id">ID of the discussion to comment on.</param>
    /// <param name="comment">The comment text.</param>
    /// <param name="userPrincipal">The current user's claims principal.</param>
    /// <returns>True if the comment was added successfully, otherwise false.</returns>
    public async Task<bool> DiscussionCommentPostAsync(int id, string comment, ClaimsPrincipal userPrincipal)
    {
        // Validate user
        var user = await userManager.GetUserAsync(userPrincipal);
        if (user == null)
        {
            logger.LogWarning("No logged-in user found. Aborting comment creation.");
            return false;
        }

        logger.LogInformation("User {UserId} adding comment to discussion with ID: {id}", user.Id, id);

        var post = await context.Posts.FindAsync(id);
        if (post == null || !CanSee(post, userPrincipal))
        {
            logger.LogWarning("Discussion with ID {id} not found.", id);
            return false;
        }

        // Create new comment
        var postComment = new PostComment
        {
            PostId = id,
            Content = comment,
            CreatedDate = DateTime.UtcNow,
            Author = user // Or store user.Id separately if you prefer
        };

        context.PostComments.Add(postComment);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<DiscussionModel?> CreateDiscussionAsync(DiscussionModel discussionModel, ClaimsPrincipal userPrincipal)
    {
        var user = await userManager.GetUserAsync(userPrincipal);
        if (user == null)
        {
            logger.LogWarning("No logged-in user found. Aborting discussion creation.");
            return null;
        }

        // Admins can post on behalf of someone else.
        var authorId = userPrincipal.IsInRole("Admin") && !string.IsNullOrEmpty(discussionModel.CreatedID)
            ? discussionModel.CreatedID
            : user.Id;

        logger.LogInformation("Creating a new discussion with title: {Title}", discussionModel.Title);
        var discussion = new Post
        {
            Title = discussionModel.Title,
            Content = discussionModel.Content,
            Description = discussionModel.Description,
            Cover = discussionModel.Cover,
            IsFeatured = discussionModel.IsFeatured,
            IsPublic = discussionModel.IsPublic,
            PostType = discussionModel.PostType,
            PostViews = discussionModel.PostViews,
            Published = discussionModel.Published,
            Rating = discussionModel.Rating,
            Selected = discussionModel.Selected,
            Slug = GenerateSlug(discussionModel.Title),
            CreatedDate = DateTime.UtcNow,
            ModifiedDate = DateTime.UtcNow,
            CreatedID = authorId,
            ModifiedID = user.Id,
            AuthorId = authorId,
            PostCategories = await GetKeywordsAsync(discussionModel.Tags),
        };

        context.Posts.Add(discussion);
        await context.SaveChangesAsync();
        return new DiscussionModel(discussion);
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteDiscussionAsync(int id, ClaimsPrincipal userPrincipal)
    {
        logger.LogInformation("Deleting discussion with ID: {id}", id);
        var discussion = await context.Posts.FindAsync(id);
        if (discussion == null || !CanChange(discussion, userPrincipal))
            return false;

        await using var transaction = await context.Database.BeginTransactionAsync();
        // Uploads stay in their owner's library; the database refuses the delete while they point to the post.
        await context.Media.Where(m => m.PostId == id || m.Comment!.PostId == id)
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.PostId, (int?)null).SetProperty(m => m.CommentId, (int?)null));
        await context.PostComments.Where(c => c.ParentPostId == id)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.ParentPostId, (int?)null));
        context.Posts.Remove(discussion);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>A post that isn't public can be seen only by its author and admins.</summary>
    internal static bool CanSee(Post post, ClaimsPrincipal? user) =>
        post.IsPublic || user?.IsInRole("Admin") == true
            || (post.AuthorId != null && post.AuthorId == user?.FindFirstValue(ClaimTypes.NameIdentifier));

    /// <summary>Only the author or an admin may change or delete a post.</summary>
    private bool CanChange(Post post, ClaimsPrincipal userPrincipal)
    {
        var userId = userManager.GetUserId(userPrincipal);
        if (userPrincipal.IsInRole("Admin") || (userId != null && post.AuthorId == userId))
            return true;

        logger.LogWarning("User {UserId} may not change post {PostId}.", userId, post.Id);
        return false;
    }

    private async Task<List<Keyword>> GetKeywordsAsync(List<string> names, CancellationToken ct = default) =>
        await context.Keywords.Where(k => names.Contains(k.Name)).ToListAsync(ct);

    /// <summary>The signed-in person's own posts, hidden ones included.</summary>
    public async Task<List<DiscussionModel>> GetAllUserDiscussionsAsync()
    {
        // Get The Current User Id
        var userId = httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

        var posts = await context.Posts
            .Where(p => p.AuthorId == userId)
            .Include(p => p.Author)
            .Include(p => p.PostCategories)
            .ToListAsync();

        return [.. posts.Select(p => new DiscussionModel(p))];
    }
    /// <inheritdoc/>
    public async Task<List<DiscussionModel>> GetAllDiscussionsAsync(bool onlyPublic = true)
    {
        logger.LogInformation("Retrieving all discussions. Only public: {OnlyPublic}", onlyPublic);
        var posts = await context.Posts
            .Where(p => !onlyPublic || p.IsPublic)
            .Include(p => p.Author)
            .Include(p => p.PostCategories)
            .ToListAsync();

        return [.. posts.Select(p => new DiscussionModel(p))];
    }

    public async Task<DiscussionModel?> GetPostByIdAsync(int id)
    {
        logger.LogInformation("Retrieving discussion with ID: {id}", id);

        // Fetch the discussion with all related data
        var post = await context.Posts
            .Include(p => p.Author)
            .Include(p => p.PostCategories)
            .Include(p => p.Likes).ThenInclude(l => l.User)
            .Include(p => p.Comments).ThenInclude(c => c.Author)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (post == null || !CanSee(post, httpContextAccessor.HttpContext?.User))
        {
            return null;
        }

        // Increment the view count (even if it fails due to concurrency conflict)
        post.PostViews++;

        // Try saving the changes
        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Log the error but don't throw or interrupt the flow
            logger.LogWarning("Concurrency conflict occurred while updating discussion view count for PostId: {id}. Error: {Message}", id, ex.Message);
            // Optionally, you can log more details about the exception if needed
        }

        // Map to DiscussionModel for return
        DiscussionModel returnDiscussion = new(post);
        returnDiscussion.Content = StringToHtml(returnDiscussion.Content);

        return returnDiscussion;
    }


    /// <inheritdoc/>
    public async Task<List<DiscussionModel>> GetDiscussionsAsync(int perPage, int pageNumber)
    {
        logger.LogInformation("Retrieving page {PageNumber} with {PerPage} discussions per page", pageNumber, perPage);

        var posts = await context.Posts
            .Where(p => p.IsPublic)
            .OrderByDescending(p => p.Published)
            .Skip((pageNumber - 1) * perPage)
            .Take(perPage)
            .AsNoTracking()
            .ToListAsync();

        return [.. posts.Select(p => new DiscussionModel(p))];
    }

    /// <summary>
    /// Retrieves a paginated and optionally sorted set of posts.
    /// </summary>
    public async Task<PaginatedPostResult> GetDiscussionsAsync(int pageNumber, int pageSize, SortType sortType)
    {
        logger.LogInformation("Retrieving posts with sort type: {SortType}, page number: {PageNumber}, page size: {PageSize}",
            sortType, pageNumber, pageSize);

        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1) pageSize = 10;

        IQueryable<Post> query = context.Posts.Include(i => i.Author).Where(p => p.IsPublic);

        switch (sortType)
        {
            case SortType.Recent:
                query = query.OrderByDescending(p => p.Published);
                break;
            case SortType.Popular:
                query = query.OrderByDescending(p => p.PostViews);
                break;
            default:
                query = query.OrderByDescending(p => p.Id);
                break;
        }

        var totalCount = await query.CountAsync();

        var posts = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .AsNoTracking()
            .ToListAsync();

        return new PaginatedPostResult
        {
            Posts = [.. posts.Select(p => new DiscussionModel(p))],
            CurrentPage = pageNumber,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }


    /// <summary>
    /// Allows a logged-in user to "like" a discussion.
    /// </summary>
    /// <param name="postId">ID of the discussion to like.</param>
    /// <param name="userPrincipal">The current user's claims principal.</param>
    /// <returns>True if the discussion was successfully liked, otherwise false.</returns>
    public async Task<bool> LikePostAsync(int postId, ClaimsPrincipal userPrincipal)
    {
        // Validate user
        var user = await userManager.GetUserAsync(userPrincipal);
        if (user == null)
        {
            logger.LogWarning("No logged-in user found. Aborting like operation.");
            return false;
        }

        logger.LogInformation("User {UserId} is liking discussion with ID: {PostId}", user.Id, postId);

        var post = await context.Posts.FindAsync(postId);
        if (post == null)
        {
            logger.LogWarning("Post with ID {PostId} not found.", postId);
            return false;
        }

        // Check if user already liked the discussion
        var postLike = await context.PostLikes
            .FirstOrDefaultAsync(pl => pl.PostId == postId && pl.UserId == user.Id);

        if (postLike != null)
        {
            logger.LogInformation("User {UserId} has already liked discussion {PostId}.", user.Id, postId);
            return false;
        }

        // Create new like
        postLike = new PostLike
        {
            PostId = postId,
            UserId = user.Id
        };

        context.PostLikes.Add(postLike);
        await context.SaveChangesAsync();
        return true;
    }
    /// <inheritdoc/>
    public async Task<List<DiscussionModel>> FeaturedPostsAsync(int count)
    {
        logger.LogInformation("Retrieving {Count} featured posts", count);
        var posts = await context.Posts
            .Include(p => p.Author)
            .Include(p => p.Comments).ThenInclude(c => c.Author)
            .Where(p => p.IsPublic)
            .Where(p => p.IsFeatured)
            .OrderByDescending(p => p.Comments.Count)
            .Take(count)
            .AsNoTracking()
            .ToListAsync();

        return [.. posts.Select(p => new DiscussionModel(p))];
    }

    /// <inheritdoc/>
    public async Task<List<DiscussionModel>> MostCommentedPostsAsync(int count)
    {
        logger.LogInformation("Retrieving {Count} most commented posts", count);
        var posts = await context.Posts
            .Include(p => p.Author)
            .Include(p => p.Comments).ThenInclude(c => c.Author)
            .Where(p => p.IsPublic)
            .OrderByDescending(p => p.Comments.Count)
            .Take(count)
            .AsNoTracking()
            .ToListAsync();

        return [.. posts.Select(p => new DiscussionModel(p))];
    }

    /// <inheritdoc/>
    public async Task<List<DiscussionModel>> MostPopularPostsAsync(int count)
    {
        logger.LogInformation("Retrieving {Count} most popular posts", count);
        var posts = await context.Posts
            .Include(p => p.Author)
            .Include(p => p.Comments).ThenInclude(c => c.Author)
            .Where(p => p.IsPublic)
            .OrderByDescending(p => p.PostViews)
            .Take(count)
            .AsNoTracking()
            .ToListAsync();

        return [.. posts.Select(p => new DiscussionModel(p))];
    }

    /// <inheritdoc/>
    public async Task<List<DiscussionModel>> MostRecentPostsAsync(int count)
    {
        logger.LogInformation("Retrieving {Count} most recent posts", count);
        var posts = await context.Posts
            .Include(p => p.Author)
            .Include(p => p.Comments).ThenInclude(c => c.Author)
            .Where(p => p.IsPublic)
            .OrderByDescending(p => p.Published)
            .Take(count)
            .AsNoTracking()
            .ToListAsync().ConfigureAwait(false);

        return [.. posts.Select(p => new DiscussionModel(p))];
    }

    /// <inheritdoc/>
    public async Task<bool> UpdatePostAsync(DiscussionModel discussionModel, ClaimsPrincipal userPrincipal, CancellationToken ct = default)
    {
        try
        {

            var user = await userManager.GetUserAsync(userPrincipal).ConfigureAwait(false);
            if (user == null)
            {
                logger.LogWarning("No logged-in user found. Aborting discussion update.");
                return false;
            }
            logger.LogInformation("Updating discussion with ID: {PostId}", discussionModel.Id);

            var existingPost = await context.Posts.
                Where(p => p.Id == discussionModel.Id)
                .Include(discussionModel => discussionModel.PostCategories)
                .FirstOrDefaultAsync(ct).ConfigureAwait(false);

            if (existingPost == null)
                return false;

            if (!CanChange(existingPost, userPrincipal))
                return false;

            // The author stays the same unless an admin picked someone else.
            if (userPrincipal.IsInRole("Admin") && !string.IsNullOrEmpty(discussionModel.Creator?.Id)
                && existingPost.AuthorId != discussionModel.Creator.Id)
            {
                existingPost.AuthorId = discussionModel.Creator.Id;
                existingPost.CreatedID = discussionModel.Creator.Id;
            }
            existingPost.ModifiedID = user.Id;


            existingPost.Title = discussionModel.Title;
            existingPost.Content = discussionModel.Content;
            existingPost.Description = discussionModel.Description;
            existingPost.Cover = discussionModel.Cover;
            existingPost.IsFeatured = discussionModel.IsFeatured;
            existingPost.IsPublic = discussionModel.IsPublic;
            existingPost.PostType = discussionModel.PostType;
            existingPost.Published = discussionModel.Published;
            existingPost.Selected = discussionModel.Selected;
            existingPost.Slug = GenerateSlug(discussionModel.Title);
            existingPost.ModifiedDate = DateTime.UtcNow;

            existingPost.PostCategories.Clear();

            foreach (var keyword in await GetKeywordsAsync(discussionModel.Tags, ct))
                existingPost.PostCategories.Add(keyword);

            context.Posts.Update(existingPost);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error updating discussion with ID: {PostId}.", discussionModel.Id);

            // find inner exception if any
            if (ex.InnerException != null)
            {
                logger.LogError(ex.InnerException, "Inner exception: {Message}", ex.InnerException.Message);
            }


        }
        return false;
    }
    /// <summary>
    /// Allows a logged-in user to delete a comment on a discussion.
    /// </summary>
    /// <param name="postId">ID of the discussion containing the comment.</param>
    /// <param name="commentId">ID of the comment to delete.</param>
    /// <param name="userPrincipal">The current user's claims principal.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True if the comment was deleted successfully, otherwise false.</returns>
    public async Task<bool> DeleteCommentAsync(int postId, int commentId, ClaimsPrincipal userPrincipal, CancellationToken ct)
    {
        // Validate user
        var user = await userManager.GetUserAsync(userPrincipal).ConfigureAwait(false);
        if (user == null)
        {
            logger.LogWarning("No logged-in user found. Aborting comment deletion.");
            return false;
        }

        logger.LogInformation("User {UserId} attempting to delete comment with ID: {CommentId} from discussion with ID: {PostId}", user.Id, commentId, postId);

        var comment = await context.PostComments
            .Include(c => c.Post)
            .FirstOrDefaultAsync(c => c.Id == commentId && c.PostId == postId, ct).ConfigureAwait(false);

        if (comment == null)
        {
            logger.LogWarning("Comment with ID {CommentId} not found in discussion with ID {PostId}.", commentId, postId);
            return false;
        }

        if (string.Compare(comment.Author.Id, user.Id, StringComparison.Ordinal) != 0)
        {
            logger.LogWarning("User {UserId} attempted to delete a comment they do not own.", user.Id);
            return false;
        }

        context.PostComments.Remove(comment);
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    public async Task<List<DiscussionModel>> GetDiscussionsByTagAsync(string id, bool onlyPublic = true)
    {
        logger.LogInformation("Retrieving posts by tag: {Tag}", id);
        var posts = await context.Posts
            .Where(p => !onlyPublic || p.IsPublic)
            .Include(p => p.Author)
            .Include(p => p.PostCategories)
            .Where(p => p.IsPublic)
            .Where(p => p.PostCategories.Any(c => c.Name == id))
            .AsNoTracking()
            .Select(p => new DiscussionModel(p))
            .ToListAsync().ConfigureAwait(true);

        return posts ?? new List<DiscussionModel>();
    }

    /// <summary>
    /// Toggle save/bookmark for a discussion. Returns true if saved, false if unsaved.
    /// </summary>
    public async Task<bool> SaveDiscussionAsync(int postId, string userId)
    {
        var existing = await context.PostSaves
            .FirstOrDefaultAsync(ps => ps.PostId == postId && ps.UserId == userId);

        if (existing is not null)
        {
            context.PostSaves.Remove(existing);
            await context.SaveChangesAsync();
            logger.LogInformation("User {UserId} unsaved discussion {PostId}", userId, postId);
            return false; // unsaved
        }

        var post = await context.Posts.FindAsync(postId);
        if (post is null)
        {
            logger.LogWarning("Post {PostId} not found for save operation", postId);
            return false;
        }

        context.PostSaves.Add(new PostSave { PostId = postId, UserId = userId });
        await context.SaveChangesAsync();
        logger.LogInformation("User {UserId} saved discussion {PostId}", userId, postId);
        return true; // saved
    }

    /// <summary>
    /// Get all discussions saved by a user.
    /// </summary>
    public async Task<List<DiscussionModel>> GetSavedDiscussionsAsync(string userId)
    {
        var posts = await context.PostSaves
            .AsNoTracking()
            .Where(ps => ps.UserId == userId && (ps.Post.IsPublic || ps.Post.AuthorId == userId))
            .Include(ps => ps.Post).ThenInclude(p => p.Author)
            .Include(ps => ps.Post).ThenInclude(p => p.PostCategories)
            .OrderByDescending(ps => ps.CreatedDate)
            .Select(ps => ps.Post)
            .ToListAsync();

        return [.. posts.Select(p => new DiscussionModel(p))];
    }

    /// <summary>
    /// Check whether a user has saved a specific post.
    /// </summary>
    public async Task<bool> IsDiscussionSavedAsync(int postId, string userId)
    {
        return await context.PostSaves
            .AnyAsync(ps => ps.PostId == postId && ps.UserId == userId);
    }

    /// <summary>
    /// Record a share — increments the post's ShareCount.
    /// </summary>
    public async Task<bool> ShareDiscussionAsync(int postId, string userId)
    {
        var post = await context.Posts.FindAsync(postId);
        if (post is null)
        {
            logger.LogWarning("Post {PostId} not found for share operation", postId);
            return false;
        }

        post.ShareCount++;
        await context.SaveChangesAsync();
        logger.LogInformation("User {UserId} shared discussion {PostId} (total shares: {Count})", userId, postId, post.ShareCount);
        return true;
    }
}
