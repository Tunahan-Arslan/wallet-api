namespace WalletApi.Domain;

/// <summary>
/// Rules for the amount of a single money operation. Amounts are whole numbers of the smallest
/// currency unit (kurus): 1250 means 12.50 TRY.
/// </summary>
public static class AmountRules
{
    /// <summary>1,000,000.00 TRY.</summary>
    public const long MaxPerOperation = 100_000_000;

    public static bool IsValid(long amountMinor) => amountMinor is > 0 and <= MaxPerOperation;
}
