using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using TecNM.Api.Core.Security;
using TecNM.Api.Data;

internal static class IntegrationApiChecks
{
    private const string ValidReadKey = "test-institutional-read-key-2026-secure";
    private const string NoScopeKey = "test-institutional-noscope-key-2026";
    private const string DisabledKey = "test-institutional-disabled-key-2026";

    public static async Task RunAsync()
    {
        var connection = Environment.GetEnvironmentVariable("DOCUMENT_TEST_CONNECTION");
        if (string.IsNullOrEmpty(connection))
        {
            Console.WriteLine("Integration API HTTP checks skipped: isolated PostgreSQL required.");
            return;
        }

        if (new NpgsqlConnectionStringBuilder(connection).Database != "document_checks")
        {
            throw new Exception("Isolated database required for IntegrationApiChecks.");
        }

        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", connection);
        Environment.SetEnvironmentVariable("Jwt__SecretKey", "document-tests-only-signing-key-at-least-32-bytes");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "document-tests");
        Environment.SetEnvironmentVariable("Jwt__Audience", "document-tests");
        Environment.SetEnvironmentVariable("Jwt__LifetimeHours", "8");
        Environment.SetEnvironmentVariable("Cors__AllowedOrigin", "https://localhost");
        Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_TECNM_API", Path.GetFullPath("backend"));

        using var factory = new WebApplicationFactory<TecNMDbContext>().WithWebHostBuilder(builder =>
            builder.UseContentRoot(Path.GetFullPath("backend"))
                .UseEnvironment("Testing")
                .ConfigureLogging(logging => logging.ClearProviders())
                .ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["OpenApi:ExposePublicSpec"] = "true",
                        ["OpenApi:ExposeInternalSpec"] = "false",
                        ["Integration:Clients:0:Name"] = "servicios-escolares-test",
                        ["Integration:Clients:0:Key"] = ValidReadKey,
                        ["Integration:Clients:0:Enabled"] = "true",
                        ["Integration:Clients:0:Scopes:0"] = ApiKeyAuthenticationDefaults.ReadScope,
                        ["Integration:Clients:1:Name"] = "cliente-sin-scope",
                        ["Integration:Clients:1:Key"] = NoScopeKey,
                        ["Integration:Clients:1:Enabled"] = "true",
                        ["Integration:Clients:1:Scopes:0"] = "other.scope",
                        ["Integration:Clients:2:Name"] = "cliente-deshabilitado",
                        ["Integration:Clients:2:Key"] = DisabledKey,
                        ["Integration:Clients:2:Enabled"] = "false",
                        ["Integration:Clients:2:Scopes:0"] = ApiKeyAuthenticationDefaults.ReadScope
                    });
                }));

        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        // 1. OpenAPI & Swagger checks
        var openApiRes = await client.GetAsync("/openapi/v1-institutional.json");
        Expect(openApiRes, HttpStatusCode.OK, "Public OpenAPI spec must be accessible");
        var openApiJson = await openApiRes.Content.ReadFromJsonAsync<JsonElement>();
        Check(openApiJson.TryGetProperty("openapi", out _), "OpenAPI version property missing");
        var paths = openApiJson.GetProperty("paths");
        var pathKeys = paths.EnumerateObject().Select(p => p.Name).ToList();
        Check(pathKeys.Count == 5, $"Expected 5 institutional paths in OpenAPI, found {pathKeys.Count}");
        Check(pathKeys.All(p => p.StartsWith("/api/v1/institutional/", StringComparison.Ordinal)),
            "OpenAPI v1-institutional document leaked non-institutional paths");
        Check(
            openApiJson.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("ApiKey", out var scheme)
            && scheme.GetProperty("name").GetString() == ApiKeyAuthenticationDefaults.HeaderName,
            "OpenAPI spec must declare X-Api-Key security scheme");

        var swaggerRes = await client.GetAsync("/swagger/index.html");
        Expect(swaggerRes, HttpStatusCode.OK, "Swagger UI must be accessible");

        var internalOpenApiRes = await client.GetAsync("/openapi/internal.json");
        Expect(internalOpenApiRes, HttpStatusCode.NotFound, "Internal OpenAPI spec must not be exposed outside Development");

        // 2. Authentication & isolation checks
        var missingKeyRes = await client.GetAsync("/api/v1/institutional/periods");
        Expect(missingKeyRes, HttpStatusCode.Unauthorized, "Missing X-Api-Key must return 401");
        Check(missingKeyRes.Content.Headers.ContentType?.MediaType == "application/problem+json",
            "401 response must be RFC 7807 ProblemDetails");

        using (var badReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/institutional/periods"))
        {
            badReq.Headers.Add(ApiKeyAuthenticationDefaults.HeaderName, "wrong-key");
            Expect(await client.SendAsync(badReq), HttpStatusCode.Unauthorized, "Invalid X-Api-Key must return 401");
        }

        using (var disabledReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/institutional/periods"))
        {
            disabledReq.Headers.Add(ApiKeyAuthenticationDefaults.HeaderName, DisabledKey);
            Expect(await client.SendAsync(disabledReq), HttpStatusCode.Unauthorized, "Disabled client key must return 401");
        }

        using (var noScopeReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/institutional/periods"))
        {
            noScopeReq.Headers.Add(ApiKeyAuthenticationDefaults.HeaderName, NoScopeKey);
            Expect(await client.SendAsync(noScopeReq), HttpStatusCode.Forbidden, "Client without sspp.read scope must return 403");
        }

        // Isolation: valid API key cannot call internal SPA endpoint
        using (var internalReq = new HttpRequestMessage(HttpMethod.Get, "/api/students"))
        {
            internalReq.Headers.Add(ApiKeyAuthenticationDefaults.HeaderName, ValidReadKey);
            Expect(await client.SendAsync(internalReq), HttpStatusCode.Unauthorized, "API key must not grant access to internal endpoints");
        }

        // Isolation: authenticated SPA cookie cannot call institutional endpoint
        using var spaClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var loginRes = await spaClient.PostAsJsonAsync("/api/auth/login", new { identifier = "jefa.vinculacion", password = "Password123!" });
        if (loginRes.IsSuccessStatusCode)
        {
            Expect(await spaClient.GetAsync("/api/v1/institutional/periods"), HttpStatusCode.Unauthorized,
                "SPA cookie session must not grant access to institutional API");
        }

        // 3. Functional endpoint checks with valid API key
        using var apiClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        apiClient.DefaultRequestHeaders.Add(ApiKeyAuthenticationDefaults.HeaderName, ValidReadKey);

        var periodsRes = await apiClient.GetAsync("/api/v1/institutional/periods");
        Expect(periodsRes, HttpStatusCode.OK, "GET /periods must succeed");
        var periods = await periodsRes.Content.ReadFromJsonAsync<JsonElement>();
        Check(periods.ValueKind == JsonValueKind.Array && periods.GetArrayLength() > 0, "Expected at least one seeded period");
        var firstPeriodCode = periods[0].GetProperty("code").GetString()!;

        string existingControlNumber;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TecNMDbContext>();
            existingControlNumber = await db.Students
                .AsNoTracking()
                .Where(s => s.DeletedAt == null)
                .OrderBy(s => s.Id)
                .Select(s => s.ControlNumber)
                .FirstAsync();
        }

        var accredRes = await apiClient.GetAsync($"/api/v1/institutional/students/{existingControlNumber}/accreditation");
        Expect(accredRes, HttpStatusCode.OK, "GET /students/{controlNumber}/accreditation must succeed");
        var accredJson = await accredRes.Content.ReadFromJsonAsync<JsonElement>();
        Check(accredJson.GetProperty("controlNumber").GetString() == existingControlNumber, "Control number mismatch");
        Check(!accredJson.TryGetProperty("personalEmail", out _), "PII personalEmail must not be exposed");
        Check(!accredJson.TryGetProperty("phoneNumber", out _), "PII phoneNumber must not be exposed");
        Check(!accredJson.TryGetProperty("imssValidityFileUrl", out _), "Internal file path must not be exposed");
        Check(!accredJson.TryGetProperty("passwordHash", out _), "passwordHash must not be exposed");

        var notFoundRes = await apiClient.GetAsync("/api/v1/institutional/students/NOEXISTE999/accreditation");
        Expect(notFoundRes, HttpStatusCode.NotFound, "Unknown control number must return 404");

        var releasesRes = await apiClient.GetAsync("/api/v1/institutional/releases?page=1&pageSize=10");
        Expect(releasesRes, HttpStatusCode.OK, "GET /releases must succeed");
        var releasesJson = await releasesRes.Content.ReadFromJsonAsync<JsonElement>();
        Check(releasesJson.TryGetProperty("items", out _) && releasesJson.TryGetProperty("totalItems", out _),
            "Releases must return PagedResponse");

        Expect(await apiClient.GetAsync("/api/v1/institutional/releases?tramiteType=invalid"),
            HttpStatusCode.BadRequest, "Invalid tramiteType must return 400");
        Expect(await apiClient.GetAsync("/api/v1/institutional/releases?releasedFrom=2026-12-01&releasedTo=2026-01-01"),
            HttpStatusCode.BadRequest, "Inverted date range must return 400");

        var companiesRes = await apiClient.GetAsync("/api/v1/institutional/companies?onlyWithActiveAgreement=false&page=1&pageSize=10");
        Expect(companiesRes, HttpStatusCode.OK, "GET /companies must succeed");
        Expect(await apiClient.GetAsync("/api/v1/institutional/companies?sector=invalid"),
            HttpStatusCode.BadRequest, "Invalid sector must return 400");

        var indicatorsRes = await apiClient.GetAsync($"/api/v1/institutional/indicators?periodCode={Uri.EscapeDataString(firstPeriodCode)}");
        Expect(indicatorsRes, HttpStatusCode.OK, "GET /indicators with valid periodCode must succeed");
        var indicatorsJson = await indicatorsRes.Content.ReadFromJsonAsync<JsonElement>();
        Check(indicatorsJson.GetProperty("periodCode").GetString() == firstPeriodCode, "Indicators periodCode mismatch");
        Check(indicatorsJson.TryGetProperty("socialService", out _) && indicatorsJson.TryGetProperty("internship", out _),
            "Indicators must include socialService and internship breakdowns");

        Expect(await apiClient.GetAsync("/api/v1/institutional/indicators?periodCode=NO-EXISTE"),
            HttpStatusCode.NotFound, "Unknown periodCode must return 404");

        Console.WriteLine("Integration API checks passed.");
    }

    private static void Expect(HttpResponseMessage response, HttpStatusCode expected, string message)
    {
        if (response.StatusCode != expected)
        {
            var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            throw new Exception($"{message}: expected {(int)expected} ({expected}), got {(int)response.StatusCode} ({response.StatusCode}). Body: {body}");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }
}
