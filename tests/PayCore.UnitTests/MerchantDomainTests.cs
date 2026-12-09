using System.Globalization;
using System.Reflection;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.UnitTests;

public sealed class MerchantDomainTests
{
    [Fact]
    public void RegistrationCreatesMerchantAndFirstApiKeyTogether()
    {
        DateTimeOffset now = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture);
        (Merchant merchant, string rawApiKey) = Merchant.Register(" Example Shop ", now);

        Assert.Equal("Example Shop", merchant.Name);
        _ = Assert.Single(merchant.ApiKeys);
        Assert.True(ApiKeyHasher.TryParse(rawApiKey, out string keyId, out byte[] secretHash));
        Assert.Equal(keyId, Assert.Single(merchant.ApiKeys).KeyId);
        Assert.Equal(secretHash, Assert.Single(merchant.ApiKeys).SecretHash);
        Assert.Empty(typeof(Merchant).GetConstructors(BindingFlags.Public | BindingFlags.Instance));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pk_sandbox_bad_secret")]
    [InlineData("pk_sandbox_0123456789ABCDEF_0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("pk_sandbox_0123456789abcdef_0123456789abcdef0123456789abcdef0123456789abcdef_extra")]
    public void InvalidApiKeysAreRejected(string? rawApiKey)
    {
        Assert.False(ApiKeyHasher.TryParse(rawApiKey, out _, out _));
    }

    [Fact]
    public void AuthenticationAcceptsCorrectSecretAndRejectsWrongSecret()
    {
        DateTimeOffset now = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture);
        (Merchant merchant, string rawApiKey) = Merchant.Register("Example Shop", now);

        Assert.True(ApiKeyHasher.TryParse(rawApiKey, out string keyId, out _));
        string secret = rawApiKey.Split('_')[3];
        Assert.True(merchant.Authenticate(keyId, secret, now));
        Assert.False(merchant.Authenticate(keyId, "wrong-secret", now));
    }

    [Fact]
    public void ExpiredAndRevokedKeysCannotAuthenticate()
    {
        DateTimeOffset now = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture);
        DateTimeOffset expiresAtUtc = now.AddHours(1);
        (Merchant merchant, string rawApiKey) = Merchant.Register("Example Shop", now, expiresAtUtc);
        Assert.True(ApiKeyHasher.TryParse(rawApiKey, out string keyId, out _));
        string secret = rawApiKey.Split('_')[3];

        Assert.False(merchant.Authenticate(keyId, secret, expiresAtUtc));
        merchant.RevokeApiKey(Assert.Single(merchant.ApiKeys).Id, now);
        Assert.False(merchant.Authenticate(keyId, secret, now));
    }

    [Fact]
    public void MerchantCannotRevokeAnotherMerchantsKey()
    {
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant firstMerchant, _) = Merchant.Register("First Shop", now);
        (Merchant secondMerchant, _) = Merchant.Register("Second Shop", now);

        _ = Assert.Throws<ArgumentException>(() => firstMerchant.RevokeApiKey(Assert.Single(secondMerchant.ApiKeys).Id, now));
    }

    [Fact]
    public void MerchantNameMustBeBetweenOneAndOneHundredCharacters()
    {
        DateTimeOffset now = TimeProvider.System.GetUtcNow();

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Merchant.Register("  ", now));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Merchant.Register(new string('x', 101), now));
    }
}
