using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace WalletApi.Data;

/// <summary>
/// Logs failed database commands and saves in place of Entity Framework's own error entries, so that one
/// expected case can be left out: a unique index refusing a repeated Idempotency-Key or an e-mail that is
/// already registered. Both are normal answers of the API, and the second one would put an e-mail address
/// into the log. Every other failure is logged as an error.
/// </summary>
public sealed class DatabaseFailureLog(ILogger<DatabaseFailureLog> logger)
    : IDbCommandInterceptor, ISaveChangesInterceptor
{
    private static readonly string[] ExpectedDuplicates =
        ["IX_Transactions_InitiatorUserId_IdempotencyKey", "IX_Users_Email"];

    public void CommandFailed(DbCommand command, CommandErrorEventData eventData) =>
        Log(eventData.Exception, "Database command failed.");

    public Task CommandFailedAsync(
        DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Log(eventData.Exception, "Database command failed.");
        return Task.CompletedTask;
    }

    public void SaveChangesFailed(DbContextErrorEventData eventData) =>
        Log(eventData.Exception, "Saving changes to the database failed.");

    public Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Log(eventData.Exception, "Saving changes to the database failed.");
        return Task.CompletedTask;
    }

    private void Log(Exception exception, string message)
    {
        if (!IsExpected(exception))
        {
            logger.LogError(exception, "{Failure}", message);
        }
    }

    private static bool IsExpected(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is SqlException { Number: 2601 or 2627 } duplicate)
            {
                return ExpectedDuplicates.Any(index => duplicate.Message.Contains(index, StringComparison.Ordinal));
            }
        }

        return false;
    }
}
