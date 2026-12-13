using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using WalletApi.Domain;
using WalletApi.Features.Transfers;
using WalletApi.Features.Wallets;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class TransferTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const long Limit = Wallet.DailyTransferLimit;

    private static async Task<TransactionResponse> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TransactionResponse>())!;
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response, string title)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(title, (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
    }

    private async Task<(HttpClient Client, Guid WalletId)> NewUserAsync(long balance = 0, HttpClient? client = null)
    {
        client ??= factory.CreateClient();
        var walletId = balance == 0 ? await client.SignUpAsync() : await client.SignUpWithBalanceAsync(balance);
        return (client, walletId);
    }

    [Fact]
    public async Task A_transfer_moves_money_between_two_wallets()
    {
        var (alice, aliceWallet) = await NewUserAsync(1000);
        var (bob, bobWallet) = await NewUserAsync();

        var transfer = await ReadAsync(await alice.TransferAsync(bobWallet, 300));

        Assert.Equal(("Transfer", 300L, 700L), (transfer.Type, transfer.AmountMinor, transfer.BalanceMinor));
        Assert.Equal(700, (await alice.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(300, (await bob.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(-300, (await factory.AssertLedgerMatchesBalanceAsync(aliceWallet))[^1].Amount);
        Assert.Equal(300, Assert.Single(await factory.AssertLedgerMatchesBalanceAsync(bobWallet)).Amount);
        await factory.AssertAllTransactionsAreCompleteAsync();
    }

    [Fact]
    public async Task A_transfer_to_your_own_wallet_is_refused()
    {
        var (alice, aliceWallet) = await NewUserAsync(1000);

        await AssertRefusedAsync(
            await alice.TransferAsync(aliceWallet, 100), "You cannot transfer to your own wallet.");

        Assert.Single(await factory.AssertLedgerMatchesBalanceAsync(aliceWallet));
    }

    [Fact]
    public async Task A_transfer_to_an_unknown_wallet_is_not_found()
    {
        var (alice, aliceWallet) = await NewUserAsync(1000);

        var response = await alice.TransferAsync(Guid.NewGuid(), 100);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Single(await factory.AssertLedgerMatchesBalanceAsync(aliceWallet));
    }

    [Theory]
    [InlineData("""{"amountMinor":100}""")]
    [InlineData("""{"recipientWalletId":"00000000-0000-0000-0000-000000000000","amountMinor":100}""")]
    [InlineData("""{"recipientWalletId":"not-a-guid","amountMinor":100}""")]
    [InlineData("""{"recipientWalletId":"6f9619ff-8b86-d011-b42d-00c04fc964ff","amountMinor":0}""")]
    [InlineData("""{"recipientWalletId":"6f9619ff-8b86-d011-b42d-00c04fc964ff","amountMinor":-5}""")]
    public async Task Invalid_transfer_requests_are_rejected(string json)
    {
        var (alice, _) = await NewUserAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, MoneyExtensions.Transfers)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", MoneyExtensions.NewKey());

        Assert.Equal(HttpStatusCode.BadRequest, (await alice.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task A_transfer_needs_a_key_and_a_login()
    {
        var (alice, _) = await NewUserAsync();
        var body = new TransferRequest(Guid.NewGuid(), 100);

        var withoutKey = await alice.SendMoneyAsync(MoneyExtensions.Transfers, body, null);
        var withoutLogin = await factory.CreateClient()
            .SendMoneyAsync(MoneyExtensions.Transfers, body, MoneyExtensions.NewKey());

        Assert.Equal(HttpStatusCode.BadRequest, withoutKey.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, withoutLogin.StatusCode);
    }

    [Fact]
    public async Task Insufficient_funds_leaves_no_trace_and_keeps_the_key_free()
    {
        var (alice, aliceWallet) = await NewUserAsync(100);
        var (_, bobWallet) = await NewUserAsync();
        var key = MoneyExtensions.NewKey();

        await AssertRefusedAsync(await alice.TransferAsync(bobWallet, 101, key), "Insufficient funds.");
        Assert.Single(await factory.AssertLedgerMatchesBalanceAsync(aliceWallet));
        Assert.Empty(await factory.AssertLedgerMatchesBalanceAsync(bobWallet));

        await alice.DepositAsync(1);
        await ReadAsync(await alice.TransferAsync(bobWallet, 101, key));
        await factory.AssertAllTransactionsAreCompleteAsync();
    }

    [Fact]
    public async Task A_repeated_transfer_gets_the_original_answer_and_moves_nothing()
    {
        var (alice, _) = await NewUserAsync(1000);
        var (bob, bobWallet) = await NewUserAsync();
        var key = MoneyExtensions.NewKey();

        var first = await (await alice.TransferAsync(bobWallet, 300, key)).Content.ReadAsStringAsync();
        await alice.DepositAsync(50);
        var second = await alice.TransferAsync(bobWallet, 300, key);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(first, await second.Content.ReadAsStringAsync());
        Assert.Equal(750, (await alice.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(300, (await bob.GetWalletAsync())!.BalanceMinor);
    }

    [Fact]
    public async Task The_same_key_with_another_amount_recipient_or_operation_is_refused()
    {
        var (alice, aliceWallet) = await NewUserAsync(1000);
        var (_, bobWallet) = await NewUserAsync();
        var (_, carolWallet) = await NewUserAsync();
        var key = MoneyExtensions.NewKey();
        await ReadAsync(await alice.TransferAsync(bobWallet, 100, key));
        const string reused = "This Idempotency-Key was already used for a different request.";

        await AssertRefusedAsync(await alice.TransferAsync(bobWallet, 101, key), reused);
        await AssertRefusedAsync(await alice.TransferAsync(carolWallet, 100, key), reused);
        await AssertRefusedAsync(await alice.WithdrawAsync(100, key), reused);

        Assert.Equal(2, (await factory.AssertLedgerMatchesBalanceAsync(aliceWallet)).Count);
    }

    [Fact]
    public async Task The_daily_limit_can_be_used_exactly_and_not_passed()
    {
        var (alice, aliceWallet) = await NewUserAsync(Limit * 2);
        var (_, bobWallet) = await NewUserAsync();
        var key = MoneyExtensions.NewKey();
        const string overLimit = "Daily transfer limit exceeded.";

        await AssertRefusedAsync(await alice.TransferAsync(bobWallet, Limit + 1), overLimit);
        var first = await ReadAsync(await alice.TransferAsync(bobWallet, Limit - 1, key));
        await ReadAsync(await alice.TransferAsync(bobWallet, 1));
        await AssertRefusedAsync(await alice.TransferAsync(bobWallet, 1), overLimit);

        // A replay is not a new transfer, so the used-up limit does not matter.
        Assert.Equal(first, await ReadAsync(await alice.TransferAsync(bobWallet, Limit - 1, key)));
        Assert.Equal(Limit, (await alice.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(3, (await factory.AssertLedgerMatchesBalanceAsync(aliceWallet)).Count);
        await factory.AssertAllTransactionsAreCompleteAsync();
    }

    [Fact]
    public async Task Deposits_withdrawals_and_received_money_do_not_count_toward_the_limit()
    {
        var (alice, aliceWallet) = await NewUserAsync(Limit * 3);
        var (bob, bobWallet) = await NewUserAsync();
        await ReadAsync(await alice.WithdrawAsync(Limit));

        await ReadAsync(await alice.TransferAsync(bobWallet, Limit));

        // Bob has only received so far, so the whole limit is still free.
        await ReadAsync(await bob.TransferAsync(aliceWallet, Limit));
        await factory.AssertAllTransactionsAreCompleteAsync();
    }

    [Fact]
    public async Task The_daily_limit_starts_again_at_midnight_utc()
    {
        var (alice, _) = await NewUserAsync(Limit * 3);
        var (_, bobWallet) = await NewUserAsync();
        var clock = new AdjustableClock();
        await using var api = clock.ApplyTo(factory);
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = alice.DefaultRequestHeaders.Authorization;

        // One second before a midnight that has not happened yet.
        var midnight = new DateTimeOffset(clock.GetUtcNow().UtcDateTime.Date.AddDays(2), TimeSpan.Zero);
        clock.Advance(midnight - clock.GetUtcNow() - TimeSpan.FromSeconds(1));
        await ReadAsync(await client.TransferAsync(bobWallet, Limit));
        await AssertRefusedAsync(await client.TransferAsync(bobWallet, 1), "Daily transfer limit exceeded.");

        clock.Advance(TimeSpan.FromSeconds(1));

        await ReadAsync(await client.TransferAsync(bobWallet, Limit));
    }
}
