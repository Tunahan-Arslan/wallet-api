using WalletApi.Common;

namespace WalletApi.UnitTests;

public class IdempotencyKeyTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("3f2b8c1e-9d4a-4c7b-a1e2-5f6a7b8c9d0e")]
    [InlineData("order_42")]
    public void Accepts_simple_keys(string key) => Assert.True(IdempotencyKey.IsValid(key));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("with space")]
    [InlineData("a,b")]
    [InlineData("ğ")]
    public void Rejects_missing_or_unexpected_characters(string? key) => Assert.False(IdempotencyKey.IsValid(key));

    [Fact]
    public void Rejects_keys_longer_than_the_limit()
    {
        Assert.True(IdempotencyKey.IsValid(new string('a', IdempotencyKey.MaxLength)));
        Assert.False(IdempotencyKey.IsValid(new string('a', IdempotencyKey.MaxLength + 1)));
    }

    [Fact]
    public void The_hash_depends_on_the_operation_and_the_amount()
    {
        var hash = IdempotencyKey.HashRequest("Deposit", 100);

        Assert.Equal(32, hash.Length);
        Assert.Equal(hash, IdempotencyKey.HashRequest("Deposit", 100));
        Assert.NotEqual(hash, IdempotencyKey.HashRequest("Withdrawal", 100));
        Assert.NotEqual(hash, IdempotencyKey.HashRequest("Deposit", 101));
    }

    [Fact]
    public void The_hash_of_a_transfer_depends_on_the_recipient()
    {
        var recipient = Guid.NewGuid();

        var hash = IdempotencyKey.HashRequest("Transfer", 100, recipient);

        Assert.Equal(hash, IdempotencyKey.HashRequest("Transfer", 100, recipient));
        Assert.NotEqual(hash, IdempotencyKey.HashRequest("Transfer", 100, Guid.NewGuid()));
    }
}
