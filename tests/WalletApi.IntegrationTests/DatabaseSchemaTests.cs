using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WalletApi.Data;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class DatabaseSchemaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void The_migrations_match_the_model()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task The_database_refuses_a_negative_balance()
    {
        await factory.CreateClient().RegisterAsync(ApiClientExtensions.NewEmail());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var exception = await Assert.ThrowsAsync<SqlException>(
            () => db.Database.ExecuteSqlRawAsync("UPDATE Wallets SET Balance = -1"));

        Assert.Contains("CK_Wallets_Balance_NotNegative", exception.Message);
    }

    [Fact]
    public void A_short_signing_key_stops_the_startup()
    {
        using var api = factory.WithWebHostBuilder(builder => builder.UseSetting("Jwt:SigningKey", "too-short"));

        Assert.Throws<OptionsValidationException>(() => api.CreateClient());
    }
}
