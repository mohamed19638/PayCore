namespace PayCore.Domain.Modules.MerchantAccess;

public sealed class ApiKey
{
    private ApiKey()
    {
        KeyId = string.Empty;
        SecretHash = [];
    }

    private ApiKey(
        Guid id,
        Guid merchantId,
        string keyId,
        byte[] secretHash,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expiresAtUtc)
    {
        Id = id;
        MerchantId = merchantId;
        KeyId = keyId;
        SecretHash = [.. secretHash];
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
        ExpiresAtUtc = expiresAtUtc?.ToUniversalTime();
    }

    public Guid Id { get; private set; }

    public Guid MerchantId { get; private set; }

    public string KeyId { get; private set; }

    public byte[] SecretHash { get; private set; }

    public bool IsRevoked { get; private set; }

    public DateTimeOffset? ExpiresAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public static ApiKey Create(
        Guid merchantId,
        string keyId,
        byte[] secretHash,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expiresAtUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        ArgumentNullException.ThrowIfNull(secretHash);

        return merchantId == Guid.Empty
            ? throw new ArgumentException("Merchant ID cannot be empty.", nameof(merchantId))
            : secretHash.Length != 32
            ? throw new ArgumentException("Secret hash must be a SHA-256 digest.", nameof(secretHash))
            : expiresAtUtc is not null && expiresAtUtc <= createdAtUtc
            ? throw new ArgumentException("Expiry must be later than creation time.", nameof(expiresAtUtc))
            : new ApiKey(Guid.CreateVersion7(), merchantId, keyId, secretHash, createdAtUtc, expiresAtUtc);
    }

    public bool IsUsableAt(DateTimeOffset now)
    {
        return !IsRevoked && (ExpiresAtUtc is null || now < ExpiresAtUtc);
    }

    internal void Revoke(DateTimeOffset now)
    {
        IsRevoked = true;
        RevokedAtUtc = now.ToUniversalTime();
    }

}
