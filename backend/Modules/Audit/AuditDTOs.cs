using System.Text.Json;

namespace TecNM.Api.Modules.Audit;

public sealed record AuditLogResponse(
    long Id,
    DateTimeOffset OccurredAt,
    string TableName,
    string Module,
    string Operation,
    long? RecordId,
    string RecordPk,
    long? ActorUserId,
    string? ActorUsername,
    string? ActorEmail,
    string DbUser,
    string? ClientAddr,
    string? ApplicationName,
    long TransactionId,
    string? RequestId,
    string[] ChangedFields,
    JsonElement? OldValues,
    JsonElement? NewValues
);

public sealed record AuditLogFilterQuery(
    int Page = 1,
    int PageSize = 25,
    string? Search = null,
    string? Module = null,
    string? TableName = null,
    string? Operation = null,
    long? ActorUserId = null,
    string? Actor = null,
    string? RecordPk = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null
);

public sealed record AuditActorRef(
    long Id,
    string Username,
    string Email,
    string FullName
);

public sealed record AuditRecordResponse(
    string Entity,
    string TableName,
    long Id,
    string Label,
    string? SecondaryLabel,
    bool IsDeleted,
    DateTimeOffset CreatedAt,
    AuditActorRef? CreatedBy,
    DateTimeOffset UpdatedAt,
    AuditActorRef? UpdatedBy,
    DateTimeOffset? DeletedAt,
    AuditActorRef? DeletedBy
);

public sealed record AuditRecordFilterQuery(
    string Entity = "students",
    string Status = "all",
    string? Search = null,
    long? ActorUserId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Page = 1,
    int PageSize = 25
);

public static class AuditModuleCatalog
{
    private static readonly Dictionary<string, string[]> TablesByModule = new(StringComparer.OrdinalIgnoreCase)
    {
        ["security"] = ["roles", "users", "user_roles"],
        ["students"] = ["students"],
        ["companies"] = ["companies", "agreements"],
        ["catalogs"] = ["institutional_authorities", "document_series"],
        ["social_service"] = ["social_services", "social_service_evaluations", "social_service_activity_assessments"],
        ["internships"] = ["internships", "internship_evaluations"],
        ["documents"] = ["expedient_documents", "document_templates", "document_template_versions"],
        ["quality"] = ["non_conformances"]
    };

    private static readonly Dictionary<string, string> ModuleByTable = TablesByModule
        .SelectMany(kv => kv.Value.Select(table => (table, module: kv.Key)))
        .ToDictionary(x => x.table, x => x.module, StringComparer.OrdinalIgnoreCase);

    public static string ResolveModule(string tableName) =>
        ModuleByTable.TryGetValue(tableName, out var module) ? module : "other";

    public static string[]? ResolveTablesForModule(string? module)
    {
        if (string.IsNullOrWhiteSpace(module))
        {
            return null;
        }

        return TablesByModule.TryGetValue(module.Trim(), out var tables) ? tables : [];
    }
}
