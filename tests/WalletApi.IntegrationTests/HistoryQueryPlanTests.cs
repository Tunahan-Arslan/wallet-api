using System.Data.Common;
using System.Net.Http.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Data;
using WalletApi.Features.Wallets;
using WalletApi.IntegrationTests.Infrastructure;
using Xunit.Abstractions;

namespace WalletApi.IntegrationTests;

/// <summary>
/// Takes the exact SQL and parameters the history endpoint sends, runs them again with
/// SET STATISTICS XML and checks the execution plan SQL Server really used.
/// </summary>
public class HistoryQueryPlanTests(ApiFactory factory, ITestOutputHelper output) : IClassFixture<ApiFactory>
{
    private const string Index = "[IX_LedgerEntries_WalletId_Id]";
    private static readonly XNamespace Plan = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";

    private sealed class CaptureHistoryQuery : DbCommandInterceptor
    {
        public List<(string Sql, SqlParameter[] Parameters)> Queries { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [LedgerEntries]", StringComparison.Ordinal))
            {
                Queries.Add((command.CommandText, command.Parameters.Cast<SqlParameter>()
                    .Select(p => (SqlParameter)((ICloneable)p).Clone()).ToArray()));
            }

            return new ValueTask<InterceptionResult<DbDataReader>>(result);
        }
    }

    [Fact]
    public async Task The_history_seeks_the_wallet_index_and_reads_only_one_page()
    {
        var capture = new CaptureHistoryQuery();
        await using var api = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(capture))));

        // Two hard cases: a busy wallet among 100 others, and a quiet one whose entries are all older
        // than everybody else's.
        var quiet = api.CreateClient();
        var busy = api.CreateClient();
        var quietWallet = await quiet.SignUpAsync();
        var busyWallet = await busy.SignUpAsync();
        await SeedAsync(quietWallet, busyWallet);

        foreach (var (name, client) in new[] { ("quiet", quiet), ("busy", busy) })
        {
            capture.Queries.Clear();
            var first = await client.GetFromJsonAsync<HistoryPage>("/api/wallet/transactions?limit=20");
            var second = await client.GetFromJsonAsync<HistoryPage>(
                $"/api/wallet/transactions?limit=20&cursor={first!.NextCursor}");

            Assert.Equal(20, second!.Items.Count);
            Assert.Equal(2, capture.Queries.Count);
            foreach (var (sql, parameters) in capture.Queries)
            {
                Assert.DoesNotContain("OFFSET", sql, StringComparison.OrdinalIgnoreCase);
                await AssertSeeksOnePageAsync(name, sql, parameters);
            }
        }
    }

    private async Task AssertSeeksOnePageAsync(string name, string sql, SqlParameter[] parameters)
    {
        var plan = await ExecutionPlanAsync(sql, parameters);
        var operators = plan.Descendants(Plan + "RelOp").ToList();

        output.WriteLine($"{name} wallet:{Environment.NewLine}{sql}");
        foreach (var op in operators)
        {
            var target = op.Elements().Elements(Plan + "Object").FirstOrDefault();
            output.WriteLine(
                $"  {(string)op.Attribute("PhysicalOp")!,-22} rows: {Counter(op, "ActualRows"),3}  " +
                $"rows read: {Counter(op, "ActualRowsRead"),6}  page reads: {Counter(op, "ActualLogicalReads"),4}  " +
                $"{(string?)target?.Attribute("Table")} {(string?)target?.Attribute("Index")}");
        }

        // The ledger is read twice: for the page, and for the other side of each transfer. Both must be
        // index seeks.
        var ledger = operators.Where(op => op.Elements().Elements(Plan + "Object")
            .Any(o => (string?)o.Attribute("Table") == "[LedgerEntries]")).ToList();
        Assert.Equal(2, ledger.Count);
        Assert.All(ledger, op => Assert.Equal("Index Seek", (string)op.Attribute("PhysicalOp")!));
        var page = Assert.Single(ledger, op => (string?)op.Elements().Elements(Plan + "Object").Single()
            .Attribute("Index") == Index);
        // One page plus the row that tells whether there is another one, and not a row more.
        Assert.Equal(21, Counter(page, "ActualRowsRead"));
        var counterparty = Assert.Single(ledger, op => op != page);
        Assert.InRange(Counter(counterparty, "ActualRowsRead"), 0, 2 * 21);
        Assert.DoesNotContain(operators, op => (string)op.Attribute("PhysicalOp")! == "Sort");
    }

    private static long Counter(XElement relOp, string name) => relOp
        .Elements(Plan + "RunTimeInformation").Elements(Plan + "RunTimeCountersPerThread")
        .Sum(counter => (long?)counter.Attribute(name) ?? 0);

    /// <summary>
    /// 100 other wallets and about 50,000 ledger entries: first 200 of the quiet wallet, then 50,000
    /// more of which every tenth belongs to the busy wallet.
    /// </summary>
    private async Task SeedAsync(Guid quietWallet, Guid busyWallet)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO Users (Email, PasswordHash, CreatedAtUtc, FailedLoginCount)
            SELECT CONCAT('seed-', value, '@example.com'), 'x', SYSUTCDATETIME(), 0 FROM GENERATE_SERIES(1, 100);

            INSERT INTO Wallets (PublicId, UserId, Balance, OutgoingTransferTotal)
            SELECT NEWID(), Id, 0, 0 FROM Users WHERE Email LIKE 'seed-%';

            INSERT INTO Transactions (PublicId, Type, Amount, InitiatorUserId, IdempotencyKey, RequestHash, CreatedAtUtc)
            SELECT NEWID(), 'Deposit', 1, w.UserId, CONCAT('quiet-', s.value), 0x00, SYSUTCDATETIME()
            FROM GENERATE_SERIES(1, 200) AS s
            CROSS JOIN Wallets AS w
            WHERE w.PublicId = {quietWallet}
            ORDER BY s.value;

            -- Number 0 is the busy wallet, 1 to 100 are the others.
            WITH Numbered AS (
                SELECT w.UserId, ROW_NUMBER() OVER (
                           ORDER BY CASE WHEN w.PublicId = {busyWallet} THEN 0 ELSE 1 END, w.Id) - 1 AS Number
                FROM Wallets AS w JOIN Users AS u ON u.Id = w.UserId
                WHERE w.PublicId = {busyWallet} OR u.Email LIKE 'seed-%')
            INSERT INTO Transactions (PublicId, Type, Amount, InitiatorUserId, IdempotencyKey, RequestHash, CreatedAtUtc)
            SELECT NEWID(), 'Deposit', 1, n.UserId, CONCAT('seed-', s.value), 0x00, SYSUTCDATETIME()
            FROM GENERATE_SERIES(1, 50000) AS s
            JOIN Numbered AS n ON n.Number = CASE WHEN s.value % 10 = 0 THEN 0 ELSE 1 + s.value % 100 END
            ORDER BY s.value;

            INSERT INTO LedgerEntries (TransactionId, WalletId, Amount, BalanceAfter)
            SELECT t.Id, w.Id, 1, 1 FROM Transactions AS t
            JOIN Wallets AS w ON w.UserId = t.InitiatorUserId
            ORDER BY t.Id;

            UPDATE STATISTICS Wallets; UPDATE STATISTICS Transactions; UPDATE STATISTICS LedgerEntries;
            """);
    }

    private async Task<XDocument> ExecutionPlanAsync(string sql, SqlParameter[] parameters)
    {
        await using var connection = new SqlConnection(ApiFactory.ConnectionStringFor(factory.DatabaseName));
        await connection.OpenAsync();
        await using (var on = new SqlCommand("SET STATISTICS XML ON", connection))
        {
            await on.ExecuteNonQueryAsync();
        }

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddRange(parameters.Select(p => (SqlParameter)((ICloneable)p).Clone()).ToArray());
        await using var reader = await command.ExecuteReaderAsync();
        do
        {
            while (await reader.ReadAsync())
            {
                if (reader.GetName(0).Contains("Showplan", StringComparison.Ordinal))
                {
                    return XDocument.Parse(reader.GetString(0));
                }
            }
        }
        while (await reader.NextResultAsync());

        throw new InvalidOperationException("SQL Server returned no execution plan.");
    }
}
