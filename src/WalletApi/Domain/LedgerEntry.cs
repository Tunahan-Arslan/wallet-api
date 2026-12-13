namespace WalletApi.Domain;

/// <summary>One change of one wallet's balance. Never changed after it is written.</summary>
public sealed class LedgerEntry
{
    private LedgerEntry()
    {
    }

    internal LedgerEntry(Transaction transaction, long walletId, long amount, long balanceAfter)
    {
        Transaction = transaction;
        WalletId = walletId;
        Amount = amount;
        BalanceAfter = balanceAfter;
    }

    public long Id { get; private set; }

    public long TransactionId { get; private set; }

    public Transaction Transaction { get; private set; } = null!;

    public long WalletId { get; private set; }

    /// <summary>Signed: positive adds money, negative removes it.</summary>
    public long Amount { get; private set; }

    public long BalanceAfter { get; private set; }
}
