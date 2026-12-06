using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.Application.Modules.Payments.Acceptance;

public sealed record CreatePaymentResult(CreatePaymentOutcome Outcome, Payment? Payment);
