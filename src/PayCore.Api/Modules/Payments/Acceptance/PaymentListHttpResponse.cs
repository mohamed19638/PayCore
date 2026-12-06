namespace PayCore.Api.Modules.Payments.Acceptance;

public sealed record PaymentListHttpResponse(
    IReadOnlyList<PaymentHttpResponse> Items,
    string? NextCursor,
    bool HasMore);
