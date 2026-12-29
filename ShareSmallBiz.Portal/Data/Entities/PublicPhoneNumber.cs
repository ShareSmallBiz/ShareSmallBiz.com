namespace ShareSmallBiz.Portal.Data.Entities;

/// <summary>The phone number a member chooses to show. It is separate from the private account number.</summary>
public static class PublicPhoneNumber
{
    public const string Error = "Enter a full phone number, such as (316) 555-0100.";

    /// <summary>
    /// Returns a US number as (316) 555-0100 or another country's as +445550100200, or null when it is not a full number.
    /// </summary>
    public static string? Clean(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Any(c => !char.IsAsciiDigit(c) && !" ()-.+".Contains(c)) || text.LastIndexOf('+') > 0)
            return null;

        var digits = string.Concat(text.Where(char.IsAsciiDigit));
        if (text[0] == '+' && digits[..Math.Min(1, digits.Length)] != "1")
            return digits.Length is >= 8 and <= 15 ? $"+{digits}" : null;

        if (digits.Length == 11 && digits[0] == '1')
            digits = digits[1..];
        return digits.Length == 10 && digits[0] > '1' && digits[3] > '1' ? $"({digits[..3]}) {digits[3..6]}-{digits[6..]}" : null;
    }

    /// <summary>The link that starts a call, or null when the number is not one <see cref="Clean"/> accepts.</summary>
    public static string? Link(string? text) => Clean(text) is not { } phone ? null
        : phone[0] == '+' ? $"tel:{phone}" : $"tel:+1{string.Concat(phone.Where(char.IsAsciiDigit))}";
}
