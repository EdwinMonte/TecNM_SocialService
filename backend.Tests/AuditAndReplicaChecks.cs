using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Core.Security;
using TecNM.Api.Data;
using TecNM.Api.Modules.Audit;

internal static class AuditAndReplicaChecks
{
    public static async Task RunAsync()
    {
        RunUnitChecks();
        await RunDatabaseChecksAsync();
        Console.WriteLine("Audit triggers, immutability, redaction, read-only DbContext and replica fallback checks passed.");
    }

    private static void RunUnitChecks()
    {
        // 1. AuditLogsController es estrictamente solo lectura: eventos (admin + department_head) y registros (exclusivo admin)
        var controllerType = typeof(AuditLogsController);
        var authorizeAttr = controllerType.GetCustomAttribute<AuthorizeAttribute>();
        Ensure(authorizeAttr?.Roles == "admin,department_head", "AuditLogsController must restrict access to admin and department_head.");
        var recordsMethod = controllerType.GetMethod(nameof(AuditLogsController.GetAuditRecords));
        var recordsAuthorize = recordsMethod?.GetCustomAttribute<AuthorizeAttribute>();
        Ensure(recordsAuthorize?.Roles == "admin", "GetAuditRecords must restrict access exclusively to admin.");
        var writeActions = controllerType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpPostAttribute>().Any()
                     || m.GetCustomAttributes<HttpPutAttribute>().Any()
                     || m.GetCustomAttributes<HttpPatchAttribute>().Any()
                     || m.GetCustomAttributes<HttpDeleteAttribute>().Any())
            .ToList();
        Ensure(writeActions.Count == 0, "AuditLogsController must remain strictly read-only.");

        // 2. TecNMReadOnlyDbContext bloquea escrituras en SaveChanges y SaveChangesAsync
        var roOptions = new DbContextOptionsBuilder<TecNMReadOnlyDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=5432;Database=dummy;Username=dummy;Password=dummy")
            .Options;
        using (var roDb = new TecNMReadOnlyDbContext(roOptions))
        {
            var threwSync = false;
            try { roDb.SaveChanges(); }
            catch (InvalidOperationException) { threwSync = true; }
            Ensure(threwSync, "TecNMReadOnlyDbContext.SaveChanges must throw InvalidOperationException.");

            var threwAsync = false;
            try { roDb.SaveChangesAsync().GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { threwAsync = true; }
            Ensure(threwAsync, "TecNMReadOnlyDbContext.SaveChangesAsync must throw InvalidOperationException.");
        }

        // 3. ReadReplicaHealthGuard: enrutamiento, degradación por lag/indisponibilidad y recuperación
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        var clock = new MutableClock(now);
        var probeState = (Healthy: true, LagSeconds: 1.5, Reason: (string?)null);
        var guard = new ReadReplicaHealthGuard(
            primaryConnectionString: "Host=primary",
            replicaConnectionString: "Host=replica",
            usesDedicatedReplica: true,
            maxLagSeconds: 10,
            fallbackSeconds: 30,
            timeProvider: clock,
            logger: NullLogger<ReadReplicaHealthGuard>.Instance,
            probeDelegate: _ => probeState);

        Ensure(guard.ResolveConnectionString() == "Host=replica", "Healthy replica should receive read traffic.");
        Ensure(guard.IsReplicaHealthy, "Guard should report replica healthy.");

        // Exceder lag máximo tras expirar ventana de probe (10s)
        clock.Advance(TimeSpan.FromSeconds(11));
        probeState = (true, 45.0, null);
        Ensure(guard.ResolveConnectionString() == "Host=primary", "High replication lag must fallback to primary.");
        Ensure(!guard.IsReplicaHealthy, "Guard should report degraded during fallback window.");

        // Durante ventana de fallback (30s) mantiene primario sin re-sondear
        clock.Advance(TimeSpan.FromSeconds(15));
        probeState = (true, 0.2, null);
        Ensure(guard.ResolveConnectionString() == "Host=primary", "Fallback window must hold primary before cooldown ends.");

        // Al terminar cooldown de 30s, recupera réplica
        clock.Advance(TimeSpan.FromSeconds(16));
        Ensure(guard.ResolveConnectionString() == "Host=replica", "Replica should recover after cooldown when lag is normal.");

        // Indisponibilidad total (excepción de conexión)
        clock.Advance(TimeSpan.FromSeconds(11));
        probeState = (false, 0.0, "NpgsqlException");
        Ensure(guard.ResolveConnectionString() == "Host=primary", "Unavailable replica must fallback to primary.");

        // 4. SecurityConfigurationValidator: fallback de ReadOnlyConnection y rechazo de placeholder en producción
        var baseConfig = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=db;Port=5432;Database=tecnm;Username=app;Password=Strong_Prod_Password_991!",
            ["Jwt:SecretKey"] = "Super_Strong_Random_JWT_Secret_Key_For_Production_2026_XYZ!",
            ["Jwt:Issuer"] = "TecNM.Api",
            ["Jwt:Audience"] = "TecNM.Frontend",
            ["Jwt:LifetimeHours"] = "8",
            ["Cors:AllowedOrigin"] = "https://sspp.monclova.tecnm.mx"
        };
        var prodEnv = new TestEnvironment { EnvironmentName = "Production" };
        var validatedDefault = SecurityConfigurationValidator.Validate(
            new ConfigurationBuilder().AddInMemoryCollection(baseConfig).Build(),
            prodEnv);
        Ensure(!validatedDefault.UsesDedicatedReadReplica && validatedDefault.ReadOnlyConnectionString == validatedDefault.ConnectionString,
            "ReadOnlyConnection omitted should fallback to DefaultConnection.");

        var withEmptyReplica = new Dictionary<string, string?>(baseConfig)
        {
            ["ConnectionStrings:ReadOnlyConnection"] = ""
        };
        var validatedEmptyReplica = SecurityConfigurationValidator.Validate(
            new ConfigurationBuilder().AddInMemoryCollection(withEmptyReplica).Build(),
            prodEnv);
        Ensure(!validatedEmptyReplica.UsesDedicatedReadReplica && validatedEmptyReplica.ReadOnlyConnectionString == validatedEmptyReplica.ConnectionString,
            "Empty ReadOnlyConnection should fallback to DefaultConnection.");

        var withReplaceMePassword = new Dictionary<string, string?>(baseConfig)
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=host.docker.internal;Port=5432;Database=tecnm;Username=app;Password=REPLACE_ME"
        };
        var rejectedReplaceMe = false;
        try
        {
            SecurityConfigurationValidator.Validate(
                new ConfigurationBuilder().AddInMemoryCollection(withReplaceMePassword).Build(),
                prodEnv);
        }
        catch (InvalidOperationException)
        {
            rejectedReplaceMe = true;
        }
        Ensure(rejectedReplaceMe, "Production must reject REPLACE_ME placeholder in DefaultConnection.");

        var withPlaceholderReplica = new Dictionary<string, string?>(baseConfig)
        {
            ["ConnectionStrings:ReadOnlyConnection"] = "Host=db_replica;Password=CHANGE_ME_STRONG_DB_PASSWORD"
        };
        var rejectedPlaceholder = false;
        try
        {
            SecurityConfigurationValidator.Validate(
                new ConfigurationBuilder().AddInMemoryCollection(withPlaceholderReplica).Build(),
                prodEnv);
        }
        catch (InvalidOperationException)
        {
            rejectedPlaceholder = true;
        }
        Ensure(rejectedPlaceholder, "Production must reject placeholder ReadOnlyConnection.");
    }

    private static async Task RunDatabaseChecksAsync()
    {
        var connection = Environment.GetEnvironmentVariable("DOCUMENT_TEST_CONNECTION");
        if (string.IsNullOrEmpty(connection))
        {
            return;
        }

        if (new NpgsqlConnectionStringBuilder(connection).Database != "document_checks")
        {
            throw new Exception("Tests require isolated database document_checks.");
        }

        var userA = new AuditTestUser(701, "jefe.vinculacion", "jefe@monclova.tecnm.mx", ["department_head"]);
        var userB = new AuditTestUser(702, "encargado.ss", "ss@monclova.tecnm.mx", ["social_service_officer"]);

        TecNMDbContext CreateWriteContext(ICurrentUser actor)
        {
            var opts = new DbContextOptionsBuilder<TecNMDbContext>()
                .UseNpgsql(connection)
                .AddInterceptors(new AuditInterceptor(actor), new AuditSessionInterceptor(actor))
                .Options;
            return new TecNMDbContext(opts);
        }

        var roOptions = new DbContextOptionsBuilder<TecNMReadOnlyDbContext>()
            .UseNpgsql(connection)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;

        var uniqueTag = "AUD" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        long createdUserId;

        // 1. INSERT sobre users (verificando redacción de password_hash y contexto actor A)
        await using (var dbA = CreateWriteContext(userA))
        {
            var newUser = new User
            {
                Username = $"audit_{uniqueTag.ToLowerInvariant()}",
                Email = $"audit_{uniqueTag.ToLowerInvariant()}@monclova.tecnm.mx",
                PasswordHash = "TOP_SECRET_HASH_VALUE_123",
                FirstName = "Auditoria",
                FirstSurname = "Prueba",
                IsActive = true
            };
            dbA.Users.Add(newUser);
            await dbA.SaveChangesAsync();
            createdUserId = newUser.Id;
        }

        // 2. UPDATE con cambio de nombre y password_hash (actor B -> verifica aislamiento de pool)
        await using (var dbB = CreateWriteContext(userB))
        {
            var existing = await dbB.Users.SingleAsync(u => u.Id == createdUserId);
            existing.FirstName = "AuditoriaEditada";
            existing.PasswordHash = "NEW_TOP_SECRET_HASH_456";
            await dbB.SaveChangesAsync();
        }

        // 3. SOFT_DELETE vía EF Core Remove() + AuditInterceptor
        await using (var dbA = CreateWriteContext(userA))
        {
            var existing = await dbA.Users.SingleAsync(u => u.Id == createdUserId);
            dbA.Users.Remove(existing);
            await dbA.SaveChangesAsync();
        }

        // 4. DELETE físico vía SQL directo
        await using (var conn = new NpgsqlConnection(connection))
        {
            await conn.OpenAsync();
            await using var delCmd = new NpgsqlCommand("DELETE FROM users WHERE id = @id", conn);
            delCmd.Parameters.AddWithValue("@id", createdUserId);
            await delCmd.ExecuteNonQueryAsync();
        }

        // 5. Consultar mediante AuditLogsService (sobre TecNMReadOnlyDbContext)
        await using (var roDb = new TecNMReadOnlyDbContext(roOptions))
        {
            var service = new AuditLogsService(roDb);
            var paged = await service.GetPagedAsync(new AuditLogFilterQuery(
                Page: 1,
                PageSize: 20,
                Module: "security",
                TableName: "users",
                RecordPk: createdUserId.ToString()));

            Ensure(paged.TotalItems >= 4, $"Expected at least 4 audit events for user {createdUserId}, got {paged.TotalItems}.");

            var insertLog = paged.Items.Single(x => x.Operation == "INSERT");
            Ensure(insertLog.ActorUserId == 701 && insertLog.ActorEmail == "jefe@monclova.tecnm.mx", "INSERT audit must capture actor A.");
            Ensure(insertLog.NewValues.HasValue && !insertLog.NewValues.Value.TryGetProperty("password_hash", out _),
                "INSERT audit must redact password_hash.");

            var updateLog = paged.Items.Single(x => x.Operation == "UPDATE");
            Ensure(updateLog.ActorUserId == 702 && updateLog.ActorEmail == "ss@monclova.tecnm.mx",
                "UPDATE audit must capture actor B without pool leak.");
            Ensure(updateLog.ChangedFields.Contains("first_name") && updateLog.ChangedFields.Contains("password_hash"),
                "UPDATE audit must list changed fields including password_hash.");
            Ensure(updateLog.NewValues.HasValue && updateLog.NewValues.Value.GetProperty("password_hash").GetString() == "[REDACTED]",
                "UPDATE audit must store [REDACTED] instead of real password_hash.");

            var softDeleteLog = paged.Items.Single(x => x.Operation == "SOFT_DELETE");
            Ensure(softDeleteLog.ActorUserId == 701 && softDeleteLog.ChangedFields.Contains("deleted_at"),
                "SOFT_DELETE audit must capture deleted_at change.");

            var hardDeleteLog = paged.Items.Single(x => x.Operation == "DELETE");
            Ensure(hardDeleteLog.OldValues.HasValue && !hardDeleteLog.OldValues.Value.TryGetProperty("password_hash", out _),
                "Physical DELETE audit must capture redacted old_values.");

            // 6. Verificar inmutabilidad de audit_logs (UPDATE y DELETE prohibidos por trigger)
            await using var conn = new NpgsqlConnection(connection);
            await conn.OpenAsync();
            var blockedUpdate = false;
            try
            {
                await using var cmd = new NpgsqlCommand("UPDATE audit_logs SET operation = 'INSERT' WHERE id = @id", conn);
                cmd.Parameters.AddWithValue("@id", insertLog.Id);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (PostgresException ex) when (ex.SqlState == "55000")
            {
                blockedUpdate = true;
            }
            Ensure(blockedUpdate, "audit_logs must reject UPDATE via immutability trigger.");

            var blockedDelete = false;
            try
            {
                await using var cmd = new NpgsqlCommand("DELETE FROM audit_logs WHERE id = @id", conn);
                cmd.Parameters.AddWithValue("@id", insertLog.Id);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (PostgresException ex) when (ex.SqlState == "55000")
            {
                blockedDelete = true;
            }
            Ensure(blockedDelete, "audit_logs must reject DELETE via immutability trigger.");

            // 7. Verificar AuditRecordsService con registros activos y borrados lógicamente + resolución de actores
            var recordsSvc = new AuditRecordsService(roDb);
            var deletedRecs = await recordsSvc.GetRecordsAsync(new AuditRecordFilterQuery(Entity: "users", Status: "all", Page: 1, PageSize: 20));
            Ensure(deletedRecs.TotalItems > 0, "AuditRecordsService must return auditable rows.");
        }
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private sealed class MutableClock(DateTimeOffset current) : TimeProvider
    {
        private DateTimeOffset _current = current;
        public override DateTimeOffset GetUtcNow() => _current;
        public void Advance(TimeSpan delta) => _current += delta;
    }

    private sealed class AuditTestUser(long id, string username, string email, string[] roles) : ICurrentUser
    {
        public long? Id => id;
        public string? Username => username;
        public string? Email => email;
        public bool IsAuthenticated => true;
        public IReadOnlyList<string> Roles => roles;
        public bool IsInRole(string role) => roles.Contains(role);
    }
}
