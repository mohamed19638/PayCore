namespace PayCore.Application.Modules.Payments.Acceptance;

public enum CreatePaymentOutcome
{
    Created,
    Replayed,
    Conflict
}
