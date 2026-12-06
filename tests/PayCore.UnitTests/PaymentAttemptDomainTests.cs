using PayCore.Domain.Modules.Payments.Execution;

namespace PayCore.UnitTests;

public sealed class PaymentAttemptDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateSetsPendingStatusAndStableExternalReference()
    {
        Guid paymentId = Guid.NewGuid();
        PaymentAttempt attempt = PaymentAttempt.Create(paymentId, Guid.NewGuid(), Now);

        Assert.Equal(PaymentAttemptStatus.Pending, attempt.Status);
        Assert.Equal($"pay-{paymentId:N}", attempt.ExternalReference);
        Assert.Equal(0, attempt.RetryCount);
    }

    [Fact]
    public void NeedsCheckRecoveryKeepsExternalReferenceAndRequestsGatewayLookup()
    {
        PaymentAttempt attempt = PaymentAttempt.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        string externalReference = attempt.ExternalReference;
        Guid firstLease = Guid.NewGuid();
        _ = attempt.Claim(firstLease, Now.AddMinutes(1), Now);
        attempt.MarkNeedsCheck(firstLease, "Gateway outcome was ambiguous.");

        bool needsGatewayLookup = attempt.Claim(Guid.NewGuid(), Now.AddMinutes(2), Now.AddMinutes(1));

        Assert.True(needsGatewayLookup);
        Assert.Equal(externalReference, attempt.ExternalReference);
        Assert.Equal(2, attempt.RetryCount);
        Assert.Equal(PaymentAttemptStatus.Processing, attempt.Status);
    }

    [Fact]
    public void ExpiredProcessingLeaseCanBeRecoveredButActiveLeaseCannot()
    {
        PaymentAttempt attempt = PaymentAttempt.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        _ = attempt.Claim(Guid.NewGuid(), Now.AddMinutes(1), Now);

        _ = Assert.Throws<InvalidOperationException>(() =>
            attempt.Claim(Guid.NewGuid(), Now.AddMinutes(2), Now.AddSeconds(30)));

        bool needsGatewayLookup = attempt.Claim(
            Guid.NewGuid(),
            Now.AddMinutes(3),
            Now.AddMinutes(1));

        Assert.True(needsGatewayLookup);
        Assert.Equal(2, attempt.RetryCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TerminalAttemptCannotBeClaimedOrFinalizedAgain(bool succeeded)
    {
        PaymentAttempt attempt = PaymentAttempt.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        Guid leaseToken = Guid.NewGuid();
        _ = attempt.Claim(leaseToken, Now.AddMinutes(1), Now);
        if (succeeded)
        {
            attempt.MarkSucceeded(leaseToken);
        }
        else
        {
            attempt.MarkFailed(leaseToken, "Declined.");
        }

        _ = Assert.Throws<InvalidOperationException>(() =>
            attempt.Claim(Guid.NewGuid(), Now.AddMinutes(2), Now.AddMinutes(1)));
        _ = Assert.Throws<InvalidOperationException>(() => attempt.MarkNeedsCheck(leaseToken, "Too late."));
    }

    [Fact]
    public void FinalizationRejectsStaleLeaseToken()
    {
        PaymentAttempt attempt = PaymentAttempt.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        _ = attempt.Claim(Guid.NewGuid(), Now.AddMinutes(1), Now);

        _ = Assert.Throws<InvalidOperationException>(() => attempt.MarkSucceeded(Guid.NewGuid()));
    }
}
