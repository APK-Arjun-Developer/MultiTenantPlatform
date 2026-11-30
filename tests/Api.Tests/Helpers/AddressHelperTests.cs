using Application.DTOs.Common;
using Application.Interfaces.Tenant;
using Domain.Entities;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Api.Tests.Helpers;

public class AddressHelperTests
{
    [Fact]
    public async Task ApplyUserAddressUpdate_CreatesUpdatesAndClearsAddress()
    {
        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(tenantId);
        var user = new Infrastructure.Identity.Entities.ApplicationUser { Id = Guid.NewGuid(), TenantId = tenantId };
        var request = Address("1 First St");

        await AddressHelper.ApplyUserAddressUpdateAsync(context, user, request, clearAddress: false);
        await context.SaveChangesAsync();
        var address = await context.Addresses.SingleAsync();
        Assert.Equal(user.Id, address.UserId);
        Assert.Equal(tenantId, address.TenantId);
        Assert.Equal("1 First St", address.Line1);

        await AddressHelper.ApplyUserAddressUpdateAsync(context, user, null, clearAddress: false);
        Assert.Equal("1 First St", address.Line1);
        await AddressHelper.ApplyUserAddressUpdateAsync(context, user, Address("2 Second St"), clearAddress: false);
        Assert.Equal("2 Second St", address.Line1);
        Assert.NotNull(address.UpdatedAt);

        await AddressHelper.ApplyUserAddressUpdateAsync(context, user, null, clearAddress: true);
        Assert.Null(address.UserId);
        Assert.NotNull(address.DeletedAt);
    }

    [Fact]
    public async Task ApplyUserAddressUpdate_ClearWithoutExistingAddressIsNoOp()
    {
        await using var context = CreateContext(Guid.NewGuid());
        var user = new Infrastructure.Identity.Entities.ApplicationUser { Id = Guid.NewGuid() };

        await AddressHelper.ApplyUserAddressUpdateAsync(context, user, null, clearAddress: true);

        Assert.Empty(await context.Addresses.ToListAsync());
    }

    [Fact]
    public async Task ApplyTenantAddressUpdate_CreatesUpdatesAndClearsAddress()
    {
        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(tenantId);
        var tenant = new Tenant { Id = tenantId };

        await AddressHelper.ApplyTenantAddressUpdateAsync(context, tenant, Address("1 First St"), clearAddress: false);
        await context.SaveChangesAsync();
        var address = await context.Addresses.SingleAsync();
        Assert.Equal(tenantId, address.OwnerTenantId);
        Assert.Equal(tenantId, address.TenantId);

        await AddressHelper.ApplyTenantAddressUpdateAsync(context, tenant, Address("2 Second St"), clearAddress: false);
        Assert.Equal("2 Second St", address.Line1);
        Assert.NotNull(address.UpdatedAt);

        await AddressHelper.ApplyTenantAddressUpdateAsync(context, tenant, null, clearAddress: true);
        Assert.Null(address.OwnerTenantId);
        Assert.NotNull(address.DeletedAt);
    }

    [Fact]
    public async Task GetAddressCollections_ReturnOnlyActiveRequestedOwners()
    {
        var tenantId = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        await using var context = CreateContext(tenantId);
        context.Addresses.AddRange(
            NewAddress(tenantId, userId, null, "user"),
            NewAddress(otherTenant, otherUserId, null, "other"),
            NewAddress(tenantId, null, tenantId, "tenant"),
            NewAddress(tenantId, Guid.NewGuid(), null, "deleted", deleted: true));
        await context.SaveChangesAsync();

        Assert.Empty(await AddressHelper.GetUserAddressesAsync(context, [], ignoreTenantFilter: true));
        Assert.Empty(await AddressHelper.GetTenantAddressesAsync(context, []));
        var userAddresses = await AddressHelper.GetUserAddressesAsync(context, [userId, otherUserId], ignoreTenantFilter: false);
        Assert.Contains(userId, userAddresses.Keys);
        Assert.Contains(otherUserId, userAddresses.Keys);
        Assert.Equal("other", (await AddressHelper.GetUserAddressesAsync(context, [otherUserId], ignoreTenantFilter: true))[otherUserId].Line1);
        Assert.Equal("tenant", (await AddressHelper.GetTenantAddressesAsync(context, [tenantId]))[tenantId].Line1);
    }

    [Fact]
    public async Task GetSingleAddress_RespectsTenantFilterOptionAndSkipsDeletedRecords()
    {
        var tenantId = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        await using var context = CreateContext(tenantId);
        context.Addresses.AddRange(
            NewAddress(otherTenant, otherUserId, null, "other"),
            NewAddress(tenantId, Guid.NewGuid(), tenantId, "tenant"),
            NewAddress(tenantId, userId, null, "deleted-user", deleted: true));
        await context.SaveChangesAsync();

        Assert.Equal("other", (await AddressHelper.GetUserAddressAsync(context, otherUserId, ignoreTenantFilter: false))?.Line1);
        Assert.Equal("other", (await AddressHelper.GetUserAddressAsync(context, otherUserId, ignoreTenantFilter: true))?.Line1);
        Assert.Equal("tenant", (await AddressHelper.GetTenantAddressAsync(context, tenantId))?.Line1);
        Assert.Null(await AddressHelper.GetUserAddressAsync(context, userId, ignoreTenantFilter: true));
    }

    private static ApplicationDbContext CreateContext(Guid tenantId)
    {
        var tenant = new Mock<ICurrentTenantService>();
        tenant.SetupGet(service => service.TenantId).Returns(tenantId);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options, tenant.Object);
    }

    private static AddressRequest Address(string line1) => new()
    {
        Line1 = line1, City = "Springfield", PostalCode = "12345", Country = "US",
    };

    private static Address NewAddress(Guid tenantId, Guid? userId, Guid? ownerTenantId, string line1, bool deleted = false) => new()
    {
        Id = Guid.NewGuid(), TenantId = tenantId, UserId = userId, OwnerTenantId = ownerTenantId,
        Line1 = line1, City = "Springfield", PostalCode = "12345", Country = "US",
        CreatedAt = DateTime.UtcNow, DeletedAt = deleted ? DateTime.UtcNow : null,
    };
}
