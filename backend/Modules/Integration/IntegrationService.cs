using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Domain;
using TecNM.Api.Core.Entities;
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
        var normalized = InstitutionalIdentifiers.NormalizeControlNumber(controlNumber);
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
                s.Curp,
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

        var socialServiceRow = await db.SocialServices
            .AsNoTracking()
            .Where(ss => ss.DeletedAt == null && ss.StudentId == student.Id)
            .OrderByDescending(ss => ss.Status == "released")
            .ThenByDescending(ss => ss.ReleasedAt)
            .ThenByDescending(ss => ss.CreatedAt)
            .ThenByDescending(ss => ss.Id)
            .Select(ss => new
            {
                ss.Id,
                PeriodCode = ss.Period != null ? ss.Period.Code : string.Empty,
                PeriodName = ss.Period != null ? ss.Period.Name : string.Empty,
                ss.Status,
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
                CompanyName = ss.Company != null ? ss.Company.Name : string.Empty,
                CompanyRfc = ss.Company != null ? ss.Company.Rfc : null,
                ss.UpdatedBy
            })
            .FirstOrDefaultAsync(cancellationToken);

        SocialServiceAccreditationSummary? socialService = null;
        if (socialServiceRow is not null)
        {
            var releasedByEmail = socialServiceRow.Status == "released"
                ? await ResolveReleasedByEmailAsync("social_service", socialServiceRow.Id, socialServiceRow.UpdatedBy, cancellationToken)
                : null;

            socialService = new SocialServiceAccreditationSummary(
                socialServiceRow.Id,
                socialServiceRow.PeriodCode,
                socialServiceRow.PeriodName,
                socialServiceRow.Status,
                socialServiceRow.Status == "released",
                socialServiceRow.AccumulatedHours,
                socialServiceRow.RequiredHours,
                socialServiceRow.StartDate,
                socialServiceRow.EndDate,
                socialServiceRow.ReleaseCertificateFolio,
                socialServiceRow.ReleasedAt,
                socialServiceRow.FinalGradeLevel,
                socialServiceRow.FinalScore,
                socialServiceRow.SchoolServicesActSent,
                socialServiceRow.SchoolServicesActFolio,
                socialServiceRow.CompanyName,
                socialServiceRow.CompanyRfc,
                releasedByEmail);
        }

        var internshipRow = await db.Internships
            .AsNoTracking()
            .Where(i => i.DeletedAt == null && i.StudentId == student.Id)
            .OrderByDescending(i => i.Status == "released")
            .ThenByDescending(i => i.ReleasedAt)
            .ThenByDescending(i => i.CreatedAt)
            .ThenByDescending(i => i.Id)
            .Select(i => new
            {
                i.Id,
                PeriodCode = i.Period != null ? i.Period.Code : string.Empty,
                PeriodName = i.Period != null ? i.Period.Name : string.Empty,
                i.Status,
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
                CompanyName = i.Company != null ? i.Company.Name : null,
                CompanyRfc = i.Company != null ? i.Company.Rfc : null,
                i.UpdatedBy
            })
            .FirstOrDefaultAsync(cancellationToken);

        InternshipAccreditationSummary? internship = null;
        if (internshipRow is not null)
        {
            var releasedByEmail = internshipRow.Status == "released"
                ? await ResolveReleasedByEmailAsync("internship", internshipRow.Id, internshipRow.UpdatedBy, cancellationToken)
                : null;

            internship = new InternshipAccreditationSummary(
                internshipRow.Id,
                internshipRow.PeriodCode,
                internshipRow.PeriodName,
                internshipRow.Status,
                internshipRow.Status == "released",
                internshipRow.CompletedHours,
                internshipRow.RequiredHours,
                internshipRow.CreditsAwarded,
                internshipRow.StartDate,
                internshipRow.EndDate,
                internshipRow.ReleaseCertificateFolio,
                internshipRow.ReleaseDate,
                internshipRow.ReleasedAt,
                internshipRow.SchoolServicesActSent,
                internshipRow.SchoolServicesActFolio,
                internshipRow.CompanyName,
                internshipRow.CompanyRfc,
                releasedByEmail);
        }

        return new StudentAccreditationResponse(
            student.ControlNumber,
            student.Curp,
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
                    CompanyRfc = ss.Company != null ? ss.Company.Rfc : null,
                    ss.ReleaseCertificateFolio,
                    ss.ReleasedAt,
                    ss.SchoolServicesActSent,
                    ss.SchoolServicesActFolio,
                    ss.FinalGradeLevel,
                    ss.FinalScore,
                    ss.UpdatedBy
                })
                .ToListAsync(cancellationToken);

            var ssReleasedByMap = await ResolveReleasedByEmailsBatchAsync(
                "social_service",
                ssRows.Select(r => (r.Id, r.UpdatedBy)).ToList(),
                cancellationToken);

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
                r.CompanyRfc,
                r.ReleaseCertificateFolio,
                r.ReleasedAt,
                r.SchoolServicesActSent,
                r.SchoolServicesActFolio,
                null,
                r.FinalGradeLevel,
                r.FinalScore,
                ssReleasedByMap.GetValueOrDefault(r.Id))));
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
                    CompanyRfc = i.Company != null ? i.Company.Rfc : null,
                    i.ReleaseCertificateFolio,
                    i.ReleasedAt,
                    i.SchoolServicesActSent,
                    i.SchoolServicesActFolio,
                    i.CreditsAwarded,
                    i.UpdatedBy
                })
                .ToListAsync(cancellationToken);

            var intReleasedByMap = await ResolveReleasedByEmailsBatchAsync(
                "internship",
                intRows.Select(r => (r.Id, r.UpdatedBy)).ToList(),
                cancellationToken);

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
                r.CompanyRfc,
                r.ReleaseCertificateFolio,
                r.ReleasedAt,
                r.SchoolServicesActSent,
                r.SchoolServicesActFolio,
                r.CreditsAwarded,
                null,
                null,
                intReleasedByMap.GetValueOrDefault(r.Id))));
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

    public async Task<IReadOnlyList<InstitutionalAuthorityItem>> GetAuthoritiesAsync(
        CancellationToken cancellationToken = default)
    {
        return await db.InstitutionalAuthorities
            .AsNoTracking()
            .Where(a => a.DeletedAt == null && a.IsActive)
            .OrderBy(a => a.RoleKey)
            .ThenBy(a => a.FullName)
            .Select(a => new InstitutionalAuthorityItem(
                a.RoleKey,
                a.Title,
                a.FullName,
                a.Position,
                a.Email,
                a.SignatureInitials))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DistributedTransactionItem>> GetTransactionsByCorrelationIdAsync(
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var normalized = (correlationId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 64)
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El parámetro 'correlationId' es obligatorio y no debe exceder 64 caracteres.",
                "Parámetro inválido");
        }

        var rows = await db.DistributedTransactionLogs
            .AsNoTracking()
            .Where(t => t.DeletedAt == null && t.CorrelationId == normalized)
            .OrderBy(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .Select(t => new DistributedTransactionItem(
                t.Id,
                t.CorrelationId,
                t.IdempotencyKey,
                t.SourceSystem,
                t.OperationType,
                t.SubjectIdentifierType,
                t.SubjectIdentifier,
                t.ActorEmail,
                t.TramiteType,
                t.TramiteId,
                t.ExternalReference,
                t.Status,
                t.CreatedAt))
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            throw new NotFoundException(
                "integration.transaction_not_found",
                $"No se encontraron transacciones distribuidas para el correlationId '{normalized}'.");
        }

        return rows;
    }

    public async Task<SchoolServicesActAckResponse> AcknowledgeSchoolServicesActAsync(
        string sourceSystem,
        string? idempotencyKey,
        string? correlationId,
        SchoolServicesActAckRequest request,
        CancellationToken cancellationToken = default)
    {
        var normIdempotencyKey = (idempotencyKey ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normIdempotencyKey) || normIdempotencyKey.Length > 128)
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.missing_idempotency_key",
                "El encabezado 'Idempotency-Key' es obligatorio (1 a 128 caracteres).",
                "Idempotencia requerida");
        }

        var normCorrelationId = string.IsNullOrWhiteSpace(correlationId)
            ? Guid.NewGuid().ToString("N")
            : correlationId.Trim();
        if (normCorrelationId.Length > 64)
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El encabezado 'X-Correlation-Id' no debe exceder 64 caracteres.",
                "Parámetro inválido");
        }

        var normControl = InstitutionalIdentifiers.NormalizeControlNumber(request.ControlNumber);
        if (string.IsNullOrEmpty(normControl) || normControl.Length > 32)
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El campo 'controlNumber' es obligatorio (máx. 32 caracteres).",
                "Parámetro inválido");
        }

        var normType = (request.TramiteType ?? string.Empty).Trim().ToLowerInvariant();
        if (!ValidTramiteTypes.Contains(normType))
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El campo 'tramiteType' debe ser 'social_service' o 'internship'.",
                "Parámetro inválido");
        }

        var normReleaseFolio = InstitutionalIdentifiers.NormalizeOptionalUpper(request.ReleaseCertificateFolio);
        if (normReleaseFolio is { Length: > 64 })
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El campo 'releaseCertificateFolio' no debe exceder 64 caracteres.",
                "Parámetro inválido");
        }

        var normActFolio = string.IsNullOrWhiteSpace(request.SchoolServicesActFolio)
            ? null
            : request.SchoolServicesActFolio.Trim();
        if (normActFolio is { Length: > 64 })
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El campo 'schoolServicesActFolio' no debe exceder 64 caracteres.",
                "Parámetro inválido");
        }

        var normActorEmail = InstitutionalIdentifiers.NormalizeInstitutionalEmail(request.ActorEmail);
        if (normActorEmail is not null && !InstitutionalIdentifiers.IsValidEmail(normActorEmail))
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El campo 'actorEmail' debe ser un correo institucional válido.",
                "Parámetro inválido");
        }

        var normExternalRef = string.IsNullOrWhiteSpace(request.ExternalReference)
            ? null
            : request.ExternalReference.Trim();
        if (normExternalRef is { Length: > 128 })
        {
            throw new AppException(
                StatusCodes.Status400BadRequest,
                "integration.invalid_filter",
                "El campo 'externalReference' no debe exceder 128 caracteres.",
                "Parámetro inválido");
        }

        var normSourceSystem = string.IsNullOrWhiteSpace(sourceSystem) ? "unknown" : sourceSystem.Trim();
        if (normSourceSystem.Length > 64)
        {
            normSourceSystem = normSourceSystem[..64];
        }

        var payloadHash = InstitutionalIdentifiers.ComputePayloadHash(
            "school_services_act_ack",
            normControl,
            normType,
            normReleaseFolio,
            normActFolio,
            normActorEmail,
            normExternalRef);

        var existing = await db.DistributedTransactionLogs
            .AsNoTracking()
            .SingleOrDefaultAsync(
                t => t.DeletedAt == null && t.SourceSystem == normSourceSystem && t.IdempotencyKey == normIdempotencyKey,
                cancellationToken);

        if (existing is not null)
        {
            return await BuildReplayResponseAsync(existing, payloadHash, cancellationToken);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var student = await db.Students
            .AsNoTracking()
            .Where(s => s.DeletedAt == null && s.ControlNumber.ToUpper() == normControl)
            .Select(s => new { s.Id, s.ControlNumber })
            .SingleOrDefaultAsync(cancellationToken);

        if (student is null)
        {
            throw new NotFoundException(
                "integration.student_not_found",
                $"No se encontró un estudiante con número de control '{normControl}'.");
        }

        var now = timeProvider.GetUtcNow();
        long tramiteId;
        bool actSent;
        string? actFolio;
        DateTimeOffset? actSentAt;

        if (normType == "social_service")
        {
            var releasedList = await db.SocialServices
                .Where(ss => ss.DeletedAt == null && ss.StudentId == student.Id && ss.Status == "released")
                .OrderByDescending(ss => ss.ReleasedAt)
                .ThenByDescending(ss => ss.Id)
                .ToListAsync(cancellationToken);

            if (releasedList.Count == 0)
            {
                throw new NotFoundException(
                    "integration.released_tramite_not_found",
                    $"El estudiante '{student.ControlNumber}' no cuenta con un trámite liberado de Servicio Social.");
            }

            var target = normReleaseFolio is null
                ? releasedList[0]
                : releasedList.FirstOrDefault(ss => string.Equals(
                    InstitutionalIdentifiers.NormalizeOptionalUpper(ss.ReleaseCertificateFolio),
                    normReleaseFolio,
                    StringComparison.Ordinal));

            if (target is null)
            {
                throw new ConflictException(
                    "integration.folio_mismatch",
                    $"El folio de constancia '{normReleaseFolio}' no coincide con el trámite liberado de Servicio Social del estudiante '{student.ControlNumber}'.");
            }

            target.SchoolServicesActSent = true;
            target.SchoolServicesActSentAt ??= now;
            if (normActFolio is not null && string.IsNullOrWhiteSpace(target.SchoolServicesActFolio))
            {
                target.SchoolServicesActFolio = normActFolio;
            }

            tramiteId = target.Id;
            actSent = target.SchoolServicesActSent;
            actFolio = target.SchoolServicesActFolio;
            actSentAt = target.SchoolServicesActSentAt;
        }
        else
        {
            var releasedList = await db.Internships
                .Where(i => i.DeletedAt == null && i.StudentId == student.Id && i.Status == "released")
                .OrderByDescending(i => i.ReleasedAt)
                .ThenByDescending(i => i.Id)
                .ToListAsync(cancellationToken);

            if (releasedList.Count == 0)
            {
                throw new NotFoundException(
                    "integration.released_tramite_not_found",
                    $"El estudiante '{student.ControlNumber}' no cuenta con un trámite liberado de Prácticas Profesionales.");
            }

            var target = normReleaseFolio is null
                ? releasedList[0]
                : releasedList.FirstOrDefault(i => string.Equals(
                    InstitutionalIdentifiers.NormalizeOptionalUpper(i.ReleaseCertificateFolio),
                    normReleaseFolio,
                    StringComparison.Ordinal));

            if (target is null)
            {
                throw new ConflictException(
                    "integration.folio_mismatch",
                    $"El folio de constancia '{normReleaseFolio}' no coincide con el trámite liberado de Prácticas Profesionales del estudiante '{student.ControlNumber}'.");
            }

            target.SchoolServicesActSent = true;
            target.SchoolServicesActSentAt ??= now;
            if (normActFolio is not null && string.IsNullOrWhiteSpace(target.SchoolServicesActFolio))
            {
                target.SchoolServicesActFolio = normActFolio;
            }

            tramiteId = target.Id;
            actSent = target.SchoolServicesActSent;
            actFolio = target.SchoolServicesActFolio;
            actSentAt = target.SchoolServicesActSentAt;
        }

        var log = new DistributedTransactionLog
        {
            CorrelationId = normCorrelationId,
            IdempotencyKey = normIdempotencyKey,
            SourceSystem = normSourceSystem,
            OperationType = "school_services_act_ack",
            SubjectIdentifierType = InstitutionalIdentifiers.SubjectControlNumber,
            SubjectIdentifier = student.ControlNumber,
            ActorEmail = normActorEmail,
            TramiteType = normType,
            TramiteId = tramiteId,
            ExternalReference = normExternalRef,
            Status = "applied",
            PayloadHash = payloadHash,
            ResultSummary = $"act_sent={actSent};folio={actFolio ?? string.Empty}"
        };

        db.DistributedTransactionLogs.Add(log);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_distributed_tx__source_idempotency" })
        {
            await transaction.RollbackAsync(cancellationToken);
            var concurrent = await db.DistributedTransactionLogs
                .AsNoTracking()
                .SingleAsync(
                    t => t.DeletedAt == null && t.SourceSystem == normSourceSystem && t.IdempotencyKey == normIdempotencyKey,
                    cancellationToken);
            return await BuildReplayResponseAsync(concurrent, payloadHash, cancellationToken);
        }

        return new SchoolServicesActAckResponse(
            log.Id,
            log.CorrelationId,
            log.IdempotencyKey,
            Replayed: false,
            student.ControlNumber,
            normType,
            tramiteId,
            actSent,
            actFolio,
            actSentAt,
            log.ExternalReference,
            log.Status,
            log.CreatedAt);
    }

    private async Task<SchoolServicesActAckResponse> BuildReplayResponseAsync(
        DistributedTransactionLog existing,
        string payloadHash,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(existing.PayloadHash, payloadHash, StringComparison.Ordinal))
        {
            throw new ConflictException(
                "integration.idempotency_conflict",
                $"La llave de idempotencia '{existing.IdempotencyKey}' ya fue utilizada con un payload diferente.");
        }

        bool actSent = true;
        string? actFolio = null;
        DateTimeOffset? actSentAt = null;

        if (existing.TramiteType == "social_service" && existing.TramiteId.HasValue)
        {
            var ss = await db.SocialServices
                .AsNoTracking()
                .Where(x => x.Id == existing.TramiteId.Value)
                .Select(x => new { x.SchoolServicesActSent, x.SchoolServicesActFolio, x.SchoolServicesActSentAt })
                .SingleOrDefaultAsync(cancellationToken);
            if (ss is not null)
            {
                actSent = ss.SchoolServicesActSent;
                actFolio = ss.SchoolServicesActFolio;
                actSentAt = ss.SchoolServicesActSentAt;
            }
        }
        else if (existing.TramiteType == "internship" && existing.TramiteId.HasValue)
        {
            var intern = await db.Internships
                .AsNoTracking()
                .Where(x => x.Id == existing.TramiteId.Value)
                .Select(x => new { x.SchoolServicesActSent, x.SchoolServicesActFolio, x.SchoolServicesActSentAt })
                .SingleOrDefaultAsync(cancellationToken);
            if (intern is not null)
            {
                actSent = intern.SchoolServicesActSent;
                actFolio = intern.SchoolServicesActFolio;
                actSentAt = intern.SchoolServicesActSentAt;
            }
        }

        return new SchoolServicesActAckResponse(
            existing.Id,
            existing.CorrelationId,
            existing.IdempotencyKey,
            Replayed: true,
            existing.SubjectIdentifier,
            existing.TramiteType ?? string.Empty,
            existing.TramiteId ?? 0,
            actSent,
            actFolio,
            actSentAt,
            existing.ExternalReference,
            existing.Status,
            existing.CreatedAt);
    }

    private async Task<string?> ResolveReleasedByEmailAsync(
        string tramiteType,
        long tramiteId,
        long? fallbackUpdatedBy,
        CancellationToken cancellationToken)
    {
        var map = await ResolveReleasedByEmailsBatchAsync(tramiteType, [(tramiteId, fallbackUpdatedBy)], cancellationToken);
        return map.GetValueOrDefault(tramiteId);
    }

    private async Task<Dictionary<long, string?>> ResolveReleasedByEmailsBatchAsync(
        string tramiteType,
        IReadOnlyList<(long TramiteId, long? FallbackUpdatedBy)> entries,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<long, string?>();
        if (entries.Count == 0)
        {
            return result;
        }

        var tramiteIds = entries.Select(e => e.TramiteId).Distinct().ToList();
        var logRows = await db.TramiteStatusLogs
            .AsNoTracking()
            .Where(l => l.DeletedAt == null
                && l.TramiteType == tramiteType
                && tramiteIds.Contains(l.TramiteId)
                && l.NewStatus == "released")
            .OrderByDescending(l => l.CreatedAt)
            .ThenByDescending(l => l.Id)
            .Select(l => new
            {
                l.TramiteId,
                Email = l.ActorEmail ?? (l.ChangedByUser != null ? l.ChangedByUser.Email : null)
            })
            .ToListAsync(cancellationToken);

        foreach (var row in logRows)
        {
            if (!result.ContainsKey(row.TramiteId) && !string.IsNullOrWhiteSpace(row.Email))
            {
                result[row.TramiteId] = InstitutionalIdentifiers.NormalizeInstitutionalEmail(row.Email);
            }
        }

        var missingUserIds = entries
            .Where(e => !result.ContainsKey(e.TramiteId) && e.FallbackUpdatedBy.HasValue)
            .Select(e => e.FallbackUpdatedBy!.Value)
            .Distinct()
            .ToList();

        if (missingUserIds.Count > 0)
        {
            var userEmails = await db.Users
                .AsNoTracking()
                .Where(u => missingUserIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => InstitutionalIdentifiers.NormalizeInstitutionalEmail(u.Email), cancellationToken);

            foreach (var entry in entries)
            {
                if (!result.ContainsKey(entry.TramiteId) && entry.FallbackUpdatedBy.HasValue
                    && userEmails.TryGetValue(entry.FallbackUpdatedBy.Value, out var email))
                {
                    result[entry.TramiteId] = email;
                }
            }
        }

        return result;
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
