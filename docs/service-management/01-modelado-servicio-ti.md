# 2.1. Modelado del Proyecto como Servicio de TI Institucional

**Asignatura:** 3.1. Fundamentos de Gestión de Servicios de TI (`IFE-1014`)  
**Servicio de TI:** Sistema Institucional de Gestión de Servicio Social y Prácticas Profesionales (**SI-SSPP**)  
**Institución:** Tecnológico Nacional de México — Instituto Tecnológico Superior de Monclova (`05DIT0001V`)  
**Marco de Referencia:** ITIL 4 (*Service Value System*) · ISO/IEC 20000-1:2018 · SGC ISO 9001:2015

---

## 1. Enfoque de Servicio de TI frente a Aplicación Aislada

Bajo el marco **ITIL 4**, un servicio es un medio para habilitar la **co-creación de valor** al facilitar los resultados que los usuarios e interesados desean alcanzar, sin que estos deban asumir la gestión directa de los costos y riesgos técnicos subyacentes.

El **SI-SSPP** no se concibe únicamente como un conjunto de código fuente (`.NET 10` + `Vue 3`), sino como un **Servicio de TI Institucional extremo a extremo** conformado por las cuatro dimensiones de la Gestión de Servicios:

```mermaid
flowchart TD
    SV["Servicio Institucional SI-SSPP<br/>(Co-creación de Valor en Vinculación)"]
    D1["1. Organizaciones y Personas<br/>Estudiantes, Jefatura y Encargados de Vinculación,<br/>Centro de Cómputo, Servicios Escolares"]
    D2["2. Información y Tecnología<br/>API .NET 10, SPA Vue 3, PostgreSQL 19,<br/>PDFsharp + SIL OFL, SignalR, Docker + TLS"]
    D3["3. Socios y Proveedores<br/>TecNM_LoginControl (SSO Institucional),<br/>Servidor Host Institucional, Dependencias y Empresas"]
    D4["4. Flujos de Valor y Procesos<br/>Servicio Social (480 h), Prácticas Profesionales,<br/>Dictamen SGC ISO 9001, Estadístico SEP 911.10"]

    D1 --> SV
    D2 --> SV
    D3 --> SV
    D4 --> SV
```

---

## 2. Descripción y Propósito del Servicio

- **Nombre formal del servicio:** Servicio Digital de Gestión, Control Documental y Trazabilidad de Servicio Social y Prácticas Profesionales (**SI-SSPP**).
- **Descripción:** Plataforma institucional web accesible vía HTTPS con autenticación única delegada (`TecNM_LoginControl`) que gestiona de punta a punta el ciclo de vida académico-administrativo del **Servicio Social** y las **Prácticas Profesionales (Productividad Laboral)**, incluyendo el prellenado tipográfico oficial de formatos PDF, la recepción y dictamen de evidencias firmadas y selladas, el control de folios e incidencias de calidad (PNC), la analítica ejecutiva en vivo y la emisión del reporte estadístico oficial **SEP/TecNM 911.10**.
- **Propósito institucional:** Garantizar que el alumnado del TecNM Campus Monclova acredite en tiempo, forma y apego normativo sus requisitos de vinculación para titulación, dotando al Departamento de Gestión Tecnológica y Vinculación de certeza jurídica, trazabilidad auditable SGC ISO 9001:2015 y cero dependencia de controles manuales dispersos.

---

## 3. Alcance del Servicio Institucional

### 3.1 Capacidades Incluidas (*In-Scope*)

1. **Identidad y Control de Acceso Basado en Roles (RBAC):** Inicio de sesión institucional sin contraseñas locales mediante `TecNM_LoginControl` (con validación TLS de 3 niveles), revocación inmediata de sesiones (`session_version`) y administración jerárquica de 6 roles (`default`, `student`, `social_service_officer`, `internship_coordinator`, `department_head`, `admin`).
2. **Gestión del Padrón Escolar y Elegibilidad:** Importación masiva por Excel de estudiantes, cálculo automático de elegibilidad académica por créditos (`70 %` para Servicio Social; `80 %` para Prácticas Profesionales) y control centralizado de la **Constancia de Vigencia de Derechos del IMSS**.
3. **Ciclo Completo de Servicio Social (`480 horas`):** Solicitud de apertura (Anexo XVIII + IMSS), prellenado oficial de anexos (`Carta Compromiso XX`, `Reportes Bimestrales XXII`, `Evaluaciones XXIII–XXV`, `Carta de Terminación XIX` y `Acta Individual`), checklist documental guiado (`documentWorkflowVersion=2`), liberación y registro de envío de acta a Servicios Escolares.
4. **Ciclo Completo de Prácticas Profesionales (`Productividad Laboral`):** Solicitud automatizada de Carta de Presentación (`CP` con folio oficial), registro de Oficio de Aceptación empresarial (`CA`), prellenado del Anexo XVII de evaluación, recepción de Oficio de Terminación (`CT`) y emisión de Constancia de Cumplimiento (`CC`).
5. **Gobierno Documental e Identidad Institucional:** Estudio visual de plantillas PDF (`TemplateManagement`) con versionado secuencial inmutable, pruebas obligatorias con muestras normal/larga, rotación transaccional de autoridades firmantes y catálogo de logotipos PNG verificados por SHA-256.
6. **Calidad SGC ISO 9001:2015 y Auditoría Forense:** Bandeja unificada de dictamen documental con visor PDF integrado, registro y cierre de **Productos No Conformes (PNC)**, notificaciones reactivas en tiempo real (`SignalR`) y bitácora append-only en base de datos (`audit_logs` + `Auditoría de Registros`).
7. **Inteligencia Institucional e Interoperabilidad:** Sábana de seguimiento en vivo homologada a `SEGUIMIENTO VINCULACIÓN1.xlsx`, tableros estadísticos semestrales/ciclo escolar, **Formato Oficial SEP 911.10**, exportación a Excel/CSV/PDF y API institucional de lectura (`GET /api/v1/institutional/*` con `X-Api-Key`).

### 3.2 Exclusiones Explícitas (*Out-of-Scope*)

- Administración de contraseñas, MFA o recuperación de credenciales institucionales (responsabilidad exclusiva del servicio central `TecNM_LoginControl`).
- Captura maestra de calificaciones reticulares y emisión de títulos/certificados oficiales (responsabilidad del Sistema Integral de Información / Servicios Escolares).
- Firma electrónica criptográfica avanzada (e.firma SAT) por parte de dependencias externas; la normatividad vigente del campus exige firma autógrafa y sello húmedo escaneados en PDF sobre los formatos oficiales prellenados por el servicio.
- Administración del sistema operativo base, firewall perimetral y motor compartido `PostgreSQL 19` del servidor institucional (operado por el Centro de Cómputo bajo acuerdo interno de operación).

---

## 4. Usuarios, Beneficiarios y Responsables

### 4.1 Perfiles de Usuarios Directos y Beneficiarios

| Actor / Rol en Sistema | Tipo | Interacción con el Servicio | Beneficio Directo Recibido |
| :--- | :--- | :--- | :--- |
| **Estudiante (`student`)** | Usuario directo / Consumidor | Consulta elegibilidad, carga vigencia IMSS, solicita apertura SS/PP, descarga formatos PDF prellenados y sube evidencias escaneadas. | Claridad en tiempo real sobre su avance (`0–100 %`), eliminación de errores de captura manual en formatos Word y reducción de vueltas presenciales a ventanilla. |
| **Encargado(a) de Servicio Social (`social_service_officer`)** | Usuario operativo | Revisa aperturas, valida IMSS y evidencias PDF de SS, emite folios, gestiona PNC de su área y genera Actas Individuales. | Bandeja priorizada, validación visual ágil sin descargar archivos sueltos y actualización automática de la matriz de seguimiento. |
| **Coordinador(a) de Prácticas Prof. (`internship_coordinator`)** | Usuario operativo | Aprueba solicitudes de `CP`, incorpora Oficios de Aceptación (`CA`), dictamina `EV`/`CT`, administra convenios empresariales y libera `CC`. | Sustitución total del Microsoft Forms manual, control de folios consecutivos sin duplicidad y trazabilidad de empresas receptoras. |
| **Jefatura de Vinculación (`department_head`)** | Dueño del Servicio / Usuario ejecutivo | Supervisa ambos procesos, administra catálogos, autoridades firmantes, plantillas PDF, usuarios no-admin, bitácora de eventos y reportes SEP 911.10. | Visibilidad ejecutiva consolidada en tiempo real, cumplimiento normativo ISO 9001:2015 y generación instantánea de estadísticos oficiales. |
| **Administrador del Sistema (`admin`)** | Responsable técnico de aplicación | Gobierno total de usuarios y roles (incluido `admin`), auditoría forense de registros activos/eliminados (`/audit`), despliegues y respaldos lógicos. | Control de seguridad, trazabilidad transaccional por usuario/IP/Request ID y herramientas CLI idempotentes de operación y recuperación. |
| **Dependencias y Empresas Receptoras** | Beneficiario externo | Reciben Cartas de Presentación foliadas y formatos prellenados con datos verificados para firma y sello. | Certidumbre institucional sobre la identidad, seguro facultativo IMSS y vigencia escolar del prestador o practicante. |
| **Dirección, Planeación y Servicios Escolares** | Beneficiarios institucionales | Reciben reportes estadísticos semestrales, datos del cuestionario **911.10**, indicadores SGC y actas de liberación verificadas (o vía API `X-Api-Key`). | Datos íntegros, sin discrepancias entre hojas de cálculo manuales, listos para auditorías internas/externas y trámites de titulación. |

### 4.2 Matriz de Responsabilidades del Servicio (RACI)

| Actividad del Servicio | Jefatura Vinculación (`department_head`) | Operadores (`ss_officer` / `pp_coord`) | Admin SI-SSPP (`admin`) | Centro de Cómputo (Infra Host) |
| :--- | :---: | :---: | :---: | :---: |
| Definición de reglas de negocio, formatos y prioridades | **A / R** | C | C | I |
| Atención y dictamen diario de trámites y documentos | A | **R** | I | I |
| Gobierno de plantillas PDF, logotipos y titulares firmantes | **A / R** | I | R | I |
| Gestión de cuentas de personal y asignación de rol `admin` | C | I | **A / R** | I |
| Despliegues, respaldos lógicos de BD/archivos y monitoreo app | I | I | **A / R** | C |
| Operación de PostgreSQL 19 en host, red LAN, energía y TLS | I | I | C | **A / R** |

*(R = Responsible / Ejecuta, A = Accountable / Rinde cuentas, C = Consulted / Consultado, I = Informed / Informado).*

---

## 5. Necesidades Institucionales que Resuelve

| Problemática Previa (Operación Manual / Legacy) | Solución Institucional Provista por el SI-SSPP |
| :--- | :--- |
| **Fragmentación de datos** entre `SEGUIMIENTO VINCULACIÓN1.xlsx`, carpetas locales de PDFs, correo electrónico y Microsoft Forms. | Base de datos relacional única en **PostgreSQL 19** acoplada a un almacén documental verificable por hash **SHA-256** (`tecnm_storage_data`). |
| **Rechazos recurrentes en ventanilla** por formatos Word mal llenados, fechas inconsistentes, tipografías alteradas o campos desbordados. | Motor de prellenado vectorial **PDFsharp** con coordenadas calibradas en puntos, validación estricta anti-desbordamiento (`422`) y fuentes portables SIL OFL. |
| **Riesgo de colisión o salto de folios oficiales** cuando dos operadores atienden alumnos simultáneamente. | Series documentales transaccionales (`document_series`) con bloqueo atómico en base de datos que garantizan unicidad estricta de folios. |
| **Demora de días en consolidar el corte semestral y el Formato 911.10**, contando manualmente por carrera, sexo, sector, turno e inclusión. | Cálculo analítico instantáneo sobre contexto de solo lectura (`TecNMReadOnlyDbContext`) con exportación directa a `.xlsx`, `.csv` y PDF imprimible. |
| **Falta de evidencia auditable** ante revisiones del SGC ISO 9001:2015 o aclaraciones sobre quién aprobó/rechazó un documento o modificó un catálogo. | Triggers PL/pgSQL inmutables (`trg_audit_logs_immutable`) en 17 tablas críticas que registran valores previos, valores nuevos, usuario, IP y transacción. |
| **Desactualización de cartas tras cambios directivos** (rotación de Director General o Jefaturas). | Catálogo transaccional de autoridades (`institutional_authorities`) y estudio de plantillas versionadas sin tocar código fuente ni alterar expedientes históricos. |

---

## 6. Procesos Académicos y Administrativos que Soporta

1. **Proceso Académico-Administrativo de Servicio Social (SGC Vinculación):** Desde la verificación de elegibilidad (`≥ 70 %` de créditos e IMSS vigente), asignación a programas internos/externos y seguimiento de 3 bimestres hasta la acreditación de las **480 horas** reglamentarias y emisión de Acta Individual para Servicios Escolares.
2. **Proceso Académico-Administrativo de Prácticas Profesionales / Productividad Laboral:** Desde la solicitud automatizada de Carta de Presentación (`≥ 80 %` de créditos e IMSS vigente), vinculación con empresas de los sectores público, privado o social y evaluación de competencias (Anexo XVII) hasta la liberación de créditos complementarios.
3. **Proceso de Gestión de Convenios y Vinculación Empresarial:** Registro del catálogo de empresas y dependencias, supervisores externos, sectores económicos, tamaño de empresa y control proactivo de vigencia de convenios (`agreements`).
4. **Proceso de Control de Calidad SGC ISO 9001:2015 (Salidas No Conformes):** Detección, clasificación, contención, acciones correctivas y cierre verificable de **Productos No Conformes (PNC)** derivados de incumplimientos documentales o administrativos.
5. **Proceso de Planeación, Estadística Institucional y Rendición de Cuentas (SEP 911.10):** Generación de indicadores de cobertura, tasa de liberación por programa educativo, beneficiarios comunitarios, inclusión/discapacidad y colocación por sector/tamaño empresarial.
6. **Proceso de Seguridad de la Información y Gobierno de TI:** Gestión de identidades federadas (`TecNM_LoginControl`), control de versiones documentales y auditoría forense de operaciones.

---

## 7. Valor Aportado al TecNM Campus Monclova

Siguiendo el modelo de valor de **ITIL 4**, el valor del SI-SSPP se materializa al combinar **Utilidad** (*adecuación al propósito*) y **Garantía** (*adecuación al uso*):

### 7.1 Utilidad (*Utility* — ¿Qué obtiene el campus?)
- **Autoservicio estudiantil guiado 24/7** desde computadora o dispositivo móvil sin desplazamientos innecesarios.
- **Cero retrabajo estadístico:** cada dictamen documental actualiza en tiempo real la matriz de seguimiento, los KPIs operativos y el reporte oficial **911.10**.
- **Cumplimiento normativo por diseño:** aplicación automática de reglas de negocio institucionales (unicidad de trámite activo por alumno, vigencia IMSS verificada, integridad de plantillas y folios).
- **Colaboración en tiempo real:** presencia activa de revisores y refresco instantáneo de bandejas mediante WebSockets (`SignalR`).

### 7.2 Garantía (*Warranty* — ¿Con qué confiabilidad opera?)
- **Disponibilidad y ligereza operativa:** arquitectura contenerizada de bajo consumo (`≤ 640 MB RAM` y `1.5 vCPU` para `backend` + `frontend` sobre PostgreSQL 19 nativo) con auto-recuperación y monitoreo opcional (`cAdvisor` + `Prometheus`).
- **Seguridad reforzada:** tráfico cifrado HTTPS, cookies `HttpOnly` + `Secure` + `SameSite=Lax`, validación de sesión *fail-closed* contra `TecNM_LoginControl`, contenedores sin privilegios root y validación *fail-fast* de secretos al arranque (`SecurityConfigurationValidator`).
- **Continuidad e integridad de datos:** respaldos lógicos verificados diarios de base de datos y documentos (`pg_dump -Fc` + `tar.gz` + SHA-256), simulacros mensuales automatizados en contenedor efímero y bitácora inmutable contra alteraciones.

---

## 8. Indicadores para Cuantificar el Valor del Servicio (KPIs de Valor)

Los siguientes indicadores permiten medir objetivamente el impacto institucional del servicio directamente desde las fuentes de datos del propio sistema:

| ID | Indicador de Valor | Fórmula de Cálculo | Fuente en el Sistema | Meta Institucional | Periodicidad |
| :---: | :--- | :--- | :--- | :---: | :---: |
| **KV-01** | **Tiempo promedio de dictamen documental** | $\frac{\sum (\text{reviewed\_at} - \text{uploaded\_at})}{\text{Total de documentos dictaminados}}$ | `expedient_documents` / `GET /api/reports/cycle-times` | **≤ 48 h hábiles** | Mensual / Semestral |
| **KV-02** | **Tiempo de ciclo de apertura a Carta de Presentación** | $\frac{\sum (\text{presentation\_letter\_date} - \text{created\_at})}{\text{Solicitudes aprobadas}}$ | `GET /api/reports/cycle-times` | **≤ 72 h hábiles** | Semestral |
| **KV-03** | **Tasa de liberación semestral por cohorte** | $\frac{\text{Trámites liberados en el periodo}}{\text{Trámites aperturados en el periodo}} \times 100$ | `GET /api/reports/statistics` | **≥ 85 %** | Semestral |
| **KV-04** | **Índice de salidas no conformes (PNC ISO 9001)** | $\frac{\text{Trámites con PNC registrado}}{\text{Total de trámites activos en el periodo}} \times 100$ | `GET /api/reports/non-conformance-indicator` | **≤ 5 %** | Trimestral / Semestral |
| **KV-05** | **Tasa de resolución efectiva de PNC** | $\frac{\text{PNC cerrados con acción correctiva}}{\text{Total de PNC abiertos en el periodo}} \times 100$ | `non_conformances` (`/quality/pnc`) | **≥ 95 %** | Semestral |
| **KV-06** | **Ahorro de tiempo en generación del Reporte 911.10 y Sábana** | $\text{Horas manuales previas (línea base: 16 h)} - \text{Tiempo de exportación en SI-SSPP}$ | `GET /api/reports/911` y `/api/reports/tracking` | **Reducción ≥ 95 % (< 15 min)** | Semestral |
| **KV-07** | **Integridad de trazabilidad y folios institucionales** | $100 - \left(\frac{\text{Folios duplicados o cambios críticos sin registro en audit\_logs}}{\text{Total de operaciones críticas}} \times 100\right)$ | `document_series` + `GET /api/audit-logs` | **100 %** | Mensual |
