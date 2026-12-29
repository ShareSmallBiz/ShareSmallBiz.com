namespace ShareSmallBiz.Portal.Data.Entities;

/// <summary>The social sites a member can link to from their profile, in the order they are shown.</summary>
public static class SocialSites
{
    public sealed record Site(string Name, string Icon, string[] Hosts);

    public static readonly IReadOnlyList<Site> All =
    [
        new("YouTube", "bi-youtube", ["youtube.com"]),
        new("LinkedIn", "bi-linkedin", ["linkedin.com"]),
        new("Facebook", "bi-facebook", ["facebook.com", "fb.com"]),
        new("Instagram", "bi-instagram", ["instagram.com"]),
    ];

    /// <summary>What to tell someone whose address <see cref="Clean"/> does not accept.</summary>
    public static string Error(string siteName) => siteName == "YouTube"
        ? "Enter the channel's address, such as youtube.com/@mybakery. A link to a single video won't work here."
        : $"Enter an address on {siteName}, such as {All.First(s => s.Name == siteName).Hosts[0]}/mybakery.";

    /// <summary>
    /// Returns a safe https address on the named site, or null when the text is not one.
    /// YouTube must be a channel, not a video. YouTube and Instagram also accept a name such as @mybakery.
    /// </summary>
    public static string? Clean(string siteName, string? text)
    {
        var site = All.FirstOrDefault(s => s.Name == siteName);
        text = text?.Trim();
        if (site == null || string.IsNullOrEmpty(text))
            return null;

        if (text.StartsWith('@') && !text.Contains('/'))
        {
            text = siteName switch
            {
                "YouTube" => $"https://www.youtube.com/{text}",
                "Instagram" => $"https://www.instagram.com/{text[1..]}",
                _ => text
            };
        }

        if (!Uri.TryCreate(text.Contains("://") ? text : $"https://{text}", UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.UserInfo.Length > 0
            || !uri.IsDefaultPort
            || !site.Hosts.Any(h => uri.Host == h || uri.Host.EndsWith($".{h}", StringComparison.Ordinal)))
            return null;

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return null;

        if (siteName == "YouTube")
        {
            // Keep only the channel, so a link to one of its tabs still opens its front page
            var channel = parts[0].Length > 1 && parts[0][0] == '@' ? parts[0]
                : parts.Length > 1 && parts[0] is "channel" or "c" or "user" ? $"{parts[0]}/{parts.ElementAtOrDefault(1)}"
                : null;
            return channel == null || channel.EndsWith('/') ? null : $"https://www.youtube.com/{channel}";
        }

        // Older Facebook profiles are only identified by the part after the question mark
        var query = siteName == "Facebook" ? uri.Query : string.Empty;
        return $"https://{uri.Host}{uri.AbsolutePath}{query}";
    }
}
