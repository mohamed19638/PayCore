namespace PayCore.Domain.Modules.Payments.Outbox;

public sealed record PaymentExecutionRequested(
    Guid PaymentId,
    Guid MerchantId,
    Guid AttemptId,
    string ExternalReference,
    long AmountMinor,
    string Currency,
    string PaymentToken);
