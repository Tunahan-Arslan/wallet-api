namespace WalletApi.Domain;

/// <summary>One per user. The balance is in the smallest currency unit (kurus).</summary>
public sealed class Wallet
{
    public const string Currency = "TRY";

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
