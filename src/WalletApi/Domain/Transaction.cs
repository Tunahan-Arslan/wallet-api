namespace WalletApi.Domain;

public enum TransactionType
{
    Deposit,
    Withdrawal,
    Transfer,
}

/// <summary>
/// One money operation a user asked for. Its idempotency key is unique per user, so the same request
/// cannot be carried out twice. Never changed after it is written.
/// </summary>
public sealed class Transaction
{
    private Transaction()
    {
    }

    public Transaction(
        TransactionType type, long amount, long initiatorUserId, string idempotencyKey, byte[] requestHash,
        DateTime createdAtUtc)
    {
        if (!AmountRules.IsValid(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        PublicId = Guid.NewGuid();
        Type = type;
        Amount = amount;
        InitiatorUserId = initiatorUserId;
        IdempotencyKey = idempotencyKey;
        RequestHash = requestHash;
        CreatedAtUtc = createdAtUtc;
    }

    public long Id { get; private set; }

    /// <summary>The id shown to clients.</summary>
    public Guid PublicId { get; private set; }

    public TransactionType Type { get; private set; }

    /// <summary>Always positive; the direction is in the ledger entry.</summary>
    public long Amount { get; private set; }

    public long InitiatorUserId { get; private set; }

    public string IdempotencyKey { get; private set; } = "";

    public byte[] RequestHash { get; private set; } = [];

    public DateTime CreatedAtUtc { get; private set; }
}
