namespace ShareSmallBiz.Portal.Data.Entities;

/// <summary>The business types members can choose from, and the default city.</summary>
public static class BusinessTypes
{
    public const string DefaultCity = "Wichita, KS";

    public static readonly IReadOnlyList<string> All =
    [
        "Auto",
        "Coaching and training",
        "Events and entertainment",
        "Finance and insurance",
        "Food and drink",
        "Health and beauty",
        "Home services",
        "Marketing and design",
        "Nonprofit",
        "Real estate",
        "Shops and retail",
        "Signs and print",
        "Technology",
        "Other"
    ];

    /// <summary>Returns the type when it is on the list, otherwise null.</summary>
    public static string? Clean(string? type) => All.Contains(type) ? type : null;
}
