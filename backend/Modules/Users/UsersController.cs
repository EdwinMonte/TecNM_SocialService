using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TecNM.Api.Core.Http;

namespace TecNM.Api.Modules.Users;

[ApiController]
[Route("api/users")]
[Authorize(Roles = "admin,department_head")]
public sealed class UsersController(UsersService usersService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResponse<UserListItem>>> GetPaged(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? role = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] string? sort = null,
        CancellationToken cancellationToken = default) =>
        Ok(await usersService.GetPagedAsync(page, pageSize, search, role, isActive, sort, cancellationToken));

    [HttpGet("{id:long}")]
    public async Task<ActionResult<UserDetail>> GetById(long id, CancellationToken cancellationToken = default) =>
        Ok(await usersService.GetByIdAsync(id, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<UserDetail>> Create(
        [FromBody] CreateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        var created = await usersService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<UserDetail>> Update(
        long id,
        [FromBody] UpdateUserRequest request,
        CancellationToken cancellationToken = default) =>
        Ok(await usersService.UpdateAsync(id, request, cancellationToken));

    [HttpPatch("{id:long}/status")]
    public async Task<ActionResult<UserDetail>> SetStatus(
        long id,
        [FromBody] UpdateUserStatusRequest request,
        CancellationToken cancellationToken = default) =>
        Ok(await usersService.SetStatusAsync(id, request.IsActive, cancellationToken));

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken = default)
    {
        await usersService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpGet("/api/roles")]
    public async Task<ActionResult<IReadOnlyList<RoleItem>>> GetRoles(CancellationToken cancellationToken = default) =>
        Ok(await usersService.GetRolesAsync(cancellationToken));
}
