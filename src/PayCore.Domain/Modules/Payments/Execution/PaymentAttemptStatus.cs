namespace PayCore.Domain.Modules.Payments.Execution;

public enum PaymentAttemptStatus
{
    Pending,
    Processing,
    NeedsCheck,
    Succeeded,
    Failed
}
