#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# TecNM SSPP — Simulacro DR Automatizado en Contenedor Efímero (postgres:19-alpine)
# Valida el respaldo lógico (.dump) más reciente sin tocar PostgreSQL del host.
# ==============================================================================

BACKUP_DIR=""
ENV_FILE=".env"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --backup-dir) BACKUP_DIR="$2"; shift 2 ;;
    --env-file) ENV_FILE="$2"; shift 2 ;;
    *) echo "Argumento desconocido: $1" >&2; exit 2 ;;
  esac
done

if [[ -f "$ENV_FILE" ]]; then
  set -a
  # shellcheck disable=SC1090
  source "$ENV_FILE"
  set +a
fi

BACKUP_DIR="${BACKUP_DIR:-${BACKUP_DIR_DEFAULT:-./backups}}"
ABS_LOGICAL="$(cd "$BACKUP_DIR/logical" && pwd)"
LATEST="$(ls -1t "$ABS_LOGICAL"/*.dump 2>/dev/null | head -n 1 || true)"
[[ -n "$LATEST" ]] || { echo "No hay respaldos lógicos (*.dump) en $ABS_LOGICAL" >&2; exit 1; }
LEAF="$(basename "$LATEST")"

SUFFIX="$(date +%s)"
TEMP_CTR="tecnm_dr_verify_${SUFFIX}"
cleanup() { docker stop "$TEMP_CTR" >/dev/null 2>&1 || true; }
trap cleanup EXIT

docker run -d --rm --name "$TEMP_CTR" \
  -e POSTGRES_PASSWORD=dr_verify_local \
  -e POSTGRES_DB=dr_verify \
  -v "${ABS_LOGICAL}:/backups:ro" \
  postgres:19-alpine >/dev/null

for _ in $(seq 1 30); do
  if docker exec "$TEMP_CTR" pg_isready -U postgres -d dr_verify >/dev/null 2>&1; then
    break
  fi
  sleep 1
done

docker exec "$TEMP_CTR" pg_restore -U postgres -d dr_verify --no-owner --no-privileges "/backups/${LEAF}"

docker exec -i "$TEMP_CTR" psql -v ON_ERROR_STOP=1 -U postgres -d dr_verify <<'EOSQL'
SELECT 'roles' AS tabla, count(*) AS total FROM roles
UNION ALL SELECT 'users', count(*) FROM users
UNION ALL SELECT 'students', count(*) FROM students
UNION ALL SELECT 'social_services', count(*) FROM social_services
UNION ALL SELECT 'internships', count(*) FROM internships
UNION ALL SELECT 'expedient_documents', count(*) FROM expedient_documents
UNION ALL SELECT 'audit_logs', count(*) FROM audit_logs;
EOSQL

echo "OK: Simulacro DR (PostgreSQL 19) completado sobre ${LEAF}."
