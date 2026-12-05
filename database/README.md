# Base de Datos (`database/`)

Tipología de empresas y métricas: seguir la [guía de migración incremental](./migrations/README.md). La API nueva requiere preparación, clasificación explícita de pendientes y finalización. Los seeds actualizados son solo para bases de desarrollo nuevas o aisladas.

Este directorio centraliza los recursos y especificaciones de base de datos del proyecto **TecNM SSPP**, organizados según su rol dentro del ciclo de vida del desarrollo.

| Subcarpeta | Estado | Propósito | Reglas de Uso |
| :--- | :--- | :--- | :--- |
| [`design/`](./design/) | **Esquema canónico (PG 19+)** | Diseño relacional consolidado para PostgreSQL 19 (`schema.sql`), incluye `audit_logs` y `schema_migrations`. | Solo para bases nuevas vacías (ejecutado de forma segura por `scripts/db/init-host-db.sh`). **Nunca ejecutar sobre producción existente.** |
| [`bootstrap/`](./bootstrap/) | **Producción oficial** | Semilla mínima e idempotente (`00_production_bootstrap.sql`): 5 roles oficiales, 6 carreras confirmadas, 9 programas normativos SS y 10 tipos de actividad. | Seguro para producción (sin usuarios demo ni datos ficticios). Autoridades, periodos académicos y series de folios se capturan en `/catalogs`. |
| [`migrations/`](./migrations/) | **Incrementales** | Migraciones SQL versionadas por fecha y registradas en `schema_migrations`. | Aplicar en actualizaciones mediante `scripts/db/init-host-db.sh --apply-migrations`. |
| [`seed/`](./seed/) | **Solo desarrollo local** | Datos demo (`01_dev_users.sql`..`05_dev_tramites.sql` y `scenarios/`) para pruebas locales. | **PROHIBIDO ejecutar en producción.** |
| [`legacy/`](./legacy/) | **Solo referencia** | Scripts y esquemas históricos del sistema anterior SET_MX (SQL Server). | **NO EJECUTAR.** Únicamente fuente de consulta técnica. |

---

> [!WARNING]
> La carpeta `database/legacy/` contiene scripts y esquemas del sistema legacy bajo SQL Server. No deben ejecutarse contra el motor PostgreSQL del proyecto ni intentar migrarse 1:1 sin rediseño previo.

Escenarios opcionales de seguimiento SS: ejecutar seed/scenarios/01_social_service_follow_up.sql después de la migración 20261108. Reutiliza los once alumnos demo, activa AD26, añade FJ25 y distribuye avisos, PNC, progreso constante/poco avance/pendiente, liberado y periodo de aptitud pendiente. Repetible; solo para datos de prueba autorizados.

Verificación contra estos escenarios locales: node frontend/scripts/check-live-follow-up.mjs (PLAYWRIGHT_MODULE configurado). Usa API real, verifica los siete estatus, filtros, valoración y permisos SS/PP; capturas en tmp/pdf-qa/live-follow-up.
