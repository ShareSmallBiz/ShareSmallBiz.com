using System.Text.RegularExpressions;
using ShareSmallBiz.Portal.Data.Entities;

namespace ShareSmallBiz.Portal.Infrastructure.Services;

/// <summary>Points out what often marks a spam sign-up. Only advice for the admin; nothing is blocked because of it.</summary>
public static partial class SpamHints
{
    // Common throwaway email services. Addresses with one of ThrowawayWords in the domain are caught too.
    private static readonly HashSet<string> ThrowawayDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "10minutemail.com", "10minutemail.net", "20minutemail.com", "33mail.com", "burnermail.io", "discard.email",
        "dispostable.com", "dropmail.me", "emailondeck.com", "fakeinbox.com", "getairmail.com", "getnada.com",
        "grr.la", "guerrillamail.com", "guerrillamail.net", "guerrillamail.org", "guerrillamailblock.com",
        "inboxkitten.com", "mailcatch.com", "maildrop.cc", "mailinator.com", "mailnesia.com", "mailsac.com",
        "mintemail.com", "mohmal.com", "mytemp.email", "nada.email", "sharklasers.com", "spam4.me", "spamgourmet.com",
        "tempail.com", "tempr.email", "throwawaymail.com", "trashmail.com", "trashmail.de", "yopmail.com", "yopmail.fr"
    };

    private static readonly string[] ThrowawayWords = ["tempmail", "temp-mail", "10minute", "throwaway", "disposable", "trashmail"];

    private static readonly HashSet<string> RiskyEndings = new(StringComparer.OrdinalIgnoreCase)
    {
        "top", "xyz", "click", "icu", "cyou", "buzz", "monster", "sbs", "cfd", "rest", "bond", "quest", "loan", "win", "bid"
    };

    public static List<string> For(string? email, string? bio, params string?[] names)
    {
        var hints = new List<string>();
        var domain = (email ?? string.Empty).Split('@').Last().Trim();

        if (IsThrowaway(domain))
            hints.Add("Throwaway email address");
        else if (domain.Contains('.') && RiskyEndings.Contains(domain.Split('.').Last()))
            hints.Add($"Email ends in .{domain.Split('.').Last().ToLowerInvariant()}, common for spam");

        // Some members use their email address as their name, which is not a link.
        if (names.Any(n => n != null && !n.Contains('@') && Link().IsMatch(n)))
            hints.Add("Link in name");
        if (bio != null && Link().IsMatch(bio))
            hints.Add("Link in bio");

        return hints;
    }

    public static List<string> For(ShareSmallBizUser user) =>
        For(user.Email, user.Bio, user.UserName, user.DisplayName, user.FirstName, user.LastName);

    private static bool IsThrowaway(string domain)
    {
        if (ThrowawayWords.Any(w => domain.Contains(w, StringComparison.OrdinalIgnoreCase)))
            return true;

        // Also check the parent domains, because these services hand out subdomains.
        for (var rest = domain; rest.Contains('.'); rest = rest[(rest.IndexOf('.') + 1)..])
        {
            if (ThrowawayDomains.Contains(rest))
                return true;
        }
        return false;
    }

    [GeneratedRegex(@"https?://|\bwww\.|(?<![@\w.-])[\w-]+(\.[\w-]+)*\.(com|net|org|info|biz|io|ru|cn|top|xyz|shop|online|site|store|click|link)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Link();
}
