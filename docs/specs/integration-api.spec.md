# API de Integración Institucional (v1)

Contrato canónico de la API RESTful expuesta por **TecNM SSPP** para consumo *server-to-server* por otros módulos institucionales (Servicios Escolares, Titulación, Residencias Profesionales, Planeación/Dirección y SIE), correlacionada mediante llaves foráneas lógicas (ver [institutional-identifiers.spec.md](./institutional-identifiers.spec.md)).

> **Estado:** Vigente v1.1.0. Base URL: `/api/v1/institutional`. Documentación interactiva: `/swagger` y esquema OpenAPI 3.1 en `/openapi/v1-institutional.json`.

---

## 1. Principios de Transporte y Seguridad

- **Separación estricta de scopes:**
  - `sspp.read` (política `InstitutionalRead`): exclusivamente operaciones `GET` de solo lectura, idempotentes y sin efectos secundarios.
  - `sspp.reconcile` (política `InstitutionalReconcile`): operaciones `POST` de conciliación multibase idempotentes protegidas por `Idempotency-Key`. Una llave con `sspp.read` **nunca** puede invocar endpoints `sspp.reconcile`.
- **Formato:** JSON en `camelCase` (`application/json`). Errores en formato **RFC 7807 ProblemDetails** (`application/problem+json`).
- **Fechas:** `DateOnly` en formato `"YYYY-MM-DD"`. Timestamps en ISO 8601 UTC. La fecha "hoy" para vigencias se evalúa en zona horaria `America/Monterrey`.
- **Autenticación:** Header obligatorio `X-Api-Key: <llave-del-cliente>`.
  - Esquema de autenticación aislado (`ApiKey`).
  - Los clientes se configuran mediante variables de entorno / configuración (`Integration:Clients`).
  - Validación en tiempo constante (`CryptographicOperations.FixedTimeEquals` sobre hash SHA-256). Las llaves nunca se escriben en logs.
  - **Aislamiento estricto:** Una `X-Api-Key` no otorga acceso a `/api/*` internos; una cookie `auth_token` de usuario SPA no otorga acceso a `/api/v1/institutional/*`.
- **Minimización de datos (Privacidad):** Nunca se exponen `passwordHash`, `deleted*`, `imssValidityFileUrl`, `personalEmail`, `phoneNumber`, `disabilityDescription`, `allowedActions` ni rutas físicas de archivo.

---

## 2. Documentación OpenAPI / Swagger

| Recurso | Acceso | Disponibilidad | Contenido |
| --- | --- | --- | --- |
| `GET /openapi/v1-institutional.json` | Anónimo | Todos los entornos (controlado por `OpenApi:ExposePublicSpec`, default `true`) | Exclusivamente los endpoints `/api/v1/institutional/*` y esquema `ApiKey` |
| `GET /openapi/internal.json` | Anónimo | Solo `Development` (o `OpenApi:ExposeInternalSpec=true`) | Endpoints internos `/api/*` del SPA |
| `GET /swagger` | Anónimo | Disponible cuando al menos un documento OpenAPI está expuesto | Swagger UI con selector de documentos disponibles |

---

## 3. Endpoints

### 3.1 Estatus de acreditación por número de control
`GET /api/v1/institutional/students/{controlNumber}/accreditation`

Consulta el estatus integral de Servicio Social y Prácticas Profesionales de un estudiante identificado por su número de control. Prioriza el trámite liberado (`released`); de no existir, devuelve el trámite activo/más reciente no borrado.

- **Path params:** `controlNumber` (string, recortado y normalizado a mayúsculas).
- **Respuestas:**
  - `200 OK` → `StudentAccreditationResponse`
  - `401 Unauthorized` → `integration.unauthorized`
  - `403 Forbidden` → `integration.forbidden`
  - `404 Not Found` → `integration.student_not_found`

```json
{
  "controlNumber": "23050363",
  "curp": "GALM030101MCLRNN01",
  "fullName": "GARCIA LOPEZ MARIA",
  "careerCode": "ISC",
  "careerName": "Ingeniería en Sistemas Computacionales",
  "currentSemester": 8,
  "curriculumProgressPercentage": 82.5,
  "isEnrolled": true,
  "socialService": {
    "id": 12,
    "periodCode": "2026-1",
    "periodName": "Enero - Junio 2026",
    "status": "released",
    "isReleased": true,
    "accumulatedHours": 480,
    "requiredHours": 480,
    "startDate": "2026-01-20",
    "endDate": "2026-07-20",
    "releaseCertificateFolio": "SS-2026-0042",
    "releasedAt": "2026-07-25T16:30:00Z",
    "finalGradeLevel": "excellent",
    "finalScore": 4.0,
    "schoolServicesActSent": true,
    "schoolServicesActFolio": "ACTA-SS-2026-0010",
    "companyName": "Presidencia Municipal de Monclova",
    "companyRfc": "PMM850101ABC",
    "releasedByEmail": "servicio.social@monclova.tecnm.mx"
  },
  "internship": null
}
```

---

### 3.2 Listado paginado de liberaciones y actas
`GET /api/v1/institutional/releases`

Devuelve trámites con estado `released` ordenados por `releasedAt` descendente. Útil para conciliación de actas en Servicios Escolares y validación de requisitos de titulación.

- **Query params:**
  - `tramiteType`: opcional (`social_service` | `internship`). Si se omite, devuelve ambos tipos combinados.
  - `periodCode`: opcional (código exacto de periodo académico, ej. `2026-1`).
  - `careerCode`: opcional (código exacto de carrera, ej. `ISC`).
  - `schoolServicesActSent`: opcional (`true` | `false`).
  - `releasedFrom`: opcional (`YYYY-MM-DD`).
  - `releasedTo`: opcional (`YYYY-MM-DD`, debe ser `>= releasedFrom`).
  - `page`: int ≥ 1 (default `1`).
  - `pageSize`: int 1–100 (default `20`).
- **Respuestas:**
  - `200 OK` → `PagedResponse<InstitutionalReleaseItem>`
  - `400 Bad Request` → `integration.invalid_filter`
  - `401 Unauthorized` / `403 Forbidden`

---

### 3.3 Catálogo paginado de empresas y convenios vigentes
`GET /api/v1/institutional/companies`

Devuelve empresas activas (`is_active = true`, no borradas) junto con sus convenios vigentes a la fecha actual en `America/Monterrey` (`is_active = true`, `signed_date <= today`, `expiration_date >= today`).

- **Query params:**
  - `sector`: opcional (`public` | `private` | `social` | `educational`).
  - `companyType`: opcional (string).
  - `onlyWithActiveAgreement`: bool (default `true`).
  - `search`: opcional (máx. 100 caracteres, busca en `name`, `commercialName`, `rfc`).
  - `page`: int ≥ 1 (default `1`).
  - `pageSize`: int 1–100 (default `20`).
- **Respuestas:**
  - `200 OK` → `PagedResponse<InstitutionalCompanyItem>`
  - `400 Bad Request` → `integration.invalid_filter`
  - `401 Unauthorized` / `403 Forbidden`

---

### 3.4 Indicadores agregados por periodo o ciclo escolar
`GET /api/v1/institutional/indicators`

Devuelve conteos agregados de trámites de Servicio Social y Prácticas Profesionales por estado y por carrera, así como el total de empresas activas con convenio vigente.

- **Query params:**
  - `periodCode`: opcional (si se indica y no existe → `404 integration.period_not_found`).
  - `schoolYear`: opcional (ej. `2025-2026`, ignorado si se especifica `periodCode`).
- **Respuestas:**
  - `200 OK` → `InstitutionalIndicatorsResponse`
  - `400 Bad Request` → `integration.invalid_filter`
  - `401 Unauthorized` / `403 Forbidden`
  - `404 Not Found` → `integration.period_not_found`

---

### 3.5 Catálogo de periodos académicos
`GET /api/v1/institutional/periods`

Lista los periodos académicos disponibles (ordenados por `startDate` descendente) para que consumidores externos descubran valores válidos de `periodCode` y `schoolYear`.

- **Respuestas:**
  - `200 OK` → `InstitutionalPeriodItem[]`
  - `401 Unauthorized` / `403 Forbidden`

---

### 3.6 Catálogo de autoridades institucionales activas
`GET /api/v1/institutional/authorities`

Devuelve las autoridades institucionales activas con sus llaves lógicas (`roleKey`, `email`) para correlación de firmantes y documentos oficiales sin exponer teléfonos ni IDs internos obligatorios.

- **Scope requerido:** `sspp.read`
- **Respuestas:**
  - `200 OK` → `InstitutionalAuthorityItem[]` (`roleKey`, `title`, `fullName`, `position`, `email`, `signatureInitials`)
  - `401 Unauthorized` / `403 Forbidden`

---

### 3.7 Consulta de trazabilidad distribuida por `correlationId`
`GET /api/v1/institutional/transactions/{correlationId}`

Devuelve los registros de `distributed_transaction_logs` asociados a un `correlationId` para auditoría y conciliación multibase.

- **Scope requerido:** `sspp.read`
- **Respuestas:**
  - `200 OK` → `DistributedTransactionItem[]`
  - `400 Bad Request` → `integration.invalid_filter`
  - `401 Unauthorized` / `403 Forbidden`
  - `404 Not Found` → `integration.transaction_not_found`

---

### 3.8 Conciliación idempotente de acuse de acta en Servicios Escolares
`POST /api/v1/institutional/transactions/school-services-act-ack`

Permite a Servicios Escolares o SIE confirmar la recepción/registro de un acta de liberación de Servicio Social o Prácticas Profesionales usando exclusivamente **llaves foráneas lógicas** (`controlNumber`, `tramiteType`, `releaseCertificateFolio`, `actorEmail`).

- **Scope requerido:** `sspp.reconcile` (política `InstitutionalReconcile`).
- **Headers:**
  - `Idempotency-Key` (obligatorio, 1–128 chars).
  - `X-Correlation-Id` (opcional, máx. 64 chars; si se omite se genera UUID).
- **Body (`SchoolServicesActAckRequest`):**
  - `controlNumber` (string, requerido): matrícula del estudiante.
  - `tramiteType` (string, requerido): `social_service` | `internship`.
  - `releaseCertificateFolio` (string, opcional): si se indica, valida coincidencia exacta (case-insensitive) con el folio liberado.
  - `schoolServicesActFolio` (string, opcional, máx. 64): folio de acta asignado/confirmado; si ya existía se conserva salvo que estuviera vacío.
  - `actorEmail` (string, opcional, máx. 254): correo institucional del operador que confirma en el sistema externo.
  - `externalReference` (string, opcional, máx. 128): folio o referencia en la BD externa (ej. SIE).
- **Respuestas:**
  - `200 OK` → `SchoolServicesActAckResponse` (`transactionId`, `correlationId`, `idempotencyKey`, `replayed`, `controlNumber`, `tramiteType`, `tramiteId`, `schoolServicesActSent`, `schoolServicesActFolio`, `schoolServicesActSentAt`, `externalReference`, `status`, `processedAt`) + header `X-Correlation-Id`.
  - `400 Bad Request` → `integration.invalid_filter` o `integration.missing_idempotency_key`
  - `401 Unauthorized` / `403 Forbidden`
  - `404 Not Found` → `integration.student_not_found` o `integration.released_tramite_not_found`
  - `409 Conflict` → `integration.idempotency_conflict` (mismo `Idempotency-Key` con payload distinto) o `integration.folio_mismatch`

---

## 4. Códigos de error (`ProblemDetails.code`)

| HTTP | `code` | Cuándo ocurre |
| --- | --- | --- |
| `400` | `integration.invalid_filter` | `tramiteType`, `sector`, `controlNumber`, `actorEmail`, `correlationId` o rango `releasedFrom > releasedTo` inválidos |
| `400` | `integration.missing_idempotency_key` | Header `Idempotency-Key` ausente, vacío o mayor a 128 caracteres |
| `401` | `integration.unauthorized` | Header `X-Api-Key` ausente, vacío, inválido o cliente deshabilitado |
| `403` | `integration.forbidden` | Cliente autenticado sin scope requerido (`sspp.read` o `sspp.reconcile`) |
| `404` | `integration.student_not_found` | Número de control inexistente o borrado |
| `404` | `integration.period_not_found` | `periodCode` inexistente o borrado |
| `404` | `integration.released_tramite_not_found` | El estudiante no tiene trámite liberado (`released`) del tipo solicitado |
| `404` | `integration.transaction_not_found` | `correlationId` sin transacciones registradas |
| `409` | `integration.idempotency_conflict` | Reintento con el mismo `Idempotency-Key` pero payload diferente |
| `409` | `integration.folio_mismatch` | `releaseCertificateFolio` no coincide con el trámite liberado del estudiante |
