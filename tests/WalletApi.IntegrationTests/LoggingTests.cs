using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Data;
using WalletApi.Features.Auth;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class LoggingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Repeated_keys_and_taken_emails_are_not_logged_as_errors()
    {
        var logs = new CapturedLogs();
        await using var api = logs.ApplyTo(factory);
        var client = api.CreateClient();
        await client.SignUpAsync();
        var key = MoneyExtensions.NewKey();
        var email = ApiClientExtensions.NewEmail();
        await client.RegisterAsync(email);

        // A replay, a reused key, parallel copies and a second registration: all expected.
        await client.DepositAsync(100, key);
        await client.DepositAsync(100, key);
        await client.DepositAsync(200, key);
        var parallelKey = MoneyExtensions.NewKey();
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.DepositAsync(5, parallelKey)));
        Assert.Equal(HttpStatusCode.Conflict, (await client.RegisterAsync(email)).StatusCode);

        Assert.Empty(logs.Errors);
        Assert.DoesNotContain(email, logs.AllText);
    }

    [Fact]
    public async Task Passwords_tokens_and_keys_are_never_logged()
    {
        var logs = new CapturedLogs();
        await using var api = logs.ApplyTo(factory);
        var client = api.CreateClient();
        var email = ApiClientExtensions.NewEmail();
        const string password = "Secret-password-7281";
        await client.RegisterAsync(email, password);
        await client.LoginAsync(email, "Wrong-password-9912");

        var login = await (await client.LoginAsync(email, password)).Content.ReadFromJsonAsync<LoginResponse>();
        client.UseToken(login!.AccessToken);
        await client.DepositAsync(100);

        Assert.NotEmpty(logs.Entries);
        foreach (var secret in new[] { password, "Wrong-password-9912", login.AccessToken, factory.SigningKey })
        {
            Assert.DoesNotContain(secret, logs.AllText);
        }
    }

    [Fact]
    public async Task A_real_database_failure_is_still_logged_as_an_error()
    {
        await using var broken = new ApiFactory();
        await broken.InitializeAsync();
        try
        {
            var logs = new CapturedLogs();
            await using var api = logs.ApplyTo(broken);
            var client = api.CreateClient();
            await client.SignUpAsync();
            using (var scope = broken.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
                    "CREATE TRIGGER TR_Test_Fail ON LedgerEntries AFTER INSERT AS " +
                    "THROW 50001, 'injected-database-failure', 1;");
            }

            var response = await client.DepositAsync(100);

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Contains(logs.Errors, entry => entry.Text.Contains("injected-database-failure"));
            Assert.Contains(logs.Errors, entry => entry.Category.StartsWith("WalletApi.", StringComparison.Ordinal));
        }
        finally
        {
            await ((IAsyncLifetime)broken).DisposeAsync();
        }
    }
}
