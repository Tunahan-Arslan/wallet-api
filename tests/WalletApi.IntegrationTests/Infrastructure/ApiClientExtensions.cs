using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using WalletApi.Features.Auth;
using WalletApi.Features.Wallets;

namespace WalletApi.IntegrationTests.Infrastructure;

public static class ApiClientExtensions
{
    public const string Password = "Correct-horse-1";

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@example.com";

    public static Task<HttpResponseMessage> RegisterAsync(
        this HttpClient client, string email, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password));

    public static Task<HttpResponseMessage> LoginAsync(
        this HttpClient client, string email, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));

    /// <summary>Registers a new user and puts their token on the client.</summary>
    public static async Task<Guid> SignUpAsync(this HttpClient client)
    {
        var email = NewEmail();
        var registered = await client.RegisterAsync(email);
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);

        var login = await (await client.LoginAsync(email)).Content.ReadFromJsonAsync<LoginResponse>();
        client.UseToken(login!.AccessToken);

        return (await registered.Content.ReadFromJsonAsync<RegisterResponse>())!.WalletId;
    }

    public static void UseToken(this HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public static Task<WalletResponse?> GetWalletAsync(this HttpClient client) =>
        client.GetFromJsonAsync<WalletResponse>("/api/wallet");
}
