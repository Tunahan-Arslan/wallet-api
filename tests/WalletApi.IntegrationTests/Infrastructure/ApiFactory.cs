using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Data;
using WalletApi.Features.Auth;

namespace WalletApi.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the API against a real SQL Server. The server comes from TEST_SQLSERVER; each factory
/// creates its own uniquely named database and drops it when the tests are done.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public string DatabaseName { get; } = $"WalletApi_Test_{Guid.NewGuid():N}";

    /// <summary>Random per test run; no key is stored in the repository.</summary>
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionStringFor(DatabaseName));
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        // High, so that only the rate limit tests run into the limit.
        builder.UseSetting(AuthSetup.PermitsPerMinuteKey, "10000");
    }

    public static string ConnectionStringFor(string database)
    {
        var server = Environment.GetEnvironmentVariable("TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server))
        {
            throw new InvalidOperationException(
                "Set the TEST_SQLSERVER environment variable to a SQL Server connection string " +
                "without a database name. The login needs permission to create databases.");
        }

        return new SqlConnectionStringBuilder(server) { InitialCatalog = database }.ConnectionString;
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        }

        await DisposeAsync();
    }
}
