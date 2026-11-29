using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TecNM.Api.Core.Exceptions;

namespace TecNM.Api.Modules.Companies;

public sealed class PostalCodeServiceOptions
{
    public const string SectionName = "ExternalServices:PostalCode";

    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "https://api.zippopotam.us/";
    public int TimeoutSeconds { get; set; } = 5;
    public int CacheMinutes { get; set; } = 1440;
    public string ProviderName { get; set; } = "zippopotam.us";
}

public interface IPostalCodeLookupClient
{
    Task<PostalCodeLookupResponse> LookupAsync(string postalCode, CancellationToken cancellationToken = default);
}

public sealed partial class PostalCodeLookupService(
    HttpClient httpClient,
    IMemoryCache cache,
    IOptions<PostalCodeServiceOptions> options,
    ILogger<PostalCodeLookupService> logger) : IPostalCodeLookupClient
{
    private const string UnavailableCode = "external.postal_code_unavailable";
    private const string UnavailableMessage = "El servicio externo de códigos postales no está disponible temporalmente. Puedes capturar ciudad y estado manualmente.";

    [GeneratedRegex(@"^\d{5}$")]
    private static partial Regex PostalCodeRegex();

    public async Task<PostalCodeLookupResponse> LookupAsync(string postalCode, CancellationToken cancellationToken = default)
    {
        var normalized = postalCode?.Trim() ?? "";
        if (!PostalCodeRegex().IsMatch(normalized))
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["postalCode"] = ["El código postal debe contener exactamente 5 dígitos numéricos."]
            });
        }

        var settings = options.Value;
        if (!settings.Enabled)
        {
            throw new ExternalServiceException(UnavailableCode, UnavailableMessage);
        }

        var cacheKey = $"postal_code:mx:{normalized}";
        if (cache.TryGetValue(cacheKey, out PostalCodeLookupResponse? cached) && cached is not null)
        {
            return cached with { FromCache = true };
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.GetAsync($"mx/{normalized}", cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            logger.LogWarning(ex, "Fallo de comunicación al consultar el servicio externo de códigos postales para {PostalCode}.", normalized);
            throw new ExternalServiceException(UnavailableCode, UnavailableMessage);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new NotFoundException(
                    "companies.postal_code_not_found",
                    $"No se encontró información para el código postal '{normalized}'.");
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "El servicio externo de códigos postales devolvió HTTP {StatusCode} para {PostalCode}.",
                    (int)response.StatusCode,
                    normalized);
                throw new ExternalServiceException(UnavailableCode, UnavailableMessage);
            }

            ZippopotamResponse? payload;
            try
            {
                payload = await response.Content.ReadFromJsonAsync<ZippopotamResponse>(cancellationToken: cancellationToken);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                logger.LogWarning(ex, "Respuesta JSON inválida del servicio externo de códigos postales para {PostalCode}.", normalized);
                throw new ExternalServiceException(UnavailableCode, UnavailableMessage);
            }

            var places = payload?.Places?
                .Where(p => !string.IsNullOrWhiteSpace(p.State))
                .ToList();

            if (places is null || places.Count == 0)
            {
                throw new NotFoundException(
                    "companies.postal_code_not_found",
                    $"No se encontró información para el código postal '{normalized}'.");
            }

            var firstPlace = places[0];
            var settlements = places
                .Select(p => p.PlaceName?.Trim())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var source = string.IsNullOrWhiteSpace(settings.ProviderName) ? "zippopotam.us" : settings.ProviderName.Trim();
            var result = new PostalCodeLookupResponse(
                PostalCode: normalized,
                Country: string.IsNullOrWhiteSpace(payload?.Country) ? "Mexico" : payload.Country.Trim(),
                State: firstPlace.State!.Trim(),
                StateAbbreviation: string.IsNullOrWhiteSpace(firstPlace.StateAbbreviation) ? null : firstPlace.StateAbbreviation.Trim(),
                Settlements: settlements,
                Source: source,
                FromCache: false);

            var cacheMinutes = Math.Clamp(settings.CacheMinutes, 1, 10080);
            cache.Set(cacheKey, result, TimeSpan.FromMinutes(cacheMinutes));
            return result;
        }
    }

    private sealed class ZippopotamResponse
    {
        [JsonPropertyName("country")]
        public string? Country { get; set; }

        [JsonPropertyName("post code")]
        public string? PostCode { get; set; }

        [JsonPropertyName("places")]
        public List<ZippopotamPlace>? Places { get; set; }
    }

    private sealed class ZippopotamPlace
    {
        [JsonPropertyName("place name")]
        public string? PlaceName { get; set; }

        [JsonPropertyName("state")]
        public string? State { get; set; }

        [JsonPropertyName("state abbreviation")]
        public string? StateAbbreviation { get; set; }
    }
}
