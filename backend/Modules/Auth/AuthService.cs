using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Auth;

public sealed record JwtSettings(
    string Issuer,
    string Audience,
    int LifetimeHours,
    SymmetricSecurityKey SigningKey);

public sealed class AuthService(
    TecNMDbContext dbContext,
    JwtSettings jwtSettings)
{
    public const long DefaultRoleId = 1;

    public async Task<SsoSignInResult> SignInFromLoginControlAsync(
        LoginControlUser identity,
        LoginControlSession centralSession,
        CancellationToken cancellationToken)
    {
        var microsoftEmail = NormalizeEmail(identity.MicrosoftEmail);
        var googleEmail = NormalizeEmail(identity.GoogleEmail);
        var primaryEmail = microsoftEmail ?? googleEmail;

        if (identity.Id == Guid.Empty || primaryEmail is null)
        {
            return new(null, "invalid_identity");
        }

        if (centralSession.Id == Guid.Empty || centralSession.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return new(null, "expired_central_session");
        }

        var firstName = string.IsNullOrWhiteSpace(identity.FirstNames) ? "Usuario" : identity.FirstNames.Trim();
        var firstSurname = string.IsNullOrWhiteSpace(identity.PaternalLastName) ? "TecNM" : identity.PaternalLastName.Trim();
        var secondSurname = string.IsNullOrWhiteSpace(identity.MaternalLastName) ? null : identity.MaternalLastName.Trim();
        if (firstName.Length > 100) firstName = firstName[..100];
        if (firstSurname.Length > 70) firstSurname = firstSurname[..70];
        if (secondSurname?.Length > 70) secondSurname = secondSurname[..70];

        var user = await dbContext.Users
            .Include(item => item.UserRoles)
            .ThenInclude(item => item.Role)
            .SingleOrDefaultAsync(item => item.ExternalId == identity.Id, cancellationToken);

        if (user is null)
        {
            var candidateEmails = new[] { microsoftEmail, googleEmail }
                .Where(e => e is not null)
                .Cast<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var matches = await dbContext.Users
                .Include(item => item.UserRoles)
                .ThenInclude(item => item.Role)
                .Where(item => item.ExternalId == null
                    && (candidateEmails.Contains(item.Email.ToLower())
                        || candidateEmails.Contains(item.Username.ToLower())
                        || (item.MicrosoftEmail != null && candidateEmails.Contains(item.MicrosoftEmail.ToLower()))
                        || (item.GoogleEmail != null && candidateEmails.Contains(item.GoogleEmail.ToLower()))))
                .ToListAsync(cancellationToken);

            if (matches.Count > 1)
            {
                return new(null, "ambiguous_account");
            }

            user = matches.SingleOrDefault();
            if (user is not null)
            {
                user.ExternalId = identity.Id;
                user.GoogleEmail = googleEmail ?? user.GoogleEmail;
                user.MicrosoftEmail = microsoftEmail ?? user.MicrosoftEmail;
                user.FirstName = firstName;
                user.FirstSurname = firstSurname;
                user.SecondSurname = secondSurname;
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            else
            {
                var defaultRole = await dbContext.Roles
                    .SingleOrDefaultAsync(r => r.Id == DefaultRoleId && r.DeletedAt == null, cancellationToken);
                if (defaultRole is null)
                {
                    return new(null, "default_role_missing");
                }

                user = new User
                {
                    ExternalId = identity.Id,
                    Username = primaryEmail,
                    Email = primaryEmail,
                    GoogleEmail = googleEmail,
                    MicrosoftEmail = microsoftEmail,
                    PasswordHash = null,
                    FirstName = firstName,
                    FirstSurname = firstSurname,
                    SecondSurname = secondSurname,
                    IsActive = true
                };

                var assignment = new UserRole { User = user, RoleId = defaultRole.Id, Role = defaultRole };
                user.UserRoles.Add(assignment);
                dbContext.Users.Add(user);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            var changed = false;
            if (googleEmail is not null && user.GoogleEmail != googleEmail) { user.GoogleEmail = googleEmail; changed = true; }
            if (microsoftEmail is not null && user.MicrosoftEmail != microsoftEmail) { user.MicrosoftEmail = microsoftEmail; changed = true; }
            if (user.FirstName != firstName) { user.FirstName = firstName; changed = true; }
            if (user.FirstSurname != firstSurname) { user.FirstSurname = firstSurname; changed = true; }
            if (user.SecondSurname != secondSurname) { user.SecondSurname = secondSurname; changed = true; }
            if (changed)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        if (!user.IsActive)
        {
            return new(null, "inactive_account");
        }

        var roles = user.UserRoles
            .Where(ur => ur.DeletedAt == null && ur.Role != null && ur.Role.DeletedAt == null)
            .Select(ur => ur.Role!.Name)
            .Distinct()
            .ToArray();

        if (roles.Length == 0)
        {
            var defaultRole = await dbContext.Roles
                .SingleOrDefaultAsync(r => r.Id == DefaultRoleId && r.DeletedAt == null, cancellationToken);
            if (defaultRole is not null)
            {
                dbContext.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = defaultRole.Id });
                await dbContext.SaveChangesAsync(cancellationToken);
                roles = [defaultRole.Name];
            }
        }

        return new(CreateSession(user, roles, identity.Id, centralSession), null);
    }

    public UserResponse? GetCurrentUser(ClaimsPrincipal principal)
    {
        var idValue = principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var username = principal.FindFirst("username")?.Value;
        var email = principal.FindFirst(JwtRegisteredClaimNames.Email)?.Value;
        var name = principal.FindFirst(JwtRegisteredClaimNames.Name)?.Value;
        var roles = principal.FindAll("roles").Select(c => c.Value).Distinct().ToArray();
        if (roles.Length == 0)
        {
            roles = principal.FindAll("role").Select(c => c.Value).Distinct().ToArray();
        }

        if (!long.TryParse(idValue, CultureInfo.InvariantCulture, out var id)
            || string.IsNullOrWhiteSpace(username)
            || string.IsNullOrWhiteSpace(email)
            || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return new UserResponse(id, username, email, name, roles);
    }

    private AuthSession CreateSession(User user, string[] roles, Guid externalUserId, LoginControlSession centralSession)
    {
        var localExpiry = DateTimeOffset.UtcNow.AddHours(jwtSettings.LifetimeHours);
        var expiresAt = localExpiry <= centralSession.ExpiresAt ? localExpiry : centralSession.ExpiresAt;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString(CultureInfo.InvariantCulture)),
            new("username", user.Username),
            new("sv", user.SessionVersion.ToString(CultureInfo.InvariantCulture)),
            new("lc_uid", externalUserId.ToString("D")),
            new("lc_sid", centralSession.Id.ToString("D")),
            new("lc_exp", centralSession.ExpiresAt.ToString("O", CultureInfo.InvariantCulture)),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Name, user.FullName)
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim("roles", role));
            claims.Add(new Claim("role", role));
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var token = new JwtSecurityToken(
            issuer: jwtSettings.Issuer,
            audience: jwtSettings.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(
                jwtSettings.SigningKey,
                SecurityAlgorithms.HmacSha256));

        return new AuthSession(
            new UserResponse(user.Id, user.Username, user.Email, user.FullName, roles),
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt);
    }

    private static string? NormalizeEmail(string? value)
    {
        var trimmed = value?.Trim().ToLowerInvariant();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
