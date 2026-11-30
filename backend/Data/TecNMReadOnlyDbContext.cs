using Microsoft.EntityFrameworkCore;

namespace TecNM.Api.Data;

public sealed class TecNMReadOnlyDbContext : TecNMDbContext
{
    public TecNMReadOnlyDbContext(DbContextOptions<TecNMReadOnlyDbContext> options)
        : base(options)
    {
        ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        ChangeTracker.AutoDetectChangesEnabled = false;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new InvalidOperationException("TecNMReadOnlyDbContext es de solo lectura (réplica). No permite operaciones de escritura.");

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("TecNMReadOnlyDbContext es de solo lectura (réplica). No permite operaciones de escritura.");
}
