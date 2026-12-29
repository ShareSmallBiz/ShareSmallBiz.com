using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;

namespace ShareSmallBiz.Portal.Infrastructure.Services;

public sealed record ResultTotals(int Views, int Calls, int Website, int Social);

public sealed record MonthResults(DateOnly Month, ResultTotals Totals);

public sealed record MemberResults(string UserId, string Name, bool IsPro, ResultTotals Totals);

/// <summary>Counts profile views and taps on the contact links, as totals for each day.</summary>
public class ProfileResultsService(ShareSmallBizUserContext context)
{
    public const int RecentDays = 30;
    private static readonly TimeZoneInfo Central = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Central));

    /// <summary>Adds one to today's total. Returns false when there is no such listing or action.</summary>
    public async Task<bool> CountAsync(string userId, string what, DateOnly day)
    {
        if (what is not ("view" or "call" or "website" or "social")
            || !await (await context.GetApprovedUsersAsync()).AnyAsync(u => u.Id == userId))
            return false;

        int views = what == "view" ? 1 : 0, calls = what == "call" ? 1 : 0, website = what == "website" ? 1 : 0, social = what == "social" ? 1 : 0;
        // One statement, so visits at the same moment are all counted
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO ProfileDays (UserId, Day, Views, Calls, Website, Social)
            VALUES ({userId}, {day}, {views}, {calls}, {website}, {social})
            ON CONFLICT (UserId, Day) DO UPDATE SET Views = Views + excluded.Views, Calls = Calls + excluded.Calls,
                Website = Website + excluded.Website, Social = Social + excluded.Social
            """);
        return true;
    }

    /// <summary>One member's totals for the last 30 days, counting today, and for each month, newest first.</summary>
    public async Task<(ResultTotals Recent, List<MonthResults> Months)> GetAsync(string userId, DateOnly today)
    {
        var days = await context.ProfileDays.Where(d => d.UserId == userId).AsNoTracking().ToListAsync();
        var months = days.GroupBy(d => new DateOnly(d.Day.Year, d.Day.Month, 1))
            .OrderByDescending(month => month.Key)
            .Select(month => new MonthResults(month.Key, Total(month)))
            .ToList();
        return (Total(days.Where(d => d.Day > today.AddDays(-RecentDays))), months);
    }

    /// <summary>The last 30 days for everyone in the directory or with Pro, most used first.</summary>
    public async Task<List<MemberResults>> GetEveryoneAsync(DateOnly today)
    {
        var from = today.AddDays(-RecentDays);
        var days = (await context.ProfileDays.Where(d => d.Day > from).AsNoTracking().ToListAsync()).ToLookup(d => d.UserId);
        var pro = context.UserRoles.Where(ur => context.Roles.Any(r => r.Id == ur.RoleId && r.Name == "Pro User")).Select(ur => ur.UserId);
        var business = context.UserRoles.Where(ur => context.Roles.Any(r => r.Id == ur.RoleId && r.Name == "Business")).Select(ur => ur.UserId);
        var members = await (await context.GetApprovedUsersAsync())
            .Where(u => pro.Contains(u.Id) || business.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, IsPro = pro.Contains(u.Id) })
            .ToListAsync();
        return [.. members.Select(m => new MemberResults(m.Id, m.DisplayName, m.IsPro, Total(days[m.Id])))
            .OrderByDescending(m => m.Totals.Calls + m.Totals.Website + m.Totals.Social)
            .ThenByDescending(m => m.Totals.Views).ThenBy(m => m.Name)];
    }

    /// <summary>The first day anything was counted, or null.</summary>
    public Task<DateOnly?> GetFirstDayAsync() => context.ProfileDays.MinAsync(d => (DateOnly?)d.Day);

    private static ResultTotals Total(IEnumerable<ProfileDay> days) => days.Aggregate(new ResultTotals(0, 0, 0, 0),
        (sum, d) => new(sum.Views + d.Views, sum.Calls + d.Calls, sum.Website + d.Website, sum.Social + d.Social));
}
