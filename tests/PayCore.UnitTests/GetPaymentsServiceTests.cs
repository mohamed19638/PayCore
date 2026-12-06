using PayCore.Application.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.UnitTests;

public sealed class GetPaymentsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ListAsyncReturnsEmptyPageWhenMerchantHasNoPayments()
    {
        FakeGetPaymentsRepository repository = new();
        GetPaymentsService service = new(repository);

        PaymentPage page = await service.ListAsync(Guid.NewGuid(), null, 10, CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Null(page.NextCursor);
        Assert.False(page.HasMore);
    }

    [Fact]
    public async Task ListAsyncReturnsNextCursorAtPageBoundary()
    {
        FakeGetPaymentsRepository repository = new();
        Guid merchantId = Guid.NewGuid();
        Payment oldest = CreatePayment(merchantId, Now);
        Payment middle = CreatePayment(merchantId, Now.AddMinutes(1));
        Payment newest = CreatePayment(merchantId, Now.AddMinutes(2));
        repository.Add(oldest, middle, newest);
        GetPaymentsService service = new(repository);

        PaymentPage firstPage = await service.ListAsync(merchantId, null, 2, CancellationToken.None);
        PaymentPage secondPage = await service.ListAsync(merchantId, firstPage.NextCursor, 2, CancellationToken.None);

        Assert.Equal([newest.Id, middle.Id], firstPage.Items.Select(payment => payment.Id));
        Assert.True(firstPage.HasMore);
        Assert.NotNull(firstPage.NextCursor);
        Assert.Equal(oldest.Id, Assert.Single(secondPage.Items).Id);
        Assert.False(secondPage.HasMore);
        Assert.Null(secondPage.NextCursor);
    }

    [Fact]
    public async Task ListAsyncTreatsBlankCursorAsFirstPage()
    {
        FakeGetPaymentsRepository repository = new();
        Guid merchantId = Guid.NewGuid();
        Payment payment = CreatePayment(merchantId, Now);
        repository.Add(payment);
        GetPaymentsService service = new(repository);

        PaymentPage page = await service.ListAsync(merchantId, "  ", 10, CancellationToken.None);

        Assert.Equal(payment.Id, Assert.Single(page.Items).Id);
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("eyJpZCI6bnVsbH0")]
    public async Task ListAsyncRejectsInvalidCursor(string cursor)
    {
        GetPaymentsService service = new(new FakeGetPaymentsRepository());

        _ = await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ListAsync(Guid.NewGuid(), cursor, 10, CancellationToken.None));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task ListAsyncRejectsLimitOutsideAllowedRange(int limit)
    {
        GetPaymentsService service = new(new FakeGetPaymentsRepository());

        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.ListAsync(Guid.NewGuid(), null, limit, CancellationToken.None));
    }

    [Fact]
    public async Task GetByIdAsyncReturnsNullForPaymentOutsideMerchant()
    {
        FakeGetPaymentsRepository repository = new();
        Guid firstMerchantId = Guid.NewGuid();
        Guid otherMerchantId = Guid.NewGuid();
        Payment payment = CreatePayment(otherMerchantId, Now);
        repository.Add(payment);
        GetPaymentsService service = new(repository);

        Payment? result = await service.GetByIdAsync(firstMerchantId, payment.Id, CancellationToken.None);

        Assert.Null(result);
    }

    private static Payment CreatePayment(Guid merchantId, DateTimeOffset createdAtUtc)
    {
        return Payment.Create(
            merchantId,
            Money.Create(1000, "EGP"),
            SandboxPaymentTokens.Approved,
            createdAtUtc);
    }
}
