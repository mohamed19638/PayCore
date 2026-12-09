namespace PayCore.Domain.Modules.Payments.Execution;

public sealed class PaymentAttempt
{
    private PaymentAttempt()
    {
        ExternalReference = string.Empty;
    }

    private PaymentAttempt(Guid id, Guid paymentId, Guid merchantId, DateTimeOffset createdAtUtc)
    {
        Id = id;
        PaymentId = paymentId;
        MerchantId = merchantId;
        ExternalReference = $"pay-{paymentId:N}";
        Status = PaymentAttemptStatus.Pending;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
    }

    public Guid Id { get; private set; }

    public Guid PaymentId { get; private set; }

    public Guid MerchantId { get; private set; }

    public string ExternalReference { get; private set; }

    public PaymentAttemptStatus Status { get; private set; }

    public int RetryCount { get; private set; }

    public Guid? LeaseToken { get; private set; }

    public DateTimeOffset? LeaseExpiresAtUtc { get; private set; }

    public string? FailureReason { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    private void EnsureCurrentLease(Guid leaseToken)
    {
        if (leaseToken == Guid.Empty || Status != PaymentAttemptStatus.Processing || LeaseToken != leaseToken)
        {
            throw new InvalidOperationException("The lease token is invalid or no longer active.");
        }
    }

    private void ClearLease()
    {
        LeaseToken = null;
        LeaseExpiresAtUtc = null;
    }

    public static PaymentAttempt Create(Guid paymentId, Guid merchantId, DateTimeOffset now)
    {
        if (paymentId == Guid.Empty)
        {
            throw new ArgumentException("Payment ID cannot be empty.", nameof(paymentId));
        }

        if (merchantId == Guid.Empty)
        {
            throw new ArgumentException("Merchant ID cannot be empty.", nameof(merchantId));
        }

        DateTimeOffset createdAtUtc = now.ToUniversalTime();
        return new PaymentAttempt(Guid.CreateVersion7(createdAtUtc), paymentId, merchantId, createdAtUtc);
    }

    public bool Claim(Guid leaseToken, DateTimeOffset leaseExpiresAtUtc, DateTimeOffset now)
    {
        if (leaseToken == Guid.Empty)
        {
            throw new ArgumentException("Lease token cannot be empty.", nameof(leaseToken));
        }

        DateTimeOffset normalizedNow = now.ToUniversalTime();
        DateTimeOffset normalizedExpiry = leaseExpiresAtUtc.ToUniversalTime();
        if (normalizedExpiry <= normalizedNow)
        {
            throw new ArgumentException("Lease expiry must be later than the claim time.", nameof(leaseExpiresAtUtc));
        }

        bool recoveringPreviousExecution = Status is PaymentAttemptStatus.Processing or PaymentAttemptStatus.NeedsCheck;
        if (Status == PaymentAttemptStatus.Processing && LeaseExpiresAtUtc > normalizedNow)
        {
            throw new InvalidOperationException("Payment attempt already has an active lease.");
        }

        if (Status is not (PaymentAttemptStatus.Pending or PaymentAttemptStatus.NeedsCheck or PaymentAttemptStatus.Processing))
        {
            throw new InvalidOperationException($"Cannot claim a {Status} payment attempt.");
        }

        Status = PaymentAttemptStatus.Processing;
        RetryCount = checked(RetryCount + 1);
        LeaseToken = leaseToken;
        LeaseExpiresAtUtc = normalizedExpiry;
        FailureReason = null;
        return recoveringPreviousExecution;
    }

    public void MarkNeedsCheck(Guid leaseToken, string failureReason)
    {
        EnsureCurrentLease(leaseToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(failureReason);
        Status = PaymentAttemptStatus.NeedsCheck;
        FailureReason = failureReason.Trim();
        ClearLease();
    }

    public void MarkSucceeded(Guid leaseToken)
    {
        EnsureCurrentLease(leaseToken);
        Status = PaymentAttemptStatus.Succeeded;
        FailureReason = null;
        ClearLease();
    }

    public void MarkFailed(Guid leaseToken, string failureReason)
    {
        EnsureCurrentLease(leaseToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(failureReason);
        Status = PaymentAttemptStatus.Failed;
        FailureReason = failureReason.Trim();
        ClearLease();
    }

}
