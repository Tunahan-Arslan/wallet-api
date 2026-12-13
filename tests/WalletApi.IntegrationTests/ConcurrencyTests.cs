using System.Net;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class ConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Parallel_withdrawals_never_take_more_than_the_balance()
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpWithBalanceAsync(1000);

        // Hold the wallet until the withdrawals are queued, so that they really do overlap.
        Task<HttpResponseMessage>[] withdrawals;
        await using (var held = await HeldWalletLock.AcquireAsync(factory, walletId))
        {
            withdrawals = Enumerable.Range(0, 50).Select(_ => client.WithdrawAsync(100)).ToArray();
            await held.WaitForBlockedRequestsAsync(10);
        }

        var responses = await Task.WhenAll(withdrawals);

        Assert.Equal(10, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(40, responses.Count(response => response.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(0, (await client.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(11, (await factory.AssertLedgerMatchesBalanceAsync(walletId)).Count);
        await factory.AssertSystemIsConsistentAsync();
    }

    [Fact]
    public async Task Parallel_deposits_and_withdrawals_lose_no_update()
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpWithBalanceAsync(10_000);

        var responses = await Task.WhenAll(Enumerable.Range(0, 40).Select(
            i => i % 2 == 0 ? client.DepositAsync(70) : client.WithdrawAsync(30)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Equal(10_000 + 20 * 70 - 20 * 30, (await client.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(41, (await factory.AssertLedgerMatchesBalanceAsync(walletId)).Count);
        await factory.AssertSystemIsConsistentAsync();
    }

    [Theory]
    [InlineData(MoneyExtensions.Deposits, 1100)]
    [InlineData(MoneyExtensions.Withdrawals, 900)]
    public async Task The_same_key_sent_in_parallel_moves_money_once(string path, long expectedBalance)
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpWithBalanceAsync(1000);
        var key = MoneyExtensions.NewKey();

        Task<HttpResponseMessage>[] copies;
        await using (var held = await HeldWalletLock.AcquireAsync(factory, walletId))
        {
            copies = Enumerable.Range(0, 20)
                .Select(_ => client.SendMoneyAsync(path, new Features.Wallets.MoneyRequest(100), key))
                .ToArray();
            await held.WaitForBlockedRequestsAsync(10);
        }

        var responses = await Task.WhenAll(copies);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var bodies = await Task.WhenAll(responses.Select(response => response.Content.ReadAsStringAsync()));
        Assert.Single(bodies.Distinct());
        Assert.Equal(expectedBalance, (await client.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(2, (await factory.AssertLedgerMatchesBalanceAsync(walletId)).Count);
        await factory.AssertSystemIsConsistentAsync();
    }

    [Fact]
    public async Task The_same_key_with_different_amounts_in_parallel_accepts_only_one()
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpAsync();
        var key = MoneyExtensions.NewKey();

        var responses = await Task.WhenAll(Enumerable.Range(1, 10).Select(i => client.DepositAsync(i, key)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(9, responses.Count(response => response.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Single(await factory.AssertLedgerMatchesBalanceAsync(walletId));
        await factory.AssertSystemIsConsistentAsync();
    }
}
