using ShareSmallBiz.Portal.Data.Enums;
using System.Security.Claims;
using System.Text.Json.Serialization.Metadata;

namespace ShareSmallBiz.Portal.Infrastructure.Utilities;

/// <summary>
/// System.Text.Json contract modifier that keeps private account data on <see cref="UserModel"/>
/// (and derived models) out of JSON API responses. Private fields are only written when the
/// caller is the user themself or an Admin; form-binding fields are never written.
/// Razor views render models directly and are unaffected.
/// </summary>
public static class UserPrivacyJsonModifier
{
    /// <summary>Fields visible only to the owning user and Admins.</summary>
    internal static readonly HashSet<string> PrivateProperties = new(StringComparer.Ordinal)
    {
        nameof(UserModel.Email),
        nameof(UserModel.Roles),
        nameof(UserModel.IsLockedOut),
        nameof(UserModel.IsEmailConfirmed),
        nameof(UserModel.LastLogin),
        nameof(UserModel.LoginCount),
        nameof(UserModel.ProfileCompletenessScore),
        nameof(UserModel.IncompleteProfileFields),
    };

    /// <summary>Profile details, written only for people the member's visibility setting lets in.</summary>
    internal static readonly HashSet<string> ProfileProperties = new(StringComparer.Ordinal)
    {
        nameof(UserModel.Bio),
        nameof(UserModel.WebsiteUrl),
        nameof(UserModel.City),
        nameof(UserModel.BusinessType),
        nameof(UserModel.FirstName),
        nameof(UserModel.LastName),
        nameof(UserModel.CustomProfileUrl),
        nameof(UserModel.PostCount),
        nameof(UserModel.LikeCount),
        nameof(UserModel.FollowerCount),
        nameof(UserModel.FollowingCount),
        nameof(UserModel.Posts),
    };

    /// <summary>Fields that exist only for MVC form binding and never belong in JSON output.</summary>
    internal static readonly HashSet<string> FormOnlyProperties = new(StringComparer.Ordinal)
    {
        nameof(UserModel.ProfilePictureFile),
        nameof(UserModel.ProfilePictureOption),
        nameof(UserModel.ProfilePicturePreview),
    };

    /// <summary>Creates the modifier; the current user is resolved per serialization via the accessor.</summary>
    public static Action<JsonTypeInfo> Create(IHttpContextAccessor httpContextAccessor) => typeInfo =>
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object || !typeof(UserModel).IsAssignableFrom(typeInfo.Type))
            return;

        for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
        {
            var property = typeInfo.Properties[i];
            var clrName = (property.AttributeProvider as MemberInfo)?.Name ?? property.Name;

            if (FormOnlyProperties.Contains(clrName))
            {
                typeInfo.Properties.RemoveAt(i);
            }
            else if (PrivateProperties.Contains(clrName))
            {
                property.ShouldSerialize = (owner, _) =>
                    CanViewPrivate(httpContextAccessor.HttpContext?.User, (UserModel)owner);
            }
            else if (ProfileProperties.Contains(clrName))
            {
                property.ShouldSerialize = (owner, _) =>
                    CanViewProfile(httpContextAccessor.HttpContext?.User, (UserModel)owner);
            }
            else if (clrName == nameof(UserModel.ProfileViewCount))
            {
                property.ShouldSerialize = (owner, _) =>
                {
                    var (user, model) = (httpContextAccessor.HttpContext?.User, (UserModel)owner);
                    return CanViewPrivate(user, model) || (model.ShowProfileViewCount && CanViewProfile(user, model));
                };
            }
            else if (clrName is nameof(UserModel.UserName) or nameof(UserModel.DisplayName) && property.Get is { } getName)
            {
                // Some accounts use their email address as their name.
                property.Get = owner =>
                {
                    var name = getName(owner) as string;
                    return name?.Contains('@') == true && !CanViewPrivate(httpContextAccessor.HttpContext?.User, (UserModel)owner)
                        ? UserModel.HideEmail(name)
                        : name;
                };
            }
        }
    };

    /// <summary>True when the member's visibility setting lets the principal see profile details.</summary>
    internal static bool CanViewProfile(ClaimsPrincipal? principal, UserModel model) =>
        model.ViewerHasAccess
        || model.ProfileVisibility == ProfileVisibility.Public
        || (model.ProfileVisibility == ProfileVisibility.Authenticated && principal?.Identity?.IsAuthenticated == true)
        || CanViewPrivate(principal, model);

    /// <summary>True when the principal is the model's own user or an Admin.</summary>
    internal static bool CanViewPrivate(ClaimsPrincipal? principal, UserModel model)
    {
        if (principal?.Identity?.IsAuthenticated != true)
            return false;

        if (principal.IsInRole("Admin"))
            return true;

        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return !string.IsNullOrEmpty(userId) && string.Equals(userId, model.Id, StringComparison.Ordinal);
    }
}
