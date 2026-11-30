using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Exceptions;
using TecNM.Api.Core.Http;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Audit;

public sealed class AuditLogsService(TecNMReadOnlyDbContext dbContext)
{
    private static readonly HashSet<string> ValidOperations = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT",
        "UPDATE",
        "SOFT_DELETE",
        "DELETE"
    };

    public async Task<PagedResponse<AuditLogResponse>> GetPagedAsync(
        AuditLogFilterQuery filter,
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

        var query = dbContext.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Operation))
        {
            var op = filter.Operation.Trim().ToUpperInvariant();
            if (!ValidOperations.Contains(op))
            {
                throw new ValidationException(new Dictionary<string, string[]>
                {
                    ["operation"] = [$"Operación de auditoría inválida: '{filter.Operation}'."]
                });
            }

            query = query.Where(a => a.Operation == op);
        }

        if (!string.IsNullOrWhiteSpace(filter.TableName))
        {
            var table = filter.TableName.Trim().ToLowerInvariant();
            query = query.Where(a => a.TableName == table);
        }
        else if (!string.IsNullOrWhiteSpace(filter.Module))
        {
            var tables = AuditModuleCatalog.ResolveTablesForModule(filter.Module);
            if (tables is { Length: > 0 })
            {
                query = query.Where(a => tables.Contains(a.TableName));
            }
            else
            {
                return new PagedResponse<AuditLogResponse>([], page, pageSize, 0, 0);
            }
        }

        if (filter.ActorUserId.HasValue)
        {
            query = query.Where(a => a.ActorUserId == filter.ActorUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Actor))
        {
            var pattern = $"%{filter.Actor.Trim()}%";
            query = query.Where(a =>
                (a.ActorUsername != null && EF.Functions.ILike(a.ActorUsername, pattern)) ||
                (a.ActorEmail != null && EF.Functions.ILike(a.ActorEmail, pattern)) ||
                EF.Functions.ILike(a.DbUser, pattern));
        }

        if (!string.IsNullOrWhiteSpace(filter.RecordPk))
        {
            var pk = filter.RecordPk.Trim();
            query = query.Where(a => a.RecordPk == pk);
        }

        if (filter.From.HasValue)
        {
            query = query.Where(a => a.OccurredAt >= filter.From.Value);
        }

        if (filter.To.HasValue)
        {
            query = query.Where(a => a.OccurredAt <= filter.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";
            query = query.Where(a =>
                EF.Functions.ILike(a.TableName, pattern) ||
                EF.Functions.ILike(a.RecordPk, pattern) ||
                EF.Functions.ILike(a.DbUser, pattern) ||
                (a.ActorUsername != null && EF.Functions.ILike(a.ActorUsername, pattern)) ||
                (a.ActorEmail != null && EF.Functions.ILike(a.ActorEmail, pattern)) ||
                (a.RequestId != null && EF.Functions.ILike(a.RequestId, pattern)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var rows = await query
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(a => new AuditLogResponse(
            a.Id,
            a.OccurredAt,
            a.TableName,
            AuditModuleCatalog.ResolveModule(a.TableName),
            a.Operation,
            a.RecordId,
            a.RecordPk,
            a.ActorUserId,
            a.ActorUsername,
            a.ActorEmail,
            a.DbUser,
            a.ClientAddr?.ToString(),
            a.ApplicationName,
            a.TransactionId,
            a.RequestId,
            a.ChangedFields ?? [],
            ParseJsonOrNull(a.OldValues),
            ParseJsonOrNull(a.NewValues)
        )).ToList();

        return new PagedResponse<AuditLogResponse>(items, page, pageSize, totalCount, totalPages);
    }

    private static JsonElement? ParseJsonOrNull(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }
}
