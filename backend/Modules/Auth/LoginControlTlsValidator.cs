using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace TecNM.Api.Modules.Auth;

public static class LoginControlTlsValidator
{
    public static X509Certificate2Collection LoadCertificatesFromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new InvalidOperationException(
                $"LoginControl:TrustedCaCertPath apunta a un archivo inexistente: '{path}'.");
        }

        var collection = new X509Certificate2Collection();
        try
        {
            var rawText = File.ReadAllText(path);
            if (rawText.Contains("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal))
            {
                collection.ImportFromPem(rawText);
            }
            else
            {
                collection.Add(X509CertificateLoader.LoadCertificateFromFile(path));
            }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"LoginControl:TrustedCaCertPath no contiene un certificado X.509 válido: {ex.Message}",
                ex);
        }

        if (collection.Count == 0)
        {
            throw new InvalidOperationException(
                "LoginControl:TrustedCaCertPath no contiene ningún certificado X.509.");
        }

        return collection;
    }

    public static Func<HttpRequestMessage, X509Certificate2?, X509Chain?, SslPolicyErrors, bool>? CreateValidationCallback(
        LoginControlOptions options,
        TimeProvider? timeProvider = null)
    {
        if (!string.IsNullOrWhiteSpace(options.TrustedCaCertPath))
        {
            var trustedRoots = LoadCertificatesFromFile(options.TrustedCaCertPath);
            return (_, cert, _, errors) => ValidateWithCustomCa(cert, errors, trustedRoots);
        }

        if (options.PinnedCertificateSha256 is { Length: > 0 })
        {
            var allowedDestinations = BuildAllowedDestinations(options);
            var expectedHashes = options.PinnedCertificateSha256
                .Select(Convert.FromHexString)
                .ToArray();
            var clock = timeProvider ?? TimeProvider.System;

            return (request, cert, _, _) => ValidateWithPinnedSha256(
                request.RequestUri,
                cert,
                allowedDestinations,
                expectedHashes,
                clock.GetUtcNow());
        }

        if (options.AllowInvalidServerCertificate)
        {
            return HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
        }

        return null;
    }

    internal static bool ValidateWithCustomCa(
        X509Certificate2? cert,
        SslPolicyErrors sslPolicyErrors,
        X509Certificate2Collection trustedRoots)
    {
        if (cert is null)
        {
            return false;
        }

        if ((sslPolicyErrors & (SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)) != 0)
        {
            return false;
        }

        if (sslPolicyErrors == SslPolicyErrors.None)
        {
            return true;
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.CustomTrustStore.AddRange(trustedRoots);
        return chain.Build(cert);
    }

    internal static bool ValidateWithPinnedSha256(
        Uri? requestUri,
        X509Certificate2? cert,
        HashSet<(string Host, int Port)> allowedDestinations,
        byte[][] expectedHashes,
        DateTimeOffset utcNow)
    {
        if (requestUri is null
            || !string.Equals(requestUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !allowedDestinations.Contains((requestUri.Host.ToLowerInvariant(), requestUri.Port)))
        {
            return false;
        }

        if (cert is null)
        {
            return false;
        }

        var now = utcNow.UtcDateTime;
        if (now < cert.NotBefore.ToUniversalTime() || now > cert.NotAfter.ToUniversalTime())
        {
            return false;
        }

        var actualHash = cert.GetCertHash(HashAlgorithmName.SHA256);
        foreach (var expected in expectedHashes)
        {
            if (expected.Length == actualHash.Length
                && CryptographicOperations.FixedTimeEquals(actualHash, expected))
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<(string Host, int Port)> BuildAllowedDestinations(LoginControlOptions options)
    {
        var destinations = new HashSet<(string Host, int Port)>();
        foreach (var rawUrl in new[] { options.ExchangeUrl, options.ValidateSessionUrl })
        {
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri)
                && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                destinations.Add((uri.Host.ToLowerInvariant(), uri.Port));
            }
        }

        return destinations;
    }
}
