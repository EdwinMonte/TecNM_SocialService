# Estándar de Autenticación y Gestión de Sesiones

## Visión General

El sistema delega la verificación de identidad institucional a **`TecNM_LoginControl`** (Google `@itsmva.edu.mx` / Microsoft `@monclova.tecnm.mx`) y emite su propia sesión **JWT (JSON Web Token)** firmada exclusivamente por el backend de SSPP, transportada mediante cookies seguras. No existen contraseñas ni formularios de login locales.

---

## 1. Mecanismo de Almacenamiento y Cookies

El backend emite dos cookies tras canjear exitosamente un código temporal con `TecNM_LoginControl`:

| Cookie | Tipo | Propósito |
| :--- | :--- | :--- |
| `auth_token` | `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/` | JWT firmado con `Jwt__SecretKey`. Inaccesible por JavaScript (protección anti-XSS). |
| `session_exp` | No-`HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/` | Timestamp Unix de expiración. Leído por Vue Router para UX preventiva. |
| `module_state` | `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/auth/remote-login`, `Max-Age=120` | Cookie temporal de correlación anti-Login-CSRF durante el handshake con `TecNM_LoginControl`. Se elimina inmediatamente al validar. |

---

## 2. Flujo de Acceso Delegado (`TecNM_LoginControl`)

1. El usuario inicia sesión en `TecNM_LoginControl` y selecciona el módulo **Servicio Social y Prácticas Profesionales**.
2. `LoginControl` redirige al navegador a `GET /auth/remote-login?ticket=<64_hex>`.
3. El backend genera `state` aleatorio, escribe `module_state` y redirige (`302`, `Referrer-Policy: no-referrer`) a `LoginControl /api/modules/authorize?ticket=...&state=...`.
4. `LoginControl` confirma la sesión del navegador, consume el `ticket` y redirige de vuelta a `GET /auth/remote-login?code=<64_hex>&state=<state>`.
5. El backend valida `state` contra `module_state` en tiempo constante, borra `module_state` y ejecuta `POST /api/modules/exchange` servidor-a-servidor autenticado con `Authorization: Bearer <LoginControl__ApiKey>`.
6. Con la identidad recibida (`id` UUID, nombres y correos institucionales), el backend resuelve o aprovisiona al usuario en PostgreSQL:
   - Si existe por `external_id` o coincide por correo institucional (ej. alumno del padrón importado), vincula `external_id` y conserva sus roles.
   - Si es un usuario nuevo sin registro previo en SSPP, se crea con el **Rol `id = 1` (`default`)** de acceso mínimo.
7. El backend emite `auth_token` y `session_exp` (duración fija de 8 horas, sin *Refresh Token*) y redirige `302` a `/`.

---

## 3. Responsabilidades por Capa

### Backend (.NET 10)
- **Custodia de secretos:** `Jwt__SecretKey` (HMAC-SHA256) y `LoginControl__ApiKey` (64 chars hex) viven exclusivamente en variables de entorno.
- **Claims estándar:** `sub` (`users.id`), `username`, `email`, `name`, `sv` (`session_version`), `role`, `roles`, `exp`, `iss`, `aud`.
- **Revalidación en cada petición:** `OnTokenValidated` verifica cuenta activa, `sv == session_version` y recarga los roles vigentes desde PostgreSQL.
- **Proxy inverso:** `UseForwardedHeaders` procesa `X-Forwarded-Proto` y `X-Forwarded-Host` del Nginx embebido en `frontend` (o de un proxy centralizado externo).

### Frontend (Vue 3 + TypeScript)
- **Sin formulario de credenciales:** `/login` actúa únicamente como pantalla puente institucional hacia `VITE_LOGIN_CONTROL_URL` y muestra avisos de error si el handshake falla.
- **Transporte:** Cliente Axios (`shared/api/http.ts`) configurado con `withCredentials: true` e interceptor `401`.
- **Roles:** Respeta `default`, `student`, `social_service_officer`, `internship_coordinator` y `department_head`; el backend conserva siempre la autoridad.
