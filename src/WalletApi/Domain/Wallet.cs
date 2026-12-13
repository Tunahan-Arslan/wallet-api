namespace WalletApi.Domain;

/// <summary>One per user. The balance is in the smallest currency unit (kurus).</summary>
public sealed class Wallet
{
    public const string Currency = "TRY";

    /// <summary>The most one wallet can send to others per UTC day: 50,000.00 TRY.</summary>
    public const long DailyTransferLimit = 5_000_000;

    private Wallet()
    {
    }

    public Wallet(User owner)
    {
        User = owner;
        PublicId = Guid.NewGuid();
    }

    public long Id { get; private set; }

    /// <summary>The id shown to clients; other users send money to it.</summary>
    public Guid PublicId { get; private set; }

    public long UserId { get; private set; }

    public User User { get; private set; } = null!;

    public long Balance { get; private set; }

    /// <summary>The UTC day <see cref="OutgoingTransferTotal"/> belongs to; null before the first transfer.</summary>
    public DateOnly? OutgoingTransferDay { get; private set; }

    public long OutgoingTransferTotal { get; private set; }

    /// <summary>
    /// Adds an outgoing transfer to the day's total. Returns false, and changes nothing, when it would
    /// pass the daily limit. Call only while the wallet is locked.
    /// </summary>
    public bool TryCountOutgoingTransfer(long amount, DateOnly today)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        var sentToday = OutgoingTransferDay == today ? OutgoingTransferTotal : 0;
        if (amount > DailyTransferLimit - sentToday)
        {
            return false;
        }

        OutgoingTransferDay = today;
        OutgoingTransferTotal = sentToday + amount;
        return true;
    }

    /// <summary>
    /// The only way to change the balance: it always produces the matching ledger entry. Returns null,
    /// and changes nothing, when the balance would become negative.
    /// </summary>
    public LedgerEntry? Post(Transaction transaction, long signedAmount)
    {
        ArgumentOutOfRangeException.ThrowIfZero(signedAmount);

        var balanceAfter = checked(Balance + signedAmount);
        if (balanceAfter < 0)
        {
            return null;
        }

        Balance = balanceAfter;
        return new LedgerEntry(transaction, Id, signedAmount, balanceAfter);
    }
}
