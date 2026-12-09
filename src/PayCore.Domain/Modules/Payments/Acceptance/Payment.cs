namespace PayCore.Domain.Modules.Payments.Acceptance;

public sealed class Payment
{
    private Payment()
    {
        PaymentToken = string.Empty;
    }

    private Payment(
        Guid id,
        Guid merchantId,
        Money amount,
        string paymentToken,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        MerchantId = merchantId;
        Amount = amount;
        PaymentToken = paymentToken;
        Status = PaymentStatus.Pending;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid MerchantId { get; private set; }

    public Money Amount { get; private set; }

    public string PaymentToken { get; private set; }

    public PaymentStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static Payment Create(
        Guid merchantId,
        Money amount,
        string paymentToken,
        DateTimeOffset now)
    {
        if (merchantId == Guid.Empty)
        {
            throw new ArgumentException("Merchant ID cannot be empty.", nameof(merchantId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(paymentToken);
        if (!SandboxPaymentTokens.IsAllowedSandboxToken(paymentToken))
        {
            throw new ArgumentException("Payment token must be an allowed sandbox token.", nameof(paymentToken));
        }

        DateTimeOffset normalizedNow = now.ToUniversalTime();
        return new Payment(
            Guid.CreateVersion7(normalizedNow),
            merchantId,
            amount,
            paymentToken,
            normalizedNow);
    }

    private void EnsureStatus(PaymentStatus expectedStatus, string operation)
    {
        if (Status != expectedStatus)
        {
            throw new InvalidOperationException(
                $"Cannot execute {operation} when payment status is {Status}.");
        }
    }

    private void MoveTo(PaymentStatus status, DateTimeOffset now)
    {
        Status = status;
        UpdatedAtUtc = now.ToUniversalTime();
    }

    public void StartProcessing(DateTimeOffset now)
    {
        EnsureStatus(PaymentStatus.Pending, nameof(StartProcessing));
        MoveTo(PaymentStatus.Processing, now);
    }

    public void MarkSucceeded(DateTimeOffset now)
    {
        EnsureStatus(PaymentStatus.Processing, nameof(MarkSucceeded));
        MoveTo(PaymentStatus.Succeeded, now);
    }

    public void MarkFailed(DateTimeOffset now)
    {
        EnsureStatus(PaymentStatus.Processing, nameof(MarkFailed));
        MoveTo(PaymentStatus.Failed, now);
    }

}
