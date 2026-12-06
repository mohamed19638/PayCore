using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.Api.Modules.Payments.Acceptance;

public sealed record PaymentHttpResponse(
    Guid Id,
    Guid MerchantId,
    long AmountMinor,
    string Currency,
    PaymentStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);
