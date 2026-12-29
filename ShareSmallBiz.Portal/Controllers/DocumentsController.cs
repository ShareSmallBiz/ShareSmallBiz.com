using QRCoder;
using ShareSmallBiz.Portal.Infrastructure.Services;
using ShareSmallBiz.Portal.Infrastructure.Utilities;
using ShareSmallBiz.Portal.Data;

namespace ShareSmallBiz.Portal.Controllers;

/// <summary>
/// Makes quotes, flyers and business plans to print. What people type stays in their browser: nothing is sent back
/// here or saved, except the text they choose to send to the AI service.
/// </summary>
[Route("Documents")]
[Authorize(Roles = "Admin,User")]
public class DocumentsController(ShareSmallBizUserManager userManager, IConfiguration configuration) : Controller
{
    [HttpGet("")]
    [AllowAnonymous]
    public IActionResult Index() => View();

    [HttpGet("Quote")]
    public Task<IActionResult> Quote() => DocumentAsync("Quote");

    [HttpGet("Flyer")]
    public Task<IActionResult> Flyer() => DocumentAsync("Flyer");

    [HttpGet("Plan")]
    public Task<IActionResult> Plan() => DocumentAsync("Plan");

    private async Task<IActionResult> DocumentAsync(string view)
    {
        var user = await userManager.GetUserAsync(User);
        if (user == null)
            return Challenge();

        // Pages hold the member's details, so shared computers must not keep a copy
        Response.Headers.CacheControl = "no-store";
        return View(view, DocumentStart.For(new UserModel(user), $"{Request.Scheme}://{Request.Host}",
            User.IsInRole("Pro User"), configuration["Chat:HubUrl"]));
    }
}

/// <summary>What a new document starts with.</summary>
public sealed record DocumentStart(
    string Name, string? Phone, string? Website, string? City, string? Logo,
    string ProfileAddress, string ProfileQrCode, bool IsPro, string? ChatHubUrl, string About)
{
    public static DocumentStart For(UserModel user, string siteUrl, bool isPro, string? chatHubUrl)
    {
        var profile = $"{siteUrl}/profiles/{user.ProfileAddress}";
        using var data = QRCodeGenerator.GenerateQrCode(profile, QRCodeGenerator.ECCLevel.M);
        return new(
            user.DisplayName.Contains('@') ? string.Empty : user.DisplayName,
            user.PublicPhone,
            user.WebsiteLink is { } link ? new Uri(link).Host.Replace("www.", string.Empty) : null,
            user.City,
            string.IsNullOrEmpty(user.ProfilePictureUrl) ? null : user.ProfilePictureUrl,
            profile[(profile.IndexOf("://", StringComparison.Ordinal) + 3)..],
            "data:image/png;base64," + Convert.ToBase64String(new PngByteQRCode(data).GetGraphic(8)),
            isPro,
            chatHubUrl,
            // Public profile details, so the AI reads "camera look" as a plumber would
            string.Join(". ", new[] { user.BusinessType, user.City, ShareTags.Summary(user.Bio, 400) }.Where(s => !string.IsNullOrWhiteSpace(s))));
    }
}
