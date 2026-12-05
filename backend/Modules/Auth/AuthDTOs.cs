namespace TecNM.Api.Modules.Auth;

public sealed record UserResponse(
    long Id,
    string Username,
    string Email,
    string Name,
    string[] Roles);

public sealed record AuthSession(
    UserResponse User,
    string Token,
    DateTimeOffset ExpiresAt);

public sealed record SsoSignInResult(
    AuthSession? Session,
    string? ErrorCode);
