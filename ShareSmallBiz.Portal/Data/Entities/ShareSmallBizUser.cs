using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Data.Enums;

namespace ShareSmallBiz.Portal.Data.Entities;

public class ShareSmallBizUser : IdentityUser, IUserConfirmation<ShareSmallBizUser>
{
    public ShareSmallBizUser(ShareSmallBizUser user)
    {
        Id = user.Id;
        UserName = user.UserName;
        NormalizedUserName = user.NormalizedUserName;
        Email = user.Email;
        NormalizedEmail = user.NormalizedEmail;
        EmailConfirmed = user.EmailConfirmed;
        PasswordHash = user.PasswordHash;
        SecurityStamp = user.SecurityStamp;
        ConcurrencyStamp = user.ConcurrencyStamp;
        PhoneNumber = user.PhoneNumber;
        PhoneNumberConfirmed = user.PhoneNumberConfirmed;
        TwoFactorEnabled = user.TwoFactorEnabled;
        LockoutEnd = user.LockoutEnd;
        LockoutEnabled = user.LockoutEnabled;
        AccessFailedCount = user.AccessFailedCount;
        Followers = [];
        Following = [];
        LikedPosts = [];
        LikedPostComments = [];
        Posts = [];
        SocialLinks = [];
    }
    public ShareSmallBizUser()
    {
        Followers = [];
        Following = [];
        LikedPosts = [];
        LikedPostComments = [];
        Posts = [];
        SocialLinks = [];
    }
    // ---- USER ROLES ----
    public virtual ICollection<IdentityUserRole<string>> UserRoles { get; set; } = [];

    // ---- BASIC USER INFO ----
    public string DisplayName { get; set; } = string.Empty;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }

    [MaxLength(500)]
    public string? Bio { get; set; } = string.Empty;

    public byte[]? ProfilePicture { get; set; }
    public string? ProfilePictureUrl { get; set; }
    
    /// <summary>
    /// Determines if the user has a profile picture set
    /// </summary>
    public bool HasProfilePicture => !string.IsNullOrEmpty(ProfilePictureUrl) || ProfilePicture != null;

    // ---- SEO & PUBLIC PROFILE ----
    public string? Slug { get; set; } = string.Empty;

    [MaxLength(160)]
    public string? MetaDescription { get; set; } = string.Empty;

    [MaxLength(250)]
    public string? Keywords { get; set; } = string.Empty;
    
    /// <summary>
    /// Gets or sets the visibility level of the user profile
    /// </summary>
    public ProfileVisibility ProfileVisibility { get; set; } = ProfileVisibility.Public;
    
    /// <summary>
    /// Gets or sets the custom profile URL if different from the generated slug
    /// </summary>
    [MaxLength(50)]
    public string? CustomProfileUrl { get; set; }
    
    /// <summary>
    /// Gets or sets the count of profile views
    /// </summary>
    public int ProfileViewCount { get; set; } = 0;

    /// <summary>Whether visitors see how often the profile was viewed. The owner always does.</summary>
    public bool ShowProfileViewCount { get; set; } = true;
    
    /// <summary>
    /// Gets or sets the percentage of profile completeness (0-100)
    /// </summary>
    public int ProfileCompletenessScore { get; set; } = 0;

    // ---- SOCIAL & SERVICES ----
    public virtual ICollection<SocialLink> SocialLinks { get; set; }

    // ---- SOCIAL INTERACTIONS ----
    public ICollection<UserFollow> Followers { get; set; }
    public ICollection<UserFollow> Following { get; set; }
    public virtual ICollection<PostLike> LikedPosts { get; set; }
    public virtual ICollection<PostCommentLike> LikedPostComments { get; set; }
    public virtual ICollection<Post> Posts { get; set; }
    public string? WebsiteUrl { get; set; }

    /// <summary>Shown to anyone who can see the profile. PhoneNumber is the private one. See <see cref="PublicPhoneNumber"/>.</summary>
    [MaxLength(20)]
    public string? PublicPhone { get; set; }

    [MaxLength(100)]
    public string? City { get; set; } = BusinessTypes.DefaultCity;

    /// <summary>One of <see cref="BusinessTypes.All"/>, or null when not chosen.</summary>
    [MaxLength(50)]
    public string? BusinessType { get; set; }

    /// <summary>When the account was created (UTC). Null for accounts older than this field.</summary>
    public DateTime? SignedUpDate { get; set; } = DateTime.UtcNow;

    /// <summary>When this admin was last emailed about people waiting for approval (UTC).</summary>
    [JsonIgnore]
    public DateTime? ApprovalNoteSentDate { get; set; }

    public DateTime LastModified { get; set; } = DateTime.Now;
    public int FollowerCount { get; set; } = 0; // Denormalized follower count for performance
    public int FollowingCount { get; set; } = 0; // Denormalized following count for performance
    public ICollection<Post> ReceivedPosts { get; set; } = [];
    public virtual ICollection<Media> Media { get; set; } = [];
    public virtual ICollection<LoginHistory> LoginHistories { get; set; } = new List<LoginHistory>();

    public Task<bool> IsConfirmedAsync(UserManager<ShareSmallBizUser> manager, ShareSmallBizUser user)
    {
        // Implement the method to check if the user is confirmed
        return Task.FromResult(user.EmailConfirmed);
    }
}

