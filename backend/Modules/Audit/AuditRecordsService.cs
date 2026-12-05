using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Exceptions;
using TecNM.Api.Core.Http;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Audit;

public sealed class AuditRecordsService(TecNMReadOnlyDbContext dbContext)
{
    private sealed class RawAuditRow
    {
        public long Id { get; init; }
        public string Label { get; init; } = string.Empty;
        public string? SecondaryLabel { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public long? CreatedBy { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public long? UpdatedBy { get; init; }
        public DateTimeOffset? DeletedAt { get; init; }
        public long? DeletedBy { get; init; }
    }

    public async Task<PagedResponse<AuditRecordResponse>> GetRecordsAsync(
        AuditRecordFilterQuery filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        if (filter.From.HasValue && filter.To.HasValue && filter.From.Value > filter.To.Value)
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["from"] = ["La fecha inicial no puede ser posterior a la fecha final."]
            });
        }

        var entity = string.IsNullOrWhiteSpace(filter.Entity) ? "students" : filter.Entity.Trim().ToLowerInvariant();
        var status = string.IsNullOrWhiteSpace(filter.Status) ? "all" : filter.Status.Trim().ToLowerInvariant();
        if (status is not ("all" or "active" or "deleted"))
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["status"] = [$"Estado inválido: '{filter.Status}'. Use 'all', 'active' o 'deleted'."]
            });
        }

        var query = BuildEntityQuery(entity);

        if (status == "active")
            query = query.Where(r => r.DeletedAt == null);
        else if (status == "deleted")
            query = query.Where(r => r.DeletedAt != null);

        if (filter.ActorUserId.HasValue)
        {
            var actorId = filter.ActorUserId.Value;
            query = query.Where(r => r.CreatedBy == actorId || r.UpdatedBy == actorId || r.DeletedBy == actorId);
        }

        if (filter.From.HasValue)
            query = query.Where(r => r.UpdatedAt >= filter.From.Value);

        if (filter.To.HasValue)
            query = query.Where(r => r.UpdatedAt <= filter.To.Value);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var trimmed = filter.Search.Trim();
            var pattern = $"%{trimmed}%";
            if (long.TryParse(trimmed, out var idSearch))
            {
                query = query.Where(r =>
                    r.Id == idSearch ||
                    EF.Functions.ILike(r.Label, pattern) ||
                    (r.SecondaryLabel != null && EF.Functions.ILike(r.SecondaryLabel, pattern)));
            }
            else
            {
                query = query.Where(r =>
                    EF.Functions.ILike(r.Label, pattern) ||
                    (r.SecondaryLabel != null && EF.Functions.ILike(r.SecondaryLabel, pattern)));
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var rows = await query
            .OrderByDescending(r => r.UpdatedAt)
            .ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var actorIds = rows
            .SelectMany(r => new[] { r.CreatedBy, r.UpdatedBy, r.DeletedBy })
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();

        var actors = actorIds.Length == 0
            ? new Dictionary<long, AuditActorRef>()
            : await dbContext.Users
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => actorIds.Contains(u.Id))
                .Select(u => new AuditActorRef(
                    u.Id,
                    u.Username,
                    u.Email,
                    (u.FirstName + " " + u.FirstSurname + (u.SecondSurname != null ? " " + u.SecondSurname : "")).Trim()))
                .ToDictionaryAsync(a => a.Id, cancellationToken);

        AuditActorRef? Resolve(long? id) => id.HasValue && actors.TryGetValue(id.Value, out var actor) ? actor : null;

        var items = rows.Select(r => new AuditRecordResponse(
            Entity: entity,
            TableName: entity,
            Id: r.Id,
            Label: r.Label,
            SecondaryLabel: r.SecondaryLabel,
            IsDeleted: r.DeletedAt.HasValue,
            CreatedAt: r.CreatedAt,
            CreatedBy: Resolve(r.CreatedBy),
            UpdatedAt: r.UpdatedAt,
            UpdatedBy: Resolve(r.UpdatedBy),
            DeletedAt: r.DeletedAt,
            DeletedBy: Resolve(r.DeletedBy)
        )).ToList();

        return new PagedResponse<AuditRecordResponse>(items, page, pageSize, totalCount, totalPages);
    }

    private IQueryable<RawAuditRow> BuildEntityQuery(string entity) => entity switch
    {
        "users" => dbContext.Users.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.Username, SecondaryLabel = x.Email,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "students" => dbContext.Students.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.ControlNumber + " · " + x.FirstName + " " + x.FirstSurname, SecondaryLabel = x.InstitutionalEmail,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "companies" => dbContext.Companies.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.Name, SecondaryLabel = x.Rfc,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "agreements" => dbContext.Agreements.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.AgreementNumber, SecondaryLabel = x.AgreementType,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "social_services" => dbContext.SocialServices.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = "SS #" + x.Id + (x.PresentationLetterFolio != null ? " · " + x.PresentationLetterFolio : ""), SecondaryLabel = x.Status,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "internships" => dbContext.Internships.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = "PP #" + x.Id + (x.PresentationLetterFolio != null ? " · " + x.PresentationLetterFolio : ""), SecondaryLabel = x.Status,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "expedient_documents" => dbContext.ExpedientDocuments.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.DocumentCode + " · " + x.OriginalFileName, SecondaryLabel = x.Status,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "non_conformances" => dbContext.NonConformances.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = "PNC #" + x.Id + " · " + x.Category, SecondaryLabel = x.Status,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "careers" => dbContext.Careers.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.Code + " · " + x.Name, SecondaryLabel = x.IsActive ? "Activa" : "Inactiva",
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "academic_periods" => dbContext.AcademicPeriods.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.Code + " · " + x.Name, SecondaryLabel = x.SchoolYear,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "activity_types" => dbContext.ActivityTypes.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.Code + " · " + x.Name, SecondaryLabel = x.AppliesTo,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "social_service_programs" => dbContext.SocialServicePrograms.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.Code + " · " + x.Name, SecondaryLabel = x.Category,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "institutional_authorities" => dbContext.InstitutionalAuthorities.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.FullName, SecondaryLabel = x.RoleKey,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        "document_series" => dbContext.DocumentSeries.IgnoreQueryFilters().AsNoTracking().Select(x => new RawAuditRow
        {
            Id = x.Id, Label = x.DocumentType + " (" + x.CurrentYear + ")", SecondaryLabel = x.Prefix,
            CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy, UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy
        }),

        _ => throw new ValidationException(new Dictionary<string, string[]>
        {
            ["entity"] = [$"Entidad de auditoría no soportada: '{entity}'."]
        })
    };
}
