using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.UnitTests;

public sealed class MoneyAndSandboxPaymentTokenTests
{
    [Fact]
    public void CreateNormalizesSupportedCurrency()
    {
        Money money = Money.Create(1050, " egp ");

        Assert.Equal(1050, money.AmountMinor);
        Assert.Equal("EGP", money.Currency);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10_000_000_001)]
    public void CreateRejectsInvalidAmount(long amountMinor)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Money.Create(amountMinor, "EGP"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("EUR")]
    public void CreateRejectsUnsupportedCurrency(string? currency)
    {
        _ = Assert.ThrowsAny<ArgumentException>(() => Money.Create(100, currency!));
    }

    [Fact]
    public void CreateAcceptsMaximumAmount()
    {
        Money money = Money.Create(10_000_000_000, "USD");

        Assert.Equal(10_000_000_000, money.AmountMinor);
        Assert.Equal("USD", money.Currency);
    }

    [Theory]
    [InlineData(SandboxPaymentTokens.Approved)]
    [InlineData(SandboxPaymentTokens.Decline)]
    [InlineData(SandboxPaymentTokens.TransientBefore)]
    [InlineData(SandboxPaymentTokens.TimeoutBefore)]
    [InlineData(SandboxPaymentTokens.TimeoutAfter)]
    public void IsAllowedSandboxTokenAcceptsKnownTokens(string paymentToken)
    {
        Assert.True(SandboxPaymentTokens.IsAllowedSandboxToken(paymentToken));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(SandboxPaymentTokens.Invalid)]
    [InlineData("tok_live_real_card")]
    public void IsAllowedSandboxTokenRejectsUnknownTokens(string? paymentToken)
    {
        Assert.False(SandboxPaymentTokens.IsAllowedSandboxToken(paymentToken));
    }
}
