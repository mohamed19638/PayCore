using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.Application.Modules.Payments.Acceptance;

public sealed record PaymentPage(IReadOnlyList<Payment> Items, string? NextCursor, bool HasMore);
