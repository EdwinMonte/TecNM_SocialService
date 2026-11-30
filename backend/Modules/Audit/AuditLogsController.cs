using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TecNM.Api.Core.Http;

namespace TecNM.Api.Modules.Audit;

[ApiController]
[Route("api/audit-logs")]
[Authorize(Roles = "department_head")]
public sealed class AuditLogsController(AuditLogsService service) : ControllerBase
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
}
