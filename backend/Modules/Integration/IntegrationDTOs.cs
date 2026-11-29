namespace TecNM.Api.Modules.Integration;

public sealed record StudentAccreditationResponse(
    string ControlNumber,
    string FullName,
    string CareerCode,
    string CareerName,
    int CurrentSemester,
    decimal CurriculumProgressPercentage,
    bool IsEnrolled,
    SocialServiceAccreditationSummary? SocialService,
    InternshipAccreditationSummary? Internship);

public sealed record SocialServiceAccreditationSummary(
    long Id,
    string PeriodCode,
    string PeriodName,
    string Status,
    bool IsReleased,
    int AccumulatedHours,
    int RequiredHours,
    DateOnly StartDate,
    DateOnly EndDate,
    string? ReleaseCertificateFolio,
    DateTimeOffset? ReleasedAt,
    string? FinalGradeLevel,
    decimal? FinalScore,
    bool SchoolServicesActSent,
    string? SchoolServicesActFolio,
    string CompanyName);

public sealed record InternshipAccreditationSummary(
    long Id,
    string PeriodCode,
    string PeriodName,
    string Status,
    bool IsReleased,
    int CompletedHours,
    int RequiredHours,
    int CreditsAwarded,
    DateOnly? StartDate,
    DateOnly? EndDate,
    string? ReleaseCertificateFolio,
    DateOnly? ReleaseDate,
    DateTimeOffset? ReleasedAt,
    bool SchoolServicesActSent,
    string? SchoolServicesActFolio,
    string? CompanyName);

public sealed record InstitutionalReleaseItem(
    string TramiteType,
    long TramiteId,
    string ControlNumber,
    string StudentFullName,
    string CareerCode,
    string CareerName,
    string PeriodCode,
    string PeriodName,
    string? CompanyName,
    string? ReleaseCertificateFolio,
    DateTimeOffset? ReleasedAt,
    bool SchoolServicesActSent,
    string? SchoolServicesActFolio,
    int? CreditsAwarded,
    string? FinalGradeLevel,
    decimal? FinalScore);

public sealed record InstitutionalAgreementSummary(
    string AgreementNumber,
    string AgreementType,
    DateOnly SignedDate,
    DateOnly ExpirationDate);

public sealed record InstitutionalCompanyItem(
    long Id,
    string? Rfc,
    string Name,
    string? CommercialName,
    string CompanyType,
    string Sector,
    string CompanySize,
    string City,
    string State,
    bool IsTecnmInternal,
    IReadOnlyList<InstitutionalAgreementSummary> ActiveAgreements);

public sealed record CareerTramiteCount(
    string CareerCode,
    string CareerName,
    int Total,
    int Active,
    int Released);

public sealed record TramiteStatusBreakdown(
    int Total,
    int Requested,
    int Approved,
    int Accepted,
    int Active,
    int CompletedPendingReview,
    int Released,
    int Cancelled,
    int NonCompliant,
    IReadOnlyList<CareerTramiteCount> ByCareer);

public sealed record InstitutionalIndicatorsResponse(
    string? PeriodCode,
    string? PeriodName,
    string? SchoolYear,
    DateTimeOffset GeneratedAtUtc,
    TramiteStatusBreakdown SocialService,
    TramiteStatusBreakdown Internship,
    int ActiveCompaniesWithValidAgreement);

public sealed record InstitutionalPeriodItem(
    long Id,
    string Code,
    string Name,
    string SchoolYear,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsActive);
