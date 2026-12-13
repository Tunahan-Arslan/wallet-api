using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Data;
using WalletApi.IntegrationTests.Infrastructure;
using Xunit.Sdk;

namespace WalletApi.IntegrationTests;

public class ConsistencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task The_system_stays_consistent_under_a_mixed_parallel_load()
    {
        var users = new List<(HttpClient Client, Guid WalletId)>();
        for (var i = 0; i < 5; i++)
        {
            var client = factory.CreateClient();
            users.Add((client, await client.SignUpWithBalanceAsync(2_000)));
        }

        // Deposits, withdrawals, transfers, refusals and repeated keys, all at once.
        var random = new Random(20261213);
        var requests = Enumerable.Range(0, 200).Select(i =>
        {
            var from = random.Next(users.Count);
            var to = (from + 1 + random.Next(users.Count - 1)) % users.Count;
            var amount = random.Next(1, 1_500);
            var key = i % 10 == 0 ? $"repeated-{i % 30}" : MoneyExtensions.NewKey();
            return (i % 3) switch
            {
                0 => users[from].Client.DepositAsync(amount, key),
                1 => users[from].Client.WithdrawAsync(amount, key),
                _ => users[from].Client.TransferAsync(users[to].WalletId, amount, key),
            };
        }).ToList();
        var responses = await Task.WhenAll(requests);

        Assert.All(responses, response => Assert.Contains(
            response.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity }));
        await factory.AssertSystemIsConsistentAsync();
    }

    [Fact]
    public async Task The_consistency_check_notices_a_balance_that_does_not_match_the_ledger()
    {
        await using var broken = new ApiFactory();
        await broken.InitializeAsync();
        try
        {
            await broken.CreateClient().SignUpWithBalanceAsync(100);
            await broken.AssertSystemIsConsistentAsync();

            using (var scope = broken.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.ExecuteSqlRawAsync("UPDATE Wallets SET Balance = Balance + 1");
            }

            await Assert.ThrowsAnyAsync<XunitException>(broken.AssertSystemIsConsistentAsync);
        }
        finally
        {
            await ((IAsyncLifetime)broken).DisposeAsync();
        }
    }
}
