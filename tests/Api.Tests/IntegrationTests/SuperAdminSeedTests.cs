using Domain.Enums;
using Infrastructure.Identity.Entities;
using Infrastructure.Persistence.Seed.Seeds;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Api.Tests.IntegrationTests;

[Collection("Integration")]
public class SuperAdminSeedTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public SuperAdminSeedTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ApplyAsync_CreatesSystemAdminOnce()
    {
        using var scope = _factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var seed = CreateSeed(manager, "SuperAdmin123!");

        await seed.ApplyAsync();
        await seed.ApplyAsync();

        var admins = await manager.Users.IgnoreQueryFilters()
            .Where(user => user.Email == "admin@system.com" && user.TenantId == Guid.Empty)
            .ToListAsync();
        var admin = Assert.Single(admins);
        Assert.Equal(SystemRole.SystemAdmin, admin.SystemRole);
        Assert.True(admin.EmailConfirmed);
        Assert.True(admin.IsActive);
        Assert.True(await manager.CheckPasswordAsync(admin, "SuperAdmin123!"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ApplyAsync_RequiresConfiguredAdminPassword(string? password)
    {
        using var scope = _factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var seed = CreateSeed(manager, password);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => seed.ApplyAsync());

        Assert.Contains("Seeding:AdminPassword must be configured", error.Message);
    }

    private static SuperAdminSeed CreateSeed(UserManager<ApplicationUser> manager, string? password)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seeding:AdminPassword"] = password,
            })
            .Build();
        return new SuperAdminSeed(manager, configuration);
    }
}
