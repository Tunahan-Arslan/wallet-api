using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Data;
using WalletApi.IntegrationTests.Infrastructure;
using Xunit.Abstractions;

namespace WalletApi.IntegrationTests;

public class ErrorResponseTests(ApiFactory factory, ITestOutputHelper output) : IClassFixture<ApiFactory>
{
    // Words that would tell a caller how the API is built.
    private static readonly string[] InternalDetails =
    [
        "Exception", "   at ", "StackTrace", "stackTrace", "SqlClient", "EntityFramework", "System.",
        "WalletApi.", "LedgerEntries", "Wallets", "SELECT ", "INSERT ", "injected-database-failure",
        "BytePositionInLine", "Program.cs", ".cs:line",
    ];

    private async Task AssertNothingInternalAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        output.WriteLine($"{(int)response.StatusCode} {body}");
        foreach (var detail in InternalDetails)
        {
            Assert.DoesNotContain(detail, body);
        }
    }

    [Theory]
    [InlineData("/api/wallet/deposits", "{")]
    [InlineData("/api/wallet/deposits", "not json")]
    [InlineData("/api/wallet/deposits", "[]")]
    [InlineData("/api/wallet/deposits", """{"amountMinor":"abc"}""")]
    [InlineData("/api/wallet/withdrawals", """{"amountMinor":12.5}""")]
    [InlineData("/api/transfers", """{"recipientWalletId":"x","amountMinor":1}""")]
    [InlineData("/api/auth/login", """{"email":1,"password":true}""")]
    [InlineData("/api/auth/register", "")]
    public async Task A_bad_request_body_reveals_nothing_about_the_code(string path, string body)
    {
        var client = factory.CreateClient();
        await client.SignUpAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", MoneyExtensions.NewKey());

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNothingInternalAsync(response);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task An_unexpected_failure_reveals_nothing_about_the_database(string environment)
    {
        await using var broken = new ApiFactory();
        await broken.InitializeAsync();
        try
        {
            await using var api = broken.WithWebHostBuilder(builder => builder.UseEnvironment(environment));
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
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            await AssertNothingInternalAsync(response);
        }
        finally
        {
            await ((IAsyncLifetime)broken).DisposeAsync();
        }
    }
}
