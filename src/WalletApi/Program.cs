using Microsoft.EntityFrameworkCore;
using WalletApi.Common;
using WalletApi.Common.OpenApi;
using WalletApi.Data;
using WalletApi.Features.Auth;
using WalletApi.Features.Transfers;
using WalletApi.Features.Wallets;

var builder = WebApplication.CreateBuilder(args);

// Read inside the lambda, so that configuration added by the test host is seen.
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseSqlServer(services.GetRequiredService<IConfiguration>().GetConnectionString("Default")));

builder.Services.AddControllers();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TransientDatabaseExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddWalletAuth();
builder.Services.AddScoped<IdempotentTransactions>();
builder.Services.AddScoped<WalletOperations>();
builder.Services.AddScoped<TransferService>();
// Encrypts and signs the history cursor.
builder.Services.AddDataProtection();
builder.Services.AddSingleton<HistoryCursor>();
builder.Services.AddScoped<TransactionHistory>();

var app = builder.Build();

// Fail at startup with a clear message instead of on the first request.
if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Default")))
{
    throw new InvalidOperationException(
        "Connection string 'Default' is not set. Set it with user-secrets or the " +
        "ConnectionStrings__Default environment variable.");
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "wallet-api"));
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/api/health").AllowAnonymous();

app.Run();
