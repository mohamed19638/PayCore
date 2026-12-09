using System.Security.Cryptography;
using System.Text.Json;

namespace PayCore.Domain.Modules.Payments.Acceptance;

public static class RequestHasher
{
    private const int MinimumIdempotencyKeyLength = 16;
    private const int MaximumIdempotencyKeyLength = 128;

    private sealed record CanonicalPaymentRequest(
        long AmountMinor,
        string Currency,
        string PaymentToken);

    private static string ValidateIdempotencyKey(string? idempotencyKey)
    {
        return idempotencyKey is { Length: >= MinimumIdempotencyKeyLength and <= MaximumIdempotencyKeyLength }
            ? idempotencyKey
            : throw new ArgumentException(
                $"Idempotency-Key must contain {MinimumIdempotencyKeyLength} to {MaximumIdempotencyKeyLength} characters.",
                nameof(idempotencyKey));
    }

    public static byte[] HashIdempotencyKey(string? idempotencyKey)
    {
        string validatedKey = ValidateIdempotencyKey(idempotencyKey);
        return SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(validatedKey));
    }

    public static byte[] HashPaymentRequest(
        long? amountMinor,
        string? currency,
        string? paymentToken)
    {
        if (amountMinor is null)
        {
            throw new ArgumentException("Amount is required.", nameof(amountMinor));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        ArgumentException.ThrowIfNullOrWhiteSpace(paymentToken);

        CanonicalPaymentRequest canonicalRequest = new(
            amountMinor.Value,
            currency.Trim().ToUpperInvariant(),
            paymentToken.Trim());

        byte[] canonicalJson = JsonSerializer.SerializeToUtf8Bytes(canonicalRequest);
        return SHA256.HashData(canonicalJson);
    }

}
