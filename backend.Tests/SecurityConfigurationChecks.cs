using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TecNM.Api.Core.Security;
using TecNM.Api.Modules.Auth;

internal static class SecurityConfigurationChecks
{
    private const string ValidJwtSecret = "A9fK2mP7qR4tV8wX1yZ5bC3dE6gH0jL9nQ2sU5vW8xY1zA4c";
    private const string ValidApiKey = "K7pM2xR9vN4qT8wB1cD6fG3hJ5kL0mP2nQ8rS4tU7vW9xY1z";
    private const string ValidConnection = "Host=db;Port=5432;Database=tecnm_sspp;Username=tecnm_app;Password=Strong_Random_Password_2026!";

    public static void Run()
    {
        var prodEnv = new FakeHostEnvironment("Production");
        var devEnv = new FakeHostEnvironment("Development");

        // 1. Valid production configuration passes
        var valid = SecurityConfigurationValidator.Validate(BuildConfig(), prodEnv);
        if (valid.ConnectionString != ValidConnection || valid.AllowedOrigins.Length != 1)
            throw new Exception("Valid production security configuration failed.");

        // 2. Placeholder DB password rejected in Production
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["ConnectionStrings:DefaultConnection"] = "Host=db;Database=tecnm_sspp;Username=tecnm_app;Password=tecnm_dev_pass" }),
                prodEnv),
            "Production must reject tecnm_dev_pass in ConnectionString.");

        // 3. Placeholder JWT secret rejected in Production
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["Jwt:SecretKey"] = "TecNM_SSPP_Secret_Key_Dev_2026_Minimum_32_Bytes!" }),
                prodEnv),
            "Production must reject dev default JWT secret.");

        // 4. Short JWT secret rejected in any environment
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["Jwt:SecretKey"] = "too-short-secret" }),
                devEnv),
            "Short JWT secret must be rejected.");

        // 5. Enabled integration client with short API Key rejected
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new()
                {
                    ["Integration:Clients:0:Name"] = "servicios-escolares",
                    ["Integration:Clients:0:Key"] = "short-key",
                    ["Integration:Clients:0:Enabled"] = "true"
                }),
                devEnv),
            "Enabled integration client with short API key must be rejected.");

        // 6. Enabled integration client with placeholder key rejected in Production
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new()
                {
                    ["Integration:Clients:0:Name"] = "servicios-escolares",
                    ["Integration:Clients:0:Key"] = "dev-tecnm-sspp-integration-key-2026",
                    ["Integration:Clients:0:Enabled"] = "true"
                }),
                prodEnv),
            "Production must reject dev default integration API key.");

        // 7. Disabled integration client with empty key is allowed
        SecurityConfigurationValidator.Validate(
            BuildConfig(new()
            {
                ["Integration:Clients:0:Name"] = "",
                ["Integration:Clients:0:Key"] = "",
                ["Integration:Clients:0:Enabled"] = "false"
            }),
            prodEnv);

        // 8. Enabled integration client with valid 32+ byte random key passes in Production
        SecurityConfigurationValidator.Validate(
            BuildConfig(new()
            {
                ["Integration:Clients:0:Name"] = "servicios-escolares",
                ["Integration:Clients:0:Key"] = ValidApiKey,
                ["Integration:Clients:0:Enabled"] = "true"
            }),
            prodEnv);

        // 9. LoginControl partial configuration rejected
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["LoginControl:AuthorizeUrl"] = "https://login.tecnm-monclova.local/api/modules/authorize" }),
                devEnv),
            "Partial LoginControl configuration must be rejected.");

        // 10. LoginControl AllowInvalidServerCertificate rejected in Production
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["LoginControl:AllowInvalidServerCertificate"] = "true" }),
                prodEnv),
            "Production must reject LoginControl:AllowInvalidServerCertificate=true.");

        // 11. Valid LoginControl configuration passes in Production
        var withSso = SecurityConfigurationValidator.Validate(
            BuildConfig(new()
            {
                ["LoginControl:PortalUrl"] = "https://login.tecnm-monclova.local",
                ["LoginControl:AuthorizeUrl"] = "https://login.tecnm-monclova.local/api/modules/authorize",
                ["LoginControl:ExchangeUrl"] = "https://login.tecnm-monclova.local/api/modules/exchange",
                ["LoginControl:ModuleId"] = "22222222-2222-4222-8222-222222222222",
                ["LoginControl:ApiKey"] = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
            }),
            prodEnv);
        if (!withSso.LoginControl.IsConfigured)
            throw new Exception("Valid LoginControl configuration was not marked as configured.");
        if (withSso.LoginControl.ValidateSessionUrl != "https://login.tecnm-monclova.local/api/modules/validate-session")
            throw new Exception($"Expected derived ValidateSessionUrl, got '{withSso.LoginControl.ValidateSessionUrl}'.");

        // 12. Non-HTTPS ValidateSessionUrl rejected
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new()
                {
                    ["LoginControl:PortalUrl"] = "https://login.tecnm-monclova.local",
                    ["LoginControl:AuthorizeUrl"] = "https://login.tecnm-monclova.local/api/modules/authorize",
                    ["LoginControl:ExchangeUrl"] = "https://login.tecnm-monclova.local/api/modules/exchange",
                    ["LoginControl:ValidateSessionUrl"] = "http://login.tecnm-monclova.local/api/modules/validate-session",
                    ["LoginControl:ModuleId"] = "22222222-2222-4222-8222-222222222222",
                    ["LoginControl:ApiKey"] = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
                }),
                devEnv),
            "Non-HTTPS LoginControl:ValidateSessionUrl must be rejected.");

        // 13. Valid 1 and 2 SHA-256 pins pass in Production
        const string pin1 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        const string pin2 = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";
        var withPins = SecurityConfigurationValidator.Validate(
            BuildConfig(new()
            {
                ["LoginControl:PortalUrl"] = "https://login.example.edu.mx",
                ["LoginControl:AuthorizeUrl"] = "https://login.example.edu.mx/api/modules/authorize",
                ["LoginControl:ExchangeUrl"] = "https://host.docker.internal:7001/api/modules/exchange",
                ["LoginControl:ModuleId"] = "22222222-2222-4222-8222-222222222222",
                ["LoginControl:ApiKey"] = pin1,
                ["LoginControl:PinnedCertificateSha256"] = $"{pin1.ToUpperInvariant()},{pin2}"
            }),
            prodEnv);
        if (withPins.LoginControl.PinnedCertificateSha256 is not { Length: 2 })
            throw new Exception("Expected 2 normalized SHA-256 pins.");

        // 14. Malformed / duplicate / >2 pins rejected
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["LoginControl:PinnedCertificateSha256"] = "not-a-valid-sha256" }),
                prodEnv),
            "Malformed SHA-256 pin must be rejected.");
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["LoginControl:PinnedCertificateSha256"] = $"{pin1},{pin1}" }),
                prodEnv),
            "Duplicate SHA-256 pins must be rejected.");
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["LoginControl:PinnedCertificateSha256"] = $"{pin1},{pin2},{pin1}" }),
                prodEnv),
            "More than 2 SHA-256 pins must be rejected.");

        // 15. Mutual exclusion: AllowInvalidServerCertificate + PinnedCertificateSha256 rejected even in Dev
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new()
                {
                    ["LoginControl:AllowInvalidServerCertificate"] = "true",
                    ["LoginControl:PinnedCertificateSha256"] = pin1
                }),
                devEnv),
            "Combining AllowInvalidServerCertificate with PinnedCertificateSha256 must be rejected.");

        // 16. Non-existent TrustedCaCertPath rejected
        ExpectFailure(
            () => SecurityConfigurationValidator.Validate(
                BuildConfig(new() { ["LoginControl:TrustedCaCertPath"] = Path.Combine(Path.GetTempPath(), "non-existent-ca-12345.crt") }),
                prodEnv),
            "Missing TrustedCaCertPath must be rejected.");

        // 17. Direct TLS validator tests (Pinning: valid, wrong pin, expired cert, unauthorized host; CA: valid vs NameMismatch)
        RunTlsValidatorChecks();
    }

    private static void RunTlsValidatorChecks()
    {
        using var rsa = RSA.Create(2048);
        var now = DateTimeOffset.UtcNow;

        var validReq = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        validReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var validCert = validReq.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(30));
        var validHashHex = Convert.ToHexString(validCert.GetCertHash(HashAlgorithmName.SHA256)).ToLowerInvariant();

        var expiredReq = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var expiredCert = expiredReq.CreateSelfSigned(now.AddDays(-10), now.AddDays(-1));
        var expiredHashHex = Convert.ToHexString(expiredCert.GetCertHash(HashAlgorithmName.SHA256)).ToLowerInvariant();

        var pinnedOptions = new LoginControlOptions(
            IsConfigured: true,
            AuthorizeUrl: "https://localhost:5173/api/modules/authorize",
            ExchangeUrl: "https://host.docker.internal:7001/api/modules/exchange",
            ValidateSessionUrl: "https://host.docker.internal:7001/api/modules/validate-session",
            PortalUrl: "https://localhost:5173",
            ModuleId: Guid.Parse("22222222-2222-4222-8222-222222222222"),
            ApiKey: "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
            AllowInvalidServerCertificate: false,
            TrustedCaCertPath: null,
            PinnedCertificateSha256: [validHashHex, expiredHashHex]);

        var pinnedCallback = LoginControlTlsValidator.CreateValidationCallback(pinnedOptions)
            ?? throw new Exception("Pinned TLS callback must not be null.");

        using var allowedReq = new HttpRequestMessage(HttpMethod.Post, "https://host.docker.internal:7001/api/modules/exchange");
        using var otherHostReq = new HttpRequestMessage(HttpMethod.Post, "https://evil.example.com:7001/api/modules/exchange");

        if (!pinnedCallback(allowedReq, validCert, null, SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch))
            throw new Exception("Valid pinned certificate on allowed destination must be accepted.");

        if (pinnedCallback(otherHostReq, validCert, null, SslPolicyErrors.None))
            throw new Exception("Pinned certificate on non-configured destination must be rejected.");

        if (pinnedCallback(allowedReq, expiredCert, null, SslPolicyErrors.None))
            throw new Exception("Expired certificate must be rejected even when its SHA-256 matches.");

        var wrongPinOptions = pinnedOptions with { PinnedCertificateSha256 = ["ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff"] };
        var wrongPinCallback = LoginControlTlsValidator.CreateValidationCallback(wrongPinOptions)!;
        if (wrongPinCallback(allowedReq, validCert, null, SslPolicyErrors.None))
            throw new Exception("Certificate with non-matching SHA-256 pin must be rejected.");

        // Custom CA checks (Temp PEM file)
        var tempCaPath = Path.Combine(Path.GetTempPath(), $"tecnm-ca-test-{Guid.NewGuid():N}.crt");
        try
        {
            File.WriteAllText(tempCaPath, validCert.ExportCertificatePem());
            var caOptions = pinnedOptions with { TrustedCaCertPath = tempCaPath, PinnedCertificateSha256 = null };
            var caCallback = LoginControlTlsValidator.CreateValidationCallback(caOptions)
                ?? throw new Exception("Custom CA callback must not be null.");

            if (!caCallback(allowedReq, validCert, null, SslPolicyErrors.RemoteCertificateChainErrors))
                throw new Exception("Valid certificate chained to mounted CA must be accepted.");

            if (caCallback(allowedReq, validCert, null, SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch))
                throw new Exception("Custom CA mode must reject RemoteCertificateNameMismatch without fallback.");
        }
        finally
        {
            if (File.Exists(tempCaPath)) File.Delete(tempCaPath);
        }
    }

    private static IConfiguration BuildConfig(Dictionary<string, string?>? overrides = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = ValidConnection,
            ["Jwt:SecretKey"] = ValidJwtSecret,
            ["Jwt:Issuer"] = "TecNM.Api",
            ["Jwt:Audience"] = "TecNM.Frontend",
            ["Jwt:LifetimeHours"] = "8",
            ["Cors:AllowedOrigin"] = "https://sspp.itsm.edu.mx"
        };

        if (overrides is not null)
        {
            foreach (var pair in overrides)
            {
                values[pair.Key] = pair.Value;
            }
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static void ExpectFailure(Action action, string message)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        throw new Exception(message);
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "TecNM.Api.Tests";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
