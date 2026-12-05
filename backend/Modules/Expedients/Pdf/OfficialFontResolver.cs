using PdfSharp.Fonts;
using TecNM.Api.Core.Exceptions;

namespace TecNM.Api.Modules.Expedients.Pdf;

public sealed record FontResolutionDiagnostic(string Family, string FilePath, string Source);

public sealed class OfficialFontResolver : IFontResolver
{
    private readonly string _institutionalRoot;
    private readonly string[] _fallbackRoots;

    public OfficialFontResolver(string root, string? bundledRoot = null)
    {
        _institutionalRoot = root;
        var fallbacks = new List<string>();
        if (!string.IsNullOrWhiteSpace(bundledRoot))
            fallbacks.Add(bundledRoot);

        var defaultBundled = Path.Combine(AppContext.BaseDirectory, "Resources", "Documents", "fonts", "bundled");
        if (!fallbacks.Contains(defaultBundled, StringComparer.OrdinalIgnoreCase))
            fallbacks.Add(defaultBundled);

        fallbacks.Add("/usr/share/fonts/liberation");
        fallbacks.Add("/usr/share/fonts/truetype/liberation");
        _fallbackRoots = [.. fallbacks];
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
    {
        var diagnostic = ResolveDiagnostic(familyName);
        return new FontResolverInfo(diagnostic.FilePath);
    }

    public byte[] GetFont(string faceName)
    {
        if (string.IsNullOrWhiteSpace(faceName) || !File.Exists(faceName))
            throw FontUnavailable();
        return File.ReadAllBytes(faceName);
    }

    public FontResolutionDiagnostic ResolveDiagnostic(string familyName)
    {
        var normalized = familyName.Trim().ToUpperInvariant();
        var (institutionalCandidates, fallbackCandidates) = normalized switch
        {
            "ARIAL" => (
                new[] { "arial.ttf", "Arial.ttf", "ARIAL.TTF" },
                new[] { "LiberationSans-Regular.ttf", "Arimo-Regular.ttf" }),
            "CENTURY GOTHIC" => (
                new[] { "GOTHIC.TTF", "gothic.ttf", "Gothic.ttf" },
                new[] { "Questrial-Regular.ttf", "LiberationSans-Regular.ttf", "Arimo-Regular.ttf" }),
            _ => throw FontUnavailable()
        };

        var institutionalPath = FindFileCaseInsensitive(_institutionalRoot, institutionalCandidates);
        if (institutionalPath is not null)
            return new FontResolutionDiagnostic(familyName, institutionalPath, "institutional");

        foreach (var fallbackRoot in _fallbackRoots)
        {
            var fallbackPath = FindFileCaseInsensitive(fallbackRoot, fallbackCandidates);
            if (fallbackPath is not null)
                return new FontResolutionDiagnostic(familyName, fallbackPath, "bundled-ofl");
        }

        throw FontUnavailable();
    }

    public IReadOnlyList<FontResolutionDiagnostic> ValidateRequiredFonts(IEnumerable<string> families)
    {
        var results = new List<FontResolutionDiagnostic>();
        foreach (var family in families.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var diag = ResolveDiagnostic(family);
            var bytes = GetFont(diag.FilePath);
            if (bytes.Length == 0) throw FontUnavailable();
            results.Add(diag);
        }
        return results;
    }

    private static string? FindFileCaseInsensitive(string directory, string[] candidates)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return null;

        foreach (var candidate in candidates)
        {
            var exact = Path.Combine(directory, candidate);
            if (File.Exists(exact)) return exact;
        }

        var wanted = new HashSet<string>(candidates, StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(directory, "*.ttf", SearchOption.TopDirectoryOnly))
        {
            if (wanted.Contains(Path.GetFileName(file)))
                return file;
        }

        return null;
    }

    private static ConflictException FontUnavailable() => new("documents.font_unavailable",
        "Configura las fuentes autorizadas para generar este formato.");
}
