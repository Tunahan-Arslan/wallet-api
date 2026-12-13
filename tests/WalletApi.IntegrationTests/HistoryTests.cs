using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WalletApi.Features.Wallets;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class HistoryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Path = "/api/wallet/transactions";

    private static async Task<HistoryPage> PageAsync(HttpClient client, int? limit = null, string? cursor = null)
    {
        var query = new List<string>();
        if (limit is not null)
        {
            query.Add($"limit={limit}");
        }

        if (cursor is not null)
        {
            query.Add($"cursor={cursor}");
        }

        var response = await client.GetAsync($"{Path}?{string.Join('&', query)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<HistoryPage>())!;
    }

    /// <summary>Follows the cursors from the given page to the end.</summary>
    private static async Task<List<HistoryPage>> RemainingPagesAsync(HttpClient client, HistoryPage page, int limit)
    {
        var pages = new List<HistoryPage>();
        while (page.NextCursor is not null)
        {
            page = await PageAsync(client, limit, page.NextCursor);
            pages.Add(page);
            Assert.True(pages.Count < 1000, "The cursor does not come to an end.");
        }

        return pages;
    }

    /// <summary>Deposits 1, 2, 3, ... so that every entry can be told apart by its amount.</summary>
    private async Task<HttpClient> UserWithDepositsAsync(int count)
    {
        var client = factory.CreateClient();
        await client.SignUpAsync();
        for (var amount = 1; amount <= count; amount++)
        {
            Assert.Equal(HttpStatusCode.Created, (await client.DepositAsync(amount)).StatusCode);
        }

        return client;
    }

    private static IEnumerable<long> Amounts(IEnumerable<HistoryPage> pages) =>
        pages.SelectMany(page => page.Items).Select(item => item.AmountMinor);

    private static IEnumerable<long> Descending(int from, int to) =>
        Enumerable.Range(to, from - to + 1).Reverse().Select(i => (long)i);

    [Fact]
    public async Task A_new_wallet_has_an_empty_history()
    {
        var client = factory.CreateClient();
        await client.SignUpAsync();

        var page = await PageAsync(client);

        Assert.Empty(page.Items);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task Each_side_sees_only_its_own_entries_with_its_own_sign_and_balance()
    {
        var alice = factory.CreateClient();
        var bob = factory.CreateClient();
        var carol = factory.CreateClient();
        await alice.SignUpWithBalanceAsync(1000);
        var bobWallet = await bob.SignUpWithBalanceAsync(5);
        await carol.SignUpWithBalanceAsync(777);
        await alice.WithdrawAsync(100);
        var transfer = await (await alice.TransferAsync(bobWallet, 300))
            .Content.ReadFromJsonAsync<TransactionResponse>();

        var alicePage = await PageAsync(alice);
        var bobPage = await PageAsync(bob);

        Assert.Equal(
            [("Transfer", -300L, 600L), ("Withdrawal", -100L, 900L), ("Deposit", 1000L, 1000L)],
            alicePage.Items.Select(i => (i.Type, i.AmountMinor, i.BalanceAfterMinor)));
        Assert.Equal(
            [("Transfer", 300L, 305L), ("Deposit", 5L, 5L)],
            bobPage.Items.Select(i => (i.Type, i.AmountMinor, i.BalanceAfterMinor)));
        Assert.Equal(transfer!.TransactionId, alicePage.Items[0].TransactionId);
        Assert.Equal(transfer.TransactionId, bobPage.Items[0].TransactionId);
        Assert.Equal(transfer.CreatedAtUtc, bobPage.Items[0].CreatedAtUtc);
    }

    [Fact]
    public async Task Both_sides_of_a_transfer_see_the_other_wallet_and_nobody_else_does()
    {
        var alice = factory.CreateClient();
        var bob = factory.CreateClient();
        var carol = factory.CreateClient();
        var aliceWallet = await alice.SignUpWithBalanceAsync(1000);
        var bobWallet = await bob.SignUpAsync();
        var carolWallet = await carol.SignUpWithBalanceAsync(50);
        await alice.WithdrawAsync(10);
        await alice.TransferAsync(bobWallet, 300);
        await bob.TransferAsync(aliceWallet, 100);

        var aliceItems = (await PageAsync(alice)).Items;
        var bobItems = (await PageAsync(bob)).Items;
        var carolItems = (await PageAsync(carol)).Items;

        // Newest first: transfer from Bob, transfer to Bob, withdrawal, deposit.
        Assert.Equal([bobWallet, bobWallet, null, null], aliceItems.Select(i => i.CounterpartyWalletId));
        Assert.Equal([aliceWallet, aliceWallet], bobItems.Select(i => i.CounterpartyWalletId));
        Assert.Equal((Guid?)null, Assert.Single(carolItems).CounterpartyWalletId);

        // Nothing about the transfer between the others reaches Carol's history.
        var carolJson = await carol.GetStringAsync(Path);
        Assert.DoesNotContain(aliceWallet.ToString(), carolJson);
        Assert.DoesNotContain(bobWallet.ToString(), carolJson);
        Assert.DoesNotContain(carolWallet.ToString(), await alice.GetStringAsync(Path));
    }

    [Fact]
    public async Task An_entry_has_exactly_these_fields()
    {
        var client = await UserWithDepositsAsync(1);

        using var json = JsonDocument.Parse(await client.GetStringAsync(Path));

        var item = json.RootElement.GetProperty("items")[0];
        Assert.Equal(
            ["transactionId", "type", "amountMinor", "balanceAfterMinor", "createdAtUtc", "counterpartyWalletId"],
            item.EnumerateObject().Select(property => property.Name));
        Assert.EndsWith("Z", item.GetProperty("createdAtUtc").GetString());
    }

    [Theory]
    [InlineData(25, 10, new[] { 10, 10, 5 })]
    [InlineData(20, 10, new[] { 10, 10 })]
    [InlineData(3, 1, new[] { 1, 1, 1 })]
    public async Task Pages_cover_every_entry_once_newest_first(int entries, int limit, int[] pageSizes)
    {
        var client = await UserWithDepositsAsync(entries);

        var first = await PageAsync(client, limit);
        List<HistoryPage> pages = [first, .. await RemainingPagesAsync(client, first, limit)];

        Assert.Equal(pageSizes, pages.Select(page => page.Items.Count));
        Assert.Equal(Descending(entries, 1), Amounts(pages));
        Assert.Null(pages[^1].NextCursor);
    }

    [Fact]
    public async Task Entries_added_while_paging_neither_shift_nor_repeat_the_older_ones()
    {
        var client = await UserWithDepositsAsync(12);
        var first = await PageAsync(client, 5);

        // With OFFSET, these three would push three already seen entries onto the next page.
        foreach (var amount in new[] { 13, 14, 15 })
        {
            await client.DepositAsync(amount);
        }

        var rest = await RemainingPagesAsync(client, first, 5);

        Assert.Equal(Descending(12, 1), Amounts([first, .. rest]));
        Assert.Equal(Descending(15, 11), Amounts([await PageAsync(client, 5)]));
    }

    [Fact]
    public async Task Paging_while_writes_run_in_parallel_skips_and_repeats_nothing()
    {
        var client = await UserWithDepositsAsync(30);
        var sender = factory.CreateClient();
        await sender.SignUpWithBalanceAsync(100_000);
        var walletId = (await client.GetWalletAsync())!.WalletId;

        // Own deposits and incoming transfers keep arriving while the pages are read.
        using var stop = new CancellationTokenSource();
        var writers = Enumerable.Range(0, 4).Select(writer => Task.Run(async () =>
        {
            for (var i = 0; i < 100 && !stop.IsCancellationRequested; i++)
            {
                var response = writer % 2 == 0
                    ? await client.DepositAsync(1000 + i)
                    : await sender.TransferAsync(walletId, 1000 + i);
                Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            }
        })).ToArray();

        var first = await PageAsync(client, 3);
        var rest = await RemainingPagesAsync(client, first, 3);
        await stop.CancelAsync();
        await Task.WhenAll(writers);
        List<HistoryItem> seen = [.. first.Items, .. rest.SelectMany(page => page.Items)];

        // Read everything once more, now that nothing changes: the walk must equal the part of the
        // full history that starts where the walk started.
        var all = await PageAsync(client, 100);
        List<HistoryItem> full = [.. all.Items, .. (await RemainingPagesAsync(client, all, 100)).SelectMany(p => p.Items)];
        var start = full.FindIndex(item => item.TransactionId == seen[0].TransactionId);

        Assert.Equal(full.Skip(start), seen);
        Assert.Equal(seen.Count, seen.Select(item => item.TransactionId).Distinct().Count());
        Assert.True(full.Count > 30, "No write happened during the test.");
        await factory.AssertSystemIsConsistentAsync();
    }

    [Fact]
    public async Task The_page_size_defaults_to_20_and_can_be_at_most_100()
    {
        var client = await UserWithDepositsAsync(101);

        Assert.Equal(TransactionHistory.DefaultPageSize, (await PageAsync(client)).Items.Count);
        var largest = await PageAsync(client, TransactionHistory.MaxPageSize);
        Assert.Equal(100, largest.Items.Count);
        Assert.Single((await PageAsync(client, 100, largest.NextCursor)).Items);
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=-1")]
    [InlineData("limit=101")]
    [InlineData("limit=abc")]
    [InlineData("limit=1.5")]
    [InlineData("limit=")]
    [InlineData("limit=99999999999999999999")]
    [InlineData("limit=1&limit=2")]
    [InlineData("cursor=")]
    [InlineData("cursor=abc")]
    [InlineData("cursor=not%20base64%21")]
    [InlineData("cursor=42")]
    [InlineData("cursor=a&cursor=b")]
    public async Task Invalid_paging_values_are_rejected(string query)
    {
        var client = await UserWithDepositsAsync(2);

        var response = await client.GetAsync($"{Path}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_cursor_changed_in_any_position_is_rejected()
    {
        var client = await UserWithDepositsAsync(2);
        var cursor = (await PageAsync(client, 1)).NextCursor!;

        var changed = Enumerable.Range(0, cursor.Length)
            .Select(i => cursor[..i] + (cursor[i] == 'A' ? 'B' : 'A') + cursor[(i + 1)..])
            .Append(cursor[..^1])
            .Append(cursor + "A")
            .Append(new string('A', 5000));

        foreach (var value in changed)
        {
            var response = await client.GetAsync($"{Path}?cursor={value}");
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode} for {value}");
        }

        // The untouched one still works.
        Assert.Single((await PageAsync(client, 1, cursor)).Items);
    }

    [Fact]
    public async Task A_cursor_of_another_wallet_is_rejected()
    {
        var alice = await UserWithDepositsAsync(2);
        var bob = await UserWithDepositsAsync(2);
        var aliceCursor = (await PageAsync(alice, 1)).NextCursor;

        var response = await bob.GetAsync($"{Path}?cursor={aliceCursor}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_history_needs_a_login()
    {
        var response = await factory.CreateClient().GetAsync(Path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
