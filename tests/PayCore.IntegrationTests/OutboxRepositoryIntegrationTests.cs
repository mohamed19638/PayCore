using Microsoft.EntityFrameworkCore;
using PayCore.Application.Modules.Payments.Outbox;
using PayCore.Domain.Modules.Payments.Outbox;
using PayCore.Infrastructure.Data;
using PayCore.Infrastructure.Modules.Payments.Outbox;

namespace PayCore.IntegrationTests;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class OutboxRepositoryIntegrationTests(PostgreSqlFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ConcurrentWorkersClaimDisjointMessages()
    {
        await fixture.ResetDatabaseAsync();
        await using AppDbContext setupContext = CreateContext();
        await setupContext.Database.MigrateAsync();
        setupContext.OutboxMessages.AddRange(
            CreateMessage("first", Now),
            CreateMessage("second", Now.AddSeconds(1)));
        _ = await setupContext.SaveChangesAsync();

        await using AppDbContext firstContext = CreateContext();
        await using AppDbContext secondContext = CreateContext();
        SqlOutboxRepository firstRepository = new(firstContext);
        SqlOutboxRepository secondRepository = new(secondContext);

        Task<IReadOnlyList<OutboxBatchItem>> firstClaim = firstRepository.ClaimBatchAsync(
            1,
            Now,
            TimeSpan.FromMinutes(1),
            CancellationToken.None);
        Task<IReadOnlyList<OutboxBatchItem>> secondClaim = secondRepository.ClaimBatchAsync(
            1,
            Now,
            TimeSpan.FromMinutes(1),
            CancellationToken.None);
        IReadOnlyList<OutboxBatchItem>[] claims = await Task.WhenAll(firstClaim, secondClaim);
        OutboxBatchItem[] claimedItems = [.. claims.SelectMany(claim => claim)];

        Assert.Equal(2, claimedItems.Length);
        Assert.Equal(2, claimedItems.Select(item => item.Id).Distinct().Count());
        Assert.All(claims, claim => Assert.Single(claim));
        Assert.All(claimedItems, item => Assert.NotEqual(Guid.Empty, item.LockToken));
    }

    [Fact]
    public async Task ExpiredLeaseCanBeReclaimedAndStaleTokenCannotMarkPublished()
    {
        await fixture.ResetDatabaseAsync();
        await using AppDbContext setupContext = CreateContext();
        await setupContext.Database.MigrateAsync();
        _ = setupContext.OutboxMessages.Add(CreateMessage("recover", Now));
        _ = await setupContext.SaveChangesAsync();

        await using AppDbContext firstContext = CreateContext();
        SqlOutboxRepository firstRepository = new(firstContext);
        OutboxBatchItem originalClaim = Assert.Single(await firstRepository.ClaimBatchAsync(
            1,
            Now,
            TimeSpan.FromMinutes(1),
            CancellationToken.None));

        await using AppDbContext secondContext = CreateContext();
        SqlOutboxRepository secondRepository = new(secondContext);
        OutboxBatchItem recoveredClaim = Assert.Single(await secondRepository.ClaimBatchAsync(
            1,
            Now.AddMinutes(2),
            TimeSpan.FromMinutes(1),
            CancellationToken.None));

        Assert.Equal(originalClaim.Id, recoveredClaim.Id);
        Assert.NotEqual(originalClaim.LockToken, recoveredClaim.LockToken);
        Assert.False(await secondRepository.MarkPublishedAsync(
            originalClaim.Id,
            originalClaim.LockToken,
            Now.AddMinutes(2),
            CancellationToken.None));
        Assert.True(await secondRepository.MarkPublishedAsync(
            recoveredClaim.Id,
            recoveredClaim.LockToken,
            Now.AddMinutes(2),
            CancellationToken.None));
    }

    [Fact]
    public async Task RecordFailureReleasesLeaseAndAllowsRetry()
    {
        await fixture.ResetDatabaseAsync();
        await using AppDbContext setupContext = CreateContext();
        await setupContext.Database.MigrateAsync();
        _ = setupContext.OutboxMessages.Add(CreateMessage("retry", Now));
        _ = await setupContext.SaveChangesAsync();

        await using AppDbContext workerContext = CreateContext();
        SqlOutboxRepository repository = new(workerContext);
        OutboxBatchItem claim = Assert.Single(await repository.ClaimBatchAsync(
            1,
            Now,
            TimeSpan.FromMinutes(1),
            CancellationToken.None));

        Assert.True(await repository.RecordFailureAsync(
            claim.Id,
            claim.LockToken,
            "Temporary broker outage.",
            CancellationToken.None));

        workerContext.ChangeTracker.Clear();
        OutboxMessage persistedMessage = await workerContext.OutboxMessages.SingleAsync();
        Assert.Null(persistedMessage.LockToken);
        Assert.Null(persistedMessage.LockedUntilUtc);
        Assert.Equal(1, persistedMessage.AttemptCount);
        Assert.Equal("Temporary broker outage.", persistedMessage.LastError);

        OutboxBatchItem retryClaim = Assert.Single(await repository.ClaimBatchAsync(
            1,
            Now.AddSeconds(1),
            TimeSpan.FromMinutes(1),
            CancellationToken.None));

        Assert.Equal(claim.Id, retryClaim.Id);
        Assert.NotEqual(claim.LockToken, retryClaim.LockToken);
    }

    private AppDbContext CreateContext()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }

    private static OutboxMessage CreateMessage(string payload, DateTimeOffset createdAtUtc)
    {
        return OutboxMessage.Create(
            "ExecutePayment",
            "payments.execute",
            $"{{\"payload\":\"{payload}\"}}",
            createdAtUtc);
    }
}
