using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using WalletApi.Domain;
using WalletApi.Features.Wallets;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class WalletOperationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<TransactionResponse> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TransactionResponse>())!;
    }

    [Fact]
    public async Task Deposits_and_withdrawals_move_the_balance_and_write_signed_entries()
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpAsync();

        var deposit = await ReadAsync(await client.DepositAsync(1250));
        var withdrawal = await ReadAsync(await client.WithdrawAsync(1000));

        Assert.Equal(("Deposit", 1250L, 1250L), (deposit.Type, deposit.AmountMinor, deposit.BalanceMinor));
        Assert.Equal(("Withdrawal", 1000L, 250L), (withdrawal.Type, withdrawal.AmountMinor, withdrawal.BalanceMinor));
        Assert.Equal(250, (await client.GetWalletAsync())!.BalanceMinor);
        var entries = await factory.AssertLedgerMatchesBalanceAsync(walletId);
        Assert.Equal([1250, -1000], entries.Select(entry => entry.Amount));
    }

    [Fact]
    public async Task Insufficient_funds_is_refused_and_does_not_use_up_the_key()
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpWithBalanceAsync(100);
        var key = MoneyExtensions.NewKey();

        var refused = await client.WithdrawAsync(101, key);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("Insufficient funds.", (await refused.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
        Assert.Single(await factory.AssertLedgerMatchesBalanceAsync(walletId));

        // The same request with the same key succeeds once there is enough money.
        await client.DepositAsync(1);
        Assert.Equal(0, (await ReadAsync(await client.WithdrawAsync(101, key))).BalanceMinor);
        await factory.AssertLedgerMatchesBalanceAsync(walletId);
    }

    [Fact]
    public async Task A_repeated_request_gets_the_original_answer_and_moves_nothing()
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpWithBalanceAsync(1000);
        var key = MoneyExtensions.NewKey();

        var first = await client.WithdrawAsync(300, key);
        var firstBody = await first.Content.ReadAsStringAsync();
        await client.DepositAsync(5000);
        var second = await client.WithdrawAsync(300, key);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(firstBody, await second.Content.ReadAsStringAsync());
        Assert.Equal(5700, (await client.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(3, (await factory.AssertLedgerMatchesBalanceAsync(walletId)).Count);
    }

    [Theory]
    [InlineData(MoneyExtensions.Deposits, 101)]
    [InlineData(MoneyExtensions.Withdrawals, 100)]
    public async Task The_same_key_with_a_different_request_is_refused(string path, long amount)
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpAsync();
        var key = MoneyExtensions.NewKey();
        await client.DepositAsync(100, key);

        var reused = await client.SendMoneyAsync(path, new MoneyRequest(amount), key);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        Assert.Equal(100, (await client.GetWalletAsync())!.BalanceMinor);
        Assert.Single(await factory.AssertLedgerMatchesBalanceAsync(walletId));
    }

    [Fact]
    public async Task Keys_belong_to_one_user_and_are_case_sensitive()
    {
        var alice = factory.CreateClient();
        var bob = factory.CreateClient();
        await alice.SignUpAsync();
        await bob.SignUpAsync();

        await ReadAsync(await alice.DepositAsync(10, "same-key"));
        await ReadAsync(await bob.DepositAsync(20, "same-key"));
        await ReadAsync(await alice.DepositAsync(30, "SAME-KEY"));

        Assert.Equal(40, (await alice.GetWalletAsync())!.BalanceMinor);
        Assert.Equal(20, (await bob.GetWalletAsync())!.BalanceMinor);
    }

    [Theory]
    [InlineData("""{"amountMinor":0}""")]
    [InlineData("""{"amountMinor":-1}""")]
    [InlineData("""{"amountMinor":12.5}""")]
    [InlineData("""{"amountMinor":100000001}""")]
    [InlineData("""{"amountMinor":99999999999999999999}""")]
    [InlineData("""{}""")]
    public async Task Invalid_amounts_are_rejected(string json)
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpAsync();

        foreach (var path in new[] { MoneyExtensions.Deposits, MoneyExtensions.Withdrawals })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("Idempotency-Key", MoneyExtensions.NewKey());

            Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
        }

        Assert.Empty(await factory.AssertLedgerMatchesBalanceAsync(walletId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123x")]
    public async Task A_missing_or_malformed_key_is_rejected(string? key)
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpAsync();

        var response = await client.SendMoneyAsync(MoneyExtensions.Deposits, new MoneyRequest(100), key);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await factory.AssertLedgerMatchesBalanceAsync(walletId));
    }

    [Theory]
    [InlineData(MoneyExtensions.Deposits)]
    [InlineData(MoneyExtensions.Withdrawals)]
    public async Task Moving_money_needs_a_login(string path)
    {
        var response = await factory.CreateClient()
            .SendMoneyAsync(path, new MoneyRequest(100), MoneyExtensions.NewKey());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_largest_allowed_amount_is_accepted()
    {
        var client = factory.CreateClient();
        await client.SignUpAsync();

        var deposit = await ReadAsync(await client.DepositAsync(AmountRules.MaxPerOperation));

        Assert.Equal(AmountRules.MaxPerOperation, deposit.BalanceMinor);
    }
}
