using System.ComponentModel.DataAnnotations;

namespace PayCore.Api.Modules.Payments.Acceptance;

public sealed record CreatePaymentHttpRequest
{
    [Range(typeof(long), "1", "10000000000")]
    public long AmountMinor { get; init; }

    [Required]
    [RegularExpression("^(?i:EGP|USD)$")]
    public string Currency { get; init; } = string.Empty;

    [Required]
    public string PaymentToken { get; init; } = string.Empty;
}
