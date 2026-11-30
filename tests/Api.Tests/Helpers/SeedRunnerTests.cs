using Application.Interfaces.Caching;
using Application.Interfaces.Tenant;
using Domain.Entities;
using Infrastructure.Persistence.Contexts;
using Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests.Helpers;

public class SeedRunnerTests
{
    private static readonly string[] ExpectedSeedIds = ["01_Accounts", "02_Permissions"];

    [Fact]
    public async Task PendingSeeds_AreOrderedAndExcludeAppliedEntries()
    {
        await using var context = CreateContext();
        context.SeedHistory.Add(new SeedHistory
        {
            SeedId = "02_AlreadyApplied", AppliedAt = DateTime.UtcNow, Description = "applied",
        });
        await context.SaveChangesAsync();
        var runner = CreateRunner(context,
            new FakeSeed("03_Last"), new FakeSeed("02_AlreadyApplied"), new FakeSeed("01_First"));

        var pending = await runner.GetPendingSeedIdsAsync();

        Assert.Equal(["01_First", "03_Last"], pending);
    }

    [Fact]
    public async Task ApplyPendingSeeds_RecordsEachSeedAndInvalidatesPermissionCache()
    {
        await using var context = CreateContext();
        var first = new FakeSeed("02_Permissions");
        var second = new FakeSeed("01_Accounts");
        var cache = new Mock<IAppCache>();
        var runner = CreateRunner(context, cache.Object, first, second);

        await runner.ApplyPendingSeedsAsync();

        Assert.Equal(1, first.ApplyCount);
        Assert.Equal(1, second.ApplyCount);
        Assert.Equal(ExpectedSeedIds,
            await context.SeedHistory.OrderBy(history => history.SeedId).Select(history => history.SeedId).ToArrayAsync());
        cache.Verify(value => value.InvalidatePermissionCatalogs(), Times.Once);

        await runner.ApplyPendingSeedsAsync();
        Assert.Equal(1, first.ApplyCount);
        Assert.Equal(1, second.ApplyCount);
        cache.Verify(value => value.InvalidatePermissionCatalogs(), Times.Once);
    }

    [Fact]
    public async Task FailedSeed_DoesNotRecordItOrContinueToNextSeed()
    {
        await using var context = CreateContext();
        var failing = new FakeSeed("01_Failing", fail: true);
        var later = new FakeSeed("02_Later");
        var runner = CreateRunner(context, failing, later);

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ApplyPendingSeedsAsync());

        Assert.Equal(1, failing.ApplyCount);
        Assert.Equal(0, later.ApplyCount);
        Assert.Empty(await context.SeedHistory.ToListAsync());
    }

    private static SeedRunner CreateRunner(ApplicationDbContext context, params IDataSeed[] seeds) =>
        CreateRunner(context, Mock.Of<IAppCache>(), seeds);

    private static SeedRunner CreateRunner(
        ApplicationDbContext context, IAppCache cache, params IDataSeed[] seeds) =>
        new(context, seeds, cache, NullLogger<SeedRunner>.Instance);

    private static ApplicationDbContext CreateContext()
    {
        var tenant = Mock.Of<ICurrentTenantService>();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options, tenant);
    }

    private sealed class FakeSeed(string seedId, bool fail = false) : IDataSeed
    {
        public string SeedId => seedId;
        public string Description => $"Seed {seedId}";
        public int ApplyCount { get; private set; }

        public Task ApplyAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ApplyCount++;
            return fail
                ? Task.FromException(new InvalidOperationException("Seed failed."))
                : Task.CompletedTask;
        }
    }
}
