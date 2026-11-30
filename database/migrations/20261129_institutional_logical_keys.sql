-- ============================================================================
-- Migración: 20261129_institutional_logical_keys.sql
-- Descripción:
--   1. Normaliza y blinda unicidad case-insensitive en identificadores
--      institucionales únicos (students.control_number, students.curp,
--      companies.rfc, institutional_authorities.email).
--   2. Agrega llaves foráneas lógicas (student_control_number, actor_email)
--      a tramite_status_logs con backfill automático.
--   3. Crea distributed_transaction_logs para resolución e idempotencia
--      de transacciones distribuidas / multibase.
-- ============================================================================

BEGIN;

-- ----------------------------------------------------------------------------
-- 1. Preflight de unicidad case-insensitive en identificadores naturales
-- ----------------------------------------------------------------------------
DO $$
DECLARE
    dup_controls text;
    dup_curps text;
BEGIN
    SELECT string_agg(norm_cn, ', ')
    INTO dup_controls
    FROM (
        SELECT upper(btrim(control_number)) AS norm_cn
        FROM students
        WHERE deleted_at IS NULL
        GROUP BY upper(btrim(control_number))
        HAVING count(*) > 1
    ) t;

    IF dup_controls IS NOT NULL THEN
        RAISE EXCEPTION 'Preflight fallido: existen matrículas duplicadas sin distinguir mayúsculas: %', dup_controls;
    END IF;

    SELECT string_agg(norm_curp, ', ')
    INTO dup_curps
    FROM (
        SELECT upper(btrim(curp)) AS norm_curp
        FROM students
        WHERE deleted_at IS NULL AND curp IS NOT NULL AND btrim(curp) <> ''
        GROUP BY upper(btrim(curp))
        HAVING count(*) > 1
    ) t;

    IF dup_curps IS NOT NULL THEN
        RAISE EXCEPTION 'Preflight fallido: existen CURP duplicadas sin distinguir mayúsculas: %', dup_curps;
    END IF;
END $$;

-- ----------------------------------------------------------------------------
-- 2. Normalización de valores existentes e índices case-insensitive
-- ----------------------------------------------------------------------------
UPDATE students
SET control_number = upper(btrim(control_number))
WHERE control_number <> upper(btrim(control_number));

UPDATE students
SET curp = NULLIF(upper(btrim(curp)), '')
WHERE curp IS NOT NULL AND (curp <> upper(btrim(curp)) OR btrim(curp) = '');

UPDATE companies
SET rfc = NULLIF(upper(btrim(rfc)), '')
WHERE rfc IS NOT NULL AND (rfc <> upper(btrim(rfc)) OR btrim(rfc) = '');

UPDATE institutional_authorities
SET email = NULLIF(lower(btrim(email)), '')
WHERE email IS NOT NULL AND (email <> lower(btrim(email)) OR btrim(email) = '');

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_students__control_number_norm'
    ) THEN
        ALTER TABLE students
            ADD CONSTRAINT ck_students__control_number_norm
            CHECK (control_number = upper(btrim(control_number)) AND control_number <> '');
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS uq_students__control_number_ci
    ON students (upper(control_number)) WHERE deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_students__curp_ci
    ON students (upper(curp)) WHERE curp IS NOT NULL AND deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_companies__rfc_ci
    ON companies (upper(rfc)) WHERE rfc IS NOT NULL AND deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_institutional_authorities__email_ci
    ON institutional_authorities (lower(email)) WHERE email IS NOT NULL AND deleted_at IS NULL;

-- ----------------------------------------------------------------------------
-- 3. Llaves foráneas lógicas en tramite_status_logs + backfill
-- ----------------------------------------------------------------------------
ALTER TABLE tramite_status_logs
    ADD COLUMN IF NOT EXISTS student_control_number varchar(32) NULL,
    ADD COLUMN IF NOT EXISTS actor_email varchar(254) NULL;

UPDATE tramite_status_logs l
SET student_control_number = s.control_number
FROM social_services ss
JOIN students s ON s.id = ss.student_id
WHERE l.tramite_type = 'social_service'
  AND l.tramite_id = ss.id
  AND l.student_control_number IS NULL;

UPDATE tramite_status_logs l
SET student_control_number = s.control_number
FROM internships i
JOIN students s ON s.id = i.student_id
WHERE l.tramite_type = 'internship'
  AND l.tramite_id = i.id
  AND l.student_control_number IS NULL;

UPDATE tramite_status_logs l
SET actor_email = lower(btrim(u.email))
FROM users u
WHERE l.changed_by = u.id
  AND l.actor_email IS NULL;

CREATE INDEX IF NOT EXISTS idx_tramite_status_logs__control_number
    ON tramite_status_logs (upper(student_control_number))
    WHERE student_control_number IS NOT NULL AND deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_tramite_status_logs__actor_email
    ON tramite_status_logs (lower(actor_email))
    WHERE actor_email IS NOT NULL AND deleted_at IS NULL;

-- ----------------------------------------------------------------------------
-- 4. Tabla distributed_transaction_logs (correlación e idempotencia multibase)
-- ----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS distributed_transaction_logs (
    id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    correlation_id varchar(64) NOT NULL,
    idempotency_key varchar(128) NOT NULL,
    source_system varchar(64) NOT NULL,
    operation_type varchar(64) NOT NULL,
    subject_identifier_type varchar(32) NOT NULL,
    subject_identifier varchar(64) NOT NULL,
    actor_email varchar(254) NULL,
    tramite_type varchar(32) NULL,
    tramite_id bigint NULL,
    external_reference varchar(128) NULL,
    status varchar(32) NOT NULL DEFAULT 'applied',
    payload_hash varchar(64) NOT NULL,
    result_summary text NULL,
    created_by bigint NULL,
    updated_by bigint NULL,
    deleted_by bigint NULL,
    created_at timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    deleted_at timestamp with time zone NULL,
    CONSTRAINT ck_distributed_tx__subject_type CHECK (
        subject_identifier_type IN ('control_number', 'curp', 'institutional_email', 'company_rfc', 'agreement_number')
    ),
    CONSTRAINT ck_distributed_tx__tramite_type CHECK (
        tramite_type IS NULL OR tramite_type IN ('social_service', 'internship')
    ),
    CONSTRAINT ck_distributed_tx__status CHECK (
        status IN ('pending', 'applied', 'compensated', 'failed')
    )
);

CREATE UNIQUE INDEX IF NOT EXISTS uq_distributed_tx__source_idempotency
    ON distributed_transaction_logs (source_system, idempotency_key)
    WHERE deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_distributed_tx__correlation_id
    ON distributed_transaction_logs (correlation_id)
    WHERE deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_distributed_tx__subject
    ON distributed_transaction_logs (subject_identifier_type, upper(subject_identifier))
    WHERE deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_distributed_tx__actor_email
    ON distributed_transaction_logs (lower(actor_email))
    WHERE actor_email IS NOT NULL AND deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_distributed_tx__tramite
    ON distributed_transaction_logs (tramite_type, tramite_id)
    WHERE tramite_type IS NOT NULL AND tramite_id IS NOT NULL AND deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_distributed_tx__deleted_at
    ON distributed_transaction_logs (deleted_at);

COMMIT;
