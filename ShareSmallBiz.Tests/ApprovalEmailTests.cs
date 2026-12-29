using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Services;

namespace ShareSmallBiz.Tests;

[TestClass]
public class ApprovalEmailTests
{
    // 15:00 UTC is 9:00 in Wichita in winter
    private static readonly DateTime Morning = new(2026, 12, 30, 15, 0, 0, DateTimeKind.Utc);

    private SqliteConnection _connection = null!;
    private ShareSmallBizUserContext _context = null!;
    private readonly FakeSender _mail = new();
    private readonly IdentityRole _admin = new("Admin") { NormalizedName = "ADMIN" };

    [TestInitialize]
    public void Setup()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new ShareSmallBizUserContext(
            new DbContextOptionsBuilder<ShareSmallBizUserContext>().UseSqlite(_connection).Options);
        _context.Database.Migrate();
        _context.Roles.Add(_admin);
        AddAdmin("boss");
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private ShareSmallBizUser Add(string id, string? name = null, string? email = null)
    {
        var user = TestHelper.CreateUser(id: id, displayName: name, email: email ?? $"{id}@test.com");
        user.Slug = id;
        _context.Users.Add(user);
        _context.SaveChanges();
        return user;
    }

    private ShareSmallBizUser AddAdmin(string id)
    {
        var user = Add(id);
        _context.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = _admin.Id });
        _context.SaveChanges();
        return user;
    }

    private ApprovalEmailService Service(string smtp = "smtp.test")
    {
        var manager = new ShareSmallBizUserManager(
            new UserStore<ShareSmallBizUser>(_context), Options.Create(new IdentityOptions()), new PasswordHasher<ShareSmallBizUser>(), [], [],
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!,
            TestHelper.CreateLogger<ShareSmallBizUserManager>(), _context, null!);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["EmailSettings:SmtpServer"] = smtp }).Build();
        return new ApprovalEmailService(_context, manager, _mail, config, TestHelper.CreateLogger<ApprovalEmailService>());
    }

    [TestMethod]
    public async Task DailyNote_GoesOnceADay_AfterEight_OnlyToActiveAdmins()
    {
        var blocked = AddAdmin("former");
        blocked.LockoutEnabled = true;
        blocked.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
        await _context.SaveChangesAsync();
        Add("waiting", name: "<b>Pat</b>", email: "pat@tempmail.us.com");

        Assert.AreEqual(0, await Service().SendDailyNoteAsync(Morning.AddHours(-2)), "7:00 is too early");
        Assert.AreEqual(1, await Service().SendDailyNoteAsync(Morning));
        Assert.AreEqual(0, await Service().SendDailyNoteAsync(Morning.AddHours(12)), "9 in the evening, same day");
        Assert.AreEqual(0, await Service().SendDailyNoteAsync(Morning.AddHours(16)), "1 in the morning");
        Assert.AreEqual(1, await Service().SendDailyNoteAsync(Morning.AddDays(1).AddHours(-1)), "8:00 the next day");

        Assert.IsTrue(_mail.Sent.All(m => m.To == "boss@test.com"));
        StringAssert.Contains(_mail.Sent[0].Body, "&lt;b&gt;Pat&lt;/b&gt;");
        StringAssert.Contains(_mail.Sent[0].Body, "Throwaway email address");
    }

    [TestMethod]
    public async Task DailyNote_IsNotSentWhenNobodyIsWaiting_ButStillGoesLaterThatDay()
    {
        Assert.AreEqual(0, await Service().SendDailyNoteAsync(Morning));
        Add("waiting");
        Assert.AreEqual(1, await Service().SendDailyNoteAsync(Morning.AddHours(1)));
    }

    [TestMethod]
    public async Task DailyNote_MailFailure_IsNotRepeatedTheSameDay()
    {
        Add("waiting");
        _mail.Fail = true;
        Assert.AreEqual(0, await Service().SendDailyNoteAsync(Morning));
        _mail.Fail = false;
        Assert.AreEqual(0, await Service().SendDailyNoteAsync(Morning.AddMinutes(15)));
        Assert.AreEqual(1, await Service().SendDailyNoteAsync(Morning.AddDays(1)));
    }

    [TestMethod]
    public async Task ApprovedEmail_ReportsFailureInsteadOfThrowing()
    {
        var user = Add("member", name: "A & B");
        Assert.IsTrue(await Service().SendApprovedAsync(user));
        StringAssert.Contains(_mail.Sent.Single().Body, "A &amp; B");

        Assert.IsFalse(await Service(smtp: "").SendApprovedAsync(user));
        _mail.Fail = true;
        Assert.IsFalse(await Service().SendApprovedAsync(user));
    }

    [TestMethod]
    [DataRow("a@tempmail.us.com", null, "Pat", "Throwaway email address")]
    [DataRow("a@x.mailinator.com", null, "Pat", "Throwaway email address")]
    [DataRow("a@cherryrank.top", null, "Pat", "Email ends in .top, common for spam")]
    [DataRow("a@gmail.com", "Cheap pills at www.example.ru", "Pat", "Link in bio")]
    [DataRow("a@gmail.com", null, "Buy at best-deals.shop", "Link in name")]
    [DataRow("owner@wichitasewer.com", "Sewer repair since 1980. Email owner@wichitasewer.com", "Wichita Sewer", "")]
    [DataRow("owner@stop.com", null, "owner@stop.com", "")]
    [DataRow(null, null, null, "")]
    public void SpamHints_FlagsOnlyWhatLooksLikeSpam(string? email, string? bio, string? name, string expected) =>
        Assert.AreEqual(expected, string.Join("|", SpamHints.For(email, bio, name)));

    private sealed class FakeSender : IEmailSender
    {
        public List<(string To, string Body)> Sent { get; } = [];
        public bool Fail { get; set; }

        public Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            if (Fail)
                throw new InvalidOperationException("mail server down");
            Sent.Add((email, htmlMessage));
            return Task.CompletedTask;
        }
    }
}
