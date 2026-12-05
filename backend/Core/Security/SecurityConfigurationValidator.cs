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
    string[] AllowedOrigins,
    LoginControlOptions LoginControl);

public static class SecurityConfigurationValidator
{
    public const int MinimumSecretBytes = 32;

    private static readonly string[] ForbiddenProductionFragments =
    [
        "tecnm_dev_pass",
        "TecNM_SSPP_Secret_Key_Dev_2026",
        "dev-tecnm-sspp-integration-key-2026",
        "CHANGE_ME",
        "REPLACE_ME",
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

        var rawAllowedOrigins = configuration["Cors:AllowedOrigins"] ?? configuration["Cors:AllowedOrigin"];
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

        var loginControl = ValidateLoginControl(configuration, enforceStrictSecrets);

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var jwtSettings = new JwtSettings(issuer, audience, lifetimeHours.Value, signingKey);

        return new ValidatedSecurityConfiguration(
            connectionString,
            readOnlyConnectionString,
            usesDedicatedReadReplica,
            replicaMaxLagSeconds,
            replicaFallbackSeconds,
            jwtSettings,
            allowedOrigins,
            loginControl);
    }

    private static LoginControlOptions ValidateLoginControl(IConfiguration configuration, bool enforceStrictSecrets)
    {
        var authorizeUrl = configuration["LoginControl:AuthorizeUrl"]?.Trim() ?? "";
        var exchangeUrl = configuration["LoginControl:ExchangeUrl"]?.Trim() ?? "";
        var validateSessionUrl = configuration["LoginControl:ValidateSessionUrl"]?.Trim() ?? "";
        var portalUrl = configuration["LoginControl:PortalUrl"]?.Trim() ?? "";
        var moduleIdText = configuration["LoginControl:ModuleId"]?.Trim() ?? "";
        var apiKey = configuration["LoginControl:ApiKey"]?.Trim() ?? "";
        var allowInvalidCert = configuration.GetValue<bool>("LoginControl:AllowInvalidServerCertificate");
        var trustedCaCertPath = configuration["LoginControl:TrustedCaCertPath"]?.Trim() ?? "";
        var rawPinnedSha256 = configuration["LoginControl:PinnedCertificateSha256"]?.Trim() ?? "";

        if (enforceStrictSecrets && allowInvalidCert)
        {
            throw new InvalidOperationException(
                "LoginControl__AllowInvalidServerCertificate no está permitido en producción.");
        }

        var hasTrustedCa = !string.IsNullOrWhiteSpace(trustedCaCertPath);
        var hasPinnedSha256 = !string.IsNullOrWhiteSpace(rawPinnedSha256);

        if (hasTrustedCa && hasPinnedSha256)
        {
            throw new InvalidOperationException(
                "No se puede configurar LoginControl:TrustedCaCertPath y LoginControl:PinnedCertificateSha256 simultáneamente.");
        }

        if (allowInvalidCert && (hasTrustedCa || hasPinnedSha256))
        {
            throw new InvalidOperationException(
                "LoginControl:AllowInvalidServerCertificate no puede combinarse con TrustedCaCertPath ni PinnedCertificateSha256.");
        }

        string[]? pinnedSha256 = null;
        if (hasPinnedSha256)
        {
            var rawPins = rawPinnedSha256.Split([',', ';'], StringSplitOptions.TrimEntries);
            if (rawPins.Length is 0 or > 2 || rawPins.Any(string.IsNullOrWhiteSpace))
            {
                throw new InvalidOperationException(
                    "LoginControl:PinnedCertificateSha256 debe contener 1 o 2 huellas SHA-256 válidas separadas por coma.");
            }

            var normalizedPins = new List<string>(rawPins.Length);
            foreach (var rawPin in rawPins)
            {
                var normalized = rawPin.Replace(":", "", StringComparison.Ordinal)
                    .Replace(" ", "", StringComparison.Ordinal)
                    .ToLowerInvariant();
                if (normalized.Length != 64 || !normalized.All(Uri.IsHexDigit))
                {
                    throw new InvalidOperationException(
                        "Cada huella en LoginControl:PinnedCertificateSha256 debe tener exactamente 64 caracteres hexadecimales.");
                }

                if (normalizedPins.Contains(normalized, StringComparer.Ordinal))
                {
                    throw new InvalidOperationException(
                        "LoginControl:PinnedCertificateSha256 no debe contener huellas duplicadas.");
                }

                normalizedPins.Add(normalized);
            }

            pinnedSha256 = [.. normalizedPins];
        }

        if (hasTrustedCa)
        {
            var certs = LoginControlTlsValidator.LoadCertificatesFromFile(trustedCaCertPath);
            foreach (var cert in certs)
            {
                cert.Dispose();
            }
        }

        var anyConfigured = !string.IsNullOrWhiteSpace(authorizeUrl)
            || !string.IsNullOrWhiteSpace(exchangeUrl)
            || !string.IsNullOrWhiteSpace(validateSessionUrl)
            || !string.IsNullOrWhiteSpace(portalUrl)
            || !string.IsNullOrWhiteSpace(moduleIdText)
            || !string.IsNullOrWhiteSpace(apiKey);

        if (!anyConfigured)
        {
            return LoginControlOptions.Unconfigured;
        }

        if (!IsHttpsUri(authorizeUrl) || !IsHttpsUri(exchangeUrl) || !IsHttpsUri(portalUrl))
        {
            throw new InvalidOperationException(
                "LoginControl:AuthorizeUrl, LoginControl:ExchangeUrl y LoginControl:PortalUrl deben ser URLs HTTPS absolutas.");
        }

        if (string.IsNullOrWhiteSpace(validateSessionUrl))
        {
            validateSessionUrl = DeriveValidateSessionUrl(exchangeUrl);
        }

        if (!IsHttpsUri(validateSessionUrl))
        {
            throw new InvalidOperationException(
                "LoginControl:ValidateSessionUrl debe ser una URL HTTPS absoluta.");
        }

        if (!Guid.TryParse(moduleIdText, out var moduleId) || moduleId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "LoginControl:ModuleId debe ser un UUID válido.");
        }

        if (apiKey.Length != 64 || !apiKey.All(Uri.IsHexDigit))
        {
            throw new InvalidOperationException(
                "LoginControl:ApiKey debe ser una llave hexadecimal de exactamente 64 caracteres.");
        }

        if (enforceStrictSecrets && ContainsForbiddenPlaceholder(apiKey))
        {
            throw new InvalidOperationException(
                "LoginControl:ApiKey contiene un valor de desarrollo o placeholder prohibido en producción.");
        }

        return new LoginControlOptions(
            IsConfigured: true,
            AuthorizeUrl: authorizeUrl,
            ExchangeUrl: exchangeUrl,
            ValidateSessionUrl: validateSessionUrl,
            PortalUrl: portalUrl.TrimEnd('/'),
            ModuleId: moduleId,
            ApiKey: apiKey,
            AllowInvalidServerCertificate: allowInvalidCert,
            TrustedCaCertPath: hasTrustedCa ? trustedCaCertPath : null,
            PinnedCertificateSha256: pinnedSha256);
    }

    private static string DeriveValidateSessionUrl(string exchangeUrl)
    {
        var trimmed = exchangeUrl.TrimEnd('/');
        if (trimmed.EndsWith("/exchange", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed[..^"/exchange".Length] + "/validate-session";
        }

        var uri = new Uri(exchangeUrl, UriKind.Absolute);
        return $"{uri.GetLeftPart(UriPartial.Authority)}/api/modules/validate-session";
    }

    private static bool IsHttpsUri(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static bool ContainsForbiddenPlaceholder(string value)
    {
        return ForbiddenProductionFragments.Any(fragment =>
            value.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }
}
