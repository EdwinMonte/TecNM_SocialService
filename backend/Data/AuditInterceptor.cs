using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TecNM.Api.Core.Domain;
using TecNM.Api.Core.Entities;
using TecNM.Api.Core.Security;

namespace TecNM.Api.Data;

public sealed class AuditInterceptor(ICurrentUser currentUser) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        UpdateAuditFields(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        UpdateAuditFields(eventData.Context);
        await EnrichStatusLogLogicalKeysAsync(eventData.Context, cancellationToken);
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void UpdateAuditFields(DbContext? context)
    {
        if (context == null) return;

        var now = DateTimeOffset.UtcNow;
        var currentUserId = currentUser.Id;

        foreach (var entry in context.ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.Entity is Student student && (entry.State == EntityState.Added && student.SocialServiceEligiblePeriodId.HasValue || entry.State == EntityState.Modified && entry.Property(nameof(Student.SocialServiceEligiblePeriodId)).IsModified))
            {
                student.SocialServiceEligiblePeriodUpdatedAt = now;
                student.SocialServiceEligiblePeriodUpdatedBy = currentUserId;
            }
            if (entry.Entity is TramiteStatusLog statusLog && entry.State == EntityState.Added)
            {
                if (string.IsNullOrWhiteSpace(statusLog.ActorEmail) && !string.IsNullOrWhiteSpace(currentUser.Email))
                {
                    statusLog.ActorEmail = InstitutionalIdentifiers.NormalizeInstitutionalEmail(currentUser.Email);
                }
            }
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.CreatedBy = currentUserId;
                    entry.Entity.UpdatedBy = currentUserId;
                    break;

                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = currentUserId;
                    break;

                case EntityState.Deleted:
                    // Soft delete automático: intercepta borrado y convierte a UPDATE
                    entry.State = EntityState.Modified;
                    entry.Entity.DeletedAt = now;
                    entry.Entity.DeletedBy = currentUserId;
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = currentUserId;
                    break;
            }
        }
    }

    private static async Task EnrichStatusLogLogicalKeysAsync(DbContext? context, CancellationToken cancellationToken)
    {
        if (context is not TecNMDbContext db)
        {
            return;
        }

        var addedLogs = db.ChangeTracker.Entries<TramiteStatusLog>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)
            .ToList();

        if (addedLogs.Count == 0)
        {
            return;
        }

        foreach (var log in addedLogs)
        {
            if (string.IsNullOrWhiteSpace(log.ActorEmail) && log.ChangedBy > 0)
            {
                var email = await db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == log.ChangedBy)
                    .Select(u => u.Email)
                    .FirstOrDefaultAsync(cancellationToken);

                log.ActorEmail = InstitutionalIdentifiers.NormalizeInstitutionalEmail(email);
            }

            if (string.IsNullOrWhiteSpace(log.StudentControlNumber) && log.TramiteId > 0)
            {
                string? controlNumber = log.TramiteType switch
                {
                    "social_service" => await db.SocialServices
                        .AsNoTracking()
                        .Where(ss => ss.Id == log.TramiteId)
                        .Select(ss => ss.Student != null ? ss.Student.ControlNumber : null)
                        .FirstOrDefaultAsync(cancellationToken),
                    "internship" => await db.Internships
                        .AsNoTracking()
                        .Where(i => i.Id == log.TramiteId)
                        .Select(i => i.Student != null ? i.Student.ControlNumber : null)
                        .FirstOrDefaultAsync(cancellationToken),
                    _ => null
                };

                log.StudentControlNumber = InstitutionalIdentifiers.NormalizeOptionalUpper(controlNumber);
            }
        }
    }
}
