using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Core.Exceptions;
using TecNM.Api.Core.Http;
using TecNM.Api.Core.Security;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Users;

public sealed class UsersService(TecNMDbContext dbContext, ICurrentUser currentUser)
{
    public async Task<PagedResponse<UserListItem>> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        string? role,
        bool? isActive,
        string? sort,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.Users
            .AsNoTracking()
            .Include(u => u.UserRoles.Where(ur => ur.DeletedAt == null))
            .ThenInclude(ur => ur.Role)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(u =>
                u.Username.ToLower().Contains(term)
                || u.Email.ToLower().Contains(term)
                || u.FirstName.ToLower().Contains(term)
                || u.FirstSurname.ToLower().Contains(term)
                || (u.SecondSurname != null && u.SecondSurname.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            var normalizedRole = role.Trim().ToLowerInvariant();
            query = query.Where(u => u.UserRoles.Any(ur =>
                ur.DeletedAt == null && ur.Role != null && ur.Role.DeletedAt == null && ur.Role.Name == normalizedRole));
        }

        if (isActive.HasValue)
        {
            query = query.Where(u => u.IsActive == isActive.Value);
        }

        query = sort?.Trim().ToLowerInvariant() switch
        {
            "username" => query.OrderBy(u => u.Username).ThenBy(u => u.Id),
            "createdat" => query.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id),
            _ => query.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id)
        };

        var totalItems = await query.CountAsync(cancellationToken);
        var users = await query
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(cancellationToken);

        var userIds = users.Select(u => u.Id).ToArray();
        var studentMap = userIds.Length == 0
            ? new Dictionary<long, long>()
            : await dbContext.Students
                .AsNoTracking()
                .Where(s => s.UserId != null && userIds.Contains(s.UserId.Value))
                .ToDictionaryAsync(s => s.UserId!.Value, s => s.Id, cancellationToken);

        var items = users.Select(u => ToListItem(u, studentMap.TryGetValue(u.Id, out var sid) ? sid : null)).ToList();
        var totalPages = (int)Math.Ceiling(totalItems / (double)safeSize);
        return new PagedResponse<UserListItem>(items, safePage, safeSize, totalItems, totalPages);
    }

    public async Task<UserDetail> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .Include(u => u.UserRoles.Where(ur => ur.DeletedAt == null))
            .ThenInclude(ur => ur.Role)
            .SingleOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new NotFoundException("users.not_found", $"Usuario con id {id} no encontrado.");

        var studentId = await dbContext.Students
            .AsNoTracking()
            .Where(s => s.UserId == user.Id)
            .Select(s => (long?)s.Id)
            .SingleOrDefaultAsync(cancellationToken);

        return ToDetail(user, studentId);
    }

    public async Task<UserDetail> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        var (email, firstName, firstSurname, secondSurname, roles) = await ValidateAndResolveAsync(
            request.Email, request.FirstName, request.FirstSurname, request.SecondSurname, request.Roles, null, cancellationToken);

        EnsureCanAssignRoles(roles);

        var user = new User
        {
            Username = email,
            Email = email,
            PasswordHash = null,
            FirstName = firstName,
            FirstSurname = firstSurname,
            SecondSurname = secondSurname,
            IsActive = true
        };

        foreach (var role in roles)
        {
            user.UserRoles.Add(new UserRole { User = user, RoleId = role.Id, Role = role });
        }

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetByIdAsync(user.Id, cancellationToken);
    }

    public async Task<UserDetail> UpdateAsync(long id, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .Include(u => u.UserRoles.Where(ur => ur.DeletedAt == null))
            .ThenInclude(ur => ur.Role)
            .SingleOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new NotFoundException("users.not_found", $"Usuario con id {id} no encontrado.");

        var (email, firstName, firstSurname, secondSurname, roles) = await ValidateAndResolveAsync(
            request.Email, request.FirstName, request.FirstSurname, request.SecondSurname, request.Roles, id, cancellationToken);

        EnsureCanManageTargetUser(user);
        EnsureCanAssignRoles(roles);

        var targetRoleIds = roles.Select(r => r.Id).ToHashSet();
        var existingAssignments = user.UserRoles.Where(ur => ur.DeletedAt == null).ToList();
        var existingRoleIds = existingAssignments.Select(ur => ur.RoleId).ToHashSet();

        var identityOrRolesChanged = !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase)
            || !existingRoleIds.SetEquals(targetRoleIds);

        if (currentUser.Id == user.Id)
        {
            if (currentUser.IsInRole("admin") && !roles.Any(r => r.Name == "admin"))
            {
                throw new BusinessRuleException("users.cannot_remove_own_admin_role", "No puedes retirar tu propio rol de Administrador.");
            }
            if (!currentUser.IsInRole("admin") && currentUser.IsInRole("department_head") && !roles.Any(r => r.Name == "department_head"))
            {
                throw new BusinessRuleException("users.cannot_remove_own_admin_role", "No puedes retirar tu propio rol de Jefatura de Vinculación.");
            }
        }

        user.Email = email;
        if (user.Username.Contains('@')) user.Username = email;
        user.FirstName = firstName;
        user.FirstSurname = firstSurname;
        user.SecondSurname = secondSurname;
        if (identityOrRolesChanged) user.SessionVersion++;

        foreach (var assignment in existingAssignments.Where(a => !targetRoleIds.Contains(a.RoleId)))
        {
            dbContext.UserRoles.Remove(assignment);
        }

        foreach (var roleId in targetRoleIds.Where(rid => !existingRoleIds.Contains(rid)))
        {
            dbContext.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleId });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetByIdAsync(user.Id, cancellationToken);
    }

    public async Task<UserDetail> SetStatusAsync(long id, bool isActive, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .Include(u => u.UserRoles.Where(ur => ur.DeletedAt == null))
            .ThenInclude(ur => ur.Role)
            .SingleOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new NotFoundException("users.not_found", $"Usuario con id {id} no encontrado.");

        EnsureCanManageTargetUser(user);

        if (!isActive && currentUser.Id == user.Id)
        {
            throw new BusinessRuleException("users.cannot_deactivate_self", "No puedes desactivar tu propia cuenta.");
        }

        if (user.IsActive != isActive)
        {
            user.IsActive = isActive;
            user.SessionVersion++;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return await GetByIdAsync(user.Id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .Include(u => u.UserRoles.Where(ur => ur.DeletedAt == null))
            .ThenInclude(ur => ur.Role)
            .SingleOrDefaultAsync(u => u.Id == id, cancellationToken)
            ?? throw new NotFoundException("users.not_found", $"Usuario con id {id} no encontrado.");

        EnsureCanManageTargetUser(user);

        if (currentUser.Id == user.Id)
        {
            throw new BusinessRuleException("users.cannot_delete_self", "No puedes eliminar tu propia cuenta.");
        }

        user.IsActive = false;
        user.SessionVersion++;
        dbContext.Users.Remove(user);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RoleItem>> GetRolesAsync(CancellationToken cancellationToken = default) =>
        await dbContext.Roles
            .AsNoTracking()
            .OrderBy(r => r.Id)
            .Select(r => new RoleItem(r.Id, r.Name, r.Description))
            .ToListAsync(cancellationToken);

    private void EnsureCanAssignRoles(IEnumerable<Role> targetRoles)
    {
        if (!currentUser.IsInRole("admin") && targetRoles.Any(r => r.Name == "admin"))
        {
            throw new AppException(403, "users.admin_role_restricted", "Solo un Administrador puede asignar o gestionar el rol admin.");
        }
    }

    private void EnsureCanManageTargetUser(User targetUser)
    {
        var targetIsAdmin = targetUser.UserRoles.Any(ur => ur.DeletedAt == null && ur.Role != null && ur.Role.Name == "admin");
        if (!currentUser.IsInRole("admin") && targetIsAdmin)
        {
            throw new AppException(403, "users.admin_account_protected", "Solo un Administrador puede modificar, desactivar o eliminar una cuenta con rol admin.");
        }
    }

    private async Task<(string Email, string FirstName, string FirstSurname, string? SecondSurname, List<Role> Roles)> ValidateAndResolveAsync(
        string? rawEmail,
        string? rawFirstName,
        string? rawFirstSurname,
        string? rawSecondSurname,
        string[]? rawRoles,
        long? excludeUserId,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var email = rawEmail?.Trim().ToLowerInvariant() ?? "";
        if (email.Length == 0 || email.Length > 254 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
            errors["email"] = ["Indica un correo institucional válido (máximo 254 caracteres)."];

        var firstName = rawFirstName?.Trim() ?? "";
        if (firstName.Length is 0 or > 100)
            errors["firstName"] = ["El nombre es obligatorio (máximo 100 caracteres)."];

        var firstSurname = rawFirstSurname?.Trim() ?? "";
        if (firstSurname.Length is 0 or > 70)
            errors["firstSurname"] = ["El apellido paterno es obligatorio (máximo 70 caracteres)."];

        var secondSurname = string.IsNullOrWhiteSpace(rawSecondSurname) ? null : rawSecondSurname.Trim();
        if (secondSurname?.Length > 70)
            errors["secondSurname"] = ["El apellido materno no puede exceder 70 caracteres."];

        var requestedRoleNames = (rawRoles ?? [])
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim().ToLowerInvariant())
            .Distinct()
            .ToArray();

        if (requestedRoleNames.Length == 0)
            errors["roles"] = ["Selecciona al menos un rol válido."];

        if (errors.Count > 0)
            throw new ValidationException(errors);

        var roles = await dbContext.Roles
            .Where(r => requestedRoleNames.Contains(r.Name))
            .ToListAsync(cancellationToken);

        if (roles.Count != requestedRoleNames.Length)
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["roles"] = ["Uno o más roles seleccionados no existen en el catálogo."]
            });
        }

        var emailInUse = await dbContext.Users.AnyAsync(
            u => u.Id != excludeUserId && (u.Email.ToLower() == email || u.Username.ToLower() == email),
            cancellationToken);

        if (emailInUse)
        {
            throw new ConflictException("users.duplicated_email", "Ya existe una cuenta registrada con ese correo institucional.",
                new Dictionary<string, string[]> { ["email"] = ["Este correo ya está registrado."] });
        }

        return (email, firstName, firstSurname, secondSurname, roles);
    }

    private static string[] ExtractRoles(User user) =>
        user.UserRoles
            .Where(ur => ur.DeletedAt == null && ur.Role != null && ur.Role.DeletedAt == null)
            .Select(ur => ur.Role!.Name)
            .Distinct()
            .OrderBy(r => r)
            .ToArray();

    private static UserListItem ToListItem(User user, long? studentId) =>
        new(user.Id, user.Username, user.Email, user.FullName, ExtractRoles(user), user.IsActive, user.ExternalId.HasValue, studentId);

    private static UserDetail ToDetail(User user, long? studentId) =>
        new(user.Id, user.Username, user.Email, user.FullName, ExtractRoles(user), user.IsActive, user.ExternalId.HasValue, studentId,
            user.FirstName, user.FirstSurname, user.SecondSurname, user.GoogleEmail, user.MicrosoftEmail, user.CreatedAt, user.UpdatedAt);
}
