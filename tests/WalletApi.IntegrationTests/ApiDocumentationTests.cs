using System.Net;
using Microsoft.AspNetCore.Hosting;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class ApiDocumentationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Document = "/openapi/v1.json";
    private const string Ui = "/swagger/index.html";

    [Fact]
    public async Task The_document_and_swagger_ui_are_served_in_development()
    {
        await using var api = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Document)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Ui)).StatusCode);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Testing")]
    public async Task They_do_not_exist_anywhere_else(string environment)
    {
        await using var api = factory.WithWebHostBuilder(builder => builder.UseEnvironment(environment));
        var anonymous = api.CreateClient();
        var loggedIn = api.CreateClient();
        await loggedIn.SignUpAsync();

        foreach (var path in new[] { Document, Ui, "/swagger/swagger-ui.css" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await loggedIn.GetAsync(path)).StatusCode);
        }
    }
}
