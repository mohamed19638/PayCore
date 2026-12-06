using PayCore.Application.Interfaces.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.Application.Modules.MerchantAccess;

public sealed class RevokeApiKeyService
{
    private readonly IMerchantRepository _merchantRepository;
    private readonly TimeProvider _timeProvider;

    public RevokeApiKeyService(IMerchantRepository merchantRepository, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(merchantRepository);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _merchantRepository = merchantRepository;
        _timeProvider = timeProvider;
    }

    public async Task<bool> ExecuteAsync(Guid merchantId, string keyId, CancellationToken cancellationToken)
    {
        if (merchantId == Guid.Empty || string.IsNullOrWhiteSpace(keyId))
        {
            return false;
        }

        Merchant? merchant = await _merchantRepository.FindByIdForUpdateAsync(merchantId, cancellationToken);
        if (merchant is null)
        {
            return false;
        }

        ApiKey? apiKey = merchant.ApiKeys.SingleOrDefault(candidate => candidate.KeyId == keyId);
        if (apiKey is null)
        {
            return false;
        }

        merchant.RevokeApiKey(apiKey.Id, _timeProvider.GetUtcNow());
        await _merchantRepository.UpdateAsync(merchant, cancellationToken);
        return true;
    }
}
