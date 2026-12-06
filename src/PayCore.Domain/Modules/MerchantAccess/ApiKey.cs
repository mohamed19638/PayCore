using System.Security.Cryptography;
using System.Text;

namespace PayCore.Domain.Modules.MerchantAccess;

public sealed class ApiKey
{
    private const string SandboxPrefix = "pk_sandbox";
    private const int KeyIdByteLength = 8;
    private const int SecretByteLength = 32;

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

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public static (string RawApiKey, string KeyId, byte[] SecretHash) CreateSandboxKey()
    {
        string keyId = Convert.ToHexString(RandomNumberGenerator.GetBytes(KeyIdByteLength)).ToLowerInvariant();
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretByteLength)).ToLowerInvariant();

        return ($"{SandboxPrefix}_{keyId}_{secret}", keyId, HashSecret(secret));
    }

    public static bool TryParse(string? rawApiKey, out string keyId, out byte[] secretHash)
    {
        keyId = string.Empty;
        secretHash = [];

        if (string.IsNullOrWhiteSpace(rawApiKey))
        {
            return false;
        }

        string[] parts = rawApiKey.Split('_');
        if (parts.Length != 4 || parts[0] != "pk" || parts[1] != "sandbox"
            || !IsLowercaseHex(parts[2], KeyIdByteLength * 2)
            || !IsLowercaseHex(parts[3], SecretByteLength * 2))
        {
            return false;
        }

        keyId = parts[2];
        secretHash = HashSecret(parts[3]);
        return true;
    }

    public static byte[] HashSecret(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        return SHA256.HashData(Encoding.ASCII.GetBytes(secret));
    }

    public static bool VerifySecret(byte[]? expectedHash, string? presentedSecret)
    {
        if (expectedHash is not { Length: SHA256.HashSizeInBytes } || string.IsNullOrWhiteSpace(presentedSecret))
        {
            return false;
        }

        byte[] candidateHash = HashSecret(presentedSecret);
        return CryptographicOperations.FixedTimeEquals(expectedHash, candidateHash);
    }

    private static bool IsLowercaseHex(string value, int expectedLength)
    {
        return value.Length == expectedLength
            && value.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }
}
