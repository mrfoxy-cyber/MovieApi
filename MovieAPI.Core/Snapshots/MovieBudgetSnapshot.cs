namespace MovieAPI.Core.Snapshots;

/// <summary>Amount and currency read together from a movie's budget.</summary>
public sealed record MovieBudgetSnapshot
{
    public decimal Amount { get; }
    public string Currency { get; }

    public MovieBudgetSnapshot(decimal amount, string currency)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);

        Amount = amount;
        Currency = currency;
    }
}
