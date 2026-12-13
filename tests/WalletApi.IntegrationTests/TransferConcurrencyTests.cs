using System.Net;
using WalletApi.Domain;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class TransferConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(HttpClient Client, Guid WalletId)> NewUserAsync(long balance)
    {
        var client = factory.CreateClient();
        var walletId = balance == 0 ? await client.SignUpAsync() : await client.SignUpWithBalanceAsync(balance);
        return (client, walletId);
    }

    private static async Task<long> TotalAsync(params HttpClient[] clients)
    {
        long total = 0;
        foreach (var client in clients)
        {
            total += (await client.GetWalletAsync())!.BalanceMinor;
        }

        return total;
    }

    private static string Statuses(IEnumerable<HttpResponseMessage> responses) => string.Join(
        ", ", responses.GroupBy(r => (int)r.StatusCode).Select(g => $"{g.Count()} x {g.Key}"));

    [Fact]
    public async Task Opposite_transfers_in_parallel_do_not_deadlock_and_keep_the_total()
    {
        var (alice, aliceWallet) = await NewUserAsync(10_000);
        var (bob, bobWallet) = await NewUserAsync(10_000);

        // Both wallets are held while the requests queue up, then released at once. If the two directions
        // locked in different orders, each would now get one wallet and wait for the other.
        Task<HttpResponseMessage>[] transfers;
        await using (var held = await HeldWalletLock.AcquireAsync(factory, aliceWallet))
        {
            await held.AlsoLockAsync(bobWallet);
            transfers = Enumerable.Range(0, 40)
                .Select(i => i % 2 == 0 ? alice.TransferAsync(bobWallet, 70) : bob.TransferAsync(aliceWallet, 30))
                .ToArray();
            await held.WaitForBlockedRequestsAsync(10);
        }

        var responses = await Task.WhenAll(transfers);

        Assert.True(responses.All(r => r.StatusCode == HttpStatusCode.Created), Statuses(responses));
        Assert.Equal(10_000 - 20 * 70 + 20 * 30, (await alice.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(20_000, await TotalAsync(alice, bob));
        await factory.AssertLedgerMatchesBalanceAsync(aliceWallet);
        await factory.AssertLedgerMatchesBalanceAsync(bobWallet);
        await factory.AssertAllTransactionsAreCompleteAsync();
    }

    [Fact]
    public async Task Transfers_around_a_circle_of_wallets_keep_the_total()
    {
        var users = new List<(HttpClient Client, Guid WalletId)>();
        for (var i = 0; i < 4; i++)
        {
            users.Add(await NewUserAsync(1_000));
        }

        // Everyone sends to the next one, and to the previous one, all at once.
        var responses = await Task.WhenAll(Enumerable.Range(0, 80).Select(i =>
        {
            var from = i % 4;
            var to = (from + (i / 4 % 2 == 0 ? 1 : 3)) % 4;
            return users[from].Client.TransferAsync(users[to].WalletId, 100);
        }));

        // Which ones find enough money depends on the order, but nothing else may go wrong.
        Assert.All(responses, r => Assert.Contains(
            r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity }));
        Assert.Equal(4_000, await TotalAsync(users.Select(user => user.Client).ToArray()));
        foreach (var user in users)
        {
            await factory.AssertLedgerMatchesBalanceAsync(user.WalletId);
        }

        await factory.AssertAllTransactionsAreCompleteAsync();
    }

    [Fact]
    public async Task Parallel_transfers_never_take_more_than_the_balance()
    {
        var (alice, aliceWallet) = await NewUserAsync(1_000);
        var (bob, bobWallet) = await NewUserAsync(0);

        Task<HttpResponseMessage>[] transfers;
        await using (var held = await HeldWalletLock.AcquireAsync(factory, aliceWallet))
        {
            transfers = Enumerable.Range(0, 40).Select(_ => alice.TransferAsync(bobWallet, 100)).ToArray();
            await held.WaitForBlockedRequestsAsync(10);
        }

        var responses = await Task.WhenAll(transfers);

        Assert.Equal(10, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(30, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(0, (await alice.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(1_000, (await bob.GetWalletAsync())!.BalanceMinor);
        await factory.AssertLedgerMatchesBalanceAsync(aliceWallet);
        await factory.AssertLedgerMatchesBalanceAsync(bobWallet);
        await factory.AssertAllTransactionsAreCompleteAsync();
    }

    [Fact]
    public async Task Parallel_transfers_cannot_pass_the_daily_limit()
    {
        const long amount = Wallet.DailyTransferLimit / 10;
        // The sender first: its wallet gets the lower Id and is the one the requests queue on.
        var (alice, aliceWallet) = await NewUserAsync(Wallet.DailyTransferLimit * 4);
        var (bob, bobWallet) = await NewUserAsync(0);

        Task<HttpResponseMessage>[] transfers;
        await using (var held = await HeldWalletLock.AcquireAsync(factory, aliceWallet))
        {
            transfers = Enumerable.Range(0, 40).Select(_ => alice.TransferAsync(bobWallet, amount)).ToArray();
            await held.WaitForBlockedRequestsAsync(10);
        }

        var responses = await Task.WhenAll(transfers);

        Assert.Equal(10, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(30, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(Wallet.DailyTransferLimit, (await bob.GetWalletAsync())!.BalanceMinor);
        await factory.AssertLedgerMatchesBalanceAsync(aliceWallet);
        await factory.AssertAllTransactionsAreCompleteAsync();
    }

    [Fact]
    public async Task The_same_transfer_sent_in_parallel_moves_money_once()
    {
        var (alice, aliceWallet) = await NewUserAsync(1_000);
        var (bob, bobWallet) = await NewUserAsync(0);
        var key = MoneyExtensions.NewKey();

        Task<HttpResponseMessage>[] copies;
        await using (var held = await HeldWalletLock.AcquireAsync(factory, aliceWallet))
        {
            copies = Enumerable.Range(0, 20).Select(_ => alice.TransferAsync(bobWallet, 100, key)).ToArray();
            await held.WaitForBlockedRequestsAsync(10);
        }

        var responses = await Task.WhenAll(copies);

        Assert.True(responses.All(r => r.StatusCode == HttpStatusCode.Created), Statuses(responses));
        var bodies = await Task.WhenAll(responses.Select(r => r.Content.ReadAsStringAsync()));
        Assert.Single(bodies.Distinct());
        Assert.Equal(900, (await alice.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(100, (await bob.GetWalletAsync())!.BalanceMinor);
        await factory.AssertAllTransactionsAreCompleteAsync();
    }
}
