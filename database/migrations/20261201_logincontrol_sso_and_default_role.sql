-- ============================================================================
-- Migración: Integración SSO con TecNM_LoginControl y Rol 1 = default
-- Archivo: database/migrations/20261201_logincontrol_sso_and_default_role.sql
-- Motor: PostgreSQL 18+
-- Idempotente y transaccional.
-- ============================================================================

BEGIN;

LOCK TABLE roles, user_roles, users IN SHARE ROW EXCLUSIVE MODE;

-- 1. Adaptar tabla users para identidad delegada (conservar password_hash NULL por compatibilidad con trigger de auditoría)
ALTER TABLE users ALTER COLUMN password_hash DROP NOT NULL;
UPDATE users SET password_hash = NULL WHERE password_hash IS NOT NULL;

ALTER TABLE users
    ADD COLUMN IF NOT EXISTS external_id uuid NULL,
    ADD COLUMN IF NOT EXISTS google_email varchar(254) NULL,
    ADD COLUMN IF NOT EXISTS microsoft_email varchar(254) NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_users__external_id
    ON users (external_id)
    WHERE external_id IS NOT NULL AND deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_users__google_email_ci
    ON users (lower(google_email))
    WHERE google_email IS NOT NULL AND deleted_at IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS uq_users__microsoft_email_ci
    ON users (lower(microsoft_email))
    WHERE microsoft_email IS NOT NULL AND deleted_at IS NULL;

-- 2. Garantizar que roles.id = 1 corresponda siempre al rol activo 'default'
DO $$
DECLARE
    v_existing_id1_name text;
    v_existing_default_id bigint;
    v_next_id bigint;
BEGIN
    SELECT name INTO v_existing_id1_name
    FROM roles
    WHERE id = 1;

    IF v_existing_id1_name IS NOT NULL AND v_existing_id1_name <> 'default' THEN
        SELECT COALESCE(MAX(id), 1) + 1 INTO v_next_id FROM roles;
        -- fk_user_roles__roles tiene ON UPDATE CASCADE: preserva automáticamente asignaciones existentes.
        UPDATE roles
        SET id = v_next_id, updated_at = now()
        WHERE id = 1;
    END IF;

    SELECT id INTO v_existing_default_id
    FROM roles
    WHERE name = 'default' AND deleted_at IS NULL
    ORDER BY id
    LIMIT 1;

    IF v_existing_default_id IS NOT NULL AND v_existing_default_id <> 1 THEN
        UPDATE roles
        SET id = 1, description = 'Predeterminado / Acceso mínimo', updated_at = now()
        WHERE id = v_existing_default_id;
    ELSIF v_existing_default_id IS NULL THEN
        INSERT INTO roles (id, name, description)
        OVERRIDING SYSTEM VALUE
        VALUES (1, 'default', 'Predeterminado / Acceso mínimo');
    ELSE
        UPDATE roles
        SET description = 'Predeterminado / Acceso mínimo', deleted_at = NULL, updated_at = now()
        WHERE id = 1;
    END IF;

    -- Asegurar existencia del resto de roles oficiales vigentes
    INSERT INTO roles (name, description) VALUES
        ('student', 'Estudiante / Prestador de SS / Practicante'),
        ('social_service_officer', 'Encargado(a) de Servicio Social'),
        ('internship_coordinator', 'Coordinador(a) de Prácticas Profesionales'),
        ('department_head', 'Jefe(a) de División de Gestión Tecnológica y Vinculación')
    ON CONFLICT (name) WHERE deleted_at IS NULL DO NOTHING;

    PERFORM setval(pg_get_serial_sequence('roles', 'id'), COALESCE((SELECT MAX(id) FROM roles), 1));

    IF NOT EXISTS (SELECT 1 FROM roles WHERE id = 1 AND name = 'default' AND deleted_at IS NULL) THEN
        RAISE EXCEPTION 'Post-condición fallida: roles.id = 1 debe ser el rol activo default.';
    END IF;
END $$;

COMMIT;
