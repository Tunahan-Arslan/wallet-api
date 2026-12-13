using WalletApi.Domain;

namespace WalletApi.UnitTests;

public class AmountRulesTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(1250)]
    [InlineData(AmountRules.MaxPerOperation)]
    public void Accepts_amounts_from_one_up_to_the_limit(long amountMinor) =>
        Assert.True(AmountRules.IsValid(amountMinor));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(long.MinValue)]
    [InlineData(AmountRules.MaxPerOperation + 1)]
    [InlineData(long.MaxValue)]
    public void Rejects_zero_negative_and_too_large_amounts(long amountMinor) =>
        Assert.False(AmountRules.IsValid(amountMinor));
}
