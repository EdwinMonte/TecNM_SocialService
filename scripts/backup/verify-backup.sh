#!/usr/bin/env sh
set -eu

BACKUP_DIR=""
ENV_FILE=".env"

while [ "$#" -gt 0 ]; do
    case "$1" in
        --backup-dir) BACKUP_DIR="$2"; shift 2 ;;
        --env-file) ENV_FILE="$2"; shift 2 ;;
        *) echo "Argumento desconocido: $1" >&2; exit 2 ;;
    esac
done

if [ -f "$ENV_FILE" ]; then
    set -a
    # shellcheck disable=SC1090
    . "$ENV_FILE"
    set +a
fi

BACKUP_DIR="${BACKUP_DIR:-${BACKUP_DIR_DEFAULT:-./backups}}"
ABS_PHYS=$(cd "$BACKUP_DIR/physical" && pwd)
LATEST=$(ls -1d "$ABS_PHYS"/* 2>/dev/null | sort -r | while read -r d; do
    if [ -f "$d/backup_manifest" ]; then basename "$d"; break; fi
done)
[ -n "$LATEST" ] || { echo "No hay respaldos físicos en $ABS_PHYS" >&2; exit 1; }

CURSOR="$LATEST"
CHAIN=""
while [ -n "$CURSOR" ]; do
    CHAIN="/backups/${CURSOR} ${CHAIN}"
    META="${ABS_PHYS}/${CURSOR}/metadata.json"
    if [ -f "$META" ]; then
        CURSOR=$(sed -n 's/.*"parent"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$META" | head -n 1)
    else
        CURSOR=""
    fi
done

SUFFIX=$(date +%s)
TEMP_VOL="tecnm_dr_verify_${SUFFIX}"
TEMP_CTR="tecnm_dr_verify_${SUFFIX}"
cleanup() {
    docker stop "$TEMP_CTR" >/dev/null 2>&1 || true
    docker volume rm -f "$TEMP_VOL" >/dev/null 2>&1 || true
}
trap cleanup EXIT

docker volume create "$TEMP_VOL" >/dev/null
docker run --rm -v "${ABS_PHYS}:/backups:ro" -v "${TEMP_VOL}:/target" postgres:18-alpine \
    sh -c "set -eu; pg_combinebackup -o /target/data ${CHAIN} && pg_verifybackup /target/data && chown -R postgres:postgres /target/data && chmod 700 /target/data"

docker run -d --rm --name "$TEMP_CTR" -v "${TEMP_VOL}:/target" -e PGDATA=/target/data \
    postgres:18-alpine postgres -D /target/data -c archive_mode=off >/dev/null

i=0
while [ "$i" -lt 30 ]; do
    if docker exec "$TEMP_CTR" pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB" >/dev/null 2>&1; then
        break
    fi
    i=$((i + 1))
    sleep 1
done

docker exec -i "$TEMP_CTR" psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" <<-EOSQL
SELECT 'users' AS tabla, count(*) AS total FROM users
UNION ALL SELECT 'students', count(*) FROM students
UNION ALL SELECT 'social_services', count(*) FROM social_services
UNION ALL SELECT 'internships', count(*) FROM internships
UNION ALL SELECT 'expedient_documents', count(*) FROM expedient_documents
UNION ALL SELECT 'audit_logs', count(*) FROM audit_logs;
EOSQL

echo "OK: Simulacro DR completado sobre ${LATEST}."
