# Guía de Despliegue, HTTPS y Configuración Local

## 1. Arquitectura de Contenedores (Autocontenida)

El stack en `docker-compose.yml` expone **un único punto de entrada HTTPS**: el contenedor `frontend` (`nginx:alpine`) en `${FRONTEND_PORT:-6070}:443` (sin ocupar los puertos `80`/`443` del host, que permanecen libres para `TecNM_LoginControl` o un proxy maestro).

- `frontend` (`tecnm_frontend`, `nginx:alpine`): termina TLS/HTTPS en `:443` (publicado en `${FRONTEND_PORT:-6070}`), redirige HTTP accidental en el mismo puerto (`error_page 497 =301`), sirve la SPA Vue 3 (`dist/`) y reenvía en el mismo origen:
  - `/auth/remote-login` → `backend:8080/auth/remote-login` (`access_log off`, `Referrer-Policy: no-referrer`)
  - `/api/`, `/swagger`, `/openapi/` y WebSockets SignalR (`/api/hubs/sspp`) → `backend:8080`
  - `/health` → `200 {"status":"ok"}`
- `backend` (`tecnm_backend`): reside únicamente en `app_net` y `data_net`, sin puertos publicados en `docker-compose.yml`. Usa `extra_hosts: host.docker.internal:host-gateway` para comunicarse con `TecNM_LoginControl` cuando ambos corren en el mismo equipo.
- `db` y `db_replica`: PostgreSQL 18 en `data_net` (`internal: true`) con replicación física y archivado WAL.

## 2. Etapa 1 — Integración Local con Docker (`https://localhost:6070`)

### Paso 1 — Generar certificados TLS locales (fuera de Git)

```powershell
# Windows (PowerShell)
pwsh -File scripts/generate-dev-certs.ps1
```

```bash
# Linux / macOS / Git Bash
bash scripts/generate-dev-certs.sh
```

Genera `.docker/certs/server.crt` y `.docker/certs/server.key` válidos para `DNS:localhost` e `IP:127.0.0.1` (y opcionalmente `-HostName` / `-ServerIp` para otro entorno).

### Paso 2 — Configurar `.env` para integración local con `TecNM_LoginControl`

Copiar `.env.example` a `.env` y reemplazar los valores `CHANGE_ME_*`. Obtener la huella SHA-256 del certificado local de `TecNM_LoginControl` directamente desde su archivo público `.crt`:

```powershell
[System.Security.Cryptography.X509Certificates.X509Certificate2]::new("C:\Dev\TecNM_LoginControl\.docker\certs\localhost.crt").GetCertHashString("SHA256")
```

Configurar en `.env`:

```ini
FRONTEND_PORT=6070
TLS_CERTS_PATH=./.docker/certs
TLS_TRUST_PATH=./.docker/trust
Cors__AllowedOrigin="https://localhost:6070,https://127.0.0.1:6070"

# URLs del navegador (portal LoginControl)
LOGIN_CONTROL_PORTAL_URL=https://localhost:5173
LOGIN_CONTROL_AUTHORIZE_URL=https://localhost:5173/api/modules/authorize
VITE_LOGIN_CONTROL_URL=https://localhost:5173

# URLs servidor-a-servidor (contenedor tecnm_backend -> host LoginControl)
LOGIN_CONTROL_EXCHANGE_URL=https://host.docker.internal:7001/api/modules/exchange
LOGIN_CONTROL_VALIDATE_SESSION_URL=https://host.docker.internal:7001/api/modules/validate-session

LOGIN_CONTROL_MODULE_ID=<UUID_DEL_MODULO>
LOGIN_CONTROL_API_KEY=<API_KEY_64_HEX>
LOGIN_CONTROL_PINNED_CERT_SHA256=<HUELLA_64_HEX_DE_LOCALHOST_CRT>
LOGIN_CONTROL_ALLOW_INVALID_CERT=false
```

### Paso 3 — Registrar el módulo en `TecNM_LoginControl`

- **Nombre:** `Servicio Social y Prácticas Profesionales`
- **URL del sitio (`entryUrl`):** `https://localhost:6070` *(solo origen HTTPS raíz, sin path; `LoginControl` resuelve `/auth/remote-login` automáticamente)*
- **Activo:** `true` · **Solo administradores (`adminOnly`):** `false`

### Paso 4 — Levantar y verificar

```powershell
docker compose up -d --build
docker compose ps
curl.exe -k -sS https://localhost:6070/health
curl.exe -k -sS https://localhost:6070/api/health
```

Para depuración local exponiendo `db`, `db_replica` y `backend` (`6080`) exclusivamente en `127.0.0.1`:

```powershell
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d
```

## 3. Etapa 2 — Despliegue Institucional (Sin Cambios de Código)

Toda dirección, puerto y política TLS se controla desde `.env`:

1. Colocar los certificados del servidor en `${TLS_CERTS_PATH}` (`server.crt` y `server.key`) con el SAN del host/IP oficial `<SSPP_PUBLIC_HOST>`.
2. Ajustar `FRONTEND_PORT`, `Cors__AllowedOrigin="https://<SSPP_PUBLIC_HOST>[:<FRONTEND_PORT>]"` y las URLs `LOGIN_CONTROL_*` / `VITE_LOGIN_CONTROL_URL`.
3. Elegir **un solo nivel** de confianza TLS saliente hacia `TecNM_LoginControl` (`LOGIN_CONTROL_ALLOW_INVALID_CERT=false` siempre en producción):
   - **Nivel 1 (CA pública confiable):** dejar `LOGIN_CONTROL_TRUSTED_CA_CERT_PATH` y `LOGIN_CONTROL_PINNED_CERT_SHA256` vacías.
   - **Nivel 2 (CA privada institucional con SAN válido):** copiar el `.crt` público de la CA a `.docker/trust/logincontrol-ca.crt` y definir `LOGIN_CONTROL_TRUSTED_CA_CERT_PATH=/etc/ssl/tecnm/logincontrol-ca.crt`.
   - **Nivel 3 (certificado autofirmado independiente):** definir `LOGIN_CONTROL_PINNED_CERT_SHA256=<SHA256_64_HEX>` (admite hasta 2 huellas separadas por coma durante rotaciones planificadas).
4. Registrar en `TecNM_LoginControl` la URL base `https://<SSPP_PUBLIC_HOST>[:<FRONTEND_PORT>]` con `adminOnly = false`.

> Si el servidor institucional dispone de un proxy inverso centralizado HTTPS en `80`/`443`, basta apuntarlo con `proxy_pass https://127.0.0.1:${FRONTEND_PORT};` preservando `Host`, `X-Forwarded-Proto https`, `Upgrade` y `Connection`.

## 4. Verificación Rápida

```bash
API_URL=https://localhost:6070 bash scripts/smoke-template.sh
pnpm --prefix frontend run build
node frontend/scripts/check-layout.mjs
dotnet build backend/TecNM.Api.csproj
pwsh -File backend.Tests/run-isolated.ps1
```
