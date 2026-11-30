#!/bin/sh
set -eu

# Entrypoint automático para PostgreSQL 18 Hot Standby (réplica de solo lectura)
PRIMARY_HOST="${POSTGRES_PRIMARY_HOST:-db}"
PRIMARY_PORT="${POSTGRES_PRIMARY_PORT:-5432}"
REP_USER="${POSTGRES_REPLICATION_USER:?Defina POSTGRES_REPLICATION_USER}"
REP_PASS="${POSTGRES_REPLICATION_PASSWORD:?Defina POSTGRES_REPLICATION_PASSWORD}"
REP_SLOT="${POSTGRES_REPLICATION_SLOT:-tecnm_replica_slot}"
DATA_DIR="${PGDATA:-/var/lib/postgresql/18/docker}"

# Ajustar permisos y bajar privilegios a usuario postgres si corre como root
if [ "$(id -u)" = "0" ]; then
    mkdir -p "$DATA_DIR" /var/run/postgresql
    chown -R postgres:postgres "$DATA_DIR" /var/run/postgresql
    chmod 700 "$DATA_DIR"
    if command -v gosu >/dev/null 2>&1; then
        exec gosu postgres sh "$0" "$@"
    elif command -v su-exec >/dev/null 2>&1; then
        exec su-exec postgres sh "$0" "$@"
    else
        exec su postgres -s /bin/sh -c "exec sh '$0'"
    fi
fi

if [ ! -s "${DATA_DIR}/PG_VERSION" ]; then
    echo "[db_replica] Volumen vacío detectado. Esperando primario ${PRIMARY_HOST}:${PRIMARY_PORT}..."
    until pg_isready -h "$PRIMARY_HOST" -p "$PRIMARY_PORT" -U "$REP_USER" >/dev/null 2>&1; do
        sleep 2
    done

    echo "[db_replica] Inicializando réplica con pg_basebackup (slot=${REP_SLOT})..."
    rm -rf "${DATA_DIR:?}"/*
    export PGPASSWORD="$REP_PASS"
    pg_basebackup \
        -h "$PRIMARY_HOST" \
        -p "$PRIMARY_PORT" \
        -U "$REP_USER" \
        -D "$DATA_DIR" \
        -Fp \
        -Xs \
        -P \
        -R \
        -S "$REP_SLOT"
    unset PGPASSWORD
    chmod 700 "$DATA_DIR"
    echo "[db_replica] Basebackup completado. Iniciando Hot Standby..."
else
    # Garantizar presencia de standby.signal en reinicios
    if [ ! -f "${DATA_DIR}/standby.signal" ]; then
        touch "${DATA_DIR}/standby.signal"
    fi
fi

exec postgres \
    -D "$DATA_DIR" \
    -c "hot_standby=on" \
    -c "hot_standby_feedback=on" \
    -c "max_standby_streaming_delay=${DB_REPLICA_MAX_STANDBY_DELAY:-60s}" \
    -c "max_standby_archive_delay=${DB_REPLICA_MAX_STANDBY_DELAY:-60s}" \
    -c "shared_buffers=${DB_REPLICA_SHARED_BUFFERS:-64MB}" \
    -c "work_mem=${DB_REPLICA_WORK_MEM:-4MB}" \
    -c "max_connections=${DB_REPLICA_MAX_CONNECTIONS:-50}"
