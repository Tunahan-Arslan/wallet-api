using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Data;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class LedgerImmutabilityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int AppendOnlyError = 51000;

    private async Task<string> SnapshotAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var rows = await db.LedgerEntries.AsNoTracking()
            .OrderBy(entry => entry.Id)
            .Select(entry => $"{entry.Id}:{entry.Amount}:{entry.BalanceAfter}:{entry.Transaction.Amount}")
            .ToListAsync();
        return string.Join(';', rows);
    }

    private async Task CreateHistoryAsync()
    {
        var alice = factory.CreateClient();
        var bob = factory.CreateClient();
        await alice.SignUpWithBalanceAsync(1000);
        var bobWallet = await bob.SignUpAsync();
        await alice.WithdrawAsync(100);
        await alice.TransferAsync(bobWallet, 200);
    }

    [Theory]
    [InlineData("UPDATE LedgerEntries SET Amount = 999999")]
    [InlineData("UPDATE LedgerEntries SET BalanceAfter = BalanceAfter WHERE Id = -1")]
    [InlineData("DELETE FROM LedgerEntries")]
    [InlineData("DELETE TOP (1) FROM LedgerEntries")]
    [InlineData("UPDATE Transactions SET Amount = 999999")]
    [InlineData("DELETE FROM Transactions")]
    [InlineData("MERGE LedgerEntries AS t USING (SELECT 1 AS x) AS s ON 1 = 1 WHEN MATCHED THEN DELETE;")]
    public async Task The_database_refuses_to_change_or_remove_history(string sql)
    {
        await CreateHistoryAsync();
        var before = await SnapshotAsync();
        await using var connection = new SqlConnection(ApiFactory.ConnectionStringFor(factory.DatabaseName));
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);

        var exception = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());

        Assert.Equal(AppendOnlyError, exception.Number);
        Assert.Contains("append-only", exception.Message);
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task Deposits_withdrawals_and_transfers_still_add_to_the_history()
    {
        var before = await SnapshotAsync();

        await CreateHistoryAsync();

        var after = await SnapshotAsync();
        Assert.StartsWith(before, after);
        Assert.Equal(4, after.Split(';').Length - (before.Length == 0 ? 0 : before.Split(';').Length));
        await factory.AssertSystemIsConsistentAsync();
    }
}
