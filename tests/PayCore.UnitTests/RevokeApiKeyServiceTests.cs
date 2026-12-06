using PayCore.Application.Modules.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.UnitTests;

public sealed class RevokeApiKeyServiceTests
{
    [Fact]
    public async Task ExecuteAsyncRevokesKeyOwnedByMerchant()
    {
        FakeMerchantRepository repository = new();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Example Shop", now);
        await repository.AddAsync(merchant, CancellationToken.None);
        string keyId = Assert.Single(merchant.ApiKeys).KeyId;
        RevokeApiKeyService service = new(repository, TimeProvider.System);

        bool revoked = await service.ExecuteAsync(merchant.Id, keyId, CancellationToken.None);

        Assert.True(revoked);
        Assert.True(Assert.Single(merchant.ApiKeys).IsRevoked);
    }

    [Fact]
    public async Task ExecuteAsyncReturnsFalseForKeyOutsideMerchantAggregate()
    {
        FakeMerchantRepository repository = new();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Example Shop", now);
        await repository.AddAsync(merchant, CancellationToken.None);
        RevokeApiKeyService service = new(repository, TimeProvider.System);

        bool revoked = await service.ExecuteAsync(merchant.Id, "0123456789abcdef", CancellationToken.None);

        Assert.False(revoked);
        Assert.False(Assert.Single(merchant.ApiKeys).IsRevoked);
    }
}
