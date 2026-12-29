using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ShareSmallBiz.Portal.Data;
using ShareSmallBiz.Portal.Data.Entities;
using ShareSmallBiz.Portal.Infrastructure.Models;

namespace ShareSmallBiz.Tests;

[TestClass]
public class CityAndBusinessTypeTests
{
    [TestMethod]
    public void Migrations_MatchTheModel()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var context = Create(connection);
        Assert.IsFalse(context.Database.HasPendingModelChanges());
    }

    [TestMethod]
    public void Upgrade_GivesExistingMembersTheDefaultCity()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var context = Create(connection);
        var migrations = context.Database.GetMigrations().ToList();
        var before = migrations[migrations.FindIndex(m => m.EndsWith("_AddCityAndBusinessType")) - 1];

        context.GetService<IMigrator>().Migrate(before);
        using (var insert = connection.CreateCommand())
        {
            var required = context.Database.SqlQueryRaw<string>(
                "SELECT name AS Value FROM pragma_table_info('AspNetUsers') WHERE \"notnull\" = 1 AND dflt_value IS NULL").ToList();
            insert.CommandText = $"INSERT INTO AspNetUsers ({string.Join(",", required.Select(c => $"\"{c}\""))}) VALUES ({string.Join(",", required.Select(c => c == "Id" ? "'old'" : "0"))})";
            insert.ExecuteNonQuery();
        }
        context.Database.Migrate();

        Assert.AreEqual("Wichita, KS", context.Users.Where(u => u.Id == "old").Select(u => u.City).Single());
        Assert.AreEqual("Wichita, KS", new ShareSmallBizUser().City);
    }

    [TestMethod]
    [DataRow("Home services", "Home services")]
    [DataRow("Something else", null)]
    [DataRow("", null)]
    [DataRow(null, null)]
    public void BusinessType_MustBeOnTheList(string? type, string? expected) =>
        Assert.AreEqual(expected, BusinessTypes.Clean(type));

    [TestMethod]
    public void TypeAndCity_LeavesOutWhatIsMissing()
    {
        Assert.AreEqual("Auto · Derby, KS", new UserModel { BusinessType = "Auto", City = "Derby, KS" }.TypeAndCity);
        Assert.AreEqual("Derby, KS", new UserModel { City = "Derby, KS" }.TypeAndCity);
        Assert.AreEqual("", new UserModel { City = "" }.TypeAndCity);
    }

    private static ShareSmallBizUserContext Create(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<ShareSmallBizUserContext>().UseSqlite(connection).Options);
}
