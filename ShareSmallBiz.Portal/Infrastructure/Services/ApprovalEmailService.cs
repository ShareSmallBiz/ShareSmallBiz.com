using System.Net;
using Microsoft.AspNetCore.Identity.UI.Services;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;

namespace ShareSmallBiz.Portal.Infrastructure.Services;

/// <summary>Tells members they were approved, and tells admins once a day when people are waiting.</summary>
public class ApprovalEmailService(
    ShareSmallBizUserContext context,
    ShareSmallBizUserManager userManager,
    IEmailSender emailSender,
    IConfiguration configuration,
    ILogger<ApprovalEmailService> logger)
{
    public const int NoteHour = 8;
    private const int MaxListed = 20;
    private static readonly TimeZoneInfo Central = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private string SiteUrl => (configuration["SiteUrl"] ?? "https://sharesmallbiz.com").TrimEnd('/');

    /// <summary>Returns false when the email could not be sent. The approval itself still stands.</summary>
    public Task<bool> SendApprovedAsync(ShareSmallBizUser user) =>
        TrySendAsync(user, "You're approved to post on ShareSmallBiz", $"""
            <p>Hi {WebUtility.HtmlEncode(user.DisplayName)},</p>
            <p>Good news: your ShareSmallBiz account is approved, and you can now post.</p>
            <p>If you're already signed in, sign out and back in first.</p>
            <p><a href="{SiteUrl}/Identity/Account/Login">Sign in to ShareSmallBiz</a></p>
            <p>New here? <a href="{SiteUrl}/Guide">Your guide</a> shows what you can do and how to get started.</p>
            <p>Welcome!<br>ShareSmallBiz</p>
            """);

    /// <summary>
    /// Emails each admin when people are waiting: at most once a day, from 8 in the morning Wichita time. The date is
    /// saved before sending, so a restart or a mail problem can never turn into repeated emails.
    /// </summary>
    public async Task<int> SendDailyNoteAsync(DateTime utcNow, CancellationToken ct = default)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(utcNow, Central);
        if (local.Hour < NoteHour)
            return 0;

        var todayStart = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local.Date.AddHours(NoteHour), DateTimeKind.Unspecified), Central);
        var due = await context.Users
            .Where(u => u.EmailConfirmed
                && (u.ApprovalNoteSentDate == null || u.ApprovalNoteSentDate < todayStart)
                && context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == "Admin")))
            .AsNoTracking()
            .ToListAsync(ct);
        due.RemoveAll(u => u.IsBlocked());
        if (due.Count == 0)
            return 0;

        var waiting = await userManager.GetUsersAwaitingApprovalAsync();
        if (waiting.Count == 0)
            return 0;

        var subject = waiting.Count == 1
            ? "1 person is waiting for approval on ShareSmallBiz"
            : $"{waiting.Count} people are waiting for approval on ShareSmallBiz";
        var body = BuildNote(waiting);

        var sent = 0;
        foreach (var admin in due)
        {
            var claimed = await context.Users
                .Where(u => u.Id == admin.Id && (u.ApprovalNoteSentDate == null || u.ApprovalNoteSentDate < todayStart))
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.ApprovalNoteSentDate, utcNow), ct);
            if (claimed == 1 && await TrySendAsync(admin, subject, body))
                sent++;
        }
        return sent;
    }

    private string BuildNote(List<ShareSmallBizUser> waiting)
    {
        var lines = waiting.Take(MaxListed).Select(u =>
        {
            var hints = SpamHints.For(u);
            var warning = hints.Count > 0 ? $" <strong>Possible spam: {WebUtility.HtmlEncode(string.Join("; ", hints))}</strong>" : "";
            return $"<li>{WebUtility.HtmlEncode(u.DisplayName)} ({WebUtility.HtmlEncode(u.Email)}){warning}</li>";
        });
        var more = waiting.Count > MaxListed ? $"<p>And {waiting.Count - MaxListed} more.</p>" : "";

        return $"""
            <p>These people confirmed their email and can't post until you approve them:</p>
            <ul>{string.Concat(lines)}</ul>{more}
            <p><a href="{SiteUrl}/Admin/UserRoles?view=pending">Review them</a></p>
            <p>You get this at most once a day, only while someone is waiting. Approve, lock or delete an account to take it off the list.</p>
            """;
    }

    private async Task<bool> TrySendAsync(ShareSmallBizUser user, string subject, string body)
    {
        if (string.IsNullOrWhiteSpace(user.Email) || string.IsNullOrWhiteSpace(configuration["EmailSettings:SmtpServer"]))
        {
            logger.LogWarning("No email sent to user {UserId}: no address, or the mail server is not set up.", user.Id);
            return false;
        }

        try
        {
            // The mail client has no time limit of its own.
            await emailSender.SendEmailAsync(user.Email, subject, body).WaitAsync(TimeSpan.FromSeconds(20));
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not email user {UserId}: {Subject}", user.Id, subject);
            return false;
        }
    }
}

/// <summary>Checks every 15 minutes whether the daily note is due.</summary>
public class ApprovalNoteWorker(IServiceScopeFactory scopes, ILogger<ApprovalNoteWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        try
        {
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<ApprovalEmailService>().SendDailyNoteAsync(DateTime.UtcNow, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "The daily approval note failed.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // The site is stopping.
        }
    }
}
