#!/bin/sh
set -eu

# Inicialización automática de replicación física en PostgreSQL 18 (primario)
# Montado en /docker-entrypoint-initdb.d/00_init_replication.sh

REP_USER="${POSTGRES_REPLICATION_USER:?Defina POSTGRES_REPLICATION_USER}"
REP_PASS="${POSTGRES_REPLICATION_PASSWORD:?Defina POSTGRES_REPLICATION_PASSWORD}"
REP_SLOT="${POSTGRES_REPLICATION_SLOT:-tecnm_replica_slot}"
WAL_ARCHIVE_DIR="${PG_WAL_ARCHIVE_DIR:-/var/lib/postgresql/wal_archive}"

mkdir -p "$WAL_ARCHIVE_DIR"
chmod 700 "$WAL_ARCHIVE_DIR" || true

# Escapar comillas simples para SQL seguro
ESC_PASS=$(printf "%s" "$REP_PASS" | sed "s/'/''/g")

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<-EOSQL
DO \$\$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '${REP_USER}') THEN
        EXECUTE format('CREATE ROLE %I WITH REPLICATION LOGIN ENCRYPTED PASSWORD %L', '${REP_USER}', '${ESC_PASS}');
    ELSE
        EXECUTE format('ALTER ROLE %I WITH REPLICATION LOGIN ENCRYPTED PASSWORD %L', '${REP_USER}', '${ESC_PASS}');
    END IF;
END
\$\$;

SELECT pg_create_physical_replication_slot('${REP_SLOT}')
WHERE NOT EXISTS (
    SELECT 1 FROM pg_replication_slots WHERE slot_name = '${REP_SLOT}'
);
EOSQL

HBA_FILE="${PGDATA}/pg_hba.conf"
HBA_RULE="host replication ${REP_USER} all scram-sha-256"
if ! grep -Fq "$HBA_RULE" "$HBA_FILE"; then
    echo "" >> "$HBA_FILE"
    echo "# Replicación física interna (red data_net)" >> "$HBA_FILE"
    echo "$HBA_RULE" >> "$HBA_FILE"
fi
