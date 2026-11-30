using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TecNM.Api.Core.Entities;

namespace TecNM.Api.Data.Configurations;

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        builder.Property(a => a.OccurredAt).HasColumnName("occurred_at").HasDefaultValueSql("CURRENT_TIMESTAMP").IsRequired();
        builder.Property(a => a.TableName).HasColumnName("table_name").HasMaxLength(128).IsRequired();
        builder.Property(a => a.Operation).HasColumnName("operation").HasMaxLength(16).IsRequired();
        builder.Property(a => a.RecordId).HasColumnName("record_id");
        builder.Property(a => a.RecordPk).HasColumnName("record_pk").IsRequired();
        builder.Property(a => a.ActorUserId).HasColumnName("actor_user_id");
        builder.Property(a => a.ActorUsername).HasColumnName("actor_username").HasMaxLength(254);
        builder.Property(a => a.ActorEmail).HasColumnName("actor_email").HasMaxLength(254);
        builder.Property(a => a.DbUser).HasColumnName("db_user").HasMaxLength(128).IsRequired();
        builder.Property(a => a.ClientAddr).HasColumnName("client_addr").HasColumnType("inet");
        builder.Property(a => a.ApplicationName).HasColumnName("application_name").HasMaxLength(128);
        builder.Property(a => a.TransactionId).HasColumnName("transaction_id").IsRequired();
        builder.Property(a => a.RequestId).HasColumnName("request_id").HasMaxLength(64);
        builder.Property(a => a.OldValues).HasColumnName("old_values").HasColumnType("jsonb");
        builder.Property(a => a.NewValues).HasColumnName("new_values").HasColumnType("jsonb");
        builder.Property(a => a.ChangedFields).HasColumnName("changed_fields").HasColumnType("text[]");
    }
}
