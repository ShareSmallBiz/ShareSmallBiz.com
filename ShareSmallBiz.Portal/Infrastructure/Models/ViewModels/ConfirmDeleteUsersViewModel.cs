namespace ShareSmallBiz.Portal.Infrastructure.Models.ViewModels;

/// <summary>The accounts an admin is about to delete together, and the chosen ones that will be kept.</summary>
public class ConfirmDeleteUsersViewModel
{
    public List<UserModel> Delete { get; set; } = [];
    public List<UserModel> Keep { get; set; } = [];

    /// <summary>The list to return to: "pending", "unconfirmed" or null for all users.</summary>
    public string? ListView { get; set; }
}
