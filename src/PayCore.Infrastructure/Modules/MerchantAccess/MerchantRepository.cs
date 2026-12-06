using Microsoft.EntityFrameworkCore;
using PayCore.Application.Interfaces.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Infrastructure.Data;

namespace PayCore.Infrastructure.Modules.MerchantAccess;

public sealed class MerchantRepository(AppDbContext dbContext) : IMerchantRepository
{
    public async Task AddAsync(Merchant merchant, CancellationToken cancellationToken)
    {
        _ = dbContext.Merchants.Add(merchant);
        _ = await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<Merchant?> FindByIdAsync(Guid merchantId, CancellationToken cancellationToken)
    {
        return dbContext.Merchants
            .AsNoTracking()
            .Include(merchant => merchant.ApiKeys)
            .SingleOrDefaultAsync(merchant => merchant.Id == merchantId, cancellationToken);
    }

    public Task<Merchant?> FindByIdForUpdateAsync(Guid merchantId, CancellationToken cancellationToken)
    {
        return dbContext.Merchants
            .Include(merchant => merchant.ApiKeys)
            .SingleOrDefaultAsync(merchant => merchant.Id == merchantId, cancellationToken);
    }

    public Task<Merchant?> FindByKeyIdAsync(string keyId, CancellationToken cancellationToken)
    {
        return dbContext.Merchants
            .AsNoTracking()
            .Include(merchant => merchant.ApiKeys)
            .SingleOrDefaultAsync(merchant => merchant.ApiKeys.Any(apiKey => apiKey.KeyId == keyId), cancellationToken);
    }

    public async Task UpdateAsync(Merchant merchant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(merchant);
        _ = dbContext.Merchants.Update(merchant);
        _ = await dbContext.SaveChangesAsync(cancellationToken);
    }
}
