namespace TecNM.Api.Modules.Users;

public sealed record UserListItem(
    long Id,
    string Username,
    string Email,
    string FullName,
    string[] Roles,
    bool IsActive,
    bool IsLinkedToLoginControl,
    long? StudentId);

public sealed record UserDetail(
    long Id,
    string Username,
    string Email,
    string FullName,
    string[] Roles,
    bool IsActive,
    bool IsLinkedToLoginControl,
    long? StudentId,
    string FirstName,
    string FirstSurname,
    string? SecondSurname,
    string? GoogleEmail,
    string? MicrosoftEmail,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateUserRequest(
    string Email,
    string FirstName,
    string FirstSurname,
    string? SecondSurname,
    string[] Roles);

public sealed record UpdateUserRequest(
    string Email,
    string FirstName,
    string FirstSurname,
    string? SecondSurname,
    string[] Roles);

public sealed record UpdateUserStatusRequest(bool IsActive);

public sealed record RoleItem(long Id, string Name, string? Description);
