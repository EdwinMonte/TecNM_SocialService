#!/usr/bin/env sh
set -eu

MODE="physical"
BACKUP_PATH=""
STORAGE_BACKUP_PATH=""
TARGET_TIME=""
ENV_FILE=".env"
PRIMARY_VOLUME="tecnm_pg18_data"
REPLICA_VOLUME="tecnm_pg18_replica_data"
WAL_ARCHIVE_VOLUME="tecnm_pg18_wal_archive"
STORAGE_VOLUME="tecnm_storage_data"
PRIMARY_CONTAINER="tecnm_postgres"
DRY_RUN="0"
CONFIRM="0"

while [ "$#" -gt 0 ]; do
    case "$1" in
        --mode) MODE="$2"; shift 2 ;;
        --backup-path) BACKUP_PATH="$2"; shift 2 ;;
        --storage-backup-path) STORAGE_BACKUP_PATH="$2"; shift 2 ;;
        --target-time) TARGET_TIME="$2"; shift 2 ;;
        --env-file) ENV_FILE="$2"; shift 2 ;;
        --dry-run) DRY_RUN="1"; shift 1 ;;
        --confirm-destructive) CONFIRM="1"; shift 1 ;;
        *) echo "Argumento desconocido: $1" >&2; exit 2 ;;
    esac
done

[ -n "$BACKUP_PATH" ] || { echo "Defina --backup-path" >&2; exit 2; }
[ -e "$BACKUP_PATH" ] || { echo "No existe: $BACKUP_PATH" >&2; exit 2; }
if [ "$MODE" = "pitr" ] && [ -z "$TARGET_TIME" ]; then
    echo "El modo pitr requiere --target-time" >&2; exit 2
fi
if [ "$DRY_RUN" = "0" ] && [ "$CONFIRM" = "0" ]; then
    echo "Operación destructiva bloqueada. Use --dry-run o --confirm-destructive." >&2
    exit 2
fi

if [ -f "$ENV_FILE" ]; then
    set -a
    # shellcheck disable=SC1090
    . "$ENV_FILE"
    set +a
fi

if [ "$MODE" = "logical" ]; then
    ABS_DIR=$(cd "$(dirname "$BACKUP_PATH")" && pwd)
    LEAF=$(basename "$BACKUP_PATH")
    if [ "$DRY_RUN" = "1" ]; then
        docker run --rm -v "${ABS_DIR}:/backups:ro" postgres:18-alpine pg_restore --list "/backups/${LEAF}" | head -n 20
        echo "DRY-RUN OK: Dump lógico válido."
        exit 0
    fi
    docker compose stop backend db_replica
    docker exec -i -e "PGPASSWORD=${POSTGRES_PASSWORD}" "$PRIMARY_CONTAINER" \
        pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists --no-owner < "$BACKUP_PATH"
else
    ABS_LEAF=$(cd "$BACKUP_PATH" && pwd)
    PHYS_ROOT=$(dirname "$ABS_LEAF")
    CURSOR=$(basename "$ABS_LEAF")
    CHAIN=""
    while [ -n "$CURSOR" ]; do
        CHAIN="/backups/${CURSOR} ${CHAIN}"
        META="${PHYS_ROOT}/${CURSOR}/metadata.json"
        if [ -f "$META" ]; then
            NEXT=$(sed -n 's/.*"parent"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$META" | head -n 1)
            CURSOR="$NEXT"
        else
            CURSOR=""
        fi
    done

    if [ "$DRY_RUN" = "1" ]; then
        docker run --rm -v "${PHYS_ROOT}:/backups:ro" postgres:18-alpine \
            sh -c "pg_combinebackup -o /tmp/dryrun ${CHAIN} && pg_verifybackup /tmp/dryrun && rm -rf /tmp/dryrun"
        echo "DRY-RUN OK: Cadena física combinada y verificada."
        exit 0
    fi

    docker compose stop backend db_replica db

    PITR_CMD=""
    if [ "$MODE" = "pitr" ]; then
        PITR_CMD="touch /pgdata/18/docker/recovery.signal && printf '\nrestore_command = '\''cp /var/lib/postgresql/wal_archive/%f %p'\''\nrecovery_target_time = '\''${TARGET_TIME}'\''\nrecovery_target_action = '\''promote'\''\n' >> /pgdata/18/docker/postgresql.auto.conf"
    fi

    docker run --rm \
        -v "${PHYS_ROOT}:/backups:ro" \
        -v "${PRIMARY_VOLUME}:/pgdata" \
        -v "${WAL_ARCHIVE_VOLUME}:/var/lib/postgresql/wal_archive:ro" \
        postgres:18-alpine sh -c "
            set -eu
            pg_combinebackup -o /tmp/combined ${CHAIN}
            pg_verifybackup /tmp/combined
            mkdir -p /pgdata/18/docker
            rm -rf /pgdata/18/docker/*
            cp -a /tmp/combined/. /pgdata/18/docker/
            ${PITR_CMD}
            chown -R postgres:postgres /pgdata/18/docker
            chmod 700 /pgdata/18/docker
            rm -rf /tmp/combined
        "

    docker run --rm -v "${REPLICA_VOLUME}:/replica" postgres:18-alpine sh -c "rm -rf /replica/18/docker/*"
fi

if [ -n "$STORAGE_BACKUP_PATH" ]; then
    S_DIR=$(cd "$(dirname "$STORAGE_BACKUP_PATH")" && pwd)
    S_LEAF=$(basename "$STORAGE_BACKUP_PATH")
    docker run --rm -v "${S_DIR}:/storage_bkp:ro" -v "${STORAGE_VOLUME}:/target" \
        postgres:18-alpine sh -c "rm -rf /target/* && tar -xzf /storage_bkp/${S_LEAF} -C /target"
fi

docker compose up -d
echo "OK: Restauración completada."
