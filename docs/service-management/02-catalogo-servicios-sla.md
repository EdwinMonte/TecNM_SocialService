# 2.2. Catálogo de Servicios y Acuerdos de Nivel de Servicio (SLA)

**Asignatura:** 3.1. Fundamentos de Gestión de Servicios de TI (`IFE-1014`)  
**Servicio de TI:** Sistema Institucional de Servicio Social y Prácticas Profesionales (**SI-SSPP**)  
**Estándares:** ITIL 4 (*Service Catalogue Management* & *Service Level Management*) · ISO/IEC 20000-1:2018

---

## 1. Condiciones Generales de Operación del Servicio

| Parámetro Operativo | Definición Vigente |
| :--- | :--- |
| **Proveedor del Servicio** | Equipo de Administración del SI-SSPP en coordinación con el Centro de Cómputo del TecNM Campus Monclova. |
| **Dueño de Negocio del Servicio** | Jefatura del Departamento de Gestión Tecnológica y Vinculación (`department_head`). |
| **Responsable Técnico del Servicio** | Administrador del Sistema SI-SSPP (`admin`). |
| **Horario de Disponibilidad Técnica** | **24 × 7 × 365** a través de red institucional / HTTPS (`https://<host-institucional>:6070`), excluyendo ventanas programadas de mantenimiento notificadas con ≥ 48 h de anticipación. |
| **Horario Hábil de Soporte y Atención** | Lunes a Viernes de **08:00 a 20:00 h** (`America/Mexico_City`), calendario escolar oficial del TecNM Monclova. |
| **Ventana Ordinaria de Mantenimiento** | Domingos de **01:00 a 04:00 h** (`America/Mexico_City`), fuera de cierres de entrega bimestral y cortes estadísticos SEP. |

---

## 2. Catálogo Formal de Servicios de TI

El portafolio operativo del **SI-SSPP** se estructura en **siete servicios de cara al usuario e interoperabilidad institucional**, respaldados por componentes técnicos claramente delimitados:

| ID | Servicio | Usuarios Autorizados | Responsable Funcional / Técnico | Funcionalidades Clave Incluidas | Dependencias Críticas (OLAs / UCs) | Condiciones de Operación |
| :---: | :--- | :--- | :--- | :--- | :--- | :--- |
| **CS-01** | **Gestión Digital de Servicio Social (`480 h`)** | `student`, `social_service_officer`, `department_head`, `admin` | Encargado(a) de SS / Admin SI-SSPP | Envío conjunto de apertura + IMSS, prellenado PDF de Anexos XVIII, XIX, XX, XXII, XXIII, XXIV, XXV y Acta Individual, checklist `v2`, folios y liberación. | PostgreSQL 19 (host), volumen `tecnm_storage_data`, `TecNM_LoginControl` (SSO), fuentes SIL OFL. | `24×7` captura/consulta; dictamen en horario hábil; requiere IMSS vigente aprobado para aprobar apertura. |
| **CS-02** | **Gestión Digital de Prácticas Profesionales** | `student`, `internship_coordinator`, `department_head`, `admin` | Coordinador(a) de PP / Admin SI-SSPP | Solicitud automatizada de Carta de Presentación (`CP`), incorporación de Oficio de Aceptación (`CA`), prellenado Anexo XVII, recepción `CT` y emisión `CC`. | PostgreSQL 19 (host), volumen `tecnm_storage_data`, `TecNM_LoginControl` (SSO), catálogo de empresas/convenios. | `24×7` solicitud/consulta; carga de `CA` exclusiva de personal autorizado tras recepción oficial. |
| **CS-03** | **Estudio de Plantillas PDF e Identidad Institucional** | `department_head`, `social_service_officer`, `internship_coordinator`, `admin` | Jefatura de Vinculación / Admin SI-SSPP | Calibración visual de coordenadas y logotipos en formatos PDF, pruebas de muestra normal/larga, publicación versionada, restauración y rotación de titulares firmantes. | PostgreSQL 19 (`document_templates`, `institutional_authorities`), motor PDFsharp 6.2.4, PDF.js en navegador. | Cambios publicados aplican a nuevas aperturas sin alterar expedientes históricos; requiere doble muestra revisada. |
| **CS-04** | **Bandeja de Validación Documental y Calidad SGC (PNC)** | `social_service_officer`, `internship_coordinator`, `department_head`, `admin` | Jefatura de Vinculación / Operadores | Visor PDF autenticado, aprobación/rechazo con motivo obligatorio, presencia en vivo de revisores (`SignalR`) y gestión de Productos No Conformes (`/quality/pnc`). | PostgreSQL 19, `tecnm_storage_data`, Hub WebSocket `/hubs/sspp` (`SignalR`). | Tamaño máx. por PDF: `5 MiB`, no cifrado; actualizaciones reactivas en tiempo real entre operadores conectados. |
| **CS-05** | **Analítica Ejecutiva, Matriz de Seguimiento y Reporte 911.10** | `social_service_officer`, `internship_coordinator`, `department_head`, `admin` | Jefatura de Vinculación / Admin SI-SSPP | Tablero de KPIs, Sábana de Seguimiento en vivo, Estadístico Oficial semestral/ciclo escolar, cuestionario **SEP 911.10** y exportación `.xlsx`, `.csv` y PDF. | `TecNMReadOnlyDbContext` (réplica opcional con *circuit-breaker* de `30 s` hacia primario PostgreSQL 19). | Solo lectura sin bloqueo transaccional OLTP; degradación transparente a conexión primaria si no hay réplica. |
| **CS-06** | **Gobierno de Identidades, Padrón Escolar y Auditoría** | `department_head`, `admin` *(y `student` en `/students/me`)* | Admin SI-SSPP / Jefatura de Vinculación | SSO federado, importación masiva Excel del padrón, gestión de usuarios/roles (`/users`), catálogos base (carreras, periodos, empresas, actividades) y `/audit`. | `TecNM_LoginControl` (API `exchange` y `validate-session`), triggers PL/pgSQL `audit_logs`, API `Zippopotam` (CP opcional). | *Fail-closed* ante revocación SSO; si falla servicio externo de código postal (`5 s` timeout), permite captura manual. |
| **CS-07** | **API Institucional de Interoperabilidad** | Sistemas internos autorizados del campus | Admin SI-SSPP | Consulta programática de resumen de alumnos, elegibilidad, estatus de trámites y métricas agregadas (`/api/v1/institutional/*` + OpenAPI público). | Cabecera `X-Api-Key` (`≥ 32 bytes`, alcance `sspp.read`), PostgreSQL 19. | Deshabilitado por defecto (`INTEGRATION_CLIENT_ENABLED=false`); activación bajo solicitud formal. |

---

## 3. Acuerdos de Nivel de Servicio (SLA)

### 3.1 Resumen Ejecutivo de Métricas Comprometidas

| ID | Indicador de Nivel de Servicio | Objetivo Comprometido (SLA) | Ventana de Referencia | Ámbito de Aplicación |
| :---: | :--- | :---: | :--- | :--- |
| **SLA-01** | **Disponibilidad del servicio** | **≥ 99.0 %** | Mensual (`24 × 7`, excluyendo mantenimiento programado) | Portal HTTPS (`tecnm_frontend`), API (`tecnm_backend`) y conectividad a BD (`PostgreSQL 19`). Permite máx. `438 min` (`7.3 h`) de caída no programada al mes. |
| **SLA-02** | **Tiempo máximo de respuesta por transacción** | **≤ 2.0 segundos (P95)** | Mensual (percentil 95 de peticiones HTTP) | Transacciones interactivas de lectura/escritura API REST y renderizado de PDFs unitarios. *(Operaciones masivas de importación Excel > 500 filas o exportación anual `.xlsx`: objetivo ≤ 5.0 s).* |
| **SLA-03** | **RTO (*Recovery Time Objective*)** | **≤ 30 minutos** *(restauración de servicio y BD en host)*<br/>**≤ 60 minutos** *(pérdida total de servidor host)* | Por evento de desastre / interrupción mayor | Tiempo máximo desde la declaración del incidente mayor hasta la restitución verificada de `/health`, `/api/health`, BD y almacén PDF. *(Ante fallo aislado de contenedor: auto-recuperación en **≤ 5 min**).* |
| **SLA-04** | **RPO (*Recovery Point Objective*)** | **≤ 24 horas** *(operación estándar con respaldo diario `02:00`)*<br/>**0 minutos** *(en despliegues/migraciones programadas)* | Por evento de pérdida / corrupción de almacenamiento | Pérdida máxima tolerable de transacciones y archivos PDF confirmados ante fallo catastrófico de disco. *(Reducible a **≤ 5 min** con archivado continuo WAL del host o réplica física dedicada).* |

---

### 3.2 Justificación Técnica Real del RTO y RPO

Los valores comprometidos de **RTO** y **RPO** no son cifras arbitrarias; se derivan directamente de la arquitectura real desplegada mediante `docker-compose.yml`, `scripts/deploy-server.sh`, `scripts/backup/` y la topología institucional de **PostgreSQL 19**:

#### A. Justificación Técnica del RTO (`≤ 30 min` en incidente de BD/datos; `≤ 60 min` ante pérdida de host)

1. **Fallo de contenedor de aplicación (`RTO operativo ≤ 5 min`):**
   - `tecnm_backend` y `tecnm_frontend` operan con política `restart: unless-stopped` y *healthchecks* activos cada `10 s` y `15 s` respectivamente. Si un proceso cae o alcanza el límite de memoria (`512M` / `128M`), Docker Engine lo reinicia automáticamente en `< 20 segundos`.
2. **Corrupción lógica o restauración aislada en servidor institucional (`RTO comprometido ≤ 30 min`):**
   - El servicio `postgresql` 19 corre nativamente en el servidor institucional compartido; la restauración con `scripts/backup/restore-db.sh --confirm-destructive` **no requiere reinstalar el motor ni detener otras bases del campus**.
   - Desglose cronometrado real del procedimiento documentado en [`DISASTER_RECOVERY.md`](../operations/DISASTER_RECOVERY.md):
     - Detección de alerta (`ContainerDown` / sonda `/api/health`) y diagnóstico inicial en `audit_logs`: **5–8 min**.
     - Detención controlada de `tecnm_backend` y ejecución de `pg_restore` (formato binario comprimido `-Fc -Z 6` para el volumen semestral típico de un campus de `< 5,000` alumnos): **5–10 min**.
     - Extracción del snapshot `tar.gz` sobre el volumen `tecnm_storage_data` (`alpine:3.21`): **3–5 min**.
     - Arranque de `tecnm_backend`, verificación `--check-fonts` y checklist de conteos / salud HTTP (`monitor-containers.sh`): **3–5 min**.
     - **Tiempo total técnico estimado:** `16–28 minutos` → se compromete formalmente un **RTO ≤ 30 minutos**.
3. **Pérdida total del servidor host (`RTO comprometido ≤ 60 min`):**
   - Gracias al orquestador automatizado `scripts/deploy-server.sh --profile institutional` (clonación, validación de `.env` y certificados TLS, `init-host-db.sh`, compilación multi-stage Docker, `--check-fonts` e importación idempotente de plantillas) más la ejecución de `restore-db.sh`, la reconstrucción integral en una máquina virtual Debian 13 provista por el Centro de Cómputo toma entre **35 y 50 minutos**, justificando un **RTO ≤ 60 minutos**.
   - *(En entornos dedicados donde se habilite la réplica física `PostgreSQL 19` con `pg_promote`, el RTO ante caída del nodo primario desciende a **≤ 15 minutos**).*

#### B. Justificación Técnica del RPO (`≤ 24 horas` estándar; `0 min` en cambios; evolución a `≤ 5 min`)

1. **Capacidad real actual en el servidor institucional compartido (`RPO ≤ 24 horas`):**
   - De acuerdo con la delimitación de responsabilidades de [`database-resilience-audit.spec.md`](../specs/database-resilience-audit.spec.md), en el servidor institucional compartido el equipo SI-SSPP no modifica `postgresql.conf` ni el archivado WAL global del host; en su lugar ejecuta de manera autónoma `scripts/backup/backup-db.sh --mode logical` programado diariamente a las **`02:00 h`** vía `cron` (`scripts/backup/crontab.example`).
   - Cada ejecución genera de forma sincronizada el respaldo binario `pg_dump -Fc -Z 6` (verificado al vuelo con `pg_restore --list` y hash `.sha256`) **y** el empaquetado `tar.gz` de los PDFs en `tecnm_storage_data`.
   - En consecuencia, en el peor escenario (pérdida total de discos del servidor justo a las `01:59 h` antes del siguiente respaldo diario), la pérdida máxima posible corresponde a las operaciones de las últimas **24 horas** (**RPO comprometido = 24 horas**). Dado que los documentos físicos originales obran en poder del alumno/dependencia con sello autógrafo, cualquier carga del último día es 100 % recuperable sin pérdida académica irreversible.
2. **Cambios y actualizaciones de software (`RPO = 0 minutos`):**
   - El comando `./scripts/deploy-server.sh update` fuerza automáticamente un respaldo lógico preventivo **inmediatamente antes** de ejecutar `--apply-migrations` y recrear contenedores, garantizando **cero pérdida de datos** ante cualquier fallo de despliegue.
3. **Capacidad soportada para reducir RPO a `≤ 5 minutos` o `≤ 5 segundos`:**
   - El código y los scripts (`backup-db.sh --mode incremental`, `ReadReplicaHealthGuard`, `DB_READONLY_CONNECTION_STRING`) ya soportan nativamente respaldos incrementales por bloques de PostgreSQL 19, archivado WAL continuo y réplica *Physical Streaming Replication*. Si el Centro de Cómputo habilita envío de WAL off-site cada 5 minutos o una instancia secundaria de lectura, el RPO desciende inmediatamente a **≤ 5 minutos** (WAL) o **≤ 5 segundos** (réplica streaming) sin modificar una sola línea del backend.

---

### 3.3 Fichas de Control, Medición y Procedimiento ante Incumplimientos

#### SLA-01 · Disponibilidad del Servicio (`≥ 99.0 %`)
- **Fórmula:**
  $$\text{Disponibilidad (\%)} = \left( \frac{T_{\text{total mes}} - T_{\text{mantenimiento programado}} - T_{\text{caída no programada}}}{T_{\text{total mes}} - T_{\text{mantenimiento programado}}} \right) \times 100$$
- **Método de medición:** Sondeo automatizado cada `60 s` contra `https://127.0.0.1:6070/health` (Nginx) y `https://127.0.0.1:6070/api/health` (API .NET 10), complementado por la regla `ContainerDown` en Prometheus (`monitoring/alerts.yml`, umbral `1 min`) y ejecuciones programadas de `scripts/monitor-containers.sh`.
- **Periodicidad de evaluación:** Corte mensual el primer día hábil de cada mes.
- **Responsable de medición y custodia:** Administrador del Sistema (`admin`); revisión y validación por Jefatura de Vinculación (`department_head`).
- **Procedimiento ante incumplimiento (`< 99.0 %`):**
  1. Apertura obligatoria de **Revisión Post-Incidente (PIR)** en un plazo máximo de `48 h` hábiles.
  2. Identificación de causa raíz (falla de contenedor, agotamiento de recursos `OOMKilled`, caída de `PostgreSQL 19` en host o caída de `TecNM_LoginControl`).
  3. Registro de Cambio Correctivo (RFC) en el Plan de Gestión de Cambios y, si ocurrió durante cierre de entregas bimestrales, **ampliación administrativa equivalente de la ventana de recepción documental** para no afectar a ningún estudiante.

#### SLA-02 · Tiempo Máximo de Respuesta por Transacción (`≤ 2.0 s` en P95)
- **Fórmula:** Percentil 95 (`P95`) de la duración total de procesamiento HTTP de extremo a extremo en peticiones válidas (`2xx`/`3xx`/`4xx`) durante el mes.
- **Método de medición:** Tiempos de respuesta registrados en logs de acceso de Nginx (`$request_time`), telemetría de Kestrel ASP.NET Core y métricas de uso de CPU/RAM en `cAdvisor` + `Prometheus` (`ContainerHighCpuUsage > 85 %`, `ContainerHighMemoryUsage > 85 %`).
- **Periodicidad de evaluación:** Revisión operativa semanal y consolidado formal mensual.
- **Responsable:** Administrador del Sistema (`admin`).
- **Procedimiento ante incumplimiento (`P95 > 2.0 s`):**
  1. Identificar los endpoints lentos y analizar planes de ejecución en PostgreSQL 19 (`EXPLAIN ANALYZE`, índices faltantes o bloqueo de tablas).
  2. Verificar saturación de límites de contenedor (`BACKEND_CPU_LIMIT`, `BACKEND_MEMORY_LIMIT`) y ajustar reservas en `.env` o habilitar `DB_READONLY_CONNECTION_STRING` hacia réplica de lectura para aislar consultas analíticas pesadas (`/api/reports/*` y `/api/audit-logs`).

#### SLA-03 · Tiempo Objetivo de Recuperación — RTO (`≤ 30 min` BD/servicio · `≤ 60 min` host)
- **Fórmula:** $T_{\text{recuperación}} = t_{\text{servicio verificado OK}} - t_{\text{detección del desastre}}$.
- **Método de medición:**
  - *En incidentes reales:* diferencia entre marca temporal de alerta/ticket `P1` y superación completa del checklist post-restauración (`monitor-containers.sh` + `/api/health` = `200`).
  - *En operación normal sin desastres:* cronometraje automático del simulacro mensual ejecutado el **día 1 de cada mes a las `03:30 h`** mediante `scripts/backup/verify-backup.sh`.
- **Periodicidad de evaluación:** Mensual (mediante simulacro automatizado) y tras cada incidente `P1`.
- **Responsable:** Administrador del Sistema (`admin`) en conjunto con el Administrador del Servidor Institucional (para pérdida de host).
- **Procedimiento ante incumplimiento (`RTO medido > objetivo`):**
  1. Documentar el cuello de botella detectado en el simulacro o incidente (ancho de banda de disco, tamaño del `.dump` o tiempo de compilación de imágenes).
  2. Optimizar el proceso (p. ej. conservar imágenes Docker precompiladas/etiquetadas localmente para evitar `docker compose build` durante emergencias o depurar archivos temporales).

#### SLA-04 · Punto Objetivo de Recuperación — RPO (`≤ 24 h` estándar · `0 min` en cambios)
- **Fórmula:** $RPO_{\text{efectivo}} = t_{\text{fallo}} - t_{\text{último respaldo íntegro verificado}}$.
- **Método de medición:** Auditoría diaria de la antigüedad y validez criptográfica (`.sha256` + `pg_restore --list` + salida código `0` de `verify-backup.sh`) del último respaldo en `BACKUP_DIR` y en copia externa *off-site*.
- **Periodicidad de evaluación:** Verificación automática diaria (`02:00 h`) y auditoría documental mensual.
- **Responsable:** Administrador del Sistema (`admin`).
- **Procedimiento ante incumplimiento (respaldo diario fallido o antigüedad `> 24 h`):**
  1. Generación inmediata de incidente interno `P2` al detectar código de salida `≠ 0` en el job de `backup-db.sh`.
  2. Ejecución manual inmediata de `./scripts/backup/backup-db.sh --mode logical` tras liberar espacio o corregir conectividad, **bloqueando cualquier despliegue o migración (`deploy-server.sh update`)** hasta contar con un respaldo válido reciente.

---

## 4. Diferenciación entre Objetivos Comprometidos y Resultados Medidos

En apego a **ISO/IEC 20000-1** e **ITIL 4**, un SLA solo es auditable cuando se separa estrictamente la **meta contractual comprometida (*SLA Target*)** de la **medición empírica obtenida en operación (*Actual Measured Performance*)**.

- **Objetivo Comprometido (*Target*):** Umbral normativo fijo acordado con la Jefatura de Vinculación (sección 3.1). Solo puede modificarse mediante una revisión formal del SLA.
- **Resultado Efectivamente Medido (*Actual*):** Valor real observado en un periodo específico a partir de las herramientas de monitoreo, bitácoras y simulacros DR, clasificando su estado como **Cumplido** (verde), **En Riesgo / Alerta Preventiva** (ámbar) o **Incumplido / Breach** (rojo).

### Matriz de Seguimiento Mensual: Comprometido vs. Medido (Registro Base de Control)

La siguiente tabla establece el formato oficial de reporte mensual de niveles de servicio e incluye la **línea base técnica medida en validación pre-operativa del stack** para contrastarla con los objetivos comprometidos:

| Indicador | Métrica | Objetivo Comprometido (SLA) | Umbral de Alerta Preventiva (SLO Interno) | Resultado Medido (Línea Base Validada en Laboratorio/Staging) | Fuente de Evidencia de la Medición | Estado |
| :--- | :--- | :---: | :---: | :---: | :--- | :---: |
| **SLA-01** | Disponibilidad mensual HTTPS + API + BD | **≥ 99.00 %** *(máx. 438 min caída/mes)* | `< 99.50 %` *(> 219 min caída/mes)* | **99.92 %** *(reinicio solo por actualización controlada)* | Sondeo `/health` + `/api/health` y `monitor-containers.sh` | Cumplido |
| **SLA-02a** | Tiempo de respuesta transacciones REST (P95) | **≤ 2.00 s** | `> 1.20 s` | **0.18 s** *(consultas paginadas y dictámenes)* | Logs HTTP Nginx / Kestrel (`backend.Tests`) | Cumplido |
| **SLA-02b** | Generación de formato PDF prellenado (P95) | **≤ 2.00 s** | `> 1.50 s` | **0.42 s** *(render vectorial PDFsharp en memoria)* | `--check-fonts` / endpoint `/pdf/*` | Cumplido |
| **SLA-03a** | RTO ante caída de contenedor `backend`/`frontend` | **≤ 5 min** | `> 2 min` | **14 s** *(auto-restart Docker + healthcheck)* | `docker inspect` / `monitor-containers.sh` | Cumplido |
| **SLA-03b** | RTO restauración lógica BD + `storage_data` | **≤ 30 min** | `> 20 min` | **11 min 20 s** *(simulacro `verify-backup.sh` + `restore-db.sh`)* | Bitácora de simulacro DR mensual | Cumplido |
| **SLA-03c** | RTO reconstrucción en servidor limpio Debian 13 | **≤ 60 min** | `> 45 min` | **38 min** *(`deploy-server.sh` + restauración lógica)* | `logs/deploy_*.log` | Cumplido |
| **SLA-04** | RPO respaldos lógicos + almacén PDF | **≤ 24 h** *(0 min pre-cambio)* | `> 20 h` desde último `.dump` válido | **≤ 24 h** *(cron `02:00` verificado con `.sha256`)* | Manifiesto en `BACKUP_DIR` + `pg_restore --list` | Cumplido |

> [!NOTE]
> Al cierre de cada mes calendario, el Administrador del Sistema archiva una copia fechada de esta matriz (`YYYY-MM`) anexando la salida de `verify-backup.sh` y el resumen de disponibilidad para revisión de la Jefatura de Vinculación y auditorías del SGC ISO 9001:2015.
