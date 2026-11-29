using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TecNM.Api.Core.Exceptions;
using TecNM.Api.Modules.Companies;

internal static class PostalCodeChecks
{
    public static async Task RunAsync()
    {
        // 1. Consulta exitosa + deduplicación de colonias + caché en memoria
        using (var cache = new MemoryCache(new MemoryCacheOptions()))
        {
            var handler = new StubHttpMessageHandler((request, _) =>
            {
                Check(request.RequestUri?.AbsolutePath == "/mx/25700", $"Unexpected path: {request.RequestUri}");
                const string json = """
                {
                  "country": "Mexico",
                  "country abbreviation": "MX",
                  "post code": "25700",
                  "places": [
                    { "place name": "Monclova Centro", "state": "Coahuila de Zaragoza", "state abbreviation": "COA" },
                    { "place name": "Zona Centro", "state": "Coahuila de Zaragoza", "state abbreviation": "COA" },
                    { "place name": "monclova centro", "state": "Coahuila de Zaragoza", "state abbreviation": "COA" }
                  ]
                }
                """;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });
            });

            var service = CreateService(handler, cache);
            var first = await service.LookupAsync(" 25700 ");
            Check(first.PostalCode == "25700", "Postal code should be trimmed");
            Check(first.Country == "Mexico", "Country mismatch");
            Check(first.State == "Coahuila de Zaragoza", "State mismatch");
            Check(first.StateAbbreviation == "COA", "State abbreviation mismatch");
            Check(first.Settlements.Count == 2 && first.Settlements[0] == "Monclova Centro" && first.Settlements[1] == "Zona Centro",
                "Settlements should be deduplicated case-insensitively");
            Check(first.Source == "zippopotam.us", "Source mismatch");
            Check(!first.FromCache, "First lookup must not come from cache");
            Check(handler.CallCount == 1, "First lookup must invoke upstream once");

            var second = await service.LookupAsync("25700");
            Check(second.FromCache, "Second lookup must come from cache");
            Check(second.State == first.State && second.Settlements.Count == 2, "Cached payload mismatch");
            Check(handler.CallCount == 1, "Cached lookup must not invoke upstream again");
        }

        // 2. Formato inválido -> 400 ValidationException sin llamadas HTTP
        using (var cache = new MemoryCache(new MemoryCacheOptions()))
        {
            var handler = new StubHttpMessageHandler((_, _) => throw new Exception("HTTP must not be called for invalid format"));
            var service = CreateService(handler, cache);
            foreach (var invalid in new[] { "", "1234", "123456", "25A00" })
            {
                try
                {
                    await service.LookupAsync(invalid);
                    throw new Exception($"Invalid postal code '{invalid}' accepted");
                }
                catch (ValidationException ex)
                {
                    Check(ex.StatusCode == 400 && ex.Errors is not null && ex.Errors.ContainsKey("postalCode"),
                        $"Expected 400 postalCode validation error for '{invalid}'");
                }
            }
            Check(handler.CallCount == 0, "Invalid format must never call upstream");
        }

        // 3. CP inexistente (404 upstream) -> NotFoundException companies.postal_code_not_found
        using (var cache = new MemoryCache(new MemoryCacheOptions()))
        {
            var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
            var service = CreateService(handler, cache);
            try
            {
                await service.LookupAsync("00000");
                throw new Exception("404 postal code should throw NotFoundException");
            }
            catch (NotFoundException ex)
            {
                Check(ex.StatusCode == 404 && ex.Code == "companies.postal_code_not_found",
                    $"Unexpected NotFoundException: {ex.StatusCode} {ex.Code}");
            }
        }

        // 4. Error 500, timeout y JSON inválido -> 503 ExternalServiceException
        foreach (var (name, factory) in new (string, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>)[]
        {
            ("upstream 500", (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError))),
            ("timeout", (_, _) => throw new TaskCanceledException("Simulated HTTP timeout")),
            ("network error", (_, _) => throw new HttpRequestException("Simulated DNS failure")),
            ("invalid json", (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{ invalid json", Encoding.UTF8, "application/json")
            }))
        })
        {
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var handler = new StubHttpMessageHandler(factory);
            var service = CreateService(handler, cache);
            try
            {
                await service.LookupAsync("64000");
                throw new Exception($"Scenario '{name}' should throw ExternalServiceException");
            }
            catch (ExternalServiceException ex)
            {
                Check(ex.StatusCode == 503 && ex.Code == "external.postal_code_unavailable",
                    $"Unexpected error for '{name}': {ex.StatusCode} {ex.Code}");
            }
        }

        // 5. Servicio deshabilitado -> 503 sin invocar HTTP
        using (var cache = new MemoryCache(new MemoryCacheOptions()))
        {
            var handler = new StubHttpMessageHandler((_, _) => throw new Exception("HTTP must not be called when disabled"));
            var service = CreateService(handler, cache, new PostalCodeServiceOptions { Enabled = false });
            try
            {
                await service.LookupAsync("25700");
                throw new Exception("Disabled service should throw ExternalServiceException");
            }
            catch (ExternalServiceException ex)
            {
                Check(ex.StatusCode == 503 && ex.Code == "external.postal_code_unavailable",
                    "Disabled service must return 503 external.postal_code_unavailable");
            }
            Check(handler.CallCount == 0, "Disabled service must never call upstream");
        }

        Console.WriteLine("Postal code external service checks passed.");
    }

    private static PostalCodeLookupService CreateService(
        HttpMessageHandler handler,
        IMemoryCache cache,
        PostalCodeServiceOptions? options = null)
    {
        var opts = options ?? new PostalCodeServiceOptions();
        var client = new HttpClient(handler) { BaseAddress = new Uri(opts.BaseUrl, UriKind.Absolute) };
        return new PostalCodeLookupService(
            client,
            cache,
            Options.Create(opts),
            NullLogger<PostalCodeLookupService>.Instance);
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return responder(request, cancellationToken);
        }
    }
}
