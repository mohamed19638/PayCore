using PayCore.Application.Modules.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.UnitTests;

public sealed class RegisterMerchantServiceTests
{
    [Fact]
    public async Task ExecuteAsyncCreatesMerchantAndSavesItsInitialApiKey()
    {
        FakeMerchantRepository repository = new();
        RegisterMerchantService service = new(repository, TimeProvider.System);
        CancellationToken cancellationToken = new(canceled: false);
        DateTimeOffset startedAtUtc = TimeProvider.System.GetUtcNow();
        DateTimeOffset expiresAtUtc = startedAtUtc.AddHours(1);

        RegisterMerchantResult result = await service.ExecuteAsync(
            new RegisterMerchantCommand(" Example Shop ", expiresAtUtc),
            cancellationToken);

        DateTimeOffset completedAtUtc = TimeProvider.System.GetUtcNow();
        Merchant savedMerchant = Assert.IsType<Merchant>(repository.AddedMerchant);
        Assert.Equal(result.MerchantId, savedMerchant.Id);
        Assert.Equal("Example Shop", savedMerchant.Name);
        Assert.InRange(savedMerchant.CreatedAtUtc, startedAtUtc, completedAtUtc);
        ApiKey savedApiKey = Assert.Single(savedMerchant.ApiKeys);
        Assert.Equal(expiresAtUtc, savedApiKey.ExpiresAtUtc);
        Assert.Equal(cancellationToken, repository.ReceivedCancellationToken);
        Assert.True(ApiKeyHasher.TryParse(result.RawApiKey, out string keyId, out _));
        Assert.Equal(keyId, savedApiKey.KeyId);
    }
}
