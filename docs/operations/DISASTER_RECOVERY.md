# Procedimiento de Respaldo, Restauración y Recuperación ante Desastres (Disaster Recovery)

Runbook operativo para **TecNM SSPP** (PostgreSQL 18 + almacenamiento documental `storage_data`).

---

## 1. Objetivos de Recuperación (RPO / RTO)

| Escenario | RPO (Pérdida máxima de datos) | RTO (Tiempo máximo de recuperación) | Mecanismo |
| :--- | :---: | :---: | :--- |
| Caída del nodo primario (`db`) | ≤ 5 segundos (replicación streaming) | ≤ 15 minutos | Failover / promoción de `db_replica` |
| Corrupción lógica o borrado accidental | ≤ 5 minutos (archivado continuo WAL) | ≤ 30 minutos | PITR (`pg_combinebackup` + `pg_wal_archive`) |
| Pérdida total del servidor host | ≤ 24 horas (respaldo incremental diario) / ≤ 5 min (con copia off-site de WAL) | ≤ 45 minutos | Restauración física + `storage_data` |

---

## 2. Arquitectura y Calendario de Respaldos

Los respaldos se ejecutan mediante scripts CLI nativos sin contenedores permanentes adicionales:

| Frecuencia | Hora | Modo | Contenido | Script |
| :--- | :---: | :--- | :--- | :--- |
| **Semanal (Domingo)** | `02:00` | `full` | `pg_basebackup` completo + manifiesto SHA-256 + `pg_verifybackup` + snapshot completo de `storage_data` (`tar.gz`) | `scripts/backup/backup-db.{ps1,sh}` |
| **Diario (Lun–Sáb)** | `02:00` | `incremental` | `pg_basebackup --incremental` (PG 18, solo bloques modificados) + `pg_verifybackup` + respaldo incremental de `storage_data` | `scripts/backup/backup-db.{ps1,sh}` |
| **Continuo** | Tiempo real | `WAL` | Segmentos WAL archivados automáticamente en volumen `pg_wal_archive` | `archive_command` en `db` |
| **Pre-migración** | Bajo demanda | `logical` | `pg_dump -Fc -Z 6` validado con `pg_restore --list` | `scripts/backup/backup-db.{ps1,sh}` |
| **Mensual (Día 1)** | `03:30` | `verify` | Simulacro automatizado en contenedor efímero (`pg_combinebackup` + `pg_verifybackup` + conteo de tablas) | `scripts/backup/verify-backup.{ps1,sh}` |

### Programación Nativa

- **Windows (Task Scheduler):**
  ```powershell
  pwsh -File scripts/backup/register-schedule.ps1 -BackupDir "D:\TecNM-Backups"
  ```
- **Linux (`cron`):**
  Consultar e instalar [scripts/backup/crontab.example](file:///c:/Dev/tecnm-sspp/scripts/backup/crontab.example).

> [!IMPORTANT]
> Copiar periódicamente el directorio `BACKUP_DIR` y una copia de `pg_wal_archive` hacia almacenamiento externo/off-site (NAS institucional o servidor remoto) y resguardar `.env` en bóveda segura separada.

---

## 3. Escenario 1: Caída del Primario (`db`) — Failover a Réplica

1. **Confirmar estado del primario y la réplica:**
   ```bash
   docker ps -a --filter "name=tecnm_postgres"
   docker exec tecnm_postgres_replica psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "SELECT pg_is_in_recovery(), pg_last_wal_replay_lsn(), pg_last_xact_replay_timestamp();"
   ```
2. **Detener backend para evitar escrituras parciales durante el corte:**
   ```bash
   docker compose stop backend
   ```
3. **Promover la réplica a primario de escritura:**
   ```bash
   docker exec tecnm_postgres_replica psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "SELECT pg_promote(wait => true, wait_seconds => 60);"
   ```
   Verificar que `SELECT pg_is_in_recovery();` devuelva `f`.
4. **Reapuntar el backend temporalmente a `db_replica`** (ajustando `ConnectionStrings__DefaultConnection` hacia `Host=db_replica` o recreando `db` desde el nuevo primario) y arrancar `backend`.
5. **Reconstrucción definitiva del primario original:**
   Una vez reparado el nodo primario, tomar un respaldo físico de la réplica promovida, restaurarlo en `pgdata`, reiniciar `db` como primario y limpiar `pgdata_replica` para que `db_replica` se vuelva a inicializar automáticamente vía `pg_basebackup`.

---

## 4. Escenario 2: Corrupción Lógica o Borrado Accidental (PITR)

1. **Identificar el instante exacto del incidente** consultando `audit_logs` (vía `/audit`, `GET /api/audit-logs` o `psql`):
   ```sql
   SELECT id, occurred_at, table_name, operation, record_pk, actor_email, db_user
   FROM audit_logs
   ORDER BY occurred_at DESC
   LIMIT 30;
   ```
   Anotar un `recovery_target_time` unos segundos **antes** del evento destructivo (formato ISO-8601 UTC, ej. `2026-11-30 14:25:00+00`).
2. **Ensayar en modo simulación (`-DryRun`):**
   ```powershell
   pwsh -File scripts/backup/restore-db.ps1 -Mode pitr -BackupPath "D:\TecNM-Backups\physical\inc_20261130_020000" -TargetTime "2026-11-30 14:25:00+00" -DryRun
   ```
3. **Ejecutar restauración PITR:**
   ```powershell
   pwsh -File scripts/backup/restore-db.ps1 -Mode pitr -BackupPath "D:\TecNM-Backups\physical\inc_20261130_020000" -TargetTime "2026-11-30 14:25:00+00" -ConfirmDestructive
   ```
   El script:
   - Detiene `backend` y `db_replica`.
   - Resuelve la cadena completa `full -> inc_1 -> ... -> inc_N` y ejecuta `pg_combinebackup` + `pg_verifybackup`.
   - Reemplaza el clúster en `pgdata`, configura `recovery.signal`, `restore_command` desde `/var/lib/postgresql/wal_archive` y `recovery_target_time` con `recovery_target_action = 'promote'`.
   - Arranca `db`, espera a que complete la recuperación y promocione, re-sincroniza `db_replica` y reinicia `backend`.

---

## 5. Escenario 3: Pérdida Total del Servidor Host

1. Provisionar servidor con Docker Engine + Docker Compose v2 y clonar el repositorio `tecnm-sspp`.
2. Restaurar archivo `.env` desde bóveda institucional (verificando `POSTGRES_*`, `POSTGRES_REPLICATION_*`, `Jwt__SecretKey`).
3. Copiar respaldos físicos (`full` + cadena `incremental`) y respaldos de documentos (`storage_*.tar.gz`) al directorio `BACKUP_DIR`.
4. Crear volúmenes e inicializar restauración completa (BD + documentos):
   ```powershell
   pwsh -File scripts/backup/restore-db.ps1 `
     -Mode physical `
     -BackupPath "D:\TecNM-Backups\physical\inc_20261130_020000" `
     -StorageBackupPath "D:\TecNM-Backups\storage\storage_full_20261129_020000.tar.gz" `
     -ConfirmDestructive
   ```
   *(En Linux usar `./scripts/backup/restore-db.sh --mode physical --backup-path ... --storage-backup-path ... --confirm-destructive`.)*
5. Levantar el stack completo: `docker compose up -d`.

---

## 6. Checklist de Validación Post-Restauración

1. **Salud de contenedores y replicación:**
   ```powershell
   pwsh -File scripts/monitor-containers.ps1
   ```
2. **Integridad de datos críticos:**
   ```bash
   docker exec tecnm_postgres psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "
     SELECT 'users' AS tbl, count(*) FROM users
     UNION ALL SELECT 'students', count(*) FROM students
     UNION ALL SELECT 'social_services', count(*) FROM social_services
     UNION ALL SELECT 'internships', count(*) FROM internships
     UNION ALL SELECT 'expedient_documents', count(*) FROM expedient_documents
     UNION ALL SELECT 'audit_logs', count(*) FROM audit_logs;"
   ```
3. **Integridad de documentos físicos:** descargar un expediente PDF existente desde la interfaz web para confirmar montaje y permisos de `storage_data`.
4. **Prueba de humo de autenticación y reportes:** iniciar sesión como `department_head`, abrir `/reports` y `/audit` verificando respuesta `200`.

---

## 7. Simulacro Mensual de Recuperación

Ejecutar sin afectar producción:

```powershell
# Windows
pwsh -File scripts/backup/verify-backup.ps1 -BackupDir "D:\TecNM-Backups"
```

```bash
# Linux
./scripts/backup/verify-backup.sh --backup-dir /var/backups/tecnm-sspp
```

El script devuelve código `0` únicamente si `pg_combinebackup`, `pg_verifybackup`, el arranque en contenedor aislado y el conteo de tablas críticas tienen éxito.
