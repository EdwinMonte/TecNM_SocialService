using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using TecNM.Api.Core.Security;

namespace TecNM.Api.Core.OpenApi;

public static class OpenApiSetup
{
    public const string InstitutionalDocumentName = "v1-institutional";
    public const string InternalDocumentName = "internal";

    public static IServiceCollection AddTecNmOpenApi(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var exposePublic = configuration.GetValue("OpenApi:ExposePublicSpec", true);
        var exposeInternal = environment.IsDevelopment()
            || configuration.GetValue("OpenApi:ExposeInternalSpec", false);

        if (exposePublic)
        {
            services.AddOpenApi(InstitutionalDocumentName, options =>
            {
                options.ShouldInclude = description =>
                    string.Equals(description.GroupName, InstitutionalDocumentName, StringComparison.OrdinalIgnoreCase);

                options.AddDocumentTransformer((document, _, _) =>
                {
                    document.Info = new OpenApiInfo
                    {
                        Title = "TecNM SSPP — API de Integración Institucional",
                        Version = "1.0.0",
                        Description =
                            "API RESTful de solo lectura para que otros módulos institucionales (Servicios Escolares, Titulación, Residencias Profesionales, Planeación y SIE) consulten datos del dominio de Servicio Social y Prácticas Profesionales. Requiere autenticación mediante encabezado X-Api-Key."
                    };

                    document.Components ??= new OpenApiComponents();
                    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                    document.Components.SecuritySchemes[ApiKeyAuthenticationDefaults.AuthenticationScheme] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.ApiKey,
                        In = ParameterLocation.Header,
                        Name = ApiKeyAuthenticationDefaults.HeaderName,
                        Description = "Llave institucional asignada al módulo consumidor (encabezado X-Api-Key)."
                    };

                    document.Security ??= [];
                    document.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(ApiKeyAuthenticationDefaults.AuthenticationScheme, document)] = []
                    });

                    return Task.CompletedTask;
                });
            });
        }

        if (exposeInternal)
        {
            services.AddOpenApi(InternalDocumentName, options =>
            {
                options.ShouldInclude = description =>
                    !string.Equals(description.GroupName, InstitutionalDocumentName, StringComparison.OrdinalIgnoreCase);

                options.AddDocumentTransformer((document, _, _) =>
                {
                    document.Info = new OpenApiInfo
                    {
                        Title = "TecNM SSPP — API Interna (SPA)",
                        Version = "internal",
                        Description = "Endpoints internos consumidos por el frontend Vue 3 mediante cookie HttpOnly auth_token. Disponible únicamente en entorno de desarrollo."
                    };

                    document.Components ??= new OpenApiComponents();
                    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                    document.Components.SecuritySchemes["CookieAuth"] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.ApiKey,
                        In = ParameterLocation.Cookie,
                        Name = "auth_token",
                        Description = "Cookie HttpOnly emitida por POST /api/auth/login."
                    };

                    return Task.CompletedTask;
                });
            });
        }

        return services;
    }

    public static WebApplication UseTecNmSwaggerUi(this WebApplication app)
    {
        var exposePublic = app.Configuration.GetValue("OpenApi:ExposePublicSpec", true);
        var exposeInternal = app.Environment.IsDevelopment()
            || app.Configuration.GetValue("OpenApi:ExposeInternalSpec", false);

        if (exposePublic || exposeInternal)
        {
            app.UseSwaggerUI(options =>
            {
                options.RoutePrefix = "swagger";
                options.DocumentTitle = "TecNM SSPP — Documentación OpenAPI";

                if (exposePublic)
                {
                    options.SwaggerEndpoint(
                        $"/openapi/{InstitutionalDocumentName}.json",
                        "API de Integración Institucional (v1)");
                }

                if (exposeInternal)
                {
                    options.SwaggerEndpoint(
                        $"/openapi/{InternalDocumentName}.json",
                        "API Interna SPA (Development)");
                }
            });
        }

        return app;
    }

    public static WebApplication MapTecNmOpenApi(this WebApplication app)
    {
        var exposePublic = app.Configuration.GetValue("OpenApi:ExposePublicSpec", true);
        var exposeInternal = app.Environment.IsDevelopment()
            || app.Configuration.GetValue("OpenApi:ExposeInternalSpec", false);

        if (exposePublic || exposeInternal)
        {
            app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymous();
        }

        return app;
    }
}
