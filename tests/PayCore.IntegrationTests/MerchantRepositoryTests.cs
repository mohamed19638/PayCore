using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Infrastructure.Data;
using PayCore.Infrastructure.Modules.MerchantAccess;

namespace PayCore.IntegrationTests;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class MerchantRepositoryTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task AddAsyncPersistsMerchantWithItsApiKey()
    {
        await using AppDbContext dbContext = await CreateDatabaseAsync();
        MerchantRepository repository = new(dbContext);
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Example Shop", now);

        await repository.AddAsync(merchant, CancellationToken.None);

        Merchant? savedMerchant = await repository.FindByIdAsync(merchant.Id, CancellationToken.None);
        Assert.NotNull(savedMerchant);
        _ = Assert.Single(savedMerchant.ApiKeys);
        Assert.Equal(2, dbContext.ChangeTracker.Entries().Count());
        Assert.All(dbContext.ChangeTracker.Entries(), entry => Assert.Equal(EntityState.Unchanged, entry.State));
    }

    [Fact]
    public async Task DatabaseRejectsDuplicateKeyId()
    {
        await using AppDbContext dbContext = await CreateDatabaseAsync();
        MerchantRepository repository = new(dbContext);
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant firstMerchant, _) = Merchant.Register("First Shop", now);
        (Merchant secondMerchant, _) = Merchant.Register("Second Shop", now);
        await repository.AddAsync(firstMerchant, CancellationToken.None);
        await repository.AddAsync(secondMerchant, CancellationToken.None);
        string firstKeyId = Assert.Single(firstMerchant.ApiKeys).KeyId;
        string secondKeyId = Assert.Single(secondMerchant.ApiKeys).KeyId;

        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(async () =>
            await dbContext.Database.ExecuteSqlAsync(
                $"UPDATE api_keys SET \"KeyId\" = {firstKeyId} WHERE \"KeyId\" = {secondKeyId}"));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.NotNull(await repository.FindByIdAsync(secondMerchant.Id, CancellationToken.None));
    }

    [Fact]
    public async Task FindByKeyIdLoadsOnlyTheMatchingApiKey()
    {
        await using AppDbContext dbContext = await CreateDatabaseAsync();
        MerchantRepository repository = new(dbContext);
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Example Shop", now);
        await repository.AddAsync(merchant, CancellationToken.None);

        ApiKey targetApiKey = ApiKey.Create(
            merchant.Id,
            "target-key-id",
            ApiKeyHasher.HashSecret("target-secret"),
            now);
        ApiKey unrelatedApiKey = ApiKey.Create(
            merchant.Id,
            "unrelated-key-id",
            ApiKeyHasher.HashSecret("unrelated-secret"),
            now);
        dbContext.ApiKeys.AddRange(targetApiKey, unrelatedApiKey);
        _ = await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        Merchant? foundMerchant = await repository.FindByKeyIdAsync("target-key-id", CancellationToken.None);

        Assert.NotNull(foundMerchant);
        ApiKey matchedKey = Assert.Single(foundMerchant.ApiKeys);
        Assert.Equal("target-key-id", matchedKey.KeyId);
        Assert.Empty(dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task UpdateAsyncPersistsApiKeyRevocation()
    {
        await using AppDbContext dbContext = await CreateDatabaseAsync();
        MerchantRepository repository = new(dbContext);
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Example Shop", now);
        await repository.AddAsync(merchant, CancellationToken.None);
        string keyId = Assert.Single(merchant.ApiKeys).KeyId;

        Merchant loadedMerchant = Assert.IsType<Merchant>(
            await repository.FindByIdForUpdateAsync(merchant.Id, CancellationToken.None));
        loadedMerchant.RevokeApiKey(Assert.Single(loadedMerchant.ApiKeys).Id, now.AddMinutes(1));
        await repository.UpdateAsync(loadedMerchant, CancellationToken.None);
        dbContext.ChangeTracker.Clear();

        Merchant persistedMerchant = Assert.IsType<Merchant>(
            await repository.FindByIdAsync(merchant.Id, CancellationToken.None));
        ApiKey persistedApiKey = Assert.Single(persistedMerchant.ApiKeys);
        Assert.Equal(keyId, persistedApiKey.KeyId);
        Assert.True(persistedApiKey.IsRevoked);
        Assert.Equal(
            now.AddMinutes(1).ToUnixTimeMilliseconds(),
            Assert.IsType<DateTimeOffset>(persistedApiKey.RevokedAtUtc).ToUnixTimeMilliseconds());
    }

    private async Task<AppDbContext> CreateDatabaseAsync()
    {
        await fixture.ResetDatabaseAsync();
        AppDbContext dbContext = CreateContext();
        await dbContext.Database.MigrateAsync();
        return dbContext;
    }

    private AppDbContext CreateContext()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }
}
