using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TecNM.Api.Core.Security;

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
