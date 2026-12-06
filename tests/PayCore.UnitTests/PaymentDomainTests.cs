using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.UnitTests;

public sealed class PaymentDomainTests
{
    private static readonly DateTimeOffset CreatedAtUtc =
        new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateBuildsPendingPayment()
    {
        Guid merchantId = Guid.NewGuid();
        Money amount = Money.Create(1050, "EGP");

        Payment payment = Payment.Create(
            merchantId,
            amount,
            SandboxPaymentTokens.Approved,
            CreatedAtUtc);

        Assert.NotEqual(Guid.Empty, payment.Id);
        Assert.Equal(merchantId, payment.MerchantId);
        Assert.Equal(amount, payment.Amount);
        Assert.Equal(SandboxPaymentTokens.Approved, payment.PaymentToken);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Equal(CreatedAtUtc, payment.CreatedAtUtc);
        Assert.Equal(CreatedAtUtc, payment.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(SandboxPaymentTokens.Invalid)]
    [InlineData("tok_live_real_card")]
    public void CreateRejectsInvalidPaymentToken(string? paymentToken)
    {
        _ = Assert.ThrowsAny<ArgumentException>(() => Payment.Create(
            Guid.NewGuid(),
            Money.Create(100, "USD"),
            paymentToken!,
            CreatedAtUtc));
    }

    [Fact]
    public void CreateRejectsEmptyMerchantId()
    {
        _ = Assert.Throws<ArgumentException>(() => Payment.Create(
            Guid.Empty,
            Money.Create(100, "USD"),
            SandboxPaymentTokens.Approved,
            CreatedAtUtc));
    }

    [Fact]
    public void PaymentMovesThroughSuccessfulFlow()
    {
        Payment payment = CreatePayment();
        DateTimeOffset processingAt = CreatedAtUtc.AddMinutes(1);
        DateTimeOffset succeededAt = CreatedAtUtc.AddMinutes(2);

        payment.StartProcessing(processingAt);
        payment.MarkSucceeded(succeededAt);

        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(succeededAt, payment.UpdatedAtUtc);
    }

    [Fact]
    public void PaymentMovesThroughFailedFlow()
    {
        Payment payment = CreatePayment();

        payment.StartProcessing(CreatedAtUtc.AddMinutes(1));
        payment.MarkFailed(CreatedAtUtc.AddMinutes(2));

        Assert.Equal(PaymentStatus.Failed, payment.Status);
    }

    [Theory]
    [InlineData(nameof(Payment.MarkSucceeded))]
    [InlineData(nameof(Payment.MarkFailed))]
    public void TerminalTransitionsRequireProcessing(string transition)
    {
        Payment payment = CreatePayment();

        _ = Assert.Throws<InvalidOperationException>(() =>
        {
            if (transition == nameof(Payment.MarkSucceeded))
            {
                payment.MarkSucceeded(CreatedAtUtc.AddMinutes(1));
            }
            else
            {
                payment.MarkFailed(CreatedAtUtc.AddMinutes(1));
            }
        });
    }

    [Fact]
    public void SucceededPaymentCannotBeProcessedAgain()
    {
        Payment payment = CreatePayment();
        payment.StartProcessing(CreatedAtUtc.AddMinutes(1));
        payment.MarkSucceeded(CreatedAtUtc.AddMinutes(2));

        _ = Assert.Throws<InvalidOperationException>(() =>
            payment.StartProcessing(CreatedAtUtc.AddMinutes(3)));
    }

    private static Payment CreatePayment()
    {
        return Payment.Create(
            Guid.NewGuid(),
            Money.Create(100, "EGP"),
            SandboxPaymentTokens.Approved,
            CreatedAtUtc);
    }
}
