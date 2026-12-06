using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.Application.Interfaces.MerchantAccess;

public interface IMerchantRepository
{
    Task AddAsync(Merchant merchant, CancellationToken cancellationToken);

    Task<Merchant?> FindByIdAsync(Guid merchantId, CancellationToken cancellationToken);

    Task<Merchant?> FindByIdForUpdateAsync(Guid merchantId, CancellationToken cancellationToken);

    Task<Merchant?> FindByKeyIdAsync(string keyId, CancellationToken cancellationToken);

    Task UpdateAsync(Merchant merchant, CancellationToken cancellationToken);
}
