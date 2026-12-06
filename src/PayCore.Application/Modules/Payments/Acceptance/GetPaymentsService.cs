using System.Text.Json;
using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.Application.Modules.Payments.Acceptance;

public sealed class GetPaymentsService
{
    private const int MaximumPageSize = 100;
    private readonly IPaymentAcceptanceRepository _repository;

    public GetPaymentsService(IPaymentAcceptanceRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        _repository = repository;
    }

    public Task<Payment?> GetByIdAsync(
        Guid merchantId,
        Guid paymentId,
        CancellationToken cancellationToken)
    {
        ValidateMerchantId(merchantId);
        return _repository.FindPaymentAsync(merchantId, ValidatePaymentId(paymentId), cancellationToken);
    }

    public async Task<PaymentPage> ListAsync(
        Guid merchantId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        ValidateMerchantId(merchantId);
        if (limit is < 1 or > MaximumPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be between 1 and 100.");
        }

        DateTimeOffset? beforeCreatedAtUtc = null;
        Guid? beforeId = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            (DateTimeOffset createdAtUtc, Guid id) = DecodeCursor(cursor);
            beforeCreatedAtUtc = createdAtUtc;
            beforeId = id;
        }

        IReadOnlyList<Payment> results = await _repository.ListPaymentsCursorAsync(
            merchantId,
            beforeCreatedAtUtc,
            beforeId,
            limit + 1,
            cancellationToken);
        bool hasMore = results.Count > limit;
        Payment[] items = [.. results.Take(limit)];
        string? nextCursor = hasMore && items.Length > 0
            ? EncodeCursor(items[^1].CreatedAtUtc, items[^1].Id)
            : null;

        return new PaymentPage(items, nextCursor, hasMore);
    }

    private static string EncodeCursor(DateTimeOffset createdAtUtc, Guid id)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new CursorPayload(createdAtUtc, id));
        return Convert.ToBase64String(payload)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static (DateTimeOffset CreatedAtUtc, Guid Id) DecodeCursor(string cursor)
    {
        try
        {
            string base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 += (base64.Length % 4) switch
            {
                0 => string.Empty,
                2 => "==",
                3 => "=",
                _ => throw new FormatException("Invalid cursor encoding.")
            };

            CursorPayload? payload = JsonSerializer.Deserialize<CursorPayload>(Convert.FromBase64String(base64));
            return payload is { Id: var id } && id != Guid.Empty
                ? (payload.CreatedAtUtc.ToUniversalTime(), id)
                : throw new ArgumentException("Cursor is invalid.", nameof(cursor));
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            throw new ArgumentException("Cursor is invalid.", nameof(cursor), exception);
        }
    }

    private static void ValidateMerchantId(Guid merchantId)
    {
        _ = merchantId != Guid.Empty
            ? merchantId
            : throw new ArgumentException("Merchant ID cannot be empty.", nameof(merchantId));
    }

    private static Guid ValidatePaymentId(Guid paymentId)
    {
        return paymentId != Guid.Empty
            ? paymentId
            : throw new ArgumentException("Payment ID cannot be empty.", nameof(paymentId));
    }

    private sealed record CursorPayload(DateTimeOffset CreatedAtUtc, Guid Id);
}
