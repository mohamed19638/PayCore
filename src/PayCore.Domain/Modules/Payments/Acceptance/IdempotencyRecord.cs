namespace PayCore.Domain.Modules.Payments.Acceptance;

public sealed class IdempotencyRecord
{
    private IdempotencyRecord(
        Guid id,
        Guid merchantId,
        IdempotencyOperationScope operationScope,
        byte[] keyHash,
        byte[] requestHash,
        Guid resourceId,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        MerchantId = merchantId;
        OperationScope = operationScope;
        KeyHash = [.. keyHash];
        RequestHash = [.. requestHash];
        ResourceId = resourceId;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
    }

    public Guid Id { get; private set; }

    public Guid MerchantId { get; private set; }

    public IdempotencyOperationScope OperationScope { get; private set; }

    public byte[] KeyHash { get; private set; }

    public byte[] RequestHash { get; private set; }

    public Guid ResourceId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static IdempotencyRecord Create(
        Guid merchantId,
        IdempotencyOperationScope operationScope,
        byte[] keyHash,
        byte[] requestHash,
        Guid resourceId,
        DateTimeOffset createdAtUtc)
    {
        if (merchantId == Guid.Empty)
        {
            throw new ArgumentException("Merchant ID cannot be empty.", nameof(merchantId));
        }

        if (resourceId == Guid.Empty)
        {
            throw new ArgumentException("Resource ID cannot be empty.", nameof(resourceId));
        }

        ValidateHash(keyHash, nameof(keyHash));
        ValidateHash(requestHash, nameof(requestHash));

        return new IdempotencyRecord(
            Guid.CreateVersion7(createdAtUtc.ToUniversalTime()),
            merchantId,
            operationScope,
            keyHash,
            requestHash,
            resourceId,
            createdAtUtc);
    }

    private static void ValidateHash(byte[]? hash, string parameterName)
    {
        if (hash is not { Length: 32 })
        {
            throw new ArgumentException("Hash must be a SHA-256 digest.", parameterName);
        }
    }
}
