using PayCore.Application.Interfaces.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.Application.Modules.MerchantAccess;

public sealed class AuthenticateApiKeyService
{
    private static readonly byte[] DummySecretHash = new byte[32];

    private readonly IMerchantRepository _merchantRepository;
    private readonly TimeProvider _timeProvider;

    public AuthenticateApiKeyService(IMerchantRepository merchantRepository, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(merchantRepository);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _merchantRepository = merchantRepository;
        _timeProvider = timeProvider;
    }

    public async Task<Guid?> AuthenticateAsync(string? apiKey, CancellationToken cancellationToken)
    {
        if (apiKey is null || !ApiKey.TryParse(apiKey, out string keyId, out _))
        {
            return null;
        }

        string presentedSecret = apiKey[(apiKey.LastIndexOf('_') + 1)..];
        Merchant? merchant = await _merchantRepository.FindByKeyIdAsync(keyId, cancellationToken);

        if (merchant is null)
        {
            _ = ApiKey.VerifySecret(DummySecretHash, presentedSecret);
            return null;
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        bool secretWasChecked = merchant.IsActive
            && merchant.ApiKeys.Any(apiKey => apiKey.KeyId == keyId && apiKey.IsUsableAt(now));
        bool isAuthenticated = merchant.Authenticate(keyId, presentedSecret, now);

        if (!isAuthenticated && !secretWasChecked)
        {
            _ = ApiKey.VerifySecret(DummySecretHash, presentedSecret);
        }

        return isAuthenticated ? merchant.Id : null;
    }
}
