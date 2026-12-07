# 2.4. Procedimiento de Gestión de Incidentes y Solicitudes de Servicio

**Asignatura:** 3.1. Fundamentos de Gestión de Servicios de TI (`IFE-1014`)  
**Prácticas de Referencia:** ITIL 4 (*Incident Management* & *Service Request Management*) · ISO/IEC 20000-1:2018

---

## 1. Diferenciación Formal: Incidente Operativo vs. Solicitud de Servicio

Para evitar saturar la atención técnica o mezclar métricas de disponibilidad con tareas administrativas habituales, toda interacción entrante se clasifica obligatoriamente en una de dos vías:

| Criterio | Incidente Operativo (`INC`) | Solicitud de Servicio (`REQ`) |
| :--- | :--- | :--- |
| **Definición ITIL 4** | Interrupción **no planificada** de un servicio o reducción en la calidad comprometida de operación (incluso si aún no impacta al usuario final, p. ej. fallo de respaldo nocturno). | Petición formal de un usuario para obtener acceso, información, ajuste catalográfico o cambio estándar **preaprobado y de bajo riesgo** que forma parte normal de la entrega del servicio. |
| **Naturaleza** | Reactiva / Correctiva (algo dejó de funcionar o funciona fuera de especificación). | Planificada / Estandarizada (el sistema funciona correctamente; el usuario requiere una acción operativa). |
| **Ejemplos reales en el SI-SSPP** | • Error `502`/`503` al abrir el portal HTTPS o caída de `tecnm_backend`.<br/>• Fallo en canje SSO con `TecNM_LoginControl` o certificado TLS vencido.<br/>• Error `409 documents.font_unavailable` o `template_unavailable` al generar un PDF.<br/>• Lentitud `> 2 s` o fallo del job nocturno `backup-db.sh`. | • Asignación de rol a nuevo personal en `/users` o `./scripts/db/grant-role.sh`.<br/>• Importación semestral Excel del padrón estudiantil.<br/>• Rotación de titular firmante o alta de logotipo PNG en `/catalogs/institutional-identity`.<br/>• Publicación de nueva versión calibrada de plantilla PDF.<br/>• Orientación sobre requisitos o motivo de rechazo documental. |
| **Flujo de atención** | Diagnóstico técnico, contención (*workaround*), restauración urgente y análisis de causa raíz. | Flujo predefinido de validación de autorización y ejecución mediante interfaz administrativa o script CLI. |

---

## 2. Flujo Integral de Atención (Ciclo de Vida)

```mermaid
flowchart TD
    IN(["Recepción del reporte o alerta automática"]) --> REG["1. Registro e Identificación<br/>(Folio INC o REQ + evidencias / Request ID)"]
    REG --> TIPO{"2. ¿Es interrupción<br/>o falla técnica?"}

    TIPO -- "No: Solicitud Estándar" --> SR_VAL["Validar autorización del solicitante<br/>y clasificar catálogo SR-01..SR-06"]
    SR_VAL --> SR_EXE["Ejecutar procedimiento estándar<br/>(N1 Vinculación o N2 Admin SI-SSPP)"]
    SR_EXE --> CIERRE

    TIPO -- "Sí: Incidente Operativo" --> PRIO["Clasificar Categoría y calcular Prioridad<br/>Matriz Impacto × Urgencia (P1–P4)"]
    PRIO --> ASIG["3. Asignación inicial según dominio<br/>(N1 Funcional · N2 App/Docker · N3 Host/SSO)"]
    ASIG --> DIAG["4. Diagnóstico y Contención<br/>(monitor-containers, logs, /audit)"]
    DIAG --> RES_OK{"¿Resuelto en<br/>tiempo umbral?"}
    RES_OK -- "No" --> ESC["5. Escalamiento Funcional o Jerárquico<br/>(N2 Admin → N3 Centro de Cómputo / Jefatura)"]
    ESC --> DIAG
    RES_OK -- "Sí" --> VER["6. Resolución y Verificación<br/>(/api/health + confirmación del usuario)"]
    VER --> PIR{"¿Fue P1 o P2?"}
    PIR -- "Sí" --> DOC_PIR["Documentar Revisión Post-Incidente (PIR)<br/>y generar RFC correctivo si aplica"] --> CIERRE
    PIR -- "No" --> CIERRE(["7. Cierre formal y actualización de métricas SLA"])
```

---

## 3. Etapas Detalladas del Procedimiento

### 3.1 Registro e Identificación

Todo reporte de usuario o alerta automática de monitoreo (`Prometheus` / `monitor-containers.sh` / `backup-db.sh`) debe registrarse antes de intervenir el sistema, asignándole un identificador único secuencial:
- **Incidentes:** `INC-YYYYMMDD-NNN` *(ej. `INC-20261205-001`)*.
- **Solicitudes de Servicio:** `REQ-YYYYMMDD-NNN` *(ej. `REQ-20261205-004`)*.

**Datos mínimos obligatorios del registro:**
1. Folio, tipo (`INC` / `REQ`), fecha/hora exacta (`America/Mexico_City`) y canal de entrada (ventanilla/correo institucional/alerta automática).
2. Solicitante o actor afectado (correo institucional, matrícula si es `student`, rol).
3. Servicio afectado del catálogo (`CS-01` a `CS-07`) y ruta o pantalla involucrada.
4. Evidencia técnica cuando aplique: código de estado HTTP, mensaje `ProblemDetails`, **`Request ID` de correlación** y, si involucra datos, `id` del evento en `audit_logs`.

---

### 3.2 Clasificación y Matriz de Priorización (`Impacto × Urgencia`)

#### Categorías Técnicas y Funcionales de Incidentes
- **`CAT-DISP`:** Indisponibilidad total o parcial de contenedores (`tecnm_frontend`, `tecnm_backend`) o red HTTPS.
- **`CAT-AUTH`:** Autenticación SSO (`TecNM_LoginControl`), certificados TLS o permisos RBAC.
- **`CAT-DOC`:** Prellenado PDF, fuentes tipográficas, plantillas, carga/visor de evidencias o `storage_data`.
- **`CAT-DATA`:** Base de datos `PostgreSQL 19`, integridad de folios, migraciones o respaldos.
- **`CAT-PERF`:** Degradación de tiempos de respuesta (`> 2 s`), memoria/CPU `> 85 %` o desconexiones `SignalR`.

#### Definición de Impacto y Urgencia
- **Impacto** *(alcance del daño institucional)*:
  - **Alto:** Afecta a toda la comunidad estudiantil/personal, detiene la recepción o liberación global, o compromete seguridad/integridad de datos.
  - **Medio:** Afecta a un grupo específico (una carrera, un rol operativo o un módulo puntual como exportación Excel o estudio de plantillas) existiendo alternativa temporal.
  - **Bajo:** Afecta a un único usuario o trámite individual, o es un defecto cosmético sin bloqueo operativo.
- **Urgencia** *(sensibilidad temporal según calendario académico)*:
  - **Alta:** Periodo crítico (semana de aperturas, cierre de reportes bimestrales, corte oficial SEP 911.10 o entrega de actas a Servicios Escolares) o servicio caído sin *workaround*.
  - **Media:** Operación ordinaria semestral con *workaround* temporal disponible.
  - **Baja:** Consulta diferible o módulo sin vencimiento académico próximo.

#### Matriz de Prioridad para Incidentes Operativos

| Impacto \ Urgencia | Urgencia Alta | Urgencia Media | Urgencia Baja |
| :--- | :---: | :---: | :---: |
| **Impacto Alto** | **P1 — Crítica** | **P2 — Alta** | **P3 — Media** |
| **Impacto Medio** | **P2 — Alta** | **P3 — Media** | **P4 — Baja** |
| **Impacto Bajo** | **P3 — Media** | **P4 — Baja** | **P4 — Baja** |

---

### 3.3 Asignación de Responsables (Niveles de Soporte)

| Nivel | Grupo Responsable | Rol en Sistema | Alcance de Atención |
| :---: | :--- | :--- | :--- |
| **Nivel 1 (N1)** | **Mesa Operativa de Vinculación** | `social_service_officer`, `internship_coordinator`, `department_head` | Solicitudes funcionales de alumnos, aclaración de dictámenes/rechazos IMSS, captura de empresas/convenios, rotación de autoridades y gestión de PNC. |
| **Nivel 2 (N2)** | **Administración Técnica SI-SSPP** | `admin` | Gestión de usuarios/roles (`/users`, `grant-role.sh`), diagnóstico de contenedores Docker, logs de backend/Nginx, `--check-fonts`, respaldos/restauraciones lógicas y auditoría forense (`/audit`). |
| **Nivel 3 (N3)** | **Infraestructura Institucional / Proveedores Internos** | Centro de Cómputo / Admin `TecNM_LoginControl` | Servicio nativo `postgresql` 19 del host, sistema operativo Debian/Linux, red LAN, certificados TLS institucionales y disponibilidad del portal SSO central `TecNM_LoginControl`. |

---

### 3.4 Diagnóstico y Atención Técnica (Runbook Rápido N2)

Ante cualquier incidente escalado a **Nivel 2**, el Administrador del Sistema ejecuta una secuencia diagnóstica no destructiva:

1. **Verificar salud integral de contenedores, recursos y endpoints HTTPS:**
   ```bash
   ./scripts/deploy-server.sh status --profile institutional
   ./scripts/monitor-containers.sh
   ```
   *(Identifica de inmediato contenedores caídos, estado `unhealthy`, reinicios o bandera `OOMKilled=true`).*
2. **Inspeccionar logs estructurados recientes (sin exponer secretos):**
   ```bash
   docker compose logs --tail 150 backend frontend
   ```
3. **Diagnosticar incidentes específicos frecuentes:**
   - **Fallo de generación PDF (`409` / `422`):** ejecutar `docker compose run --rm --no-deps backend --check-fonts` para validar fuentes embebidas y revisar en `/catalogs/document-templates` que exista versión activa publicada.
   - **Fallo de inicio de sesión SSO (`/login?error=...`):** verificar vigencia del certificado o huella SHA-256 (`LOGIN_CONTROL_PINNED_CERT_SHA256`) y conectividad HTTPS hacia `LOGIN_CONTROL_EXCHANGE_URL`.
   - **Discrepancia en un registro o trámite:** consultar en `/audit` (**Bitácora de Eventos** y **Auditoría de Registros**) filtrando por `recordPk`, usuario o `Request ID` para reconstruir exactamente qué cambió y cuándo.
4. **Aplicar contención (*Workaround*) o corrección:** priorizar siempre restablecer la continuidad del servicio (p. ej. restaurar versión previa de plantilla en 1 clic, reiniciar contenedor degradado o ejecutar `restore-db.sh` si hubo corrupción lógica confirmada).

---

### 3.5 Reglas de Escalamiento Funcional y Jerárquico

- **Escalamiento Funcional (por especialidad técnica):**
  - De **N1 → N2** de forma **inmediata (`≤ 15 min`)** cuando el reporte involucre errores HTTP `5xx`, fallos de SSO, bloqueo de cuentas administrativas o errores de renderizado PDF de sistema.
  - De **N2 → N3** en **`≤ 15 min`** (para `P1`/`P2`) cuando `deploy-server.sh status` confirme que los contenedores están sanos pero falla la conexión al motor `PostgreSQL 19` del host (`host.docker.internal:5432`), el disco físico del servidor o el servicio externo `TecNM_LoginControl`.
- **Escalamiento Jerárquico (por riesgo de incumplimiento SLA):**
  - Si un incidente **`P1`** supera el **50 % de su tiempo objetivo de resolución (`> 30 min`)** sin contención efectiva, se notifica obligatoriamente a la **Jefatura de Vinculación** y a la **Jefatura del Centro de Cómputo** para habilitar medidas administrativas de contingencia (extensión de plazos estudiantiles o ventana de emergencia).

---

### 3.6 Resolución, Cierre y Revisión Post-Incidente (PIR)

1. **Condición para marcar `Resuelto`:** El servicio responde `200 OK` en `/health` y `/api/health`, la operación reportada fue probada exitosamente y se notificó al usuario solicitante.
2. **Condición para `Cerrado`:** Confirmación del usuario solicitante (o transcurso de `48 h` hábiles sin réplica tras la notificación de solución) y registro de la categoría final, causa raíz y tiempo total empleado.
3. **Revisión Post-Incidente (PIR):** Obligatoria para todo incidente **`P1`** o **`P2`** dentro de las `48 h` posteriores al cierre, documentando línea de tiempo, causa raíz (*5 Porqués*) y acción preventiva vinculada al Plan de Gestión de Cambios.

---

## 4. Tiempos Objetivo de Atención y Seguimiento

### 4.1 Niveles Objetivo para Incidentes Operativos (`P1–P4`)

| Prioridad | Tiempo Máx. de Respuesta Inicial (MTTA) | Frecuencia de Seguimiento / Actualización | Tiempo Máx. de Resolución / Contención (MTTR) | Ventana de Atención |
| :---: | :---: | :---: | :---: | :--- |
| **P1 — Crítica** | **≤ 15 minutos** | Cada **30 min** hasta restituir servicio | **≤ 1 hora** *(RTO BD ≤ 30 min; Host ≤ 60 min)* | `24 × 7` (atención inmediata) |
| **P2 — Alta** | **≤ 30 minutos** | Cada **2 horas hábiles** | **≤ 4 horas hábiles** | Lunes a Viernes `08:00–20:00` |
| **P3 — Media** | **≤ 2 horas hábiles** | Cada **24 horas hábiles** | **≤ 16 horas hábiles** *(2 días hábiles)* | Lunes a Viernes `08:00–20:00` |
| **P4 — Baja** | **≤ 8 horas hábiles** | Al cambiar de estado | **≤ 40 horas hábiles** *(5 días hábiles)* | Lunes a Viernes `08:00–20:00` |

### 4.2 Catálogo y Tiempos Objetivo para Solicitudes de Servicio (`REQ`)

| Código | Solicitud de Servicio Estándar | Autorización Requerida | Responsable | Tiempo Objetivo de Cumplimiento |
| :---: | :--- | :--- | :---: | :---: |
| **SR-01** | Alta de usuario de personal o cambio de rol operativo (`/users` / `grant-role.sh`) | Oficio / instrucción de Jefatura de Vinculación *(o Dirección para rol `admin`)* | N2 (`admin`) | **≤ 4 horas hábiles** |
| **SR-02** | Revocación urgente de acceso por baja o cambio de adscripción (`PATCH /api/users/{id}/status`) | Jefatura de Vinculación | N1 (`department_head`) / N2 (`admin`) | **≤ 30 minutos** |
| **SR-03** | Importación masiva de padrón estudiantil semestral (Excel) y alta de periodo académico | Jefatura de Vinculación | N1 (`department_head`) / N2 (`admin`) | **≤ 24 horas hábiles** |
| **SR-04** | Rotación de titular firmante o actualización de logotipo institucional PNG | Jefatura de Vinculación | N1 (`department_head`) | **≤ 4 horas hábiles** |
| **SR-05** | Ajuste visual o sustitución de plantilla PDF oficial (con validación de muestras normal/larga) | Jefatura de Vinculación | N1 (`department_head` / encargado de proceso) | **≤ 16 horas hábiles** |
| **SR-06** | Habilitación de cliente consumidor en API Institucional (`X-Api-Key`) | Jefatura de Vinculación + Centro de Cómputo | N2 (`admin`) | **≤ 24 horas hábiles** |

### 4.3 Indicadores de Desempeño de la Práctica

- **Cumplimiento de MTTA y MTTR por prioridad:** meta `≥ 90 %` de tickets dentro de tiempo objetivo.
- **Tasa de Resolución en Primer Nivel (FCR):** porcentaje de solicitudes y dudas resueltas en **N1** sin escalar a **N2** (meta `≥ 75 %`).
- **Tasa de Incidentes Reabiertos:** porcentaje de tickets reabiertos en los `5 días` siguientes a su cierre (meta `≤ 5 %`).
