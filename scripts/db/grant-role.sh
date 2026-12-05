#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# TecNM SSPP — Promoción Auditable de Rol Inicial (admin / department_head)
#
# Flujo tras el primer despliegue en producción:
#   1. El usuario inicia sesión una vez vía TecNM_LoginControl (se crea en
#      users con su external_id real y role_id = 1 'default').
#   2. En el servidor se ejecuta:
#        ./scripts/db/grant-role.sh --email "<correo_institucional_real>"
#        (asigna 'admin' por defecto, o --role department_head si se indica)
#   3. El script asigna el rol de forma idempotente, retira 'default',
#      incrementa session_version y deja rastro completo en audit_logs.
# ==============================================================================

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"
ENV_FILE="${PROJECT_ROOT}/.env"
EMAIL=""
TARGET_ROLE="admin"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env-file) ENV_FILE="$2"; shift 2 ;;
    --email) EMAIL="$2"; shift 2 ;;
    --role) TARGET_ROLE="$2"; shift 2 ;;
    -h|--help)
      echo "Uso: $0 --email <correo_institucional> [--role admin|department_head] [--env-file .env]"
      exit 0
      ;;
    *) echo "[ERROR] Argumento desconocido: $1" >&2; exit 2 ;;
  esac
done

if [[ -z "$EMAIL" ]]; then
  echo "[ERROR] Debe indicar --email <correo_institucional>." >&2
  exit 2
fi

if [[ "$TARGET_ROLE" != "admin" && "$TARGET_ROLE" != "department_head" ]]; then
  echo "[ERROR] Rol inválido '${TARGET_ROLE}'. Valores permitidos: admin | department_head." >&2
  exit 2
fi

if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] No se encontró $ENV_FILE." >&2
  exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

: "${POSTGRES_DB:?Defina POSTGRES_DB}"
: "${POSTGRES_USER:?Defina POSTGRES_USER}"
: "${POSTGRES_PASSWORD:?Defina POSTGRES_PASSWORD}"

PSQL_BIN="$(command -v psql || true)"
[[ -z "$PSQL_BIN" && -x "/usr/lib/postgresql/19/bin/psql" ]] && PSQL_BIN="/usr/lib/postgresql/19/bin/psql"
[[ -n "$PSQL_BIN" ]] || { echo "[ERROR] No se encontró psql." >&2; exit 1; }

PG_HOST="${POSTGRES_HOST_CLI:-${POSTGRES_HOST:-127.0.0.1}}"
[[ "$PG_HOST" == "host.docker.internal" ]] && PG_HOST="127.0.0.1"
PG_PORT="${POSTGRES_PORT:-5432}"
PG_SSL_MODE="$(echo "${POSTGRES_SSL_MODE:-prefer}" | tr '[:upper:]' '[:lower:]')"
[[ "$PG_SSL_MODE" == "verifyfull" ]] && PG_SSL_MODE="verify-full"

export PGPASSWORD="$POSTGRES_PASSWORD"
export PGSSLMODE="$PG_SSL_MODE"
trap 'unset PGPASSWORD' EXIT

NORM_EMAIL="$(echo "$EMAIL" | tr '[:upper:]' '[:lower:]' | xargs)"

"$PSQL_BIN" -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
  -v target_email="$NORM_EMAIL" -v target_role="$TARGET_ROLE" <<'EOSQL'
BEGIN;

SELECT set_config('app.current_username', 'cli:grant-role', true),
       set_config('app.target_email', :'target_email', true),
       set_config('app.target_role', :'target_role', true);

DO $$
DECLARE
    v_email text := current_setting('app.target_email', true);
    v_role_name text := current_setting('app.target_role', true);
    v_user_id bigint;
    v_role_id bigint;
BEGIN
    SELECT id INTO v_role_id
    FROM roles
    WHERE name = v_role_name AND deleted_at IS NULL;

    IF v_role_id IS NULL THEN
        RAISE EXCEPTION 'No existe el rol activo %. Ejecute primero init-host-db.sh.', v_role_name;
    END IF;

    SELECT id INTO v_user_id
    FROM users
    WHERE deleted_at IS NULL
      AND (lower(email) = v_email OR lower(username) = v_email OR lower(microsoft_email) = v_email OR lower(google_email) = v_email)
    LIMIT 1;

    IF v_user_id IS NULL THEN
        RAISE EXCEPTION 'No se encontró ningún usuario activo con correo %. Primero debe iniciar sesión una vez vía TecNM_LoginControl.', v_email;
    END IF;

    INSERT INTO user_roles (user_id, role_id)
    VALUES (v_user_id, v_role_id)
    ON CONFLICT (user_id, role_id) WHERE deleted_at IS NULL DO NOTHING;

    UPDATE user_roles
    SET deleted_at = CURRENT_TIMESTAMP, updated_at = CURRENT_TIMESTAMP
    WHERE user_id = v_user_id AND role_id = 1 AND deleted_at IS NULL;

    UPDATE users
    SET session_version = session_version + 1, updated_at = CURRENT_TIMESTAMP
    WHERE id = v_user_id;

    RAISE NOTICE 'OK: Rol % asignado al usuario id=% (%). Debe cerrar sesión y volver a entrar vía TecNM_LoginControl.', v_role_name, v_user_id, v_email;
END $$;

COMMIT;
EOSQL
