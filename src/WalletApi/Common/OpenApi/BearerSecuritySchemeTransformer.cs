using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace WalletApi.Common.OpenApi;

/// <summary>
/// Adds a "Bearer" security scheme to the OpenAPI document, so Swagger UI shows an
/// "Authorize" button and sends the token in the Authorization header.
/// </summary>
public class BearerSecuritySchemeTransformer : IOpenApiDocumentTransformer
{
    public const string SchemeName = "Bearer";

    public Task TransformAsync(
        OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Paste the accessToken returned by POST /api/auth/login (without the 'Bearer ' prefix).",
        };

        // Applied to all operations; anonymous endpoints simply ignore the header.
        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(SchemeName, document)] = [],
        });

        return Task.CompletedTask;
    }
}
