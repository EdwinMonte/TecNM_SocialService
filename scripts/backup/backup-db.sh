#!/usr/bin/env sh
set -eu

MODE="full"
BACKUP_DIR=""
ENV_FILE=".env"
DOCKER_NETWORK="tecnm_data_net"
PRIMARY_HOST="db"
PRIMARY_CONTAINER="tecnm_postgres"
STORAGE_VOLUME="tecnm_storage_data"
INCLUDE_STORAGE="1"
RETENTION_DAYS=""

while [ "$#" -gt 0 ]; do
    case "$1" in
        --mode) MODE="$2"; shift 2 ;;
        --backup-dir) BACKUP_DIR="$2"; shift 2 ;;
        --env-file) ENV_FILE="$2"; shift 2 ;;
        --no-storage) INCLUDE_STORAGE="0"; shift 1 ;;
        --retention-days) RETENTION_DAYS="$2"; shift 2 ;;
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
RETENTION_DAYS="${RETENTION_DAYS:-${BACKUP_RETENTION_DAYS:-28}}"
mkdir -p "$BACKUP_DIR/physical" "$BACKUP_DIR/logical" "$BACKUP_DIR/storage"
ABS_BACKUP_DIR=$(cd "$BACKUP_DIR" && pwd)
PHYSICAL_ROOT="$ABS_BACKUP_DIR/physical"
LOGICAL_ROOT="$ABS_BACKUP_DIR/logical"
STORAGE_ROOT="$ABS_BACKUP_DIR/storage"
TS=$(date -u +"%Y%m%d_%H%M%S")
ISO_START=$(date -u +"%Y-%m-%dT%H:%M:%SZ")
STORAGE_LEAF=""

backup_storage() {
    KIND="$1"
    [ "$INCLUDE_STORAGE" = "1" ] || return 0
    if [ "$KIND" = "incremental" ] && [ ! -f "$STORAGE_ROOT/.last_storage_sync" ]; then
        KIND="full"
    fi
    ARCHIVE="storage_${KIND}_${TS}.tar.gz"
    if [ "$KIND" = "full" ]; then
        docker run --rm -v "${STORAGE_VOLUME}:/source:ro" -v "${STORAGE_ROOT}:/out" postgres:18-alpine \
            sh -c "tar -czf /out/${ARCHIVE} -C /source . && sha256sum /out/${ARCHIVE} > /out/${ARCHIVE}.sha256 && touch /out/.last_storage_sync"
        STORAGE_LEAF="$ARCHIVE"
    else
        OUT=$(docker run --rm -v "${STORAGE_VOLUME}:/source:ro" -v "${STORAGE_ROOT}:/out" postgres:18-alpine \
            sh -c "set -eu; cd /source; LIST=\$(mktemp); find . -type f -newer /out/.last_storage_sync > \"\$LIST\"; if [ -s \"\$LIST\" ]; then tar -czf /out/${ARCHIVE} -T \"\$LIST\" && sha256sum /out/${ARCHIVE} > /out/${ARCHIVE}.sha256 && echo CHANGED; else echo NO_CHANGES; fi; rm -f \"\$LIST\"; touch /out/.last_storage_sync")
        if [ "$OUT" = "CHANGED" ]; then
            STORAGE_LEAF="$ARCHIVE"
        else
            STORAGE_LEAF=""
        fi
    fi
}

if [ "$MODE" = "logical" ]; then
    : "${POSTGRES_DB:?Defina POSTGRES_DB}"
    : "${POSTGRES_USER:?Defina POSTGRES_USER}"
    : "${POSTGRES_PASSWORD:?Defina POSTGRES_PASSWORD}"
    DUMP_NAME="${POSTGRES_DB}_${TS}.dump"
    docker exec -e "PGPASSWORD=${POSTGRES_PASSWORD}" "$PRIMARY_CONTAINER" \
        pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc -Z 6 > "${LOGICAL_ROOT}/${DUMP_NAME}"
    docker run --rm -v "${LOGICAL_ROOT}:/backups:ro" postgres:18-alpine \
        pg_restore --list "/backups/${DUMP_NAME}" >/dev/null
    (cd "$LOGICAL_ROOT" && sha256sum "$DUMP_NAME" > "${DUMP_NAME}.sha256")
    backup_storage "full"
    echo "OK: Respaldo lógico verificado en ${LOGICAL_ROOT}/${DUMP_NAME}"
else
    : "${POSTGRES_REPLICATION_USER:?Defina POSTGRES_REPLICATION_USER}"
    : "${POSTGRES_REPLICATION_PASSWORD:?Defina POSTGRES_REPLICATION_PASSWORD}"
    EFFECTIVE_MODE="$MODE"
    PARENT_NAME=""

    if [ "$EFFECTIVE_MODE" = "incremental" ]; then
        LATEST=$(ls -1d "$PHYSICAL_ROOT"/* 2>/dev/null | sort -r | while read -r d; do
            if [ -f "$d/backup_manifest" ]; then basename "$d"; break; fi
        done)
        if [ -z "$LATEST" ]; then
            echo "[backup-db] Sin base física previa; escalando a full."
            EFFECTIVE_MODE="full"
        else
            PARENT_NAME="$LATEST"
        fi
    fi

    PREFIX="full"
    [ "$EFFECTIVE_MODE" = "incremental" ] && PREFIX="inc"
    BKP_NAME="${PREFIX}_${TS}"

    if [ "$EFFECTIVE_MODE" = "full" ]; then
        CMD="pg_basebackup -h ${PRIMARY_HOST} -p 5432 -U ${POSTGRES_REPLICATION_USER} -D /backups/${BKP_NAME} -Fp -X stream --checkpoint=fast --manifest-checksums=SHA256 && pg_verifybackup /backups/${BKP_NAME}"
    else
        CMD="pg_basebackup -h ${PRIMARY_HOST} -p 5432 -U ${POSTGRES_REPLICATION_USER} -D /backups/${BKP_NAME} --incremental=/backups/${PARENT_NAME}/backup_manifest -Fp -X stream --checkpoint=fast --manifest-checksums=SHA256 && pg_verifybackup /backups/${BKP_NAME}"
    fi

    docker run --rm --network "$DOCKER_NETWORK" \
        -e "PGPASSWORD=${POSTGRES_REPLICATION_PASSWORD}" \
        -v "${PHYSICAL_ROOT}:/backups" \
        postgres:18-alpine sh -c "$CMD"

    backup_storage "$EFFECTIVE_MODE"
    ISO_END=$(date -u +"%Y-%m-%dT%H:%M:%SZ")
    cat > "${PHYSICAL_ROOT}/${BKP_NAME}/metadata.json" <<EOF
{
  "name": "${BKP_NAME}",
  "mode": "${EFFECTIVE_MODE}",
  "parent": $([ -n "$PARENT_NAME" ] && printf '"%s"' "$PARENT_NAME" || printf 'null'),
  "createdAtUtc": "${ISO_START}",
  "completedAtUtc": "${ISO_END}",
  "storageBackup": $([ -n "$STORAGE_LEAF" ] && printf '"%s"' "$STORAGE_LEAF" || printf 'null'),
  "verified": true
}
EOF
    echo "OK: Respaldo físico (${EFFECTIVE_MODE}) verificado en ${PHYSICAL_ROOT}/${BKP_NAME}"
fi

# Retención básica para dumps lógicos y archivos de storage vencidos
find "$LOGICAL_ROOT" -type f -mtime "+${RETENTION_DAYS}" -delete 2>/dev/null || true
find "$STORAGE_ROOT" -type f ! -name ".last_storage_sync" -mtime "+${RETENTION_DAYS}" -delete 2>/dev/null || true
