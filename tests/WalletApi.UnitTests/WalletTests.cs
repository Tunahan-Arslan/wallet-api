using System.Reflection;
using WalletApi.Domain;

namespace WalletApi.UnitTests;

public class WalletTests
{
    private static Wallet NewWallet(long balance = 0)
    {
        var wallet = new Wallet(new User("someone@example.com", DateTime.UnixEpoch));
        typeof(Wallet).GetProperty(nameof(Wallet.Balance), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(wallet, balance);
        return wallet;
    }

    private static Transaction NewTransaction(long amount = 1) =>
        new(TransactionType.Deposit, amount, 1, "key", new byte[32], DateTime.UnixEpoch);

    [Fact]
    public void Posting_changes_the_balance_and_records_the_entry()
    {
        var wallet = NewWallet(1000);

        var entry = wallet.Post(NewTransaction(), -300);

        Assert.Equal(700, wallet.Balance);
        Assert.Equal(-300, entry!.Amount);
        Assert.Equal(700, entry.BalanceAfter);
    }

    [Fact]
    public void The_whole_balance_can_be_taken_out()
    {
        var wallet = NewWallet(1000);

        Assert.NotNull(wallet.Post(NewTransaction(), -1000));
        Assert.Equal(0, wallet.Balance);
    }

    [Fact]
    public void Taking_more_than_the_balance_changes_nothing()
    {
        var wallet = NewWallet(1000);

        Assert.Null(wallet.Post(NewTransaction(), -1001));
        Assert.Equal(1000, wallet.Balance);
    }

    [Fact]
    public void A_zero_entry_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => NewWallet().Post(NewTransaction(), 0));

    [Fact]
    public void An_overflowing_balance_throws_instead_of_wrapping_around()
    {
        var wallet = NewWallet(long.MaxValue);

        Assert.Throws<OverflowException>(() => wallet.Post(NewTransaction(), 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(AmountRules.MaxPerOperation + 1)]
    public void A_transaction_cannot_have_an_invalid_amount(long amount) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => NewTransaction(amount));
}
