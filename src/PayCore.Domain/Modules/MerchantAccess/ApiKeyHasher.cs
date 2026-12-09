using System.Security.Cryptography;
using System.Text;

namespace PayCore.Domain.Modules.MerchantAccess;

public static class ApiKeyHasher
{
    private const string SandboxPrefix = "pk_sandbox";
    private const int KeyIdByteLength = 8;
    private const int SecretByteLength = 32;

    private static bool IsLowercaseHex(string value, int expectedLength)
    {
        return value.Length == expectedLength
            && value.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }

    public static byte[] HashSecret(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        return SHA256.HashData(Encoding.ASCII.GetBytes(secret));
    }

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

    public static bool VerifySecret(byte[]? expectedHash, string? presentedSecret)
    {
        if (expectedHash is not { Length: SHA256.HashSizeInBytes } || string.IsNullOrWhiteSpace(presentedSecret))
        {
            return false;
        }

        byte[] candidateHash = HashSecret(presentedSecret);
        return CryptographicOperations.FixedTimeEquals(expectedHash, candidateHash);
    }
}
