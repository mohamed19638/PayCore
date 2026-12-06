using PayCore.Application.Interfaces.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.UnitTests;

public sealed class FakeMerchantRepository : IMerchantRepository
{
    public Merchant? AddedMerchant { get; private set; }

    public CancellationToken ReceivedCancellationToken { get; private set; }

    public Task AddAsync(Merchant merchant, CancellationToken cancellationToken)
    {
        AddedMerchant = merchant;
        ReceivedCancellationToken = cancellationToken;
        return Task.CompletedTask;
    }

    public Task<Merchant?> FindByIdAsync(Guid merchantId, CancellationToken cancellationToken)
    {
        Merchant? merchant = AddedMerchant?.Id == merchantId ? AddedMerchant : null;
        return Task.FromResult(merchant);
    }

    public Task<Merchant?> FindByIdForUpdateAsync(Guid merchantId, CancellationToken cancellationToken)
    {
        return FindByIdAsync(merchantId, cancellationToken);
    }

    public Task<Merchant?> FindByKeyIdAsync(string keyId, CancellationToken cancellationToken)
    {
        Merchant? merchant = AddedMerchant?.ApiKeys.Any(apiKey => apiKey.KeyId == keyId) == true
            ? AddedMerchant
            : null;
        return Task.FromResult(merchant);
    }

    public Task UpdateAsync(Merchant merchant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(merchant);
        return Task.CompletedTask;
    }
}
