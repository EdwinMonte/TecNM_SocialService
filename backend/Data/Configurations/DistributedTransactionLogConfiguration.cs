using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TecNM.Api.Core.Entities;

namespace TecNM.Api.Data.Configurations;

public sealed class DistributedTransactionLogConfiguration : AuditableEntityConfiguration<DistributedTransactionLog>
{
    public override void Configure(EntityTypeBuilder<DistributedTransactionLog> builder)
    {
        base.Configure(builder);

        builder.ToTable("distributed_transaction_logs");
        builder.HasKey(t => t.Id).HasName("pk_distributed_transaction_logs");

        builder.Property(t => t.CorrelationId).HasColumnName("correlation_id").HasMaxLength(64).IsRequired();
        builder.Property(t => t.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(128).IsRequired();
        builder.Property(t => t.SourceSystem).HasColumnName("source_system").HasMaxLength(64).IsRequired();
        builder.Property(t => t.OperationType).HasColumnName("operation_type").HasMaxLength(64).IsRequired();
        builder.Property(t => t.SubjectIdentifierType).HasColumnName("subject_identifier_type").HasMaxLength(32).IsRequired();
        builder.Property(t => t.SubjectIdentifier).HasColumnName("subject_identifier").HasMaxLength(64).IsRequired();
        builder.Property(t => t.ActorEmail).HasColumnName("actor_email").HasMaxLength(254);
        builder.Property(t => t.TramiteType).HasColumnName("tramite_type").HasMaxLength(32);
        builder.Property(t => t.TramiteId).HasColumnName("tramite_id");
        builder.Property(t => t.ExternalReference).HasColumnName("external_reference").HasMaxLength(128);
        builder.Property(t => t.Status).HasColumnName("status").HasMaxLength(32).HasDefaultValue("applied").IsRequired();
        builder.Property(t => t.PayloadHash).HasColumnName("payload_hash").HasMaxLength(64).IsRequired();
        builder.Property(t => t.ResultSummary).HasColumnName("result_summary");

        builder.HasIndex(t => new { t.SourceSystem, t.IdempotencyKey })
            .IsUnique()
            .HasFilter("deleted_at IS NULL")
            .HasDatabaseName("uq_distributed_tx__source_idempotency");

        builder.HasIndex(t => t.CorrelationId)
            .HasFilter("deleted_at IS NULL")
            .HasDatabaseName("idx_distributed_tx__correlation_id");
    }

    protected override string GetTableName() => "distributed_transaction_logs";
}
