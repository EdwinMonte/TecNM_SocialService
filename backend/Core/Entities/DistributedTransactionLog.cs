namespace TecNM.Api.Core.Entities;

public sealed class DistributedTransactionLog : AuditableEntity
{
    public string CorrelationId { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string SourceSystem { get; set; } = string.Empty;
    public string OperationType { get; set; } = string.Empty;
    public string SubjectIdentifierType { get; set; } = string.Empty;
    public string SubjectIdentifier { get; set; } = string.Empty;
    public string? ActorEmail { get; set; }
    public string? TramiteType { get; set; }
    public long? TramiteId { get; set; }
    public string? ExternalReference { get; set; }
    public string Status { get; set; } = "applied";
    public string PayloadHash { get; set; } = string.Empty;
    public string? ResultSummary { get; set; }
}
