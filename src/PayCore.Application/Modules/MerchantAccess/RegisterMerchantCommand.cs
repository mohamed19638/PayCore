namespace PayCore.Application.Modules.MerchantAccess;

public sealed record RegisterMerchantCommand(
    string Name,
    DateTimeOffset? ExpiresAtUtc = null);
