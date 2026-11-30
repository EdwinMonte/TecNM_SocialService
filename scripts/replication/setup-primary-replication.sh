#!/usr/bin/env sh
set -eu

CONTAINER_NAME="${1:-tecnm_postgres}"
ENV_FILE="${2:-.env}"

if [ -f "$ENV_FILE" ]; then
    set -a
    # shellcheck disable=SC1090
    . "$ENV_FILE"
    set +a
fi

: "${POSTGRES_USER:?Defina POSTGRES_USER}"
: "${POSTGRES_DB:?Defina POSTGRES_DB}"
: "${POSTGRES_REPLICATION_USER:?Defina POSTGRES_REPLICATION_USER}"
: "${POSTGRES_REPLICATION_PASSWORD:?Defina POSTGRES_REPLICATION_PASSWORD}"
REP_SLOT="${POSTGRES_REPLICATION_SLOT:-tecnm_replica_slot}"
ESC_PASS=$(printf "%s" "$POSTGRES_REPLICATION_PASSWORD" | sed "s/'/''/g")

docker exec -i "$CONTAINER_NAME" psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" <<-EOSQL
DO \$\$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '${POSTGRES_REPLICATION_USER}') THEN
        EXECUTE format('CREATE ROLE %I WITH REPLICATION LOGIN ENCRYPTED PASSWORD %L', '${POSTGRES_REPLICATION_USER}', '${ESC_PASS}');
    ELSE
        EXECUTE format('ALTER ROLE %I WITH REPLICATION LOGIN ENCRYPTED PASSWORD %L', '${POSTGRES_REPLICATION_USER}', '${ESC_PASS}');
    END IF;
END
\$\$;
SELECT pg_create_physical_replication_slot('${REP_SLOT}')
WHERE NOT EXISTS (SELECT 1 FROM pg_replication_slots WHERE slot_name = '${REP_SLOT}');
EOSQL

docker exec "$CONTAINER_NAME" sh -c "HBA=\"\${PGDATA}/pg_hba.conf\"; RULE='host replication ${POSTGRES_REPLICATION_USER} all scram-sha-256'; grep -Fq \"\$RULE\" \"\$HBA\" || printf '\n# Replicación física interna\n%s\n' \"\$RULE\" >> \"\$HBA\""
docker exec "$CONTAINER_NAME" psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "SELECT pg_reload_conf();"

echo "OK: Replicación habilitada en ${CONTAINER_NAME} (usuario=${POSTGRES_REPLICATION_USER}, slot=${REP_SLOT})."
