namespace PayCore.Domain.Modules.Payments.Outbox;

public sealed record PaymentExecutionRequested( // an event that is published when a payment execution is requested
    Guid PaymentId,
    Guid MerchantId,
    Guid AttemptId,
    string ExternalReference, // like a transaction ID or order number
    long AmountMinor,
    string Currency,
    string PaymentToken);
