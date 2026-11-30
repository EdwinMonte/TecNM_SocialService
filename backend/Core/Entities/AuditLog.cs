using System.Net;

namespace TecNM.Api.Core.Entities;

public sealed class AuditLog
{
    public long Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string TableName { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public long? RecordId { get; set; }
    public string RecordPk { get; set; } = string.Empty;
    public long? ActorUserId { get; set; }
    public string? ActorUsername { get; set; }
    public string? ActorEmail { get; set; }
    public string DbUser { get; set; } = string.Empty;
    public IPAddress? ClientAddr { get; set; }
    public string? ApplicationName { get; set; }
    public long TransactionId { get; set; }
    public string? RequestId { get; set; }
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string[]? ChangedFields { get; set; }
}
