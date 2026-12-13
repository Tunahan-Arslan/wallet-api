using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Common;
using WalletApi.Data;
using WalletApi.Domain;
using WalletApi.Features.Transfers;
using WalletApi.Features.Wallets;

namespace WalletApi.IntegrationTests.Infrastructure;

public static class MoneyExtensions
{
    public const string Deposits = "/api/wallet/deposits";
    public const string Withdrawals = "/api/wallet/withdrawals";

    public const string Transfers = "/api/transfers";

    public static string NewKey() => Guid.NewGuid().ToString();

    /// <summary>A null key sends the request without the header.</summary>
    public static async Task<HttpResponseMessage> SendMoneyAsync(
        this HttpClient client, string path, object body, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation(IdempotencyKey.HeaderName, key);
        }

        return await client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> DepositAsync(this HttpClient client, long amount, string? key = null) =>
        client.SendMoneyAsync(Deposits, new MoneyRequest(amount), key ?? NewKey());

    public static Task<HttpResponseMessage> WithdrawAsync(this HttpClient client, long amount, string? key = null) =>
        client.SendMoneyAsync(Withdrawals, new MoneyRequest(amount), key ?? NewKey());

    public static Task<HttpResponseMessage> TransferAsync(
        this HttpClient client, Guid recipient, long amount, string? key = null) =>
        client.SendMoneyAsync(Transfers, new TransferRequest(recipient, amount), key ?? NewKey());

    /// <summary>
    /// Checks every transaction in the database: a transfer has two entries that sum to zero, a deposit
    /// or withdrawal has exactly one. Also checks each wallet's daily total against its ledger.
    /// </summary>
    public static async Task AssertAllTransactionsAreCompleteAsync(this ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var transactions = await db.Transactions.AsNoTracking().ToListAsync();
        var entries = (await db.LedgerEntries.AsNoTracking().ToListAsync()).ToLookup(e => e.TransactionId);

        foreach (var transaction in transactions)
        {
            var own = entries[transaction.Id].ToList();
            if (transaction.Type == TransactionType.Transfer)
            {
                Assert.Equal(2, own.Count);
                Assert.Equal(0, own.Sum(entry => entry.Amount));
                Assert.Equal(transaction.Amount, own.Max(entry => entry.Amount));
            }
            else
            {
                Assert.Equal(transaction.Amount, Math.Abs(Assert.Single(own).Amount));
            }
        }

        foreach (var wallet in await db.Wallets.AsNoTracking().ToListAsync())
        {
            var sent = transactions
                .Where(t => t.Type == TransactionType.Transfer && t.InitiatorUserId == wallet.UserId)
                .Where(t => DateOnly.FromDateTime(t.CreatedAtUtc) == wallet.OutgoingTransferDay)
                .Sum(t => t.Amount);
            Assert.Equal(sent, wallet.OutgoingTransferTotal);
        }
    }

    /// <summary>Signs up a new user and deposits the starting balance.</summary>
    public static async Task<Guid> SignUpWithBalanceAsync(this HttpClient client, long balance)
    {
        var walletId = await client.SignUpAsync();
        Assert.Equal(HttpStatusCode.Created, (await client.DepositAsync(balance)).StatusCode);
        return walletId;
    }

    /// <summary>
    /// Checks in the database that the balance equals the sum of the ledger entries and that every
    /// entry's BalanceAfter is the running total. Returns the entries, oldest first.
    /// </summary>
    public static async Task<IReadOnlyList<LedgerEntry>> AssertLedgerMatchesBalanceAsync(
        this ApiFactory factory, Guid walletId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var wallet = await db.Wallets.AsNoTracking().SingleAsync(wallet => wallet.PublicId == walletId);
        var entries = await db.LedgerEntries.AsNoTracking()
            .Where(entry => entry.WalletId == wallet.Id)
            .OrderBy(entry => entry.Id)
            .ToListAsync();

        long running = 0;
        foreach (var entry in entries)
        {
            running += entry.Amount;
            Assert.Equal(running, entry.BalanceAfter);
        }

        Assert.Equal(wallet.Balance, running);

        // No transaction without a ledger entry.
        Assert.False(await db.Transactions.AnyAsync(
            t => t.InitiatorUserId == wallet.UserId
                && !db.LedgerEntries.Any(entry => entry.TransactionId == t.Id && entry.WalletId == wallet.Id)));

        return entries;
    }
}
