using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Data.Enums;
using System.ComponentModel.DataAnnotations;

namespace ShareSmallBiz.Portal.Infrastructure.Models;

/// <summary>
/// Represents a user profile model, extending the base UserModel.
/// </summary>
public class ProfileModel : UserModel
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProfileModel"/> class.
    /// </summary>
    public ProfileModel()
    {

    }
    /// <summary>
    /// Initializes a new instance of the <see cref="ProfileModel"/> class based on a ShareSmallBizUser entity.
    /// </summary>
    /// <param name="author">The user entity.</param>
    public ProfileModel(ShareSmallBizUser author) : base(author)
    {
    }
    /// <summary>
    /// Initializes a new instance of the <see cref="ProfileModel"/> class based on a UserModel.
    /// </summary>
    /// <param name="author">The user model.</param>
    public ProfileModel(UserModel author)
    {
        if (author == null)
            return;

        Id = author.Id;
        Email = author.Email ?? string.Empty;
        UserName = author.UserName ?? string.Empty;
        DisplayName = author.DisplayName;
        WebsiteUrl = author.WebsiteUrl ?? string.Empty;
        City = author.City;
        PublicPhone = author.PublicPhone;
        MetaDescription = author.MetaDescription;
        BusinessType = author.BusinessType;
        FirstName = author.FirstName;
        LastName = author.LastName;
        Bio = author.Bio ?? string.Empty; // Handle potential null
        ProfilePictureUrl = author.ProfilePictureUrl ?? string.Empty; // Handle potential null
        PostCount = author.Posts?.Count ?? 0;
        LikeCount = author.LikeCount;
        IsHidden = author.IsHidden;
        IsPro = author.IsPro;
        SocialLinks = author.SocialLinks;
        ProfileVisibility = author.ProfileVisibility;
        ViewerHasAccess = author.ViewerHasAccess;
        CustomProfileUrl = author.CustomProfileUrl;
        ProfileViewCount = author.ProfileViewCount;
        ShowProfileViewCount = author.ShowProfileViewCount;
        ProfileCompletenessScore = author.ProfileCompletenessScore;
        IncompleteProfileFields = author.IncompleteProfileFields;
        Posts = author?.Posts ?? [];

    }
    /// <summary>
    /// Gets or sets the list of public users.
    /// </summary>
    public List<UserModel> PublicUsers { get; set; } = [];

    /// <summary>
    /// Gets or sets profile analytics data
    /// </summary>
    public ProfileAnalytics Analytics { get; set; } = new();
}

/// <summary>
/// Represents profile analytics data
/// </summary>
public class ProfileAnalytics
{
    /// <summary>
    /// Gets or sets total profile views
    /// </summary>
    public int TotalViews { get; set; }
    
    /// <summary>
    /// Gets or sets profile view data for the last 30 days
    /// </summary>
    public Dictionary<DateTime, int> RecentViews { get; set; } = new();
    
    /// <summary>
    /// Gets or sets geographic distribution of viewers
    /// </summary>
    public Dictionary<string, int> GeoDistribution { get; set; } = new();
    
    /// <summary>
    /// Gets or sets engagement metrics for the profile
    /// </summary>
    public EngagementMetrics Engagement { get; set; } = new();
}

/// <summary>
/// Represents engagement metrics for a user profile
/// </summary>
public class EngagementMetrics
{
    /// <summary>
    /// Gets or sets total follower count
    /// </summary>
    public int FollowerCount { get; set; }
    
    /// <summary>
    /// Gets or sets new follower count in the last 30 days
    /// </summary>
    public int NewFollowers { get; set; }
    
    /// <summary>
    /// Gets or sets total likes received on all content
    /// </summary>
    public int TotalLikes { get; set; }
    
    /// <summary>
    /// Gets or sets likes received in the last 30 days
    /// </summary>
    public int RecentLikes { get; set; }
}

/// <summary>
/// Represents a base user model.
/// </summary>
public class UserModel
{
    /// <summary>
    /// Gets or sets the user's unique identifier.
    /// </summary>
    public string Id { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the user's email address.
    /// </summary>
    public string Email { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the user's username.
    /// </summary>
    public string UserName { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the user's display name.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;
    /// <summary>
    /// Name that is safe to show to anyone: some accounts use their email address as their username.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string PublicName =>
        !IsEmailLike(UserName) ? UserName : HideEmail(DisplayName);
    /// <summary>
    /// Link to the public profile, or to the member list when the username is an email address.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string PublicProfilePath =>
        CustomProfileUrl == null && IsEmailLike(UserName) ? "/profiles" : $"/profiles/{ProfileAddress}";
    /// <summary>
    /// The last part of the profile's web address: the custom one, else the username, because display names change
    /// and can hold spaces. An email address is never used.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ProfileAddress =>
        !string.IsNullOrEmpty(CustomProfileUrl) ? CustomProfileUrl
        : Uri.EscapeDataString(string.IsNullOrEmpty(UserName) || IsEmailLike(UserName) ? DisplayName : UserName);
    /// <summary>
    /// One or two letters shown when there is no profile picture: the capitals of the name, or its first letter.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Initials
    {
        get
        {
            var name = HideEmail(DisplayName);
            var capitals = name.Where(char.IsUpper).Take(2).ToArray();
            return capitals.Length == 2 ? new string(capitals) : name.Trim()[..1].ToUpperInvariant();
        }
    }
    /// <summary>
    /// Website as a safe web link, or null when it is missing or not a web address.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? WebsiteLink
    {
        get
        {
            if (string.IsNullOrWhiteSpace(WebsiteUrl))
                return null;
            var address = WebsiteUrl.Contains("://") ? WebsiteUrl : $"https://{WebsiteUrl}";
            return Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                && uri.Host.Contains('.') ? uri.AbsoluteUri : null;
        }
    }
    /// <summary>
    /// Replaces a name that contains an email address with a neutral one.
    /// </summary>
    public static string HideEmail(string? name) =>
        string.IsNullOrWhiteSpace(name) || IsEmailLike(name) ? "Member" : name;
    private static bool IsEmailLike(string? name) => name?.Contains('@') == true;
    /// <summary>
    /// Gets or sets the user's website URL.
    /// </summary>
    public string WebsiteUrl { get; set; } = string.Empty;
    /// <summary>What the member wants search results to say about them, or null.</summary>
    [JsonIgnore]
    public string? MetaDescription { get; set; }
    /// <summary>The phone number the member chose to show, or null.</summary>
    [JsonIgnore]
    [Display(Name = "Public phone number")]
    public string? PublicPhone { get; set; }
    /// <summary>
    /// Gets or sets the city the business is in.
    /// </summary>
    [MaxLength(100)]
    public string? City { get; set; }
    /// <summary>
    /// Gets or sets the kind of business, from <see cref="BusinessTypes.All"/>.
    /// </summary>
    [Display(Name = "Business type")]
    public string? BusinessType { get; set; }
    /// <summary>
    /// Business type and city in one line, leaving out what is missing.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string TypeAndCity => string.Join(" · ", new[] { BusinessType, City }.Where(s => !string.IsNullOrWhiteSpace(s)));
    /// <summary>
    /// Gets or sets the user's first name.
    /// </summary>
    public string? FirstName { get; set; }
    /// <summary>
    /// Gets or sets the user's last name.
    /// </summary>
    public string? LastName { get; set; }
    /// <summary>
    /// Gets or sets the user's biography.
    /// </summary>
    public string Bio { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the URL of the user's profile picture.
    /// </summary>
    public string ProfilePictureUrl { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the number of posts created by the user.
    /// </summary>
    public int PostCount { get; set; } = 0;
    /// <summary>
    /// Gets or sets the list of discussions (posts) created by the user.
    /// </summary>
    public List<DiscussionModel> Posts { get; set; } = [];
    /// <summary>
    /// Gets or sets the number of likes received by the user.
    /// </summary>
    public int LikeCount { get; set; } = 0;
    /// <summary>
    /// Gets or sets the roles assigned to the user.
    /// </summary>
    public IEnumerable<string> Roles { get; set; } = [];
    /// <summary>
    /// Gets or sets a value indicating whether the user is locked out.
    /// </summary>
    public bool IsLockedOut { get; set; }
    /// <summary>
    /// Gets or sets a value indicating whether the user's email is confirmed.
    /// </summary>
    public bool IsEmailConfirmed { get; set; }
    /// <summary>
    /// Gets or sets the date and time the user profile was last modified.
    /// </summary>
    public DateTime LastModified { get; set; } = DateTime.Now;
    /// <summary>When the account was created (UTC), or null for accounts older than this field.</summary>
    [JsonIgnore]
    public DateTime? SignedUpDate { get; set; }
    /// <summary>The earliest sign of an account without a sign-up date; it was created on or before this day.</summary>
    [JsonIgnore]
    public DateTime? KnownSince { get; set; }
    /// <summary>Reasons this may be a spam sign-up, shown to admins.</summary>
    [JsonIgnore]
    public List<string> SpamHints { get; set; } = [];
    /// <summary>True when only the member and admins may see the profile: not approved yet, or locked by an admin.</summary>
    [JsonIgnore]
    public bool IsHidden { get; set; }
    /// <summary>True for Pro members, who get a badge and, once they have a bio, come first in the directory.</summary>
    [JsonIgnore]
    public bool IsPro { get; set; }
    /// <summary>
    /// Directory order: Pro members with a bio, then everyone else with one, then empty listings, each by name.
    /// </summary>
    public static IEnumerable<UserModel> InDirectoryOrder(IEnumerable<UserModel> members) => members
        .OrderBy(m => string.IsNullOrWhiteSpace(m.Bio) ? 2 : m.IsPro ? 0 : 1)
        .ThenBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase);

    /// <summary>The member's links to social sites, leaving out saved ones that are not real addresses on that site.</summary>
    [JsonIgnore]
    public List<(SocialSites.Site Site, string Url)> SocialLinks { get; set; } = [];
    /// <summary>
    /// Gets or sets the date and time of the user's last login.
    /// </summary>
    public DateTime? LastLogin { get; set; } // Add this
    /// <summary>
    /// Gets or sets the number of times the user has logged in.
    /// </summary>
    public int LoginCount { get; set; }      // Add this
    /// <summary>
    /// Gets or sets the profile picture file uploaded by the user.
    /// </summary>
    [Display(Name = "Profile Picture")]
    public IFormFile? ProfilePictureFile { get; set; }

    /// <summary>
    /// Gets or sets the option for handling the profile picture (keep, upload, url, remove).
    /// </summary>
    [Display(Name = "Profile Picture Option")]
    public string ProfilePictureOption { get; set; } = "keep"; // keep, upload, url, remove

    /// <summary>
    /// Gets or sets a value indicating whether the user has a profile picture.
    /// </summary>
    public bool HasProfilePicture { get; set; }
    /// <summary>
    /// Gets or sets the preview URL for the profile picture.
    /// </summary>
    public string? ProfilePicturePreview { get; set; }
    /// <summary>
    /// Gets or sets the visibility level of the user profile
    /// </summary>
    public ProfileVisibility ProfileVisibility { get; set; } = ProfileVisibility.Public;
    
    /// <summary>
    /// Gets or sets the custom profile URL if different from the generated slug
    /// </summary>
    [Display(Name = "Custom Profile URL")]
    [RegularExpression(@"^[a-zA-Z0-9\-_]+$", ErrorMessage = "Custom URL can only contain letters, numbers, hyphens, and underscores")]
    [MaxLength(50, ErrorMessage = "Custom URL cannot exceed 50 characters")]
    public string? CustomProfileUrl { get; set; }
    
    /// <summary>
    /// Gets or sets the profile view count
    /// </summary>
    public int ProfileViewCount { get; set; }

    /// <summary>Whether visitors see <see cref="ProfileViewCount"/>. The owner always does.</summary>
    public bool ShowProfileViewCount { get; set; } = true;

    /// <summary>Set once the current viewer has been checked against <see cref="ProfileVisibility"/>.</summary>
    [JsonIgnore]
    public bool ViewerHasAccess { get; set; }
    
    /// <summary>
    /// Gets or sets the profile completeness score (0-100)
    /// </summary>
    public int ProfileCompletenessScore { get; set; }

    /// <summary>
    /// Gets or sets the fields that need completion to improve profile score
    /// </summary>
    public List<string> IncompleteProfileFields { get; set; } = [];

    /// <summary>
    /// Gets or sets the number of followers
    /// </summary>
    public int FollowerCount { get; set; } = 0;

    /// <summary>
    /// Gets or sets the number of users this user is following
    /// </summary>
    public int FollowingCount { get; set; } = 0;

    /// <summary>
    /// Gets or sets whether current user follows this user (null when unauthenticated)
    /// </summary>
    public bool? IsFollowedByMe { get; set; } = null;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserModel"/> class.
    /// </summary>
    public UserModel() { }
    /// <summary>
    /// Initializes a new instance of the <see cref="UserModel"/> class with basic information.
    /// </summary>
    /// <param name="id">The user's ID.</param>
    /// <param name="username">The user's username.</param>
    /// <param name="postCount">The user's post count.</param>
    /// <param name="likeCount">The user's like count.</param>
    public UserModel(string id, string username, int postCount, int likeCount)
    {
        Id = id;
        UserName = username;
        PostCount = postCount;
        LikeCount = likeCount;
    }
    /// <summary>
    /// Initializes a new instance of the <see cref="UserModel"/> class based on a ShareSmallBizUser entity.
    /// </summary>
    /// <param name="author">The user entity.</param>
    public UserModel(ShareSmallBizUser author)
    {
        if (author == null)
            return;

        Id = author.Id;
        Email = author.Email ?? string.Empty;
        UserName = author.UserName ?? string.Empty;
        DisplayName = author.DisplayName;
        WebsiteUrl = author.WebsiteUrl ?? string.Empty;
        City = author.City;
        PublicPhone = author.PublicPhone;
        MetaDescription = author.MetaDescription;
        BusinessType = author.BusinessType;
        FirstName = author.FirstName;
        LastName = author.LastName;
        Bio = author.Bio ?? string.Empty; // Handle potential null
        ProfilePictureUrl = author.ProfilePictureUrl ?? string.Empty; // Handle potential null
        PostCount = author.Posts?.Count ?? 0;
        LikeCount = author.LikedPosts?.Count ?? 0;
        IsLockedOut = author.LockoutEnabled && (author.LockoutEnd == null || author.LockoutEnd > DateTime.Now);
        IsEmailConfirmed = author.EmailConfirmed;
        SignedUpDate = author.SignedUpDate;
        LastModified = author.LastModified != default ? author.LastModified : DateTime.Now;
        ProfileVisibility = author.ProfileVisibility;
        CustomProfileUrl = author.CustomProfileUrl;
        ProfileViewCount = author.ProfileViewCount;
        ShowProfileViewCount = author.ShowProfileViewCount;
        ProfileCompletenessScore = author.ProfileCompletenessScore;
        FollowerCount = author.FollowerCount;
        FollowingCount = author.FollowingCount;
        // LoginCount and LastLogin will be populated separately

        if (string.IsNullOrEmpty(DisplayName))
        {
            DisplayName = UserName; // Fallback to username if display name is not set
        }

        SocialLinks = [.. SocialSites.All
            .Select(site => (Site: site, Url: SocialSites.Clean(site.Name, author.SocialLinks?.FirstOrDefault(l => l.Platform == site.Name)?.Url)))
            .Where(link => link.Url != null)
            .Select(link => (link.Site, link.Url!))];

        if (author.Posts != null)
        {
            Posts = GetPostList(author);
        }
        
        // Calculate incomplete profile fields
        CalculateIncompleteFields();
    }

    /// <summary>
    /// Calculates which profile fields are incomplete
    /// </summary>
    private void CalculateIncompleteFields()
    {
        IncompleteProfileFields = [];
        
        if (string.IsNullOrWhiteSpace(ProfilePictureUrl))
            IncompleteProfileFields.Add("Profile Picture");
            
        if (string.IsNullOrWhiteSpace(Bio))
            IncompleteProfileFields.Add("Bio");
            
        if (string.IsNullOrWhiteSpace(FirstName) || string.IsNullOrWhiteSpace(LastName))
            IncompleteProfileFields.Add("Name");
            
        if (string.IsNullOrWhiteSpace(WebsiteUrl))
            IncompleteProfileFields.Add("Website");
    }

    /// <summary>
    /// Retrieves the list of discussion models for the user's posts.
    /// </summary>
    /// <param name="author">The user entity.</param>
    /// <returns>A list of <see cref="DiscussionModel"/>.</returns>
    public List<DiscussionModel> GetPostList(ShareSmallBizUser author)
    {
        if (author.Posts == null)
            return [];
        foreach (var post in author.Posts.Where(p => p.IsPublic))
        {
            Posts.Add(new DiscussionModel()
            {
                Id = post.Id,
                Title = post.Title,
                Content = post.Content,
                Description = post.Description,
                Cover = post.Cover,
                IsFeatured = post.IsFeatured,
                IsPublic = post.IsPublic,
                PostType = post.PostType,
                PostViews = post.PostViews,
                Published = post.Published,
                Rating = post.Rating,
                Selected = post.Selected,
                Slug = post.Slug,
                CreatedID = post.CreatedID,
                ModifiedID = post.ModifiedID,
                CreatedDate = post.CreatedDate,
                ModifiedDate = post.ModifiedDate,
                Comments = post.Comments?.Select(comment => new PostCommentModel(comment)).ToList() ?? new List<PostCommentModel>(),
                Tags = post.PostCategories?.Select(x => x.Name).ToList() ?? new List<string>(),
                Creator = new UserModel()
                {
                    Id = post.Author.Id,
                    Email = post.Author.Email ?? string.Empty, // Handle potential null
                    UserName = post.Author.UserName ?? string.Empty, // Handle potential null
                    DisplayName = post.Author.DisplayName,
                    FirstName = post.Author.FirstName,
                    LastName = post.Author.LastName,
                    Bio = post.Author.Bio ?? string.Empty, // Handle potential null
                    ProfilePictureUrl = post.Author.ProfilePictureUrl ?? string.Empty // Handle potential null
                }
            }
            );
        }
        return Posts;
    }

}
/// <summary>
/// Represents a user model specifically for creating business users.
/// </summary>
public class CreateBusinessUserModel : UserModel
{
    /// <summary>
    /// Gets or sets the company name.
    /// </summary>
    public string? CompanyName { get; set; }

    /// <summary>
    /// Gets or sets the business phone number.
    /// </summary>
    [Display(Name = "Business Phone")]
    public string? BusinessPhone { get; set; } = string.Empty;

}

