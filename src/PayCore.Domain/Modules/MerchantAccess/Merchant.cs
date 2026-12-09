namespace PayCore.Domain.Modules.MerchantAccess;

public sealed class Merchant
{
    private readonly List<ApiKey> _apiKeys = [];

    private Merchant() // for EF Core
    {
        Name = string.Empty;
    }

    private Merchant(Guid id, string name, DateTimeOffset createdAtUtc)
    {
        Id = id;
        Name = name;
        CreatedAtUtc = createdAtUtc;
        IsActive = true;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<ApiKey> ApiKeys => _apiKeys.AsReadOnly();

    public static (Merchant Merchant, string RawApiKey) Register(
        string name,
        DateTimeOffset now,
        DateTimeOffset? expiresAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        string normalizedName = name.Trim();

        if (normalizedName.Length is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(name), "Merchant name must contain 1 to 100 characters.");
        }

        (string rawApiKey, string keyId, byte[] secretHash) = ApiKeyHasher.CreateSandboxKey();
        Merchant merchant = new(Guid.CreateVersion7(), normalizedName, now.ToUniversalTime());
        merchant._apiKeys.Add(ApiKey.Create(merchant.Id, keyId, secretHash, now, expiresAtUtc));

        return (merchant, rawApiKey);
    }

    public void Deactivate()
    {
        IsActive = false;
    }

    public void RevokeApiKey(Guid apiKeyId, DateTimeOffset now)
    {
        ApiKey apiKey = _apiKeys.SingleOrDefault(key => key.Id == apiKeyId)
            ?? throw new ArgumentException("API key does not belong to this merchant.", nameof(apiKeyId));

        apiKey.Revoke(now);
    }

    public bool Authenticate(string keyId, string presentedSecret, DateTimeOffset now)
    {
        if (!IsActive)
        {
            return false;
        }

        ApiKey? apiKey = _apiKeys.SingleOrDefault(key => key.KeyId == keyId);
        return apiKey is not null
            && apiKey.IsUsableAt(now)
            && ApiKeyHasher.VerifySecret(apiKey.SecretHash, presentedSecret);
    }
}
