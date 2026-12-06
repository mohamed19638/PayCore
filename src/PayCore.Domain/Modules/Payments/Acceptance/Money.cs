namespace PayCore.Domain.Modules.Payments.Acceptance;

public readonly record struct Money
{
    private const long MaximumAmountMinor = 10_000_000_000;

    private Money(long amountMinor, string currency)
    {
        AmountMinor = amountMinor;
        Currency = currency;
    }

    public long AmountMinor { get; }

    public string Currency { get; }

    public static Money Create(long amountMinor, string currency)
    {
        if (amountMinor is <= 0 or > MaximumAmountMinor)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amountMinor),
                $"Amount must be greater than zero and no more than {MaximumAmountMinor} minor units.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        string normalizedCurrency = currency.Trim().ToUpperInvariant();
        _ = normalizedCurrency is "EGP" or "USD"
            ? normalizedCurrency
            : throw new ArgumentException("Currency must be EGP or USD.", nameof(currency));

        return new Money(amountMinor, normalizedCurrency);
    }
}
