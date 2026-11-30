using Application.Common;
using Application.Interfaces.Tenant;
using Domain.Enums;
using Infrastructure.Files;
using Infrastructure.Persistence.Contexts;
using Infrastructure.Persistence.Seed.Seeds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Api.Tests.Helpers;

public class InfrastructureConfigurationTests
{
    [Fact]
    public async Task PermissionSeed_PopulatesCatalogAndCanRunTwice()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var context = new ApplicationDbContext(options, Mock.Of<ICurrentTenantService>());
        var seed = new PermissionsSeed(context);

        await seed.ApplyAsync();
        await seed.ApplyAsync();

        var permissions = await context.Permissions.AsNoTracking().ToDictionaryAsync(permission => permission.Name);
        Assert.Equal(PermissionNames.All.Order(), permissions.Keys.Order());
        Assert.Equal("Users", permissions[PermissionNames.UsersView].Module);
        Assert.Equal("Roles", permissions[PermissionNames.RolesView].Module);
        Assert.Equal("Onboarding", permissions[PermissionNames.OnboardingInvite].Module);
        Assert.Equal(SystemRole.SystemAdmin, permissions[PermissionNames.TenantsEdit].RequiredSystemRole);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LocalStorage_ResolvesConfiguredPath(bool absolute)
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var path = absolute ? directory : Path.GetRelativePath(Directory.GetCurrentDirectory(), directory);
            _ = new LocalFileStorageService(Options.Create(new FileStorageSettings { BasePath = path }));
            Assert.True(Directory.Exists(directory));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory);
        }
    }
}
