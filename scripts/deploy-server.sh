#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# TecNM SSPP — Orquestador de Despliegue en Servidor Institucional (Linux)
#
# - PostgreSQL 19 corre nativamente en el servidor (NO levanta contenedores de BD).
# - NO modifica postgresql.conf, pg_hba.conf ni reglas del firewall.
# - Ejecuta inicialización segura (init-host-db.sh), importa plantillas PDF y
#   branding de forma idempotente, y levanta tecnm_backend + tecnm_frontend.
# ==============================================================================

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
cd "$PROJECT_ROOT"

ENV_FILE=".env"
APPLY_MIGRATIONS=0
SKIP_BUILD=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env-file) ENV_FILE="$2"; shift 2 ;;
    --apply-migrations) APPLY_MIGRATIONS=1; shift 1 ;;
    --skip-build) SKIP_BUILD=1; shift 1 ;;
    -h|--help)
      echo "Uso: $0 [--env-file .env] [--apply-migrations] [--skip-build]"
      exit 0
      ;;
    *) echo "[ERROR] Argumento desconocido: $1" >&2; exit 2 ;;
  esac
done

echo "============================================================"
echo "  Despliegue Institucional — TecNM SSPP (PostgreSQL 19 Host)"
echo "============================================================"

# 1. Validar herramientas requeridas
for cmd in docker curl; do
  if ! command -v "$cmd" >/dev/null 2>&1; then
    echo "[ERROR] '$cmd' no está instalado en este servidor." >&2
    exit 1
  fi
done
if ! docker compose version >/dev/null 2>&1; then
  echo "[ERROR] 'docker compose' (plugin v2) no está disponible." >&2
  exit 1
fi

# 2. Validar .env y rechazar placeholders
if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] No existe '$ENV_FILE'. Copie .env.example a .env y configure las variables del servidor." >&2
  exit 1
fi
if grep -Eq '(CHANGE_ME|REPLACE_ME)' "$ENV_FILE"; then
  echo "[ERROR] '$ENV_FILE' aún contiene valores placeholder (CHANGE_ME / REPLACE_ME). Reemplácelos antes de desplegar." >&2
  exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

TLS_DIR="${TLS_CERTS_PATH:-./.docker/certs}"
if [[ ! -f "${TLS_DIR}/server.crt" || ! -f "${TLS_DIR}/server.key" ]]; then
  echo "[ERROR] Faltan certificados TLS en '${TLS_DIR}' (server.crt y server.key)." >&2
  exit 1
fi

# 3. Inicializar o verificar base de datos en PostgreSQL 19 del host
echo "[1/5] Inicializando / verificando base de datos en PostgreSQL 19..."
INIT_ARGS=(--env-file "$ENV_FILE")
[[ "$APPLY_MIGRATIONS" -eq 1 ]] && INIT_ARGS+=(--apply-migrations)
bash "${PROJECT_ROOT}/scripts/db/init-host-db.sh" "${INIT_ARGS[@]}"

# 4. Compilar imágenes de backend y frontend
if [[ "$SKIP_BUILD" -eq 0 ]]; then
  echo "[2/5] Compilando imágenes Docker (backend y frontend)..."
  docker compose build
else
  echo "[2/5] Compilación omitida (--skip-build)."
fi

# 5. Importación idempotente de plantillas PDF y branding (valida también red Docker -> PG 19)
echo "[3/5] Importando plantillas PDF y branding (prueba real Docker -> PostgreSQL 19)..."
if ! docker compose run --rm --no-deps backend --import-document-templates --import-document-branding; then
  echo "[ERROR] Falló la conexión desde el contenedor 'backend' hacia PostgreSQL 19 (${POSTGRES_HOST:-host.docker.internal}:${POSTGRES_PORT:-5432})." >&2
  echo "        Si init-host-db.sh funcionó desde el host pero Docker falló, solicite al administrador verificar:" >&2
  echo "        1) listen_addresses en postgresql.conf  2) regla pg_hba.conf para subred Docker  3) firewall puerto ${POSTGRES_PORT:-5432}." >&2
  exit 1
fi

# 6. Levantar backend y frontend
echo "[4/5] Levantando tecnm_backend y tecnm_frontend..."
docker compose up -d

# 7. Verificar salud
echo "[5/5] Verificando endpoints de salud..."
PORT="${FRONTEND_PORT:-6070}"
sleep 5
docker compose ps
curl -kfsS "https://127.0.0.1:${PORT}/health" >/dev/null
curl -kfsS "https://127.0.0.1:${PORT}/api/health" >/dev/null

echo ""
echo "============================================================"
echo "  DESPLIEGUE COMPLETADO EXITOSAMENTE"
echo "  Frontend HTTPS: https://127.0.0.1:${PORT}"
echo "  Health Check:   https://127.0.0.1:${PORT}/api/health"
echo "============================================================"
