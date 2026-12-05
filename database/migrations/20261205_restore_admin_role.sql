-- ============================================================================
-- Migración: Restauración del Rol 'admin' separado de 'department_head'
-- Archivo: database/migrations/20261205_restore_admin_role.sql
-- Motor: PostgreSQL 19+
-- Idempotente y transaccional.
--
-- Garantías:
--   1. NO retira ni modifica asignaciones existentes de 'department_head'.
--   2. Conserva roles.id = 1 como 'default' activo.
--   3. Reactiva 'admin' si existía con borrado lógico o lo inserta con id = 6
--      (o siguiente disponible si id = 6 estuviera ocupado).
-- ============================================================================

BEGIN;

LOCK TABLE roles IN SHARE ROW EXCLUSIVE MODE;

DO $$
DECLARE
    v_active_admin_id bigint;
    v_deleted_admin_id bigint;
    v_id6_exists boolean;
BEGIN
    SELECT id INTO v_active_admin_id
    FROM roles
    WHERE name = 'admin' AND deleted_at IS NULL
    LIMIT 1;

    IF v_active_admin_id IS NULL THEN
        SELECT id INTO v_deleted_admin_id
        FROM roles
        WHERE name = 'admin' AND deleted_at IS NOT NULL
        ORDER BY id DESC
        LIMIT 1;

        IF v_deleted_admin_id IS NOT NULL THEN
            UPDATE roles
            SET deleted_at = NULL,
                deleted_by = NULL,
                description = 'Administrador del Sistema',
                updated_at = CURRENT_TIMESTAMP
            WHERE id = v_deleted_admin_id;
        ELSE
            SELECT EXISTS(SELECT 1 FROM roles WHERE id = 6) INTO v_id6_exists;
            IF NOT v_id6_exists THEN
                INSERT INTO roles (id, name, description)
                OVERRIDING SYSTEM VALUE
                VALUES (6, 'admin', 'Administrador del Sistema');
            ELSE
                INSERT INTO roles (name, description)
                VALUES ('admin', 'Administrador del Sistema');
            END IF;
        END IF;
    END IF;

    PERFORM setval(pg_get_serial_sequence('roles', 'id'), COALESCE((SELECT MAX(id) FROM roles), 1));

    IF NOT EXISTS (SELECT 1 FROM roles WHERE name = 'admin' AND deleted_at IS NULL) THEN
        RAISE EXCEPTION 'Post-condición fallida: el rol activo admin debe existir.';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM roles WHERE id = 1 AND name = 'default' AND deleted_at IS NULL) THEN
        RAISE EXCEPTION 'Post-condición fallida: roles.id = 1 debe permanecer como rol activo default.';
    END IF;
END $$;

COMMIT;
