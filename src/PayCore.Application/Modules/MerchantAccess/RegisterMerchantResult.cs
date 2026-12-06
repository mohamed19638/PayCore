namespace PayCore.Application.Modules.MerchantAccess;

public sealed record RegisterMerchantResult(
    Guid MerchantId,
    string RawApiKey);
