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
}
