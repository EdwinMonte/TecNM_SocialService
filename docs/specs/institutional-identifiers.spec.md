# Contrato: Identificadores Institucionales Únicos y Llaves Foráneas Lógicas

> **Estado:** Vigente v1.0.0. Fuente canónica para correlación multibase, llaves foráneas lógicas y trazabilidad de transacciones distribuidas en **TecNM SSPP**.

---

## 1. Principio Rector

Los identificadores internos autoincrementales (`id BIGINT`) son privados a la base de datos de SSPP y **nunca** deben usarse como clave de integración entre sistemas o bases de datos distintas. Toda integración *server-to-server*, conciliación multibase o auditoría exportable se resuelve mediante **identificadores institucionales únicos** actuando como **llaves foráneas lógicas**.

---

## 2. Catálogo de Identificadores Institucionales

| Entidad | Columna en PostgreSQL | Tipo / Regla | Normalización | Índice / Garantía |
| :--- | :--- | :--- | :--- | :--- |
| Estudiante (primario) | `students.control_number` | `varchar(32) NOT NULL` | `Trim().ToUpperInvariant()` | `uq_students__control_number_ci` (`upper(control_number)`) + `ck_students__control_number_norm` |
| Estudiante (respaldo) | `students.curp` | `varchar(18) NULL` | `Trim().ToUpperInvariant()` | `uq_students__curp_ci` (`upper(curp)`) |
| Personal / Autoridad | `users.email`, `institutional_authorities.email` | `varchar(254/255)` | `Trim().ToLowerInvariant()` | `uq_users__email_ci`, `idx_institutional_authorities__email_ci` |
| Empresa / Dependencia | `companies.rfc` | `varchar(13) NULL` | `Trim().ToUpperInvariant()` | `idx_companies__rfc_ci` (`upper(rfc)`) |
| Convenio | `agreements.agreement_number` | `varchar(64) NOT NULL` | `Trim()` | `uq_agreements__agreement_number` |
| Carrera | `careers.code` | `varchar(16) NOT NULL` | `Trim().ToUpperInvariant()` | `uq_careers__code` |
| Periodo académico | `academic_periods.code` | `varchar(32) NOT NULL` | `Trim().ToUpperInvariant()` | `uq_academic_periods__code` |

---

## 3. Trazabilidad Local Autocontenida (`tramite_status_logs`)

Cada transición de estado registrada en `tramite_status_logs` conserva, además de las FKs locales (`tramite_type`, `tramite_id`, `changed_by`), las llaves lógicas del sujeto y del actor:
- `student_control_number varchar(32) NULL` (normalizado en mayúsculas).
- `actor_email varchar(254) NULL` (normalizado en minúsculas).

---

## 4. Transacciones Distribuidas e Idempotencia (`distributed_transaction_logs`)

Toda operación de escritura/conciliación proveniente de un sistema externo (ej. Servicios Escolares, SIE, Titulación) debe cumplir:

1. **Autenticación y scope aislado:** `X-Api-Key` con scope `sspp.reconcile` (separado de `sspp.read`).
2. **Idempotencia obligatoria:** Header `Idempotency-Key` (1–128 caracteres, sin espacios externos). Unicidad garantizada por `(source_system, idempotency_key)` donde `deleted_at IS NULL`.
3. **Correlación distribuida:** Header opcional `X-Correlation-Id` (máx. 64 caracteres). Si se omite, SSPP genera un UUID v4 en formato compacto (`N`) y lo devuelve en el cuerpo y en el header `X-Correlation-Id`.
4. **Integridad de payload:** Se calcula `payload_hash` (SHA-256 hexadecimal en minúsculas del payload canónico):
   - Mismo `(source_system, idempotency_key)` + mismo `payload_hash` → responde `200 OK` con el resultado original y `replayed: true` sin re-aplicar efectos.
   - Mismo `(source_system, idempotency_key)` + distinto `payload_hash` → responde `409 Conflict` (`integration.idempotency_conflict`).
5. **Resolución por llaves lógicas:** `subject_identifier_type` (`control_number`, `curp`, `institutional_email`, `company_rfc`, `agreement_number`) + `subject_identifier` + `actor_email` opcional + `external_reference` (folio o identificador en la BD externa).
