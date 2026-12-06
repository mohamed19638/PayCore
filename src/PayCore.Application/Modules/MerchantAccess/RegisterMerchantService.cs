using PayCore.Application.Interfaces.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.Application.Modules.MerchantAccess;

public sealed class RegisterMerchantService
{
    private readonly IMerchantRepository _merchantRepository;
    private readonly TimeProvider _timeProvider;

    public RegisterMerchantService(IMerchantRepository merchantRepository, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(merchantRepository);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _merchantRepository = merchantRepository;
        _timeProvider = timeProvider;
    }

    public async Task<RegisterMerchantResult> ExecuteAsync(
        RegisterMerchantCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        (Merchant merchant, string rawApiKey) = Merchant.Register(
            command.Name,
            _timeProvider.GetUtcNow(),
            command.ExpiresAtUtc);

        await _merchantRepository.AddAsync(merchant, cancellationToken);

        return new RegisterMerchantResult(merchant.Id, rawApiKey);
    }
}
