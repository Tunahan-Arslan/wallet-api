using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Data;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class BusyDatabaseTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static void AssertBusy(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(1), response.Headers.RetryAfter?.Delta);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_deadlock_answers_503_and_the_retry_succeeds()
    {
        var client = factory.CreateClient();
        var walletId = await client.SignUpWithBalanceAsync(1000);
        var key = MoneyExtensions.NewKey();
        long userId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            userId = (await db.Wallets.SingleAsync(wallet => wallet.PublicId == walletId)).UserId;
        }

        HttpResponseMessage response;
        await using (var held = await HeldWalletLock.AcquireAsync(factory, walletId))
        {
            var request = client.WithdrawAsync(100, key);
            await held.WaitForBlockedRequestsAsync(1);

            // The request holds the key and waits for the wallet; now wait for its key: a cycle.
            await held.ExecuteAsync(
                "INSERT INTO Transactions " +
                "(PublicId, Type, Amount, InitiatorUserId, IdempotencyKey, RequestHash, CreatedAtUtc) " +
                "VALUES (NEWID(), 'Withdrawal', 100, @userId, @key, 0x00, SYSUTCDATETIME())",
                ("@userId", userId), ("@key", key));
            response = await request;
        }

        AssertBusy(response);
        Assert.Equal(HttpStatusCode.Created, (await client.WithdrawAsync(100, key)).StatusCode);
        Assert.Equal(900, (await client.GetWalletAsync())!.BalanceMinor);
        await factory.AssertLedgerMatchesBalanceAsync(walletId);
        await factory.AssertSystemIsConsistentAsync();
    }

    [Fact]
    public async Task Waiting_too_long_for_a_lock_answers_503_and_the_retry_succeeds()
    {
        // A second API instance on the same database that gives up after two seconds.
        await using var impatient = factory.WithWebHostBuilder(builder => builder.UseSetting(
            "ConnectionStrings:Default",
            ApiFactory.ConnectionStringFor(factory.DatabaseName) + ";Command Timeout=2"));
        var client = impatient.CreateClient();
        var walletId = await client.SignUpWithBalanceAsync(1000);
        var key = MoneyExtensions.NewKey();

        await using (await HeldWalletLock.AcquireAsync(factory, walletId))
        {
            AssertBusy(await client.WithdrawAsync(100, key));
        }

        Assert.Equal(HttpStatusCode.Created, (await client.WithdrawAsync(100, key)).StatusCode);
        Assert.Equal(900, (await client.GetWalletAsync())!.BalanceMinor);
        await factory.AssertLedgerMatchesBalanceAsync(walletId);
        await factory.AssertSystemIsConsistentAsync();
    }
}
