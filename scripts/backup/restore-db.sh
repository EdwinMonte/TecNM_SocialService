#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# TecNM SSPP — Restauración Aislada (PostgreSQL 19 Nativo + storage_data)
#
# Modo por defecto: logical (pg_restore --clean --if-exists --no-owner),
# deteniendo únicamente tecnm_backend sin afectar el servicio postgresql
# compartido ni otras bases del servidor institucional.
# ==============================================================================

MODE="logical"
BACKUP_PATH=""
STORAGE_BACKUP_PATH=""
ENV_FILE=".env"
STORAGE_VOLUME="tecnm_storage_data"
DRY_RUN="0"
CONFIRM="0"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --mode) MODE="$2"; shift 2 ;;
    --backup-path) BACKUP_PATH="$2"; shift 2 ;;
    --storage-backup-path) STORAGE_BACKUP_PATH="$2"; shift 2 ;;
    --env-file) ENV_FILE="$2"; shift 2 ;;
    --dry-run) DRY_RUN="1"; shift 1 ;;
    --confirm-destructive) CONFIRM="1"; shift 1 ;;
    -h|--help)
      echo "Uso: $0 --backup-path <archivo.dump> [--storage-backup-path <storage.tar.gz>] [--mode logical] [--dry-run | --confirm-destructive]"
      exit 0
      ;;
    *) echo "Argumento desconocido: $1" >&2; exit 2 ;;
  esac
done

[[ -n "$BACKUP_PATH" ]] || { echo "Defina --backup-path" >&2; exit 2; }
[[ -e "$BACKUP_PATH" ]] || { echo "No existe: $BACKUP_PATH" >&2; exit 2; }
if [[ "$DRY_RUN" == "0" && "$CONFIRM" == "0" ]]; then
  echo "Operación destructiva bloqueada. Use --dry-run o --confirm-destructive." >&2
  exit 2
fi

if [[ -f "$ENV_FILE" ]]; then
  set -a
  # shellcheck disable=SC1090
  source "$ENV_FILE"
  set +a
fi

: "${POSTGRES_DB:?Defina POSTGRES_DB}"
: "${POSTGRES_USER:?Defina POSTGRES_USER}"
: "${POSTGRES_PASSWORD:?Defina POSTGRES_PASSWORD}"

PG_RESTORE_BIN="$(command -v pg_restore || true)"
[[ -z "$PG_RESTORE_BIN" && -x "/usr/lib/postgresql/19/bin/pg_restore" ]] && PG_RESTORE_BIN="/usr/lib/postgresql/19/bin/pg_restore"
[[ -n "$PG_RESTORE_BIN" ]] || { echo "[ERROR] No se encontró pg_restore (PostgreSQL 19)." >&2; exit 1; }

PG_HOST="${POSTGRES_HOST_CLI:-${POSTGRES_HOST:-127.0.0.1}}"
[[ "$PG_HOST" == "host.docker.internal" ]] && PG_HOST="127.0.0.1"
PG_PORT="${POSTGRES_PORT:-5432}"
PG_SSL_MODE="$(echo "${POSTGRES_SSL_MODE:-prefer}" | tr '[:upper:]' '[:lower:]')"
[[ "$PG_SSL_MODE" == "verifyfull" ]] && PG_SSL_MODE="verify-full"

if [[ "$DRY_RUN" == "1" ]]; then
  "$PG_RESTORE_BIN" --list "$BACKUP_PATH" | head -n 25
  echo "DRY-RUN OK: Archivo de respaldo lógico válido."
  exit 0
fi

export PGPASSWORD="$POSTGRES_PASSWORD"
export PGSSLMODE="$PG_SSL_MODE"
trap 'unset PGPASSWORD' EXIT

echo "[restore-db] Deteniendo únicamente el contenedor backend para evitar escrituras..."
docker compose stop backend || true

echo "[restore-db] Restaurando '${POSTGRES_DB}' en ${PG_HOST}:${PG_PORT}..."
"$PG_RESTORE_BIN" -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
  --clean --if-exists --no-owner --no-privileges "$BACKUP_PATH"

if [[ -n "$STORAGE_BACKUP_PATH" ]]; then
  S_DIR="$(cd "$(dirname "$STORAGE_BACKUP_PATH")" && pwd)"
  S_LEAF="$(basename "$STORAGE_BACKUP_PATH")"
  echo "[restore-db] Restaurando volumen ${STORAGE_VOLUME} desde ${S_LEAF}..."
  docker run --rm -v "${S_DIR}:/storage_bkp:ro" -v "${STORAGE_VOLUME}:/target" alpine:3.21 \
    sh -c "rm -rf /target/* && tar -xzf /storage_bkp/${S_LEAF} -C /target"
fi

echo "[restore-db] Reiniciando backend y frontend..."
docker compose up -d
echo "OK: Restauración lógica completada."
