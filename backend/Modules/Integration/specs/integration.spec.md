# Spec Local — Módulo Integration (`Modules/Integration`)

Implementación backend del contrato canónico [`docs/specs/integration-api.spec.md`](../../../../docs/specs/integration-api.spec.md).

## Responsabilidades
- `IntegrationController`: Thin controller bajo `api/v1/institutional`, agrupado en OpenAPI como `v1-institutional`. Endpoints `GET` protegidos con `[Authorize(Policy = "InstitutionalRead")]` (`sspp.read`); endpoints `POST` de conciliación protegidos con `[Authorize(Policy = "InstitutionalReconcile")]` (`sspp.reconcile`).
- `IntegrationService`: Consultas EF Core asíncronas `AsNoTracking()` para lectura, y transacciones EF Core explícitas con verificación de idempotencia (`distributed_transaction_logs`) para conciliación multibase. Cero SQL crudo.
- `IntegrationDTOs`: Contratos públicos correlacionados por llaves foráneas lógicas (`controlNumber`, `curp`, `companyRfc`, `releasedByEmail`, `actorEmail`, `periodCode`, `careerCode`) sin exposición de entidades EF ni PII sensible.

## Reglas de negocio
1. **Selección de trámite por estudiante (`accreditation`):**
   - Si existe al menos un trámite con `Status == "released"`, seleccionar el de `ReleasedAt` más reciente (desempate por `Id` descendente).
   - En caso contrario, seleccionar el trámite no borrado con `CreatedAt` más reciente (desempate por `Id` descendente).
2. **Vigencia de convenios (`companies` e `indicators`):**
   - Evaluar `today` usando `TimeProvider` convertido a zona horaria `America/Monterrey` (fallback `Central Standard Time (Mexico)` / `Utc`).
   - Convenio vigente: `DeletedAt == null && IsActive && SignedDate <= today && ExpirationDate >= today`.
3. **Liberaciones (`releases`):**
   - Filtrar exclusivamente `Status == "released"` y `DeletedAt == null` tanto en trámite como en estudiante/carrera/periodo.
   - `releasedFrom` y `releasedTo` se comparan sobre la fecha de `ReleasedAt` convertida a UTC (inicio de día `00:00:00` y fin de día exclusivo `nextDay 00:00:00` en `America/Monterrey`).
4. **Paginación:**
   - `page < 1` se normaliza a `1`; `pageSize` se acota a `[1, 100]` (default `20`).
   - `search` se recorta y trunca/valida a máximo 100 caracteres.
