using ShareSmallBiz.Portal.Data.Enums;
using ShareSmallBiz.Portal.Infrastructure.Models;
using ShareSmallBiz.Portal.Infrastructure.Services;
using System.Security.Claims;

namespace ShareSmallBiz.Portal.Controllers;

[Route("Profiles")]
public class ProfilesController : Controller
{
    private readonly ILogger<ProfilesController> logger;
    private readonly UserProvider userProvider;

    public ProfilesController(ILogger<ProfilesController> logger, UserProvider userProvider)
    {
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.userProvider = userProvider ?? throw new ArgumentNullException(nameof(userProvider));
    }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var users = await userProvider.FilterVisibleAsync(await userProvider.GetAllPublicUsersAsync(), User);
        return View(users);
    }
    
    [HttpGet("{id}")]
    public async Task<IActionResult> ViewProfile(string id)
    {
        var users = await userProvider.FilterVisibleAsync(await userProvider.GetAllPublicUsersAsync(), User);
        var userModel = await userProvider.GetUserByUsernameAsync(id).ConfigureAwait(false);
        if (userModel == null || !await userProvider.CanViewAsync(userModel, User))
        {
            // Signing in may be all it takes
            if (userModel is { IsHidden: false, ProfileVisibility: ProfileVisibility.Authenticated or ProfileVisibility.Connections }
                && User.Identity?.IsAuthenticated != true)
                return Challenge();

            logger.LogWarning("Missing or hidden profile: {id}", id);
            return RedirectToAction("Index");
        }

        // Check if accessing via custom URL or attempt to use custom URL if available
        if (!string.IsNullOrEmpty(userModel.CustomProfileUrl))
        {
            if (!string.Equals(id, userModel.CustomProfileUrl, StringComparison.OrdinalIgnoreCase))
            {
                // Temporary, because browsers remember a permanent one and the address can change
                return Redirect($"/Profiles/{userModel.CustomProfileUrl}");
            }
        }
        // If no custom URL but the ID doesn't match DisplayName, redirect to canonical URL
        else if (!string.Equals(id, userModel.DisplayName, StringComparison.Ordinal))
        {
            // Permanent redirect (301) to the correct userModel URL
            return RedirectPermanent($"/Profiles/{userModel.DisplayName}");
        }
        
        // Track profile view if the viewer is not the profile owner
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (currentUserId != userModel.Id)
        {
            await TrackProfileView(userModel.Id);
        }
        
        var profileModel = new ProfileModel(userModel);
        profileModel.PublicUsers = users;
        
        // Fetch and populate analytics data if the viewer is the profile owner
        if (currentUserId == userModel.Id)
        {
            await PopulateAnalyticsData(profileModel);
        }
        else if (currentUserId != null)
        {
            profileModel.IsFollowedByMe = await userProvider.CheckFollowingAsync(currentUserId, userModel.Id);
        }
        
        return View(profileModel);
    }
    
    /// <summary>Follows or unfollows the person with this account ID, then returns to their profile.</summary>
    [HttpPost("{id}/follow")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Follow(string id, bool follow)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var profile = await userProvider.GetUserByIdAsync(id);
        // Following can open a "Connections" profile, so only someone who can already see it may follow.
        if (profile == null || !await userProvider.CanViewAsync(profile, User))
            return NotFound();

        if (follow)
            await userProvider.FollowUserAsync(currentUserId, id);
        else
            await userProvider.UnfollowUserAsync(currentUserId, id);

        return RedirectToAction(nameof(ViewProfile), new { id = profile.CustomProfileUrl ?? profile.DisplayName });
    }

    /// <summary>
    /// Tracks a profile view for analytics
    /// </summary>
    private async Task TrackProfileView(string profileId)
    {
        await userProvider.IncrementProfileViewCountAsync(profileId);
        
        // Additional analytics tracking could be implemented here
        // e.g., storing geolocation data, referrer info, etc.
    }
    
    /// <summary>
    /// Populates analytics data for profile owner view
    /// </summary>
    private async Task PopulateAnalyticsData(ProfileModel profile)
    {
        // Set total view count
        profile.Analytics.TotalViews = profile.ProfileViewCount;
        
        // Get follower metrics
        var followers = await userProvider.GetFollowersAsync(profile.Id);
        profile.Analytics.Engagement.FollowerCount = followers.Count;
        
        // Calculate new followers in last 30 days (placeholder implementation)
        profile.Analytics.Engagement.NewFollowers = 0; // This would need tracking of follow dates
        
        // Set like metrics
        profile.Analytics.Engagement.TotalLikes = profile.LikeCount;
        
        // Recent likes would need implementation with tracking of like dates
        profile.Analytics.Engagement.RecentLikes = 0;
        
        // Populate recent views data (placeholder)
        profile.Analytics.RecentViews = new Dictionary<DateTime, int>
        {
            { DateTime.Today, profile.ProfileViewCount } // This would need actual tracking data
        };
    }
}
