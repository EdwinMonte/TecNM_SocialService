# Guía de Despliegue, PostgreSQL 19, HTTPS y Configuración Local

> Para pruebas rápidas en un servidor personal con **Debian 13**, consultar también la guía paso a paso en [docs/operations/DEPLOY_DEBIAN13.md](file:///c:/Dev/tecnm-sspp/docs/operations/DEPLOY_DEBIAN13.md).

## 1. Arquitectura de 3 Escenarios (Sin Cambios de Código)

El stack base en `docker-compose.yml` levanta **únicamente `backend` (`tecnm_backend`) y `frontend` (`tecnm_frontend`, Nginx HTTPS en `${FRONTEND_PORT:-6070}:443`)**. PostgreSQL 19 no corre en Docker en producción; el comportamiento cambia solo por `.env` y archivos Compose:

| Escenario | Comando | Base de datos |
| :--- | :--- | :--- |
| **1. Desarrollo local con PostgreSQL 19 en Docker** | `docker compose -f docker-compose.yml -f docker-compose.local-db.yml -f docker-compose.dev.yml up -d` | Contenedor `postgres:19-alpine` (`tecnm_pg19_data`) + seeds demo |
| **2. Desarrollo local con PostgreSQL 19 nativo** | `pwsh -File scripts/db/init-host-db.ps1` (o `.sh`) y `docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d` | PostgreSQL 19 instalado localmente en Windows/Linux |
| **3. Producción institucional (Servidor Linux)** | `./scripts/deploy-server.sh` | PostgreSQL 19 ya instalado y administrado en el servidor (0 contenedores de BD) |

---

## 2. Información a Solicitar al Administrador Institucional

> El equipo SSPP **no** instala PostgreSQL ni modifica `postgresql.conf`, `pg_hba.conf`, firewall ni otros sistemas del servidor.

| Dato a solicitar | Obligatorio | Variable en `.env` | Placeholder / Ejemplo |
| :--- | :---: | :--- | :--- |
| Host de PostgreSQL 19 visto desde Docker | Sí | `POSTGRES_HOST` | `host.docker.internal` *(o `<DB_HOST_FOR_DOCKER>`)* |
| Host de PostgreSQL 19 visto desde la terminal SSH | Opcional | `POSTGRES_HOST_CLI` | `127.0.0.1` *(o `<DB_HOST_FROM_SHELL>`)* |
| Puerto de PostgreSQL 19 | Sí | `POSTGRES_PORT` | `5432` |
| Nombre de la BD asignada | Sí | `POSTGRES_DB` | `<DB_NAME>` |
| Usuario dedicado de PostgreSQL 19 | Sí | `POSTGRES_USER` | `<DB_USER>` |
| Contraseña del usuario PostgreSQL 19 | Sí | `POSTGRES_PASSWORD` | `<STRONG_DB_PASSWORD>` |
| Política TLS hacia PostgreSQL (`Prefer` / `Require`) | Opcional | `POSTGRES_SSL_MODE` | `Prefer` |
| Escenario de provisión (A: BD vacía creada vs. B: usuario con `CREATEDB`) | Sí | — | Escenario A *(recomendado)* |
| Cadena de réplica de solo lectura (si existiera) | No | `DB_READONLY_CONNECTION_STRING` | *(vacío en instancia única)* |
| Dominio/IP y puerto HTTPS de SSPP | Sí | `FRONTEND_PORT`, `Cors__AllowedOrigin` | `6070`, `https://<SSPP_PUBLIC_HOST>:6070` |
| Certificados TLS (`server.crt`, `server.key`) | Sí | `TLS_CERTS_PATH` | `./.docker/certs` |
| Datos del módulo en `TecNM_LoginControl` | Sí (SSO) | `LOGIN_CONTROL_*`, `VITE_LOGIN_CONTROL_URL` | `MODULE_ID`, `API_KEY`, URLs y CA/huella TLS |
| Correo institucional del administrador inicial (`admin`) | Sí (post-login) | CLI `grant-role.sh --email` | `<ADMIN_EMAIL>` |

### Permisos mínimos requeridos para `POSTGRES_USER`
- **Escenario A (prioritario):** `LOGIN` (`scram-sha-256`), `CONNECT`/`TEMPORARY` en `<DB_NAME>`, y `USAGE, CREATE` en `SCHEMA public` (idealmente owner de `<DB_NAME>`). Sin `SUPERUSER`, `CREATEROLE` ni acceso a otras BDs.
- **Escenario B (alternativo):** lo anterior + `CREATEDB` y `CONNECT` a `POSTGRES_MAINTENANCE_DB` (`postgres`).

---

## 3. Primer Despliegue en Servidor Institucional (Linux)

1. Copiar `.env.example` a `.env` y completar todas las variables reales (sin `CHANGE_ME` ni `REPLACE_ME`).
2. Colocar `server.crt` y `server.key` en `${TLS_CERTS_PATH}`.
3. Ejecutar el despliegue automatizado:
   ```bash
   ./scripts/deploy-server.sh
   ```
   El script ejecuta en orden:
   - `scripts/db/init-host-db.sh`: verifica conectividad, versión PG 19, permisos en `public`, guardia anti-destrucción, aplica `database/design/schema.sql`, `database/bootstrap/00_production_bootstrap.sql` (5 roles, 6 carreras, 9 programas SS, 10 tipos de actividad; **0 usuarios demo**) y registra baseline en `schema_migrations`.
   - `docker compose build`.
   - `docker compose run --rm --no-deps backend --import-document-templates --import-document-branding` (valida red Docker→PostgreSQL 19 e importa plantillas PDF + branding de forma idempotente).
   - `docker compose up -d` (levanta únicamente `tecnm_backend` y `tecnm_frontend`) y valida `/health` y `/api/health`.
4. **Asignación inicial del Administrador (`admin`) y Jefe de Vinculación:**
   - El administrador inicial entra una vez vía `TecNM_LoginControl` (se crea automáticamente con rol `default`).
   - En el servidor ejecutar:
     ```bash
     ./scripts/db/grant-role.sh --email "<ADMIN_EMAIL>" --role admin
     ```
   - El administrador cierra sesión y vuelve a entrar: ya tiene acceso completo para asignar `department_head` y los demás roles desde `/users`, así como configurar **Autoridades**, **Periodos** y **Folios** en `/catalogs`.

---

## 4. Actualizaciones y Migraciones Futuras

```bash
# 1. Respaldo lógico previo
./scripts/backup/backup-db.sh --mode logical

# 2. Actualizar repositorio y aplicar solo migraciones SQL pendientes
git pull --ff-only
docker compose stop backend
./scripts/db/init-host-db.sh --apply-migrations

# 3. Reconstruir y levantar contenedores
./scripts/deploy-server.sh
```

---

## 5. Diagnóstico de Errores Comunes y Comprobación de Persistencia

| Síntoma | Causa probable | Acción |
| :--- | :--- | :--- |
| `Connection refused` desde Docker (pero el host sí conecta) | `listen_addresses` o firewall del servidor bloquea la interfaz bridge de Docker | Escalar al administrador institucional (no modificar archivos globales del servidor) |
| `no pg_hba.conf entry for host ...` | Subred de Docker no autorizada en `pg_hba.conf` | Solicitar al administrador regla `scram-sha-256` para `<DB_USER>` / `<DB_NAME>` |
| `permission denied for schema public` | Falta `GRANT USAGE, CREATE ON SCHEMA public` en PG 15–19 | Solicitar al administrador otorgar permisos al usuario `<DB_USER>` |
| `password authentication failed` | Credenciales incorrectas en `.env` | Revisar `POSTGRES_USER` y `POSTGRES_PASSWORD` |
| `SSL` requerido / rechazado | Política TLS distinta | Ajustar `POSTGRES_SSL_MODE=Require` (o `Prefer`) en `.env` |

### Comprobar persistencia tras reinicio/reconstrucción de contenedores
```bash
docker compose down
docker compose up -d --build
curl -kfsS "https://127.0.0.1:${FRONTEND_PORT:-6070}/api/health"
```
Al vivir PostgreSQL 19 en el host y los expedientes PDF en el volumen `tecnm_storage_data`, todos los registros y archivos permanecen intactos.

---

## 6. Desarrollo Local Rápido y Verificación

```powershell
# 1. Generar certificados TLS locales (fuera de Git)
pwsh -File scripts/generate-dev-certs.ps1

# 2. Levantar con PostgreSQL 19 en Docker (Escenario 1)
docker compose -f docker-compose.yml -f docker-compose.local-db.yml -f docker-compose.dev.yml up -d --build

# 3. Verificaciones técnicas
dotnet build backend/TecNM.Api.csproj
pnpm --prefix frontend run build
pwsh -File backend.Tests/run-isolated.ps1
```
