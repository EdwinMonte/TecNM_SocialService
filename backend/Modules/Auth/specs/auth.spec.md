> Autorización vigente: [Acceso por proceso](../../../../docs/specs/process-access.spec.md). Sus reglas prevalecen sobre permisos anteriores incompatibles.

# Auth backend

Contrato compartido: [spec raíz de autenticación](../../../../docs/specs/auth.spec.md).

## Responsabilidades

- `AuthController`: exponer `GET /auth/remote-login`, `GET /api/auth/me` y `POST /api/auth/logout`; administrar cookies `module_state` (`Path=/auth/remote-login`), `auth_token` y `session_exp`; aplicar `Cache-Control: no-store` y `Referrer-Policy: no-referrer`.
- `LoginControlClient` y `LoginControlTlsValidator`: realizar `POST /api/modules/exchange` (recibiendo `user` y `session: { id, expiresAt }`) y `POST /api/modules/validate-session` (fail-closed, solo `204` es válido) hacia `TecNM_LoginControl` con `Authorization: Bearer <ApiKey>`, usando `HttpClient` tipado (`AllowAutoRedirect = false`) y validación TLS configurable de 3 niveles (estándar SO, CA montada o pinning SHA-256 por destino).
- `AuthService`: resolver/aprovisionar usuarios desde identidad de `LoginControl` (enlace por `external_id` o correo institucional existente; creación nueva con `role_id = 1` `default`), validar `is_active` y vigencia de `session`, emitir JWT con claims `lc_uid`/`lc_sid`/`lc_exp` y reconstruir `UserResponse` desde claims en `/me`.
- `SecurityConfigurationValidator`: validar fail-fast `LoginControl__*` (incluyendo `ValidateSessionUrl` explícita o derivada de `ExchangeUrl`, `TrustedCaCertPath`, `PinnedCertificateSha256` y exclusión mutua TLS) y `Cors:AllowedOrigins ?? Cors:AllowedOrigin`.
- `Program`: registrar `ForwardedHeaders`, `ILoginControlClient`, `AuthService`, CORS, autenticación JWT y autorización.

## Integración

- Leer `auth_token` mediante `JwtBearerEvents.OnMessageReceived` y revalidar cuenta/roles/`sv` en PostgreSQL más sesión central vía `ILoginControlClient.ValidateSessionAsync` en `OnTokenValidated` (fail-closed).
- Nunca usar `PasswordHasher<User>` ni exponer `POST /api/auth/login`.
- Si `LoginControl` no está configurado, `/api/health` permanece disponible (`200`) y `/auth/remote-login` responde `503`.
