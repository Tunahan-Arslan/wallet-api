using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace WalletApi.IntegrationTests.Infrastructure;

/// <summary>
/// Holds the lock on a wallet row from a separate connection, so that requests pile up behind it.
/// Disposing releases the lock.
/// </summary>
public sealed class HeldWalletLock : IAsyncDisposable
{
    private readonly string _connectionString;
    private readonly SqlConnection _connection;
    private int _sessionId;

    private HeldWalletLock(string connectionString)
    {
        _connectionString = connectionString;
        _connection = new SqlConnection(connectionString);
    }

    public static async Task<HeldWalletLock> AcquireAsync(ApiFactory factory, Guid walletId)
    {
        var held = new HeldWalletLock(ApiFactory.ConnectionStringFor(factory.DatabaseName));
        await held._connection.OpenAsync();
        held._sessionId = (short)(await held.ScalarAsync(held._connection, "SELECT @@SPID"))!;

        // HIGH: in a deadlock, SQL Server picks the API's request as the victim.
        await held.ExecuteAsync(
            "SET DEADLOCK_PRIORITY HIGH; BEGIN TRANSACTION");

        // Separate command: a parameterized one may not open a transaction and leave it open.
        await held.ExecuteAsync(
            // Balance is not in the PublicId index, so this locks the row itself and not only the index.
            "SELECT Balance FROM Wallets WITH (UPDLOCK, ROWLOCK) WHERE PublicId = @walletId",
            ("@walletId", walletId));
        return held;
    }

    /// <summary>Takes the lock on one more wallet in the same transaction.</summary>
    public Task AlsoLockAsync(Guid walletId) => ExecuteAsync(
        "SELECT Balance FROM Wallets WITH (UPDLOCK, ROWLOCK) WHERE PublicId = @walletId", ("@walletId", walletId));

    /// <summary>Runs SQL inside the transaction that holds the lock.</summary>
    public async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new SqlCommand(sql, _connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Waits until at least this many requests are queued in the database.</summary>
    public async Task WaitForBlockedRequestsAsync(int atLeast)
    {
        await using var observer = new SqlConnection(_connectionString);
        await observer.OpenAsync();

        var waiting = Stopwatch.StartNew();
        while (true)
        {
            // Requests waiting for this session, directly or behind another waiting request.
            var blocked = (int)(await ScalarAsync(
                observer,
                "SELECT COUNT(*) FROM sys.dm_exec_requests " +
                $"WHERE database_id = DB_ID() AND blocking_session_id <> 0 AND session_id <> {_sessionId}"))!;
            if (blocked >= atLeast)
            {
                return;
            }

            Assert.True(waiting.Elapsed < TimeSpan.FromSeconds(20), $"Only {blocked} requests got blocked.");
            await Task.Delay(50);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await ExecuteAsync("IF @@TRANCOUNT > 0 ROLLBACK");
        await _connection.DisposeAsync();
    }

    private async Task<object?> ScalarAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }
}
