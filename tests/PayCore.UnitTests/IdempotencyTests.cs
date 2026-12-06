using System.Security.Cryptography;
using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.UnitTests;

public sealed class IdempotencyTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    public void HashIdempotencyKeyRejectsMissingOrShortKey(string? idempotencyKey)
    {
        _ = Assert.Throws<ArgumentException>(() => RequestHasher.HashIdempotencyKey(idempotencyKey));
    }

    [Fact]
    public void HashIdempotencyKeyRejectsKeyLongerThanMaximum()
    {
        string idempotencyKey = new('x', 129);

        _ = Assert.Throws<ArgumentException>(() => RequestHasher.HashIdempotencyKey(idempotencyKey));
    }

    [Fact]
    public void HashIdempotencyKeyReturnsSha256Digest()
    {
        const string idempotencyKey = "idem-key-12345678";

        byte[] hash = RequestHasher.HashIdempotencyKey(idempotencyKey);

        Assert.Equal(SHA256.HashSizeInBytes, hash.Length);
        Assert.Equal(hash, RequestHasher.HashIdempotencyKey(idempotencyKey));
    }

    [Theory]
    [InlineData(null, "EGP", SandboxPaymentTokens.Approved)]
    [InlineData(100L, null, SandboxPaymentTokens.Approved)]
    [InlineData(100L, "EGP", null)]
    public void HashPaymentRequestRejectsNullFields(
        long? amountMinor,
        string? currency,
        string? paymentToken)
    {
        _ = Assert.ThrowsAny<ArgumentException>(() =>
            RequestHasher.HashPaymentRequest(amountMinor, currency, paymentToken));
    }

    [Fact]
    public void HashPaymentRequestIsStableAndNormalizesCurrency()
    {
        byte[] firstHash = RequestHasher.HashPaymentRequest(100, " egp ", SandboxPaymentTokens.Approved);
        byte[] secondHash = RequestHasher.HashPaymentRequest(100, "EGP", SandboxPaymentTokens.Approved);

        Assert.Equal(firstHash, secondHash);
    }

    [Fact]
    public void ChangingAnyPaymentRequestFieldChangesTheHash()
    {
        byte[] baseline = RequestHasher.HashPaymentRequest(100, "EGP", SandboxPaymentTokens.Approved);

        byte[] changedAmount = RequestHasher.HashPaymentRequest(101, "EGP", SandboxPaymentTokens.Approved);
        byte[] changedCurrency = RequestHasher.HashPaymentRequest(100, "USD", SandboxPaymentTokens.Approved);
        byte[] changedToken = RequestHasher.HashPaymentRequest(100, "EGP", SandboxPaymentTokens.Decline);

        Assert.NotEqual(baseline, changedAmount);
        Assert.NotEqual(baseline, changedCurrency);
        Assert.NotEqual(baseline, changedToken);
    }

    [Fact]
    public void IdempotencyRecordCreatesWithSha256Hashes()
    {
        Guid merchantId = Guid.NewGuid();
        Guid resourceId = Guid.NewGuid();
        byte[] keyHash = RequestHasher.HashIdempotencyKey("idem-key-12345678");
        byte[] requestHash = RequestHasher.HashPaymentRequest(100, "EGP", SandboxPaymentTokens.Approved);
        DateTimeOffset createdAtUtc = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        IdempotencyRecord record = IdempotencyRecord.Create(
            merchantId,
            IdempotencyOperationScope.CreatePayment,
            keyHash,
            requestHash,
            resourceId,
            createdAtUtc);

        Assert.NotEqual(Guid.Empty, record.Id);
        Assert.Equal(merchantId, record.MerchantId);
        Assert.Equal(IdempotencyOperationScope.CreatePayment, record.OperationScope);
        Assert.Equal(keyHash, record.KeyHash);
        Assert.Equal(requestHash, record.RequestHash);
        Assert.Equal(resourceId, record.ResourceId);
        Assert.Equal(createdAtUtc, record.CreatedAtUtc);
    }
}
