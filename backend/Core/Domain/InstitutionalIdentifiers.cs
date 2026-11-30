using System.Security.Cryptography;
using System.Text;

namespace TecNM.Api.Core.Domain;

public static class InstitutionalIdentifiers
{
    public const string SubjectControlNumber = "control_number";
    public const string SubjectCurp = "curp";
    public const string SubjectInstitutionalEmail = "institutional_email";
    public const string SubjectCompanyRfc = "company_rfc";
    public const string SubjectAgreementNumber = "agreement_number";

    public static string NormalizeControlNumber(string? value) =>
        (value ?? string.Empty).Trim().ToUpperInvariant();

    public static string? NormalizeOptionalUpper(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().ToUpperInvariant();
    }

    public static string? NormalizeInstitutionalEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().ToLowerInvariant();
    }

    public static bool IsValidEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        var atIndex = trimmed.IndexOf('@');
        return trimmed.Length <= 254
            && atIndex > 0
            && atIndex == trimmed.LastIndexOf('@')
            && atIndex < trimmed.Length - 1
            && !trimmed.Any(char.IsWhiteSpace);
    }

    public static string ComputePayloadHash(params string?[] canonicalParts)
    {
        var canonical = string.Join('\u001F', canonicalParts.Select(p => p ?? string.Empty));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
