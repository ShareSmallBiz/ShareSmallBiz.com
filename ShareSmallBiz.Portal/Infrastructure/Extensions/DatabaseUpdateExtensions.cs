using ShareSmallBiz.Portal.Data;

namespace ShareSmallBiz.Portal.Infrastructure.Extensions;

public static class DatabaseUpdateExtensions
{
    /// <summary>
    /// Applies EF Core migrations that the database does not have yet. A failure stops the start on purpose:
    /// the VM installer then puts the previous version back.
    /// </summary>
    public static void ApplyDatabaseUpdates(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ShareSmallBizUserContext>();
        var pending = context.Database.GetPendingMigrations().ToList();
        if (pending.Count == 0)
            return;

        app.Logger.LogWarning("Updating the database: {Migrations}", string.Join(", ", pending));
        context.Database.Migrate();
    }
}
