using PayCore.Application.Modules.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.UnitTests;

public sealed class AuthenticateApiKeyServiceTests
{
    [Fact]
    public async Task AuthenticateAsyncReturnsMerchantIdForValidApiKey()
    {
        FakeMerchantRepository repository = new();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, string apiKey) = Merchant.Register("Example Shop", now);
        await repository.AddAsync(merchant, CancellationToken.None);
        AuthenticateApiKeyService service = new(repository, TimeProvider.System);

        Guid? merchantId = await service.AuthenticateAsync(apiKey, CancellationToken.None);

        Assert.Equal(merchant.Id, merchantId);
    }

    [Fact]
    public async Task AuthenticateAsyncRejectsMalformedApiKey()
    {
        AuthenticateApiKeyService service = new(new FakeMerchantRepository(), TimeProvider.System);

        Guid? missingMerchantId = await service.AuthenticateAsync(null, CancellationToken.None);
        Guid? merchantId = await service.AuthenticateAsync("not-an-api-key", CancellationToken.None);

        Assert.Null(missingMerchantId);
        Assert.Null(merchantId);
    }

    [Fact]
    public async Task AuthenticateAsyncRejectsUnknownKeyId()
    {
        FakeMerchantRepository repository = new();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, string apiKey) = Merchant.Register("Example Shop", now);
        await repository.AddAsync(merchant, CancellationToken.None);
        string[] segments = apiKey.Split('_');
        segments[2] = segments[2][0] == '0' ? "1" + segments[2][1..] : "0" + segments[2][1..];
        AuthenticateApiKeyService service = new(repository, TimeProvider.System);

        Guid? merchantId = await service.AuthenticateAsync(string.Join('_', segments), CancellationToken.None);

        Assert.Null(merchantId);
    }

    [Fact]
    public async Task AuthenticateAsyncRejectsWrongSecret()
    {
        FakeMerchantRepository repository = new();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, string apiKey) = Merchant.Register("Example Shop", now);
        await repository.AddAsync(merchant, CancellationToken.None);
        string[] segments = apiKey.Split('_');
        segments[3] = segments[3][0] == '0' ? "1" + segments[3][1..] : "0" + segments[3][1..];
        AuthenticateApiKeyService service = new(repository, TimeProvider.System);

        Guid? merchantId = await service.AuthenticateAsync(string.Join('_', segments), CancellationToken.None);

        Assert.Null(merchantId);
    }

    [Fact]
    public async Task AuthenticateAsyncRejectsInactiveMerchant()
    {
        FakeMerchantRepository repository = new();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, string apiKey) = Merchant.Register("Example Shop", now);
        merchant.Deactivate();
        await repository.AddAsync(merchant, CancellationToken.None);
        AuthenticateApiKeyService service = new(repository, TimeProvider.System);

        Guid? merchantId = await service.AuthenticateAsync(apiKey, CancellationToken.None);

        Assert.Null(merchantId);
    }

    [Fact]
    public async Task AuthenticateAsyncRejectsRevokedApiKey()
    {
        FakeMerchantRepository repository = new();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, string apiKey) = Merchant.Register("Example Shop", now);
        merchant.RevokeApiKey(Assert.Single(merchant.ApiKeys).Id, now);
        await repository.AddAsync(merchant, CancellationToken.None);
        AuthenticateApiKeyService service = new(repository, TimeProvider.System);

        Guid? merchantId = await service.AuthenticateAsync(apiKey, CancellationToken.None);

        Assert.Null(merchantId);
    }

    [Fact]
    public async Task AuthenticateAsyncRejectsExpiredApiKey()
    {
        FakeMerchantRepository repository = new();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, string apiKey) = Merchant.Register(
            "Example Shop",
            now.AddHours(-1),
            now.AddMinutes(-1));
        await repository.AddAsync(merchant, CancellationToken.None);
        AuthenticateApiKeyService service = new(repository, TimeProvider.System);

        Guid? merchantId = await service.AuthenticateAsync(apiKey, CancellationToken.None);

        Assert.Null(merchantId);
    }
}
