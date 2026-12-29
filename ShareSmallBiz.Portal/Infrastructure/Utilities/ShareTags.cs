using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ShareSmallBiz.Portal.Infrastructure.Models;

namespace ShareSmallBiz.Portal.Infrastructure.Utilities;

/// <summary>What search engines and link previews are told about a page.</summary>
public static partial class ShareTags
{
    /// <summary>Plain text that fits a search result: no HTML, one line, cut between words.</summary>
    public static string? Summary(string? html, int max = 160)
    {
        var text = WebUtility.HtmlDecode(Tags().Replace(html ?? string.Empty, " "));
        text = Spaces().Replace(text, " ").Trim();
        if (text.Length <= max)
            return text.Any(char.IsLetter) ? text : null;

        var end = text.LastIndexOf(' ', max - 1);
        return text[..(end > 0 ? end : max - 1)].TrimEnd(',', ';', ':', '-', '.', ' ') + "…";
    }

    /// <summary>The full address of a picture that link previews can show, or null when they can't show it.</summary>
    public static string? Picture(string? address, string siteUrl)
    {
        address = address?.Trim();
        if (string.IsNullOrEmpty(address) || address.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            return null;

        // The small thumbnails are below the size Facebook accepts, and originals can be several megabytes
        var media = MediaAddress().Match(address);
        if (media.Success)
            return $"{siteUrl}/Media/Thumbnail/{media.Groups[1].Value}?size=lg";
        if (address[0] == '/')
            return address.StartsWith("//") ? null : siteUrl + address;

        // Posts without a cover hold the address of the home page
        return Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.AbsolutePath != "/"
            ? uri.AbsoluteUri : null;
    }

    /// <summary>The name with what they do and where, such as "Pat's Bakery - Food and drink in Wichita, KS".</summary>
    public static string ProfileTitle(UserModel profile)
    {
        var name = UserModel.HideEmail(profile.DisplayName);
        var place = string.IsNullOrWhiteSpace(profile.City) ? null : $"in {profile.City}";
        var about = string.Join(" ", new[] { profile.BusinessType is "Other" ? null : profile.BusinessType, place }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return about.Length == 0 ? name : $"{name} - {about}";
    }

    /// <summary>The member's own search description, else their bio, else their name and place.</summary>
    public static string ProfileDescription(UserModel profile) =>
        Summary(profile.MetaDescription) ?? Summary(profile.Bio) ?? $"{ProfileTitle(profile)}. See their profile on ShareSmallBiz.";

    /// <summary>The profile as schema.org data, which is safe to write inside a script element.</summary>
    public static string ProfileData(UserModel profile, string profileUrl, string siteUrl)
    {
        var isBusiness = profile.BusinessType != null || profile.PublicPhone != null;
        var data = new Dictionary<string, object?>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = isBusiness ? "LocalBusiness" : "Person",
            ["@id"] = profileUrl,
            ["name"] = UserModel.HideEmail(profile.DisplayName),
            ["description"] = Summary(profile.Bio, 1000),
            ["image"] = Picture(profile.ProfilePictureUrl, siteUrl),
            ["url"] = profile.WebsiteLink ?? profileUrl,
            ["mainEntityOfPage"] = profileUrl,
            ["telephone"] = profile.PublicPhone,
            ["address"] = Address(profile.City),
            ["sameAs"] = profile.SocialLinks.Count > 0 ? profile.SocialLinks.Select(l => l.Url).ToArray() : null
        };
        return JsonSerializer.Serialize(data.Where(d => d.Value != null).ToDictionary(d => d.Key, d => d.Value));
    }

    private static Dictionary<string, string>? Address(string? city)
    {
        if (string.IsNullOrWhiteSpace(city))
            return null;

        var address = new Dictionary<string, string> { ["@type"] = "PostalAddress", ["addressLocality"] = city.Trim() };
        var parts = CityAndState().Match(city.Trim());
        if (parts.Success)
        {
            address["addressLocality"] = parts.Groups[1].Value;
            address["addressRegion"] = parts.Groups[2].Value.ToUpperInvariant();
            address["addressCountry"] = "US";
        }
        return address;
    }

    [GeneratedRegex(@"<(script|style)\b.*?</\1\s*>|<!--.*?-->|<[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^/Media/(?:Thumbnail/)?(\d+)/?(?:\?.*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex MediaAddress();

    [GeneratedRegex(@"^(.+?),\s*([A-Za-z]{2})$")]
    private static partial Regex CityAndState();
}
