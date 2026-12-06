namespace PayCore.Domain.Modules.Payments.Acceptance;

public enum IdempotencyOperationScope
{
    CreatePayment,
    CreateRefund
}
