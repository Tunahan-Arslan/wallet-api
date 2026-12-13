using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace WalletApi.Common;

/// <summary>
/// Answers 503 with Retry-After when SQL Server gave up on a request because of other requests
/// (deadlock, lock wait too long). The transaction is rolled back; sending the same request again with
/// the same Idempotency-Key is safe.
/// </summary>
public sealed class TransientDatabaseExceptionHandler(
    IProblemDetailsService problemDetails, ILogger<TransientDatabaseExceptionHandler> logger) : IExceptionHandler
{
    private const int CommandTimeout = -2;
    private const int Deadlock = 1205;
    private const int LockRequestTimeout = 1222;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (!IsTransient(exception))
        {
            return false;
        }

        logger.LogWarning(exception, "The database could not complete the request; answering 503.");
        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        httpContext.Response.Headers.RetryAfter = "1";

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "The service is busy. Try again.",
            },
        });
    }

    // Entity Framework wraps the SqlException, so look through the whole chain.
    private static bool IsTransient(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is SqlException { Number: CommandTimeout or Deadlock or LockRequestTimeout })
            {
                return true;
            }
        }

        return false;
    }
}
