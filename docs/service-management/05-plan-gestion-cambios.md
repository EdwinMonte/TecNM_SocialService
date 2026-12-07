# 2.5. Plan de Gestión de Cambios y Despliegues

**Asignatura:** 3.1. Fundamentos de Gestión de Servicios de TI (`IFE-1014`)  
**Prácticas de Referencia:** ITIL 4 (*Change Enablement* & *Deployment Management*) · ISO/IEC 20000-1:2018  
**Objetivo:** Maximizar el número de actualizaciones y mejoras exitosas en el **SI-SSPP** evaluando riesgos adecuadamente y minimizando las interrupciones operativas en el TecNM Campus Monclova.

---

## 1. Registro y Clasificación de Cambios (RFC)

Toda modificación a código compilado, esquema de base de datos `PostgreSQL 19`, configuración `.env`, certificados TLS, topología Docker o activos documentales productivos debe registrarse como una **Solicitud de Cambio (`RFC-YYYY-NNN`)** vinculada a su Pull Request o registro de auditoría, clasificándose en una de tres categorías:

| Tipo de Cambio | Nivel de Riesgo | Descripción y Alcance en el SI-SSPP | Autoridad de Cambio (Quién Aprueba) |
| :--- | :---: | :--- | :--- |
| **1. Cambio Estándar** *(Preautorizado)* | **Bajo** | Cambio repetitivo, documentado, probado y con rollback inmediato desde la propia UI o CLI:<br/>• Publicación/restauración de plantilla PDF en `/catalogs/document-templates` (tras aprobar muestra normal y larga).<br/>• Rotación de titular firmante o alta de logotipo PNG.<br/>• Actualización de catálogos operativos (carreras, periodos, empresas, tipos de actividad). | **Dueño del proceso / Jefatura de Vinculación** (preautorizado por rol RBAC; auditado automáticamente en `audit_logs`). |
| **2. Cambio Normal** *(Planificado)* | **Medio / Alto** | Actualización funcional o técnica que modifica contenedores, código o estructura de datos:<br/>• Despliegue de nueva versión desde `main` (`deploy-server.sh update`).<br/>• Aplicación de migraciones SQL incrementales (`database/migrations/*.sql`).<br/>• Renovación de certificados TLS, rotación de secretos o ajustes en `docker-compose.yml`. | **Comité Ligero de Cambios (CAB):** Jefatura de Vinculación (aprobación funcional y ventana) + Admin SI-SSPP (validación técnica) + Centro de Cómputo *(si toca host/red/PG 19)*. |
| **3. Cambio de Emergencia** *(Urgente)* | **Crítico** | Corrección inmediata para resolver un incidente activo **`P1`** (caída total, vulnerabilidad de seguridad crítica o corrupción de datos en curso). | **Autoridad de Emergencia (ECAB):** autorización verbal/mensaje inmediato de Jefatura de Vinculación + Admin SI-SSPP; documentación formal del RFC en `≤ 24 h` posteriores. |

---

## 2. Evaluación de Riesgos, Impacto y Autorización

Antes de autorizar cualquier **Cambio Normal**, el responsable técnico completa la siguiente matriz de evaluación en el RFC / Pull Request:

1. **Impacto funcional y de usuarios:** ¿Qué servicios (`CS-01` a `CS-07`) y qué roles se ven afectados? ¿Coincide con fechas críticas de apertura, entrega bimestral o corte SEP 911.10?
2. **Impacto en persistencia e integridad:** ¿Incluye DDL en PostgreSQL 19? ¿Es 100 % aditivo y retrocompatible (*backward-compatible*) o altera columnas existentes? ¿Afecta archivos en `tecnm_storage_data`?
3. **Impacto en integraciones y seguridad:** ¿Modifica claims JWT, `session_version`, configuración de `TecNM_LoginControl` o el contrato público `/openapi/v1-institutional.json`?
4. **Viabilidad y tiempo estimado de Rollback:** ¿Puede revertirse en `< 10 minutos` con `deploy-server.sh rollback` sin pérdida de datos?

> [!IMPORTANT]
> **Criterio de rechazo automático de RFC:** Ningún cambio pasa a producción si carece de procedimiento de rollback verificado, si introduce secretos en archivos rastreados por Git o si pretende ejecutar scripts de `database/legacy/` o recrear esquemas destructivamente.

---

## 3. Validación Obligatoria en Ambientes de Desarrollo y Pruebas

Ningún cambio llega al servidor institucional sin superar secuencialmente las compuertas de calidad automatizadas en entorno aislado:

```mermaid
flowchart LR
    DEV["1. Desarrollo y SDD<br/>Actualización previa de *.spec.md<br/>en rama feature/*"] --> TEST_BE["2. Pruebas Aisladas Backend<br/>backend.Tests/run-isolated.ps1<br/>(HTTP, RBAC, PDF, Auditoría, SSO Fake)"]
    TEST_BE --> TEST_FE["3. Compilación y E2E Frontend<br/>pnpm --prefix frontend run build<br/>+ check-template-management-ui.mjs"]
    TEST_FE --> STAGE["4. Ensayo en Entorno Personal<br/>deploy-server.sh --profile personal<br/>+ backend --check-fonts + --dry-run"]
    STAGE --> CAB["5. Revisión PR + Aprobación CAB<br/>Merge a rama main"]
```

- **Backend (`.NET 10`):** ejecución de `pwsh backend.Tests/run-isolated.ps1`, validando reglas de autorización por rol, validaciones de seguridad (`SecurityConfigurationChecks`), canje SSO simulado (`FakeLoginControlClient`), flujos PDF, unicidad de folios y replicación/auditoría.
- **Frontend (`Vue 3 + TypeScript`):** verificación estricta de tipos y empaquetado productivo con `pnpm --prefix frontend run build` (`0` errores `vue-tsc` + `vite build`) y pruebas UI automatizadas con Playwright cuando se tocan plantillas o identidad institucional.
- **Pre-vuelo de despliegue y tipografías:** simulación sin efectos secundarios con `./scripts/deploy-server.sh update --profile institutional --dry-run` y validación de renderizado vectorial en Linux Alpine (`--check-fonts`).

---

## 4. Ejecución del Despliegue: Respaldos, Contenedores y Migraciones

La ejecución en el servidor institucional está estandarizada y automatizada mediante [`scripts/deploy-server.sh`](../../scripts/deploy-server.sh) para eliminar errores humanos manuales:

### 4.1 Respaldos Obligatorios Previos al Despliegue (`RPO = 0` en cambios)
Al invocar `./scripts/deploy-server.sh update --profile institutional`:
1. Antes de tocar un solo byte de base de datos o contenedores, el orquestador ejecuta automáticamente:
   ```bash
   ./scripts/backup/backup-db.sh --mode logical --env-file .env
   ```
2. Este paso genera el respaldo binario comprimido `pg_dump -Fc -Z 6` de `POSTGRES_DB`, verifica su tabla de contenido con `pg_restore --list`, emite su suma criptográfica `.sha256` y empaqueta en `tar.gz` el volumen documental `tecnm_storage_data`. **Si el respaldo falla, el despliegue aborta de inmediato (`set -euo pipefail`).**

### 4.2 Migraciones Seguras de Base de Datos (`PostgreSQL 19`)
1. Todas las modificaciones al modelo relacional se escriben como scripts SQL incrementales e idempotentes en `database/migrations/YYYYMMDD_descripcion.sql`.
2. `scripts/db/init-host-db.sh --apply-migrations` consulta la tabla de control `schema_migrations`, aplica en orden estricto únicamente las migraciones pendientes dentro de transacciones controladas y registra su aplicación, **sin tocar jamás `postgresql.conf`, `pg_hba.conf` ni otras bases del servidor compartido**.
3. **Regla *Expand-and-Contract*:** Para evitar errores durante la actualización, todo cambio estructural destructivo (renombrar o eliminar una columna) se divide en dos despliegues separados: primero agregar la nueva columna compatible (*Expand*) y desplegar el código nuevo; en un despliegue posterior retirar la columna obsoleta (*Contract*).

### 4.3 Estrategia de Actualización de Contenedores y Servicios
1. **Compilación previa en paralelo a la operación:** `docker compose build` construye las nuevas imágenes multi-stage de `backend` (`mcr.microsoft.com/dotnet/aspnet:10.0-alpine` con usuario sin privilegios `1654`) y `frontend` (`nginx:alpine`) **mientras los contenedores vigentes continúan atendiendo peticiones**.
2. **Compuerta tipográfica y de catálogos:** en contenedores efímeros aislados (`run --rm --no-deps`), valida `--check-fonts` y sincroniza de forma idempotente plantillas y logotipos base (`--import-document-templates --import-document-branding`).
3. **Sustitución ordenada:** `docker compose up -d` recrea únicamente los servicios cuya imagen o configuración cambió, respetando `depends_on: backend (condition: service_healthy)` antes de actualizar `frontend`.

---

## 5. Procedimiento de Rollback (Reversión Segura)

Si la validación posterior al despliegue detecta anomalías no resueltas dentro de los primeros **15 minutos** de la ventana de cambio, se ejecuta el rollback según la capa afectada:

| Escenario de Fallo | Procedimiento Exacto de Rollback | Tiempo Estimado |
| :--- | :--- | :---: |
| **A. Regresión en código Frontend o Backend (con migración aditiva compatible o sin migración)** | Revertir al commit o tag estable previo conservando intactos `.env`, PostgreSQL 19 y `tecnm_storage_data`:<br/>`./scripts/deploy-server.sh rollback --profile institutional --ref <commit_o_tag_previo>` | **3 – 6 min** |
| **B. Regresión en una plantilla PDF recién publicada** | Ingresar a `/catalogs/document-templates`, abrir **Historial de versiones publicadas**, pulsar **Restaurar** sobre la versión anterior verificada y registrar motivo de auditoría. | **< 1 min** *(0 s caída)* |
| **C. Migración SQL defectuosa o corrupción lógica durante el cambio** | 1. Ejecutar rollback de código al commit previo.<br/>2. Restaurar el snapshot lógico pre-despliegue generado automáticamente en el paso 4.1:<br/>`./scripts/backup/restore-db.sh --backup-path <dump_pre_update> --storage-backup-path <tar_pre_update> --confirm-destructive` | **10 – 20 min** |

> [!CAUTION]
> **Prohibición absoluta:** Nunca ejecutar `docker compose down -v` ni eliminar el volumen `tecnm_storage_data` durante un mantenimiento o rollback.

---

## 6. Verificación Posterior al Despliegue (*Post-Deployment Checklist*)

Un cambio solo se declara **Exitoso** cuando supera las 5 comprobaciones siguientes (registradas automáticamente en `logs/deploy_YYYYMMDD_HHMMSS.log` con secretos redactados):

1. `docker compose ps` y `./scripts/monitor-containers.sh` reportan `tecnm_backend` y `tecnm_frontend` en estado `running (healthy)`, con `0` reinicios y `OOMKilled=false`.
2. `curl -kfsS https://127.0.0.1:6070/health` (Nginx TLS) y `curl -kfsS https://127.0.0.1:6070/api/health` (API .NET 10) responden `200 OK`.
3. `docker compose run --rm --no-deps backend --check-fonts` confirma resolución `[OK]` de fuentes SIL OFL y renderizado de prueba en memoria.
4. Inicio de sesión real vía `TecNM_LoginControl`, apertura del **Panel Principal** (con indicador `EN VIVO` de SignalR activo) y descarga de prueba de un formato PDF.
5. Verificación en `/audit` de la ausencia de errores inesperados y registro del cierre del RFC.

---

## 7. Comunicación de Cambios y Ventanas de Mantenimiento

| Tipo de Cambio | Anticipación Mínima de Aviso | Canal y Destinatarios | Ventana Permitida |
| :--- | :---: | :--- | :--- |
| **Cambio Estándar** *(plantillas, autoridades, catálogos)* | No requiere aviso de corte *(0 s de interrupción)* | Registro automático en bitácora interna de Vinculación | Cualquier día hábil |
| **Cambio Normal** *(nueva versión / migración SQL)* | **≥ 48 horas** antes de la ventana | Aviso oficial de Jefatura de Vinculación por correo/canales institucionales a estudiantes y encargados | **Domingos `01:00–04:00 h`** *(o Sábados `22:00–24:00 h`)* |
| **Cambio de Emergencia** *(incidente `P1`)* | **Inmediato** al detectar/aprobar intervención | Comunicado urgente a Jefatura de Vinculación, operadores y Centro de Cómputo + aviso al restablecer | Ejecución inmediata |

**Periodos de Congelamiento de Cambios (*Change Freeze*):** Durante las semanas oficiales de cierre de recepción de reportes bimestrales, liberación semestral de Servicio Social / Prácticas Profesionales y generación del corte **SEP 911.10**, quedan suspendidos los Cambios Normales no críticos, permitiéndose únicamente Cambios Estándar de catálogo y Cambios de Emergencia.

---

## 8. Análisis de la Infraestructura Actual para Despliegues sin Interrupciones (*Zero-Downtime*)

Se presenta la evaluación técnica objetiva de la arquitectura actual del **SI-SSPP** frente al objetivo de **despliegue con cero tiempo de inactividad**:

### 8.1 Capacidades Actuales que YA Permiten Operar o Actualizar sin Interrupción (o con Corte Mínimo)

1. **Cambios operativos 100 % en caliente (*0 ms de corte*):** La gestión de plantillas PDF, coordenadas de prellenado, logotipos PNG, titulares firmantes, periodos académicos, tipos de actividad y revocación de permisos (`session_version`) reside en PostgreSQL 19 y se aplica en tiempo real sin recompilar ni reiniciar contenedores.
2. **Desacoplamiento total del estado persistente:** Ni `tecnm_backend` ni `tecnm_frontend` almacenan estado crítico efímero en su sistema de archivos interno: la base de datos corre en el motor nativo **PostgreSQL 19 del host** y los expedientes PDF residen en el volumen persistente `tecnm_storage_data`, por lo que recrear contenedores es seguro y rápido.
3. **Construcción en paralelo al tráfico activo:** `docker compose build` descarga dependencias y compila `.NET 10` y `Vite/Vue 3` en segundo plano sin detener los contenedores productivos; la recreación ocurre únicamente al final (`docker compose up -d`).
4. **Secuenciación por salud (`service_healthy`) y reconexión automática WebSocket:** `frontend` espera a que el healthcheck `/api/health` de `backend` esté sano, y el cliente `SignalR` (`useRealtime.ts`) incorpora reconexión automática transparente tras cualquier micro-corte de red.

### 8.2 Limitaciones Actuales que Generan una Micro-Interrupción (`~3 a 10 segundos`)

Al analizar `docker-compose.yml`, existen tres factores concretos por los cuales un despliegue de imagen (`deploy-server.sh update`) **aún presenta una ventana breve de corte (`~3–10 s`)** y no es estrictamente *Zero-Downtime*:

1. **Instancia única con `container_name` estático y mapeo directo de puerto:** `tecnm_backend` y `tecnm_frontend` declaran `container_name` fijo y `frontend` publica directamente el puerto `6070:443` del host. Cuando Docker Compose recrea cualquiera de los dos contenedores, debe detener el contenedor anterior antes de iniciar el nuevo, interrumpiendo durante unos segundos las conexiones TCP/HTTPS activas.
2. **Aplicación de migraciones antes del cambio de contenedor sin doble réplica:** Si una migración SQL modifica o bloquea una tabla intensiva o no sigue el patrón *Expand-and-Contract*, el contenedor viejo (durante los segundos previos a su sustitución) podría consultar un esquema ya alterado.
3. **Estado de presencia en memoria de SignalR:** Al existir una sola instancia de `tecnm_backend`, la presencia efímera de revisores conectados al Hub `/hubs/sspp` se reconstruye al reconectar los clientes tras el reinicio del contenedor (`~2–5 s`).

### 8.3 Mejoras Técnicas Requeridas para Alcanzar *Zero-Downtime* Estricto (`0 ms`)

| Mejora Arquitectónica Propuesta | Mecanismo Técnico | Beneficio Obtenido |
| :--- | :--- | :--- |
| **1. Proxy Inverso Borde (Nginx/Traefik en Host) + Escalado *Rolling / Blue-Green*** | Mover la terminación TLS `6070/443` a un proxy ligero permanente, retirar `container_name` fijo en `backend` y actualizar levantando temporalmente una segunda réplica sana (`docker compose up -d --scale backend=2 --no-recreate`), esperando su healthcheck antes de drenar y retirar la instancia anterior. | **0 ms de corte HTTP** durante actualizaciones de API y Frontend. |
| **2. Drenado Elegante de Peticiones (*Graceful Shutdown*)** | Configurar `HostOptions.ShutdownTimeout` (`15–30 s`) en Kestrel junto con `stop_grace_period: 30s` en `docker-compose.yml` para que toda generación PDF o carga multipart en vuelo concluya antes de apagar el contenedor saliente. | Cero transacciones abortadas a mitad de envío. |
| **3. Disciplina Estricta *Expand-and-Contract* + Bloqueos Cortos en SQL** | Exigir `SET lock_timeout = '3s'` en migraciones DDL, usar `CREATE INDEX CONCURRENTLY` en tablas grandes y separar cambios destructivos en dos releases. | Compatibilidad simultánea entre la réplica saliente (`vN`) y la entrante (`vN+1`). |
| **4. Backplane Ligero Opcional para SignalR *(solo si operan ≥ 2 réplicas fijas)*** | Incorporar backplane Redis o PostgreSQL `LISTEN/NOTIFY` si se mantienen múltiples réplicas activas de `backend` de forma permanente. | Sincronización instantánea de eventos WebSocket entre nodos. |
