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
    /// Checks the whole database: every wallet's balance equals the sum of its entries and every
    /// BalanceAfter is the running total; a transfer has two entries that sum to zero; a deposit or
    /// withdrawal has exactly one, with the right sign; each daily total matches that day's transfers.
    /// </summary>
    public static async Task AssertSystemIsConsistentAsync(this ApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var wallets = await db.Wallets.AsNoTracking().ToListAsync();
        var transactions = await db.Transactions.AsNoTracking().ToListAsync();
        var allEntries = await db.LedgerEntries.AsNoTracking().OrderBy(entry => entry.Id).ToListAsync();
        var byTransaction = allEntries.ToLookup(entry => entry.TransactionId);
        var byWallet = allEntries.ToLookup(entry => entry.WalletId);

        foreach (var wallet in wallets)
        {
            long running = 0;
            foreach (var entry in byWallet[wallet.Id])
            {
                running += entry.Amount;
                Assert.Equal(running, entry.BalanceAfter);
            }

            Assert.Equal(running, wallet.Balance);

            var sent = transactions
                .Where(t => t.Type == TransactionType.Transfer && t.InitiatorUserId == wallet.UserId)
                .Where(t => DateOnly.FromDateTime(t.CreatedAtUtc) == wallet.OutgoingTransferDay)
                .Sum(t => t.Amount);
            Assert.Equal(sent, wallet.OutgoingTransferTotal);
        }

        var ownerOf = wallets.ToDictionary(wallet => wallet.Id, wallet => wallet.UserId);
        foreach (var transaction in transactions)
        {
            var entries = byTransaction[transaction.Id].ToList();
            if (transaction.Type == TransactionType.Transfer)
            {
                Assert.Equal(2, entries.Count);
                Assert.Equal(0, entries.Sum(entry => entry.Amount));
                // The money leaves the wallet of the user who asked, and arrives in another one.
                var debit = Assert.Single(entries, entry => entry.Amount == -transaction.Amount);
                var credit = Assert.Single(entries, entry => entry.Amount == transaction.Amount);
                Assert.Equal(transaction.InitiatorUserId, ownerOf[debit.WalletId]);
                Assert.NotEqual(debit.WalletId, credit.WalletId);
            }
            else
            {
                var entry = Assert.Single(entries);
                var sign = transaction.Type == TransactionType.Deposit ? 1 : -1;
                Assert.Equal(sign * transaction.Amount, entry.Amount);
                Assert.Equal(transaction.InitiatorUserId, ownerOf[entry.WalletId]);
            }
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
