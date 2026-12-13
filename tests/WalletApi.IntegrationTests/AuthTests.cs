using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WalletApi.Data;
using WalletApi.Domain;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string WrongPassword = "wrong-password";

    private async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task Registration_creates_a_user_with_an_empty_wallet()
    {
        var client = factory.CreateClient();

        var walletId = await client.SignUpAsync();
        var wallet = await client.GetWalletAsync();

        Assert.Equal(walletId, wallet!.WalletId);
        Assert.Equal(0, wallet.BalanceMinor);
        Assert.Equal("TRY", wallet.Currency);
    }

    [Fact]
    public async Task The_password_is_stored_only_as_a_hash()
    {
        var email = ApiClientExtensions.NewEmail();
        await factory.CreateClient().RegisterAsync(email);

        var user = await QueryAsync(db => db.Users.SingleAsync(user => user.Email == email));

        Assert.NotEmpty(user.PasswordHash);
        Assert.DoesNotContain(ApiClientExtensions.Password, user.PasswordHash);
    }

    [Fact]
    public async Task The_same_email_cannot_register_twice_even_with_different_casing()
    {
        var client = factory.CreateClient();
        var email = ApiClientExtensions.NewEmail();
        await client.RegisterAsync(email);

        var second = await client.RegisterAsync($"  {email.ToUpperInvariant()}");

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(1, await QueryAsync(db => db.Wallets.CountAsync(wallet => wallet.User.Email == email)));
    }

    [Fact]
    public async Task Parallel_registrations_create_exactly_one_account()
    {
        var client = factory.CreateClient();
        var email = ApiClientExtensions.NewEmail();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.RegisterAsync(email)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(9, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await QueryAsync(db => db.Wallets.CountAsync(wallet => wallet.User.Email == email)));
    }

    [Theory]
    [InlineData("not-an-email", "Correct-horse-1")]
    [InlineData("", "Correct-horse-1")]
    [InlineData("short@example.com", "1234567")]
    public async Task Invalid_registrations_are_rejected(string email, string password)
    {
        var response = await factory.CreateClient().RegisterAsync(email, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_unknown_email_and_locked_account_look_the_same()
    {
        var client = factory.CreateClient();
        var email = ApiClientExtensions.NewEmail();
        await client.RegisterAsync(email);

        var wrongPassword = await client.LoginAsync(email, WrongPassword);
        var unknownEmail = await client.LoginAsync(ApiClientExtensions.NewEmail());
        for (var i = 0; i < User.MaxFailedLogins; i++)
        {
            await client.LoginAsync(email, WrongPassword);
        }

        var locked = await client.LoginAsync(email);

        foreach (var response in new[] { wrongPassword, unknownEmail, locked })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
            Assert.Equal("Login failed.", problem!.Title);
            Assert.Null(problem.Detail);
        }
    }

    [Fact]
    public async Task A_successful_login_resets_the_failed_attempt_counter()
    {
        var client = factory.CreateClient();
        var email = ApiClientExtensions.NewEmail();
        await client.RegisterAsync(email);

        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < User.MaxFailedLogins - 1; i++)
            {
                await client.LoginAsync(email, WrongPassword);
            }

            Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(email)).StatusCode);
        }
    }

    [Fact]
    public async Task The_lockout_ends_after_fifteen_minutes()
    {
        var clock = new AdjustableClock();
        await using var api = clock.ApplyTo(factory);
        var client = api.CreateClient();
        var email = ApiClientExtensions.NewEmail();
        await client.RegisterAsync(email);
        for (var i = 0; i < User.MaxFailedLogins; i++)
        {
            await client.LoginAsync(email, WrongPassword);
        }

        clock.Advance(User.LockoutDuration - TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(email)).StatusCode);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(email)).StatusCode);
    }

    [Fact]
    public async Task Parallel_guesses_cannot_get_around_the_lockout()
    {
        var client = factory.CreateClient();
        var email = ApiClientExtensions.NewEmail();
        await client.RegisterAsync(email);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.LoginAsync(email, WrongPassword)));

        var user = await QueryAsync(db => db.Users.SingleAsync(user => user.Email == email));
        Assert.Equal(User.MaxFailedLogins, user.FailedLoginCount);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(email)).StatusCode);
    }
}
