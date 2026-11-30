using Microsoft.Extensions.Logging;
using Npgsql;

namespace TecNM.Api.Data;

public sealed class ReadReplicaHealthGuard
{
    private const string ProbeSql = """
        SELECT
            pg_is_in_recovery(),
            CASE
                WHEN pg_last_wal_receive_lsn() IS NOT NULL
                 AND pg_last_wal_receive_lsn() = pg_last_wal_replay_lsn() THEN 0.0::double precision
                WHEN pg_last_xact_replay_timestamp() IS NULL THEN 0.0::double precision
                ELSE GREATEST(0.0, EXTRACT(EPOCH FROM (now() - pg_last_xact_replay_timestamp())))::double precision
            END AS lag_seconds;
        """;

    private readonly string _primaryConnectionString;
    private readonly string _replicaConnectionString;
    private readonly bool _usesDedicatedReplica;
    private readonly double _maxLagSeconds;
    private readonly TimeSpan _fallbackDuration;
    private readonly TimeSpan _probeInterval;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReadReplicaHealthGuard> _logger;
    private readonly Func<string, (bool Healthy, double LagSeconds, string? Reason)> _probeDelegate;
    private readonly object _sync = new();

    private DateTimeOffset _lastProbeAt = DateTimeOffset.MinValue;
    private DateTimeOffset _fallbackUntil = DateTimeOffset.MinValue;
    private bool _lastReplicaHealthy = true;
    private double _lastLagSeconds;

    public ReadReplicaHealthGuard(
        string primaryConnectionString,
        string replicaConnectionString,
        bool usesDedicatedReplica,
        int maxLagSeconds,
        int fallbackSeconds,
        TimeProvider timeProvider,
        ILogger<ReadReplicaHealthGuard> logger,
        Func<string, (bool Healthy, double LagSeconds, string? Reason)>? probeDelegate = null)
    {
        _primaryConnectionString = primaryConnectionString;
        _replicaConnectionString = replicaConnectionString;
        _usesDedicatedReplica = usesDedicatedReplica;
        _maxLagSeconds = Math.Clamp(maxLagSeconds, 1, 3600);
        _fallbackDuration = TimeSpan.FromSeconds(Math.Clamp(fallbackSeconds, 5, 600));
        _probeInterval = TimeSpan.FromSeconds(10);
        _timeProvider = timeProvider;
        _logger = logger;
        _probeDelegate = probeDelegate ?? ProbeReplica;
    }

    public bool UsesDedicatedReplica => _usesDedicatedReplica;
    public bool IsReplicaHealthy => _usesDedicatedReplica && _lastReplicaHealthy && _timeProvider.GetUtcNow() >= _fallbackUntil;
    public double LastLagSeconds => _lastLagSeconds;

    public string ResolveConnectionString()
    {
        if (!_usesDedicatedReplica)
        {
            return _primaryConnectionString;
        }

        var now = _timeProvider.GetUtcNow();
        lock (_sync)
        {
            if (now < _fallbackUntil)
            {
                return _primaryConnectionString;
            }

            if (_lastReplicaHealthy && now - _lastProbeAt < _probeInterval)
            {
                return _replicaConnectionString;
            }

            var (healthy, lagSeconds, reason) = _probeDelegate(_replicaConnectionString);
            _lastProbeAt = now;
            _lastLagSeconds = lagSeconds;

            if (healthy && lagSeconds <= _maxLagSeconds)
            {
                if (!_lastReplicaHealthy)
                {
                    _logger.LogInformation("Réplica de solo lectura recuperada (lag={LagSeconds:F2}s). Reanudando enrutamiento de reportes.", lagSeconds);
                }

                _lastReplicaHealthy = true;
                return _replicaConnectionString;
            }

            _lastReplicaHealthy = false;
            _fallbackUntil = now + _fallbackDuration;
            _logger.LogWarning(
                "Réplica de solo lectura degradada o indisponible ({Reason}, lag={LagSeconds:F2}s, límite={MaxLagSeconds:F0}s). Enrutando temporalmente al primario por {FallbackSeconds}s.",
                reason ?? "lag_exceeded",
                lagSeconds,
                _maxLagSeconds,
                (int)_fallbackDuration.TotalSeconds);

            return _primaryConnectionString;
        }
    }

    private static (bool Healthy, double LagSeconds, string? Reason) ProbeReplica(string connectionString)
    {
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Timeout = 2,
                CommandTimeout = 2
            };

            using var conn = new NpgsqlConnection(builder.ConnectionString);
            conn.Open();
            using var cmd = new NpgsqlCommand(ProbeSql, conn);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
            {
                return (false, 0, "empty_probe_result");
            }

            var inRecovery = reader.GetBoolean(0);
            var lagSeconds = reader.IsDBNull(1) ? 0.0 : reader.GetDouble(1);

            if (!inRecovery)
            {
                // Si la réplica fue promovida temporalmente, sigue siendo legible pero se advierte.
                return (true, 0.0, null);
            }

            return (true, lagSeconds, null);
        }
        catch (Exception ex)
        {
            return (false, 0, ex.GetType().Name);
        }
    }
}
