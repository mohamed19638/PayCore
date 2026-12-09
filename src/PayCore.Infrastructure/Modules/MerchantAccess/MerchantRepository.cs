using Microsoft.EntityFrameworkCore;
using PayCore.Application.Modules.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Infrastructure.Data;

namespace PayCore.Infrastructure.Modules.MerchantAccess;

public sealed class MerchantRepository : IMerchantRepository
{
    private readonly AppDbContext _dbContext;

    public MerchantRepository(AppDbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        _dbContext = dbContext;
    }

    public async Task AddAsync(Merchant merchant, CancellationToken cancellationToken)
    {
        _ = _dbContext.Merchants.Add(merchant);
        _ = await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<Merchant?> FindByIdAsync(Guid merchantId, CancellationToken cancellationToken)
    {
        return _dbContext.Merchants
            .AsNoTracking()
            .Include(merchant => merchant.ApiKeys)
            .SingleOrDefaultAsync(merchant => merchant.Id == merchantId, cancellationToken);
    }

    public Task<Merchant?> FindByIdForUpdateAsync(Guid merchantId, CancellationToken cancellationToken)
    {
        return _dbContext.Merchants
            .Include(merchant => merchant.ApiKeys)
            .SingleOrDefaultAsync(merchant => merchant.Id == merchantId, cancellationToken);
    }

    public Task<Merchant?> FindByKeyIdAsync(string keyId, CancellationToken cancellationToken)
    {
        return _dbContext.Merchants
            .AsNoTracking()
            .Include(merchant => merchant.ApiKeys.Where(apiKey => apiKey.KeyId == keyId))
            .SingleOrDefaultAsync(merchant => merchant.ApiKeys.Any(apiKey => apiKey.KeyId == keyId), cancellationToken);
    }

    public async Task UpdateAsync(Merchant merchant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(merchant);
        _ = _dbContext.Merchants.Update(merchant);
        _ = await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
