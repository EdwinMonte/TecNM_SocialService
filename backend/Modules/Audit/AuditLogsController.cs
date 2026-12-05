using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TecNM.Api.Core.Http;
using TecNM.Api.Core.Security;

namespace TecNM.Api.Modules.Audit;

[ApiController]
[Route("api/audit-logs")]
[Authorize(Roles = AppRoles.AdminOrDepartmentHead)]
public sealed class AuditLogsController(
    AuditLogsService service,
    AuditRecordsService recordsService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResponse<AuditLogResponse>>> GetAuditLogs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null,
        [FromQuery] string? module = null,
        [FromQuery] string? tableName = null,
        [FromQuery] string? operation = null,
        [FromQuery] long? actorUserId = null,
        [FromQuery] string? actor = null,
        [FromQuery] string? recordPk = null,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        CancellationToken cancellationToken = default)
    {
        var query = new AuditLogFilterQuery(
            page,
            pageSize,
            search,
            module,
            tableName,
            operation,
            actorUserId,
            actor,
            recordPk,
            from,
            to);

        return Ok(await service.GetPagedAsync(query, cancellationToken));
    }

    [HttpGet("records")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<PagedResponse<AuditRecordResponse>>> GetAuditRecords(
        [FromQuery] string entity = "students",
        [FromQuery] string status = "all",
        [FromQuery] string? search = null,
        [FromQuery] long? actorUserId = null,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var query = new AuditRecordFilterQuery(
            entity,
            status,
            search,
            actorUserId,
            from,
            to,
            page,
            pageSize);

        return Ok(await recordsService.GetRecordsAsync(query, cancellationToken));
    }
}
