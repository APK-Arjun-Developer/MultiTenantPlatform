using Application.Interfaces.Tenant;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Api.Tests.Helpers;

public class MigrationScriptTests
{
    private const string InitialMigration = "20260706160325_InitialCreate";

    [Fact]
    public void InitialMigration_CreatesTenantTablesAndTenantScopedIndexes()
    {
        using var context = CreateContext();
        var sql = context.GetService<IMigrator>().GenerateScript(
            toMigration: InitialMigration, options: MigrationsSqlGenerationOptions.Idempotent);

        Assert.Contains("CREATE TABLE [Tenants]", sql);
        Assert.Contains("CREATE TABLE [Invitations]", sql);
        Assert.Contains("IX_Invitations_TenantId_Email", sql);
        Assert.Contains("IX_Users_Email_TenantId", sql);
        Assert.Contains("FK_Addresses_Tenants_OwnerTenantId", sql);
        Assert.Contains(InitialMigration, sql);
    }

    [Fact]
    public void InitialMigration_RollbackRemovesDependentTablesBeforeTenants()
    {
        using var context = CreateContext();
        var sql = context.GetService<IMigrator>().GenerateScript(InitialMigration, Migration.InitialDatabase);

        var addresses = sql.IndexOf("DROP TABLE [Addresses]", StringComparison.Ordinal);
        var tenants = sql.IndexOf("DROP TABLE [Tenants]", StringComparison.Ordinal);
        Assert.True(addresses >= 0 && tenants > addresses);
        Assert.Contains("DROP TABLE [Invitations]", sql);
        Assert.Contains("DELETE FROM [__EFMigrationsHistory]", sql);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=MigrationScriptTests;Integrated Security=true")
            .Options;
        return new ApplicationDbContext(options, Mock.Of<ICurrentTenantService>());
    }
}
