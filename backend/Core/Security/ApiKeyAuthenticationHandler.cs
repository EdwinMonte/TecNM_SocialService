using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace TecNM.Api.Core.Security;

public static class ApiKeyAuthenticationDefaults
{
    public const string AuthenticationScheme = "ApiKey";
    public const string HeaderName = "X-Api-Key";
    public const string PolicyName = "InstitutionalRead";
    public const string ReconcilePolicyName = "InstitutionalReconcile";
    public const string ReadScope = "sspp.read";
    public const string ReconcileScope = "sspp.reconcile";
}

public sealed class IntegrationOptions
{
    public const string SectionName = "Integration";
    public List<IntegrationClientOptions> Clients { get; set; } = [];
}

public sealed class IntegrationClientOptions
{
    public string Name { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public List<string> Scopes { get; set; } = [];
}

public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptionsMonitor<IntegrationOptions> integrationOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyAuthenticationDefaults.HeaderName, out var headerValues))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var providedKey = headerValues.ToString().Trim();
        if (string.IsNullOrEmpty(providedKey))
        {
            return Task.FromResult(AuthenticateResult.Fail("API Key vacía."));
        }

        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(providedKey));
        IntegrationClientOptions? matchedClient = null;

        foreach (var client in integrationOptions.CurrentValue.Clients)
        {
            if (!client.Enabled || string.IsNullOrWhiteSpace(client.Key) || string.IsNullOrWhiteSpace(client.Name))
            {
                continue;
            }

            var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(client.Key));
            if (CryptographicOperations.FixedTimeEquals(providedHash, expectedHash))
            {
                matchedClient = client;
            }
        }

        if (matchedClient is null)
        {
            Logger.LogWarning(
                "Rejected institutional API Key request on {Path} (TraceId={TraceId})",
                Request.Path,
                Activity.Current?.Id ?? Context.TraceIdentifier);
            return Task.FromResult(AuthenticateResult.Fail("API Key inválida o cliente deshabilitado."));
        }

        var claims = new List<Claim>
        {
            new("sub", matchedClient.Name),
            new("client_name", matchedClient.Name),
            new("auth_type", "api_key")
        };

        foreach (var scope in matchedClient.Scopes.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            claims.Add(new Claim("scope", scope.Trim()));
        }

        var identity = new ClaimsIdentity(claims, ApiKeyAuthenticationDefaults.AuthenticationScheme, "client_name", "role");
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, ApiKeyAuthenticationDefaults.AuthenticationScheme);

        Logger.LogInformation(
            "Authenticated institutional client {ClientName} for {Method} {Path}",
            matchedClient.Name,
            Request.Method,
            Request.Path);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        await WriteProblemAsync(
            StatusCodes.Status401Unauthorized,
            "Autenticación requerida",
            "integration.unauthorized",
            $"Se requiere una llave válida en el encabezado {ApiKeyAuthenticationDefaults.HeaderName}.");
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        await WriteProblemAsync(
            StatusCodes.Status403Forbidden,
            "Acceso denegado",
            "integration.forbidden",
            "El cliente institucional no cuenta con el permiso requerido para consultar este recurso.");
    }

    private async Task WriteProblemAsync(int statusCode, string title, string code, string detail)
    {
        var traceId = Activity.Current?.Id ?? Context.TraceIdentifier;
        var problem = new ProblemDetails
        {
            Type = "about:blank",
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = Request.Path,
            Extensions =
            {
                ["code"] = code,
                ["traceId"] = traceId,
                ["errors"] = null
            }
        };

        Response.StatusCode = statusCode;
        await Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: Context.RequestAborted);
    }
}
