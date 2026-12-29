namespace ShareSmallBiz.Portal.Infrastructure.Models;

/// <summary>What the home page shows.</summary>
public class HomeViewModel
{
    /// <summary>Newest public discussions.</summary>
    public List<DiscussionModel> Discussions { get; set; } = [];

    /// <summary>Member named in the FeaturedMember setting, otherwise today's Pro member. Null leaves that part out.</summary>
    public UserModel? FeaturedMember { get; set; }
}
