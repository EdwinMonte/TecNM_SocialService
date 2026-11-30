using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TecNM.Api.Core.Http;
using TecNM.Api.Core.OpenApi;
using TecNM.Api.Core.Security;

namespace TecNM.Api.Modules.Integration;

[ApiController]
[Route("api/v1/institutional")]
[ApiExplorerSettings(GroupName = OpenApiSetup.InstitutionalDocumentName)]
[Tags("Integración Institucional")]
[Produces("application/json")]
public sealed class IntegrationController(IntegrationService integrationService) : ControllerBase
{
    [HttpGet("students/{controlNumber}/accreditation")]
    [Authorize(Policy = ApiKeyAuthenticationDefaults.PolicyName)]
    [EndpointSummary("Consultar estatus de acreditación de un estudiante")]
    [EndpointDescription("Devuelve el estatus consolidado de Servicio Social y Prácticas Profesionales para el número de control indicado, priorizando trámites liberados.")]
    [ProducesResponseType<StudentAccreditationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<StudentAccreditationResponse>> GetStudentAccreditation(
        string controlNumber,
        CancellationToken cancellationToken = default)
    {
        var result = await integrationService.GetStudentAccreditationAsync(controlNumber, cancellationToken);
        return Ok(result);
    }

    [HttpGet("releases")]
    [Authorize(Policy = ApiKeyAuthenticationDefaults.PolicyName)]
    [EndpointSummary("Listar liberaciones y actas institucionales")]
    [EndpointDescription("Devuelve un listado paginado de trámites de Servicio Social y/o Prácticas Profesionales con estatus 'released', filtrable por tipo, periodo, carrera, envío de acta y rango de fechas.")]
    [ProducesResponseType<PagedResponse<InstitutionalReleaseItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PagedResponse<InstitutionalReleaseItem>>> GetReleases(
        [FromQuery] string? tramiteType = null,
        [FromQuery] string? periodCode = null,
        [FromQuery] string? careerCode = null,
        [FromQuery] bool? schoolServicesActSent = null,
        [FromQuery] DateOnly? releasedFrom = null,
        [FromQuery] DateOnly? releasedTo = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await integrationService.GetReleasesAsync(
            tramiteType,
            periodCode,
            careerCode,
            schoolServicesActSent,
            releasedFrom,
            releasedTo,
            page,
            pageSize,
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("companies")]
    [Authorize(Policy = ApiKeyAuthenticationDefaults.PolicyName)]
    [EndpointSummary("Listar empresas y convenios vigentes")]
    [EndpointDescription("Devuelve el catálogo paginado de dependencias/empresas activas junto con sus convenios vigentes a la fecha actual en zona horaria America/Monterrey.")]
    [ProducesResponseType<PagedResponse<InstitutionalCompanyItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PagedResponse<InstitutionalCompanyItem>>> GetCompanies(
        [FromQuery] string? sector = null,
        [FromQuery] string? companyType = null,
        [FromQuery] bool onlyWithActiveAgreement = true,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await integrationService.GetCompaniesAsync(
            sector,
            companyType,
            onlyWithActiveAgreement,
            search,
            page,
            pageSize,
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("indicators")]
    [Authorize(Policy = ApiKeyAuthenticationDefaults.PolicyName)]
    [EndpointSummary("Consultar indicadores institucionales agregados")]
    [EndpointDescription("Devuelve totales agregados por estado y desglose por carrera para Servicio Social y Prácticas Profesionales, más el conteo de empresas con convenio vigente.")]
    [ProducesResponseType<InstitutionalIndicatorsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<InstitutionalIndicatorsResponse>> GetIndicators(
        [FromQuery] string? periodCode = null,
        [FromQuery] string? schoolYear = null,
        CancellationToken cancellationToken = default)
    {
        var result = await integrationService.GetIndicatorsAsync(periodCode, schoolYear, cancellationToken);
        return Ok(result);
    }

    [HttpGet("periods")]
    [Authorize(Policy = ApiKeyAuthenticationDefaults.PolicyName)]
    [EndpointSummary("Listar periodos académicos disponibles")]
    [EndpointDescription("Devuelve los periodos académicos registrados para facilitar el descubrimiento de filtros válidos (periodCode y schoolYear).")]
    [ProducesResponseType<IReadOnlyList<InstitutionalPeriodItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<InstitutionalPeriodItem>>> GetPeriods(
        CancellationToken cancellationToken = default)
    {
        var result = await integrationService.GetPeriodsAsync(cancellationToken);
        return Ok(result);
    }

    [HttpGet("authorities")]
    [Authorize(Policy = ApiKeyAuthenticationDefaults.PolicyName)]
    [EndpointSummary("Listar autoridades institucionales activas")]
    [EndpointDescription("Devuelve las autoridades institucionales vigentes con sus llaves lógicas (roleKey y correo institucional) para correlación documental.")]
    [ProducesResponseType<IReadOnlyList<InstitutionalAuthorityItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<InstitutionalAuthorityItem>>> GetAuthorities(
        CancellationToken cancellationToken = default)
    {
        var result = await integrationService.GetAuthoritiesAsync(cancellationToken);
        return Ok(result);
    }

    [HttpGet("transactions/{correlationId}")]
    [Authorize(Policy = ApiKeyAuthenticationDefaults.PolicyName)]
    [EndpointSummary("Consultar trazabilidad de transacciones distribuidas")]
    [EndpointDescription("Devuelve los registros de conciliación multibase asociados al correlationId indicado.")]
    [ProducesResponseType<IReadOnlyList<DistributedTransactionItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<DistributedTransactionItem>>> GetTransactionsByCorrelationId(
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        var result = await integrationService.GetTransactionsByCorrelationIdAsync(correlationId, cancellationToken);
        return Ok(result);
    }

    [HttpPost("transactions/school-services-act-ack")]
    [Authorize(Policy = ApiKeyAuthenticationDefaults.ReconcilePolicyName)]
    [EndpointSummary("Confirmar recepción de acta de liberación (conciliación multibase idempotente)")]
    [EndpointDescription("Registra de forma idempotente el acuse de recepción/registro de acta en Servicios Escolares o SIE usando llaves foráneas lógicas (controlNumber, tramiteType, actorEmail). Requiere scope 'sspp.reconcile' y header 'Idempotency-Key'.")]
    [ProducesResponseType<SchoolServicesActAckResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<SchoolServicesActAckResponse>> AcknowledgeSchoolServicesAct(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromHeader(Name = "X-Correlation-Id")] string? correlationId,
        [FromBody] SchoolServicesActAckRequest request,
        CancellationToken cancellationToken = default)
    {
        var sourceSystem = User.FindFirst("client_name")?.Value ?? "unknown";
        var result = await integrationService.AcknowledgeSchoolServicesActAsync(
            sourceSystem,
            idempotencyKey,
            correlationId,
            request,
            cancellationToken);

        Response.Headers["X-Correlation-Id"] = result.CorrelationId;
        return Ok(result);
    }
}
