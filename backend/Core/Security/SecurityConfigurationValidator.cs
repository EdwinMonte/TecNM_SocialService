using System.Text;
using Microsoft.IdentityModel.Tokens;
using TecNM.Api.Modules.Auth;

namespace TecNM.Api.Core.Security;

public sealed record ValidatedSecurityConfiguration(
    string ConnectionString,
    string ReadOnlyConnectionString,
    bool UsesDedicatedReadReplica,
    int ReplicaMaxLagSeconds,
    int ReplicaFallbackSeconds,
    JwtSettings JwtSettings,
    string[] AllowedOrigins);

public static class SecurityConfigurationValidator
{
    public const int MinimumSecretBytes = 32;

    private static readonly string[] ForbiddenProductionFragments =
    [
        "tecnm_dev_pass",
        "TecNM_SSPP_Secret_Key_Dev_2026",
        "dev-tecnm-sspp-integration-key-2026",
        "CHANGE_ME",
        "reemplazar_con",
        "tu_password_aqui"
    ];

    public static ValidatedSecurityConfiguration Validate(IConfiguration configuration, IHostEnvironment environment)
    {
        var enforceStrictSecrets = !environment.IsDevelopment() && !environment.IsEnvironment("Testing");

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Falta ConnectionStrings__DefaultConnection en la configuración.");
        }

        if (enforceStrictSecrets && ContainsForbiddenPlaceholder(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings__DefaultConnection contiene credenciales de ejemplo o placeholder prohibidas en producción.");
        }

        var rawReadOnlyConnection = configuration.GetConnectionString("ReadOnlyConnection");
        var usesDedicatedReadReplica = !string.IsNullOrWhiteSpace(rawReadOnlyConnection)
            && !string.Equals(rawReadOnlyConnection.Trim(), connectionString.Trim(), StringComparison.Ordinal);
        var readOnlyConnectionString = usesDedicatedReadReplica ? rawReadOnlyConnection!.Trim() : connectionString;

        if (usesDedicatedReadReplica && enforceStrictSecrets && ContainsForbiddenPlaceholder(readOnlyConnectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings__ReadOnlyConnection contiene credenciales de ejemplo o placeholder prohibidas en producción.");
        }

        var replicaMaxLagSeconds = Math.Clamp(configuration.GetValue<int?>("Database:ReplicaMaxLagSeconds") ?? 30, 1, 3600);
        var replicaFallbackSeconds = Math.Clamp(configuration.GetValue<int?>("Database:ReplicaFallbackSeconds") ?? 30, 5, 600);

        var secret = configuration["Jwt:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < MinimumSecretBytes)
        {
            throw new InvalidOperationException(
                $"Jwt__SecretKey es obligatorio y debe contener al menos {MinimumSecretBytes} bytes UTF-8.");
        }

        if (enforceStrictSecrets && ContainsForbiddenPlaceholder(secret))
        {
            throw new InvalidOperationException(
                "Jwt__SecretKey contiene un valor de desarrollo o placeholder prohibido en producción.");
        }

        var issuer = configuration["Jwt:Issuer"];
        var audience = configuration["Jwt:Audience"];
        var lifetimeHours = configuration.GetValue<int?>("Jwt:LifetimeHours");
        if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience) || lifetimeHours != 8)
        {
            throw new InvalidOperationException(
                "Jwt:Issuer, Jwt:Audience y Jwt:LifetimeHours=8 son obligatorios.");
        }

        var rawAllowedOrigins = configuration["Cors:AllowedOrigin"];
        var allowedOrigins = (rawAllowedOrigins ?? "")
            .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => o.TrimEnd('/'))
            .ToArray();

        if (allowedOrigins.Length == 0)
        {
            throw new InvalidOperationException(
                "Cors__AllowedOrigin es obligatorio.");
        }

        foreach (var origin in allowedOrigins)
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
                || (originUri.Scheme != Uri.UriSchemeHttps && !originUri.IsLoopback))
            {
                throw new InvalidOperationException(
                    $"El origen CORS '{origin}' debe ser un origen HTTPS absoluto o loopback local.");
            }
        }

        var integration = configuration.GetSection(IntegrationOptions.SectionName).Get<IntegrationOptions>();
        if (integration?.Clients is { Count: > 0 })
        {
            for (var i = 0; i < integration.Clients.Count; i++)
            {
                var client = integration.Clients[i];
                if (!client.Enabled)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(client.Name))
                {
                    throw new InvalidOperationException(
                        $"Integration:Clients:{i}:Name es obligatorio cuando el cliente está habilitado.");
                }

                if (string.IsNullOrWhiteSpace(client.Key) || Encoding.UTF8.GetByteCount(client.Key) < MinimumSecretBytes)
                {
                    throw new InvalidOperationException(
                        $"Integration:Clients:{i}:Key debe contener al menos {MinimumSecretBytes} bytes UTF-8 cuando el cliente está habilitado.");
                }

                if (enforceStrictSecrets && ContainsForbiddenPlaceholder(client.Key))
                {
                    throw new InvalidOperationException(
                        $"Integration:Clients:{i}:Key contiene una llave de desarrollo o placeholder prohibida en producción.");
                }
            }
        }

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var jwtSettings = new JwtSettings(issuer, audience, lifetimeHours.Value, signingKey);

        return new ValidatedSecurityConfiguration(
            connectionString,
            readOnlyConnectionString,
            usesDedicatedReadReplica,
            replicaMaxLagSeconds,
            replicaFallbackSeconds,
            jwtSettings,
            allowedOrigins);
    }

    private static bool ContainsForbiddenPlaceholder(string value)
    {
        return ForbiddenProductionFragments.Any(fragment =>
            value.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }
}
