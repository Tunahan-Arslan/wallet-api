using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using WalletApi.Common;
using WalletApi.Common.OpenApi;
using WalletApi.Data;
using WalletApi.Features.Auth;
using WalletApi.Features.Transfers;
using WalletApi.Features.Wallets;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DatabaseFailureLog>();
// Read inside the lambda, so that configuration added by the test host is seen.
builder.Services.AddDbContext<AppDbContext>((services, options) => options
    .UseSqlServer(services.GetRequiredService<IConfiguration>().GetConnectionString("Default"))
    // DatabaseFailureLog writes these two as errors itself, leaving out the expected duplicates.
    .ConfigureWarnings(warnings => warnings.Log(
        (RelationalEventId.CommandError, LogLevel.Debug), (CoreEventId.SaveChangesFailed, LogLevel.Debug)))
    .AddInterceptors(services.GetRequiredService<DatabaseFailureLog>()));

// Without this, a malformed body is answered with the parser's message, which names internal classes.
builder.Services.AddControllers()
    .AddJsonOptions(options => options.AllowInputFormatterExceptionMessages = false);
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
