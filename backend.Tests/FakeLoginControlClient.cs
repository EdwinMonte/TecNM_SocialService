using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using TecNM.Api.Data;
using TecNM.Api.Modules.Auth;

internal sealed class FakeLoginControlClient : ILoginControlClient
{
    private readonly ConcurrentDictionary<string, LoginControlExchangeResult> _codes = new();
    private readonly ConcurrentDictionary<Guid, (Guid UserId, DateTimeOffset ExpiresAt)> _activeSessions = new();
    private readonly ConcurrentDictionary<Guid, byte> _revokedSessions = new();
    private volatile bool _simulateNetworkFailure;

    public Guid LastIssuedSessionId { get; private set; }

    public string IssueCode(LoginControlUser user, DateTimeOffset? sessionExpiresAt = null)
    {
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var session = new LoginControlSession(Guid.NewGuid(), sessionExpiresAt ?? DateTimeOffset.UtcNow.AddHours(8));
        LastIssuedSessionId = session.Id;
        _codes[code] = new LoginControlExchangeResult(true, 200, user, session, null);
        return code;
    }

    public string IssueErrorCode(int statusCode, string errorCode)
    {
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        _codes[code] = new LoginControlExchangeResult(false, statusCode, null, null, errorCode);
        return code;
    }

    public void RevokeSession(Guid sessionId) => _revokedSessions[sessionId] = 1;

    public void SetNetworkFailure(bool enabled) => _simulateNetworkFailure = enabled;

    public Task<LoginControlExchangeResult> ExchangeAsync(string code, CancellationToken cancellationToken)
    {
        if (_codes.TryRemove(code, out var result))
        {
            if (result.Success && result.User is not null && result.Session is not null)
            {
                _activeSessions[result.Session.Id] = (result.User.Id, result.Session.ExpiresAt);
            }

            return Task.FromResult(result);
        }

        return Task.FromResult(new LoginControlExchangeResult(false, 400, null, null, "invalid_code"));
    }

    public Task<bool> ValidateSessionAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        if (_simulateNetworkFailure || _revokedSessions.ContainsKey(sessionId))
        {
            return Task.FromResult(false);
        }

        if (!_activeSessions.TryGetValue(sessionId, out var active))
        {
            return Task.FromResult(false);
        }

        var valid = active.UserId == userId
            && active.ExpiresAt == expiresAt
            && active.ExpiresAt > DateTimeOffset.UtcNow;
        return Task.FromResult(valid);
    }
}

internal static class SsoTestAuth
{
    public static readonly LoginControlOptions TestOptions = new(
        IsConfigured: true,
        AuthorizeUrl: "https://login.tecnm-monclova.local/api/modules/authorize",
        ExchangeUrl: "https://login.tecnm-monclova.local/api/modules/exchange",
        ValidateSessionUrl: "https://login.tecnm-monclova.local/api/modules/validate-session",
        PortalUrl: "https://login.tecnm-monclova.local",
        ModuleId: Guid.Parse("22222222-2222-4222-8222-222222222222"),
        ApiKey: "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
        AllowInvalidServerCertificate: false);

    public static async Task SignInSeededAsync(WebApplicationFactory<TecNMDbContext> factory, HttpClient client, string usernameOrEmail)
    {
        var email = usernameOrEmail.Trim().ToLowerInvariant() switch
        {
            "jefa.vinculacion" => "vinculacion@monclova.tecnm.mx",
            "encargado.ss" => "servicio.social@monclova.tecnm.mx",
            "coord.practicas" => "arturo.martinez@monclova.tecnm.mx",
            var other => other
        };

        var fake = factory.Services.GetRequiredService<FakeLoginControlClient>();
        var id = DeterministicGuid(email);
        var identity = new LoginControlUser(id, "Usuario", "Prueba", null, null, email);
        var response = await ExecuteSsoHandshakeAsync(client, fake, identity);
        if (response.StatusCode != HttpStatusCode.Found || response.Headers.Location?.ToString() != "/")
        {
            throw new Exception($"SSO sign-in failed for {usernameOrEmail}: {(int)response.StatusCode} -> {response.Headers.Location}");
        }
    }

    public static async Task<HttpResponseMessage> ExecuteSsoHandshakeAsync(
        HttpClient client,
        FakeLoginControlClient fake,
        LoginControlUser identity)
    {
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var step1 = await client.GetAsync($"/auth/remote-login?ticket={ticket}");
        if (step1.StatusCode != HttpStatusCode.Found || step1.Headers.Location is null)
        {
            throw new Exception($"SSO step 1 failed: {(int)step1.StatusCode}");
        }

        if (!step1.Headers.TryGetValues("Referrer-Policy", out var refValues)
            || !refValues.Any(v => string.Equals(v, "no-referrer", StringComparison.OrdinalIgnoreCase)))
        {
            throw new Exception("SSO step 1 must emit Referrer-Policy: no-referrer.");
        }

        if (!step1.Headers.TryGetValues("Set-Cookie", out var setCookies)
            || !setCookies.Any(c => c.Contains("module_state=", StringComparison.Ordinal)
                && c.Contains("path=/auth/remote-login", StringComparison.OrdinalIgnoreCase)
                && c.Contains("httponly", StringComparison.OrdinalIgnoreCase)
                && c.Contains("secure", StringComparison.OrdinalIgnoreCase)))
        {
            throw new Exception("SSO step 1 must set HttpOnly Secure module_state cookie with Path=/auth/remote-login.");
        }

        var query = QueryHelpers.ParseQuery(step1.Headers.Location.Query);
        var state = query["state"].ToString();
        if (string.IsNullOrWhiteSpace(state))
        {
            throw new Exception("SSO step 1 did not emit state.");
        }

        var code = fake.IssueCode(identity);
        return await client.GetAsync($"/auth/remote-login?code={code}&state={Uri.EscapeDataString(state)}");
    }

    public static Guid DeterministicGuid(string key) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes("tecnm-sspp-test:" + key.Trim().ToLowerInvariant())));

    public static async Task VerifySsoAndUsersAsync(WebApplicationFactory<TecNMDbContext> factory)
    {
        var fake = factory.Services.GetRequiredService<FakeLoginControlClient>();

        using var anon = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var oldLogin = await anon.PostAsJsonAsync("/api/auth/login", new { username = "jefa.vinculacion", password = "TecNM-Demo-2026!" });
        if (oldLogin.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed))
            throw new Exception($"Legacy /api/auth/login must be removed, got {(int)oldLogin.StatusCode}.");

        // 1. Correlación inválida (sin cookie module_state) rechaza sin iniciar sesión
        var invalidCode = fake.IssueCode(new LoginControlUser(Guid.NewGuid(), "Intruso", "Prueba", null, null, "intruso@monclova.tecnm.mx"));
        var badState = await anon.GetAsync($"/auth/remote-login?code={invalidCode}&state=0123456789abcdef0123456789abcdef");
        if (badState.StatusCode != HttpStatusCode.Found || badState.Headers.Location?.ToString() != "/login?error=invalid_state")
            throw new Exception($"Expected invalid_state redirect, got {(int)badState.StatusCode} -> {badState.Headers.Location}");
        if ((await anon.GetAsync("/api/auth/me")).StatusCode != HttpStatusCode.Unauthorized)
            throw new Exception("Invalid state must not create a session.");

        // 1b. Ruta legada /api/auth/sso retirada (no debe responder 200/302)
        var legacySso = await anon.GetAsync("/api/auth/sso?ticket=0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef");
        if (legacySso.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Unauthorized))
            throw new Exception($"Legacy /api/auth/sso must be removed, got {(int)legacySso.StatusCode}.");

        // 2. Usuario nuevo desde LoginControl recibe estrictamente Rol 1 = default
        using var defaultClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var newEmail = $"nuevo.{Guid.NewGuid():N}"[..16] + "@monclova.tecnm.mx";
        var newIdentity = new LoginControlUser(Guid.NewGuid(), "Persona", "Nueva", "TecNM", null, newEmail);
        var defaultLogin = await ExecuteSsoHandshakeAsync(defaultClient, fake, newIdentity);
        if (defaultLogin.StatusCode != HttpStatusCode.Found || defaultLogin.Headers.Location?.ToString() != "/")
            throw new Exception($"Default user SSO failed: {(int)defaultLogin.StatusCode} -> {defaultLogin.Headers.Location}");

        var meDefault = await defaultClient.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var defaultRoles = meDefault.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToArray();
        if (defaultRoles.Length != 1 || defaultRoles[0] != "default")
            throw new Exception($"New SSO user must receive only role 'default', got [{string.Join(',', defaultRoles)}].");
        var newUserId = meDefault.GetProperty("id").GetInt64();

        foreach (var restricted in new[] { "/api/students", "/api/social-services", "/api/internships", "/api/users", "/api/roles", "/api/audit-logs" })
        {
            if ((await defaultClient.GetAsync(restricted)).StatusCode != HttpStatusCode.Forbidden)
                throw new Exception($"Default role must receive 403 on {restricted}.");
        }

        // 3. Módulo Users exclusivo de department_head: listar roles, filtrar default y promover
        using var head = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await SignInSeededAsync(factory, head, "jefa.vinculacion");
        var authOldLogin = await head.PostAsJsonAsync("/api/auth/login", new { username = "jefa.vinculacion", password = "TecNM-Demo-2026!" });
        if (authOldLogin.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed))
            throw new Exception($"Legacy /api/auth/login must return 404/405 for authenticated caller, got {(int)authOldLogin.StatusCode}.");

        using var ss = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await SignInSeededAsync(factory, ss, "encargado.ss");
        if ((await ss.GetAsync("/api/users")).StatusCode != HttpStatusCode.Forbidden)
            throw new Exception("Non-department_head must not access /api/users.");

        var rolesList = await head.GetFromJsonAsync<JsonElement>("/api/roles");
        var role1 = rolesList.EnumerateArray().Single(r => r.GetProperty("id").GetInt64() == 1);
        if (role1.GetProperty("name").GetString() != "default")
            throw new Exception("Role id=1 must be 'default'.");

        var pendingDefaults = await head.GetFromJsonAsync<JsonElement>($"/api/users?role=default&search={Uri.EscapeDataString(newEmail)}");
        if (pendingDefaults.GetProperty("totalItems").GetInt32() != 1)
            throw new Exception("Filter role=default did not return newly provisioned SSO user.");

        var promote = await head.PutAsJsonAsync($"/api/users/{newUserId}", new
        {
            email = newEmail,
            firstName = "Persona",
            firstSurname = "Nueva",
            secondSurname = "TecNM",
            roles = new[] { "social_service_officer" }
        });
        promote.EnsureSuccessStatusCode();

        // El cambio de rol incrementa session_version -> invalida el JWT anterior inmediatamente
        if ((await defaultClient.GetAsync("/api/auth/me")).StatusCode != HttpStatusCode.Unauthorized)
            throw new Exception("Role promotion must revoke previous JWT via session_version.");

        // Al volver a ingresar por SSO conserva su nuevo rol social_service_officer
        var reLogin = await ExecuteSsoHandshakeAsync(defaultClient, fake, newIdentity);
        if (reLogin.StatusCode != HttpStatusCode.Found || reLogin.Headers.Location?.ToString() != "/")
            throw new Exception("Promoted user SSO re-login failed.");
        var promotedSessionId = fake.LastIssuedSessionId;
        var mePromoted = await defaultClient.GetFromJsonAsync<JsonElement>("/api/auth/me");
        if (!mePromoted.GetProperty("roles").EnumerateArray().Any(r => r.GetString() == "social_service_officer"))
            throw new Exception("Promoted user did not retain social_service_officer role.");

        // Fail-closed ante fallo de red con LoginControl
        fake.SetNetworkFailure(true);
        try
        {
            if ((await defaultClient.GetAsync("/api/auth/me")).StatusCode != HttpStatusCode.Unauthorized)
                throw new Exception("Network failure to LoginControl validate-session must fail closed with 401.");
        }
        finally
        {
            fake.SetNetworkFailure(false);
        }
        if ((await defaultClient.GetAsync("/api/auth/me")).StatusCode != HttpStatusCode.OK)
            throw new Exception("Session should remain valid once LoginControl connectivity is restored.");

        // Revocación central en LoginControl invalida inmediatamente la sesión en SSPP
        fake.RevokeSession(promotedSessionId);
        if ((await defaultClient.GetAsync("/api/auth/me")).StatusCode != HttpStatusCode.Unauthorized)
            throw new Exception("Central session revocation must immediately return 401 on protected endpoints.");

        // Desactivar cuenta impide nuevo ingreso SSO
        (await head.PatchAsJsonAsync($"/api/users/{newUserId}/status", new { isActive = false })).EnsureSuccessStatusCode();
        using var inactiveClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var inactiveLogin = await ExecuteSsoHandshakeAsync(inactiveClient, fake, newIdentity);
        if (inactiveLogin.StatusCode != HttpStatusCode.Found || inactiveLogin.Headers.Location?.ToString() != "/login?error=inactive_account")
            throw new Exception($"Inactive account SSO must fail with inactive_account, got {inactiveLogin.Headers.Location}");

        // Auto-desactivación prohibida (422)
        var headMe = await head.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var headId = headMe.GetProperty("id").GetInt64();
        if ((await head.PatchAsJsonAsync($"/api/users/{headId}/status", new { isActive = false })).StatusCode != HttpStatusCode.UnprocessableEntity)
            throw new Exception("department_head must not deactivate self.");

        Console.WriteLine("SSO LoginControl handshake, default role (id=1), correlation rejection and Users CRUD checks passed.");
    }
}
