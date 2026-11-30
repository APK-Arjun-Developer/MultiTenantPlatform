using Application.DTOs.TenantConfig;
using Application.Exceptions;
using Application.Interfaces.Authentication;
using Application.Interfaces.Tenant;
using Infrastructure.Persistence.Contexts;
using Infrastructure.TenantConfig;
using Microsoft.EntityFrameworkCore;

namespace Api.Tests.Helpers;

public class TenantConfigServiceTests
{
    [Fact]
    public async Task GetCurrent_CreatesDefaultConfigOnce()
    {
        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(tenantId);
        var service = CreateService(context, CurrentTenant(tenantId, isSystemAdmin: false));

        var first = await service.GetCurrentAsync();
        var second = await service.GetCurrentAsync();

        Assert.Equal(tenantId, first.TenantId);
        Assert.True(first.LoginEnabled);
        Assert.True(first.WelcomeEmailEnabled);
        Assert.False(first.MaintenanceMode);
        Assert.Equal(first.TenantId, second.TenantId);
        Assert.Equal(first.LoginEnabled, second.LoginEnabled);
        Assert.Single(await context.TenantConfigs.ToListAsync());
    }

    [Fact]
    public async Task UpdateByTenantId_DisablingLoginRevokesTenantRefreshTokens()
    {
        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(null);
        var refresh = new Mock<IRefreshTokenService>();
        var service = CreateService(context, CurrentTenant(null, isSystemAdmin: true), refresh);
        await service.GetByTenantIdAsync(tenantId);

        var response = await service.UpdateByTenantIdAsync(new UpdateTenantConfigRequest
        {
            TenantId = tenantId, LoginEnabled = false, WelcomeEmailEnabled = false,
            MaintenanceMode = true, MaintenanceMessage = "Maintenance",
        });

        Assert.False(response.LoginEnabled);
        Assert.False(response.WelcomeEmailEnabled);
        Assert.True(response.MaintenanceMode);
        Assert.Equal("Maintenance", response.MaintenanceMessage);
        refresh.Verify(value => value.RevokeAllForTenantAsync(tenantId), Times.Once);

        await service.UpdateByTenantIdAsync(new UpdateTenantConfigRequest
        {
            TenantId = tenantId, LoginEnabled = false, WelcomeEmailEnabled = true,
        });
        refresh.Verify(value => value.RevokeAllForTenantAsync(tenantId), Times.Once);
    }

    [Fact]
    public async Task UpdateCurrent_PreservesSystemAdminMaintenanceSettings()
    {
        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(tenantId);
        context.TenantConfigs.Add(new Domain.Entities.TenantConfig
        {
            Id = Guid.NewGuid(), TenantId = tenantId, LoginEnabled = true,
            WelcomeEmailEnabled = true, MaintenanceMode = true, MaintenanceMessage = "System maintenance",
        });
        await context.SaveChangesAsync();
        var refresh = new Mock<IRefreshTokenService>();
        var service = CreateService(context, CurrentTenant(tenantId, isSystemAdmin: false), refresh);

        var response = await service.UpdateCurrentAsync(new UpdateCurrentTenantConfigRequest
        {
            LoginEnabled = false, WelcomeEmailEnabled = false,
        });

        Assert.False(response.LoginEnabled);
        Assert.False(response.WelcomeEmailEnabled);
        Assert.True(response.MaintenanceMode);
        Assert.Equal("System maintenance", response.MaintenanceMessage);
        refresh.Verify(value => value.RevokeAllForTenantAsync(tenantId), Times.Once);
    }

    [Fact]
    public async Task SystemAdminOnlyMethods_RejectTenantAdmin()
    {
        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(tenantId);
        var service = CreateService(context, CurrentTenant(tenantId, isSystemAdmin: false));

        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetByTenantIdAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<ForbiddenException>(() => service.UpdateByTenantIdAsync(
            new UpdateTenantConfigRequest { TenantId = Guid.NewGuid() }));
    }

    private static TenantConfigService CreateService(
        ApplicationDbContext context,
        ICurrentTenantService tenant,
        Mock<IRefreshTokenService>? refresh = null) =>
        new(context, tenant, refresh?.Object ?? Mock.Of<IRefreshTokenService>(),
            Mock.Of<Application.Interfaces.ActivityLogs.IActivityLogService>());

    private static ApplicationDbContext CreateContext(Guid? tenantId)
    {
        var tenant = new Mock<ICurrentTenantService>();
        tenant.SetupGet(value => value.TenantId).Returns(tenantId);
        tenant.SetupGet(value => value.UserId).Returns(Guid.NewGuid());
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options, tenant.Object);
    }

    private static ICurrentTenantService CurrentTenant(Guid? tenantId, bool isSystemAdmin)
    {
        var tenant = new Mock<ICurrentTenantService>();
        tenant.SetupGet(value => value.TenantId).Returns(tenantId);
        tenant.SetupGet(value => value.UserId).Returns(Guid.NewGuid());
        tenant.SetupGet(value => value.IsSystemAdmin).Returns(isSystemAdmin);
        return tenant.Object;
    }
}
