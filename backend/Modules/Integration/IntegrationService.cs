using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Exceptions;
using TecNM.Api.Core.Http;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Integration;

public sealed class IntegrationService(TecNMDbContext db, TimeProvider timeProvider)
{
    private static readonly HashSet<string> ValidTramiteTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "social_service",
        "internship"
    };

    private static readonly HashSet<string> ValidSectors = new(StringComparer.OrdinalIgnoreCase)
    {
        "public",
        "private",
        "social",
        "educational"
    };

    private static readonly TimeZoneInfo BusinessTimeZone = ResolveBusinessTimeZone();

    public async Task<StudentAccreditationResponse> GetStudentAccreditationAsync(
        string controlNumber,
        CancellationToken cancellationToken = default)
    {
        var normalized = (controlNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(normalized))
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El número de control es obligatorio.",
                "Parámetro inválido");
        }

        var student = await db.Students
            .AsNoTracking()
            .Where(s => s.DeletedAt == null && s.ControlNumber.ToUpper() == normalized)
            .Select(s => new
            {
                s.Id,
                s.ControlNumber,
                s.FirstSurname,
                s.SecondSurname,
                s.FirstName,
                CareerCode = s.Career != null ? s.Career.Code : string.Empty,
                CareerName = s.Career != null ? s.Career.Name : string.Empty,
                s.CurrentSemester,
                s.CurriculumProgressPercentage,
                s.IsEnrolled
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (student is null)
        {
            throw new NotFoundException(
                "integration.student_not_found",
                $"No se encontró un estudiante con número de control '{normalized}'.");
        }

        var socialService = await db.SocialServices
            .AsNoTracking()
            .Where(ss => ss.DeletedAt == null && ss.StudentId == student.Id)
            .OrderByDescending(ss => ss.Status == "released")
            .ThenByDescending(ss => ss.ReleasedAt)
            .ThenByDescending(ss => ss.CreatedAt)
            .ThenByDescending(ss => ss.Id)
            .Select(ss => new SocialServiceAccreditationSummary(
                ss.Id,
                ss.Period != null ? ss.Period.Code : string.Empty,
                ss.Period != null ? ss.Period.Name : string.Empty,
                ss.Status,
                ss.Status == "released",
                ss.AccumulatedHours,
                ss.RequiredHours,
                ss.StartDate,
                ss.EndDate,
                ss.ReleaseCertificateFolio,
                ss.ReleasedAt,
                ss.FinalGradeLevel,
                ss.FinalScore,
                ss.SchoolServicesActSent,
                ss.SchoolServicesActFolio,
                ss.Company != null ? ss.Company.Name : string.Empty))
            .FirstOrDefaultAsync(cancellationToken);

        var internship = await db.Internships
            .AsNoTracking()
            .Where(i => i.DeletedAt == null && i.StudentId == student.Id)
            .OrderByDescending(i => i.Status == "released")
            .ThenByDescending(i => i.ReleasedAt)
            .ThenByDescending(i => i.CreatedAt)
            .ThenByDescending(i => i.Id)
            .Select(i => new InternshipAccreditationSummary(
                i.Id,
                i.Period != null ? i.Period.Code : string.Empty,
                i.Period != null ? i.Period.Name : string.Empty,
                i.Status,
                i.Status == "released",
                i.CompletedHours,
                i.RequiredHours,
                i.CreditsAwarded,
                i.StartDate,
                i.EndDate,
                i.ReleaseCertificateFolio,
                i.ReleaseDate,
                i.ReleasedAt,
                i.SchoolServicesActSent,
                i.SchoolServicesActFolio,
                i.Company != null ? i.Company.Name : null))
            .FirstOrDefaultAsync(cancellationToken);

        return new StudentAccreditationResponse(
            student.ControlNumber,
            FormatFullName(student.FirstSurname, student.SecondSurname, student.FirstName),
            student.CareerCode,
            student.CareerName,
            student.CurrentSemester,
            student.CurriculumProgressPercentage,
            student.IsEnrolled,
            socialService,
            internship);
    }

    public async Task<PagedResponse<InstitutionalReleaseItem>> GetReleasesAsync(
        string? tramiteType,
        string? periodCode,
        string? careerCode,
        bool? schoolServicesActSent,
        DateOnly? releasedFrom,
        DateOnly? releasedTo,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var normalizedType = string.IsNullOrWhiteSpace(tramiteType) ? null : tramiteType.Trim().ToLowerInvariant();
        if (normalizedType is not null && !ValidTramiteTypes.Contains(normalizedType))
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El parámetro 'tramiteType' debe ser 'social_service' o 'internship'.",
                "Filtro inválido");
        }

        if (releasedFrom.HasValue && releasedTo.HasValue && releasedFrom.Value > releasedTo.Value)
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "La fecha 'releasedFrom' no puede ser posterior a 'releasedTo'.",
                "Filtro inválido");
        }

        var paging = new PagedRequest(page, pageSize);
        var normalizedPeriod = string.IsNullOrWhiteSpace(periodCode) ? null : periodCode.Trim().ToUpperInvariant();
        var normalizedCareer = string.IsNullOrWhiteSpace(careerCode) ? null : careerCode.Trim().ToUpperInvariant();
        var fromUtc = releasedFrom.HasValue ? ToUtcStartOfBusinessDay(releasedFrom.Value) : (DateTimeOffset?)null;
        var toExclusiveUtc = releasedTo.HasValue ? ToUtcStartOfBusinessDay(releasedTo.Value.AddDays(1)) : (DateTimeOffset?)null;

        var items = new List<InstitutionalReleaseItem>();

        if (normalizedType is null or "social_service")
        {
            var ssQuery = db.SocialServices
                .AsNoTracking()
                .Where(ss => ss.DeletedAt == null
                    && ss.Status == "released"
                    && ss.Student != null && ss.Student.DeletedAt == null
                    && ss.Period != null && ss.Period.DeletedAt == null);

            if (normalizedPeriod is not null)
            {
                ssQuery = ssQuery.Where(ss => ss.Period!.Code.ToUpper() == normalizedPeriod);
            }

            if (normalizedCareer is not null)
            {
                ssQuery = ssQuery.Where(ss => ss.Student!.Career != null && ss.Student.Career.Code.ToUpper() == normalizedCareer);
            }

            if (schoolServicesActSent.HasValue)
            {
                ssQuery = ssQuery.Where(ss => ss.SchoolServicesActSent == schoolServicesActSent.Value);
            }

            if (fromUtc.HasValue)
            {
                ssQuery = ssQuery.Where(ss => ss.ReleasedAt >= fromUtc.Value);
            }

            if (toExclusiveUtc.HasValue)
            {
                ssQuery = ssQuery.Where(ss => ss.ReleasedAt < toExclusiveUtc.Value);
            }

            var ssRows = await ssQuery
                .Select(ss => new
                {
                    ss.Id,
                    ss.Student!.ControlNumber,
                    ss.Student.FirstSurname,
                    ss.Student.SecondSurname,
                    ss.Student.FirstName,
                    CareerCode = ss.Student.Career != null ? ss.Student.Career.Code : string.Empty,
                    CareerName = ss.Student.Career != null ? ss.Student.Career.Name : string.Empty,
                    PeriodCode = ss.Period!.Code,
                    PeriodName = ss.Period.Name,
                    CompanyName = ss.Company != null ? ss.Company.Name : null,
                    ss.ReleaseCertificateFolio,
                    ss.ReleasedAt,
                    ss.SchoolServicesActSent,
                    ss.SchoolServicesActFolio,
                    ss.FinalGradeLevel,
                    ss.FinalScore
                })
                .ToListAsync(cancellationToken);

            items.AddRange(ssRows.Select(r => new InstitutionalReleaseItem(
                "social_service",
                r.Id,
                r.ControlNumber,
                FormatFullName(r.FirstSurname, r.SecondSurname, r.FirstName),
                r.CareerCode,
                r.CareerName,
                r.PeriodCode,
                r.PeriodName,
                r.CompanyName,
                r.ReleaseCertificateFolio,
                r.ReleasedAt,
                r.SchoolServicesActSent,
                r.SchoolServicesActFolio,
                null,
                r.FinalGradeLevel,
                r.FinalScore)));
        }

        if (normalizedType is null or "internship")
        {
            var intQuery = db.Internships
                .AsNoTracking()
                .Where(i => i.DeletedAt == null
                    && i.Status == "released"
                    && i.Student != null && i.Student.DeletedAt == null
                    && i.Period != null && i.Period.DeletedAt == null);

            if (normalizedPeriod is not null)
            {
                intQuery = intQuery.Where(i => i.Period!.Code.ToUpper() == normalizedPeriod);
            }

            if (normalizedCareer is not null)
            {
                intQuery = intQuery.Where(i => i.Student!.Career != null && i.Student.Career.Code.ToUpper() == normalizedCareer);
            }

            if (schoolServicesActSent.HasValue)
            {
                intQuery = intQuery.Where(i => i.SchoolServicesActSent == schoolServicesActSent.Value);
            }

            if (fromUtc.HasValue)
            {
                intQuery = intQuery.Where(i => i.ReleasedAt >= fromUtc.Value);
            }

            if (toExclusiveUtc.HasValue)
            {
                intQuery = intQuery.Where(i => i.ReleasedAt < toExclusiveUtc.Value);
            }

            var intRows = await intQuery
                .Select(i => new
                {
                    i.Id,
                    i.Student!.ControlNumber,
                    i.Student.FirstSurname,
                    i.Student.SecondSurname,
                    i.Student.FirstName,
                    CareerCode = i.Student.Career != null ? i.Student.Career.Code : string.Empty,
                    CareerName = i.Student.Career != null ? i.Student.Career.Name : string.Empty,
                    PeriodCode = i.Period!.Code,
                    PeriodName = i.Period.Name,
                    CompanyName = i.Company != null ? i.Company.Name : null,
                    i.ReleaseCertificateFolio,
                    i.ReleasedAt,
                    i.SchoolServicesActSent,
                    i.SchoolServicesActFolio,
                    i.CreditsAwarded
                })
                .ToListAsync(cancellationToken);

            items.AddRange(intRows.Select(r => new InstitutionalReleaseItem(
                "internship",
                r.Id,
                r.ControlNumber,
                FormatFullName(r.FirstSurname, r.SecondSurname, r.FirstName),
                r.CareerCode,
                r.CareerName,
                r.PeriodCode,
                r.PeriodName,
                r.CompanyName,
                r.ReleaseCertificateFolio,
                r.ReleasedAt,
                r.SchoolServicesActSent,
                r.SchoolServicesActFolio,
                r.CreditsAwarded,
                null,
                null)));
        }

        var ordered = items
            .OrderByDescending(i => i.ReleasedAt)
            .ThenByDescending(i => i.TramiteId)
            .ToList();

        var totalItems = ordered.Count;
        var totalPages = (int)Math.Ceiling(totalItems / (double)paging.PageSize);
        var pagedItems = ordered
            .Skip((paging.Page - 1) * paging.PageSize)
            .Take(paging.PageSize)
            .ToList();

        return new PagedResponse<InstitutionalReleaseItem>(
            pagedItems,
            paging.Page,
            paging.PageSize,
            totalItems,
            totalPages);
    }

    public async Task<PagedResponse<InstitutionalCompanyItem>> GetCompaniesAsync(
        string? sector,
        string? companyType,
        bool onlyWithActiveAgreement,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var normalizedSector = string.IsNullOrWhiteSpace(sector) ? null : sector.Trim().ToLowerInvariant();
        if (normalizedSector is not null && !ValidSectors.Contains(normalizedSector))
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El parámetro 'sector' debe ser 'public', 'private', 'social' o 'educational'.",
                "Filtro inválido");
        }

        var trimmedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (trimmedSearch is not null && trimmedSearch.Length > 100)
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El parámetro 'search' no debe exceder 100 caracteres.",
                "Filtro inválido");
        }

        var paging = new PagedRequest(page, pageSize, trimmedSearch);
        var today = GetBusinessToday();

        var query = db.Companies
            .AsNoTracking()
            .Where(c => c.DeletedAt == null && c.IsActive);

        if (normalizedSector is not null)
        {
            query = query.Where(c => c.Sector == normalizedSector);
        }

        if (!string.IsNullOrWhiteSpace(companyType))
        {
            var normalizedCompanyType = companyType.Trim().ToLowerInvariant();
            query = query.Where(c => c.CompanyType.ToLower() == normalizedCompanyType);
        }

        if (onlyWithActiveAgreement)
        {
            query = query.Where(c => c.Agreements.Any(a =>
                a.DeletedAt == null
                && a.IsActive
                && a.SignedDate <= today
                && a.ExpirationDate >= today));
        }

        if (paging.Search is not null)
        {
            var pattern = $"%{paging.Search}%";
            query = query.Where(c =>
                EF.Functions.ILike(c.Name, pattern)
                || (c.CommercialName != null && EF.Functions.ILike(c.CommercialName, pattern))
                || (c.Rfc != null && EF.Functions.ILike(c.Rfc, pattern)));
        }

        var projected = query
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new InstitutionalCompanyItem(
                c.Id,
                c.Rfc,
                c.Name,
                c.CommercialName,
                c.CompanyType,
                c.Sector,
                c.CompanySize,
                c.City,
                c.State,
                c.IsTecnmInternal,
                c.Agreements
                    .Where(a => a.DeletedAt == null && a.IsActive && a.SignedDate <= today && a.ExpirationDate >= today)
                    .OrderBy(a => a.ExpirationDate)
                    .Select(a => new InstitutionalAgreementSummary(
                        a.AgreementNumber,
                        a.AgreementType,
                        a.SignedDate,
                        a.ExpirationDate))
                    .ToList()));

        return await projected.ToPagedResponseAsync(paging.Page, paging.PageSize, cancellationToken);
    }

    public async Task<InstitutionalIndicatorsResponse> GetIndicatorsAsync(
        string? periodCode,
        string? schoolYear,
        CancellationToken cancellationToken = default)
    {
        var normalizedPeriodCode = string.IsNullOrWhiteSpace(periodCode) ? null : periodCode.Trim().ToUpperInvariant();
        var normalizedSchoolYear = string.IsNullOrWhiteSpace(schoolYear) ? null : schoolYear.Trim();

        long? resolvedPeriodId = null;
        string? resolvedPeriodCode = null;
        string? resolvedPeriodName = null;
        string? resolvedSchoolYear = normalizedSchoolYear;

        if (normalizedPeriodCode is not null)
        {
            var period = await db.AcademicPeriods
                .AsNoTracking()
                .Where(p => p.DeletedAt == null && p.Code.ToUpper() == normalizedPeriodCode)
                .Select(p => new { p.Id, p.Code, p.Name, p.SchoolYear })
                .SingleOrDefaultAsync(cancellationToken);

            if (period is null)
            {
                throw new NotFoundException(
                    "integration.period_not_found",
                    $"No se encontró el periodo académico '{normalizedPeriodCode}'.");
            }

            resolvedPeriodId = period.Id;
            resolvedPeriodCode = period.Code;
            resolvedPeriodName = period.Name;
            resolvedSchoolYear = period.SchoolYear;
        }

        var ssQuery = db.SocialServices
            .AsNoTracking()
            .Where(ss => ss.DeletedAt == null && ss.Student != null && ss.Student.DeletedAt == null);

        var intQuery = db.Internships
            .AsNoTracking()
            .Where(i => i.DeletedAt == null && i.Student != null && i.Student.DeletedAt == null);

        if (resolvedPeriodId.HasValue)
        {
            ssQuery = ssQuery.Where(ss => ss.PeriodId == resolvedPeriodId.Value);
            intQuery = intQuery.Where(i => i.PeriodId == resolvedPeriodId.Value);
        }
        else if (normalizedSchoolYear is not null)
        {
            ssQuery = ssQuery.Where(ss => ss.Period != null && ss.Period.DeletedAt == null && ss.Period.SchoolYear == normalizedSchoolYear);
            intQuery = intQuery.Where(i => i.Period != null && i.Period.DeletedAt == null && i.Period.SchoolYear == normalizedSchoolYear);
        }

        var ssRows = await ssQuery
            .Select(ss => new StatusCareerRow(
                ss.Status,
                ss.Student!.Career != null ? ss.Student.Career.Code : string.Empty,
                ss.Student.Career != null ? ss.Student.Career.Name : string.Empty))
            .ToListAsync(cancellationToken);

        var intRows = await intQuery
            .Select(i => new StatusCareerRow(
                i.Status,
                i.Student!.Career != null ? i.Student.Career.Code : string.Empty,
                i.Student.Career != null ? i.Student.Career.Name : string.Empty))
            .ToListAsync(cancellationToken);

        var today = GetBusinessToday();
        var activeCompaniesWithValidAgreement = await db.Companies
            .AsNoTracking()
            .Where(c => c.DeletedAt == null
                && c.IsActive
                && c.Agreements.Any(a =>
                    a.DeletedAt == null
                    && a.IsActive
                    && a.SignedDate <= today
                    && a.ExpirationDate >= today))
            .CountAsync(cancellationToken);

        return new InstitutionalIndicatorsResponse(
            resolvedPeriodCode,
            resolvedPeriodName,
            resolvedSchoolYear,
            timeProvider.GetUtcNow(),
            BuildBreakdown(ssRows),
            BuildBreakdown(intRows),
            activeCompaniesWithValidAgreement);
    }

    public async Task<IReadOnlyList<InstitutionalPeriodItem>> GetPeriodsAsync(
        CancellationToken cancellationToken = default)
    {
        return await db.AcademicPeriods
            .AsNoTracking()
            .Where(p => p.DeletedAt == null)
            .OrderByDescending(p => p.StartDate)
            .ThenByDescending(p => p.Id)
            .Select(p => new InstitutionalPeriodItem(
                p.Id,
                p.Code,
                p.Name,
                p.SchoolYear,
                p.StartDate,
                p.EndDate,
                p.IsActive))
            .ToListAsync(cancellationToken);
    }

    private sealed record StatusCareerRow(string Status, string CareerCode, string CareerName);

    private static TramiteStatusBreakdown BuildBreakdown(IReadOnlyList<StatusCareerRow> rows)
    {
        var byCareer = rows
            .GroupBy(r => new { r.CareerCode, r.CareerName })
            .OrderBy(g => g.Key.CareerCode)
            .Select(g => new CareerTramiteCount(
                g.Key.CareerCode,
                g.Key.CareerName,
                g.Count(),
                g.Count(r => r.Status == "active"),
                g.Count(r => r.Status == "released")))
            .ToList();

        return new TramiteStatusBreakdown(
            Total: rows.Count,
            Requested: rows.Count(r => r.Status == "requested"),
            Approved: rows.Count(r => r.Status == "approved"),
            Accepted: rows.Count(r => r.Status == "accepted"),
            Active: rows.Count(r => r.Status == "active"),
            CompletedPendingReview: rows.Count(r => r.Status == "completed_pending_review"),
            Released: rows.Count(r => r.Status == "released"),
            Cancelled: rows.Count(r => r.Status == "cancelled"),
            NonCompliant: rows.Count(r => r.Status == "non_compliant"),
            ByCareer: byCareer);
    }

    private static string FormatFullName(string firstSurname, string? secondSurname, string firstName) =>
        string.Join(' ', new[] { firstSurname, secondSurname, firstName }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => part!.Trim()));

    private DateOnly GetBusinessToday()
    {
        var localNow = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), BusinessTimeZone);
        return DateOnly.FromDateTime(localNow.DateTime);
    }

    private static DateTimeOffset ToUtcStartOfBusinessDay(DateOnly date)
    {
        var localMidnight = date.ToDateTime(TimeOnly.MinValue);
        var offset = BusinessTimeZone.GetUtcOffset(localMidnight);
        return new DateTimeOffset(localMidnight, offset).ToUniversalTime();
    }

    private static TimeZoneInfo ResolveBusinessTimeZone()
    {
        foreach (var id in new[] { "America/Monterrey", "Central Standard Time (Mexico)" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.Utc;
    }
}
