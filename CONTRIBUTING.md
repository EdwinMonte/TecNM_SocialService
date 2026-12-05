# Contribuir a TecNM SSPP

Esta guía organiza el trabajo conjunto en **TecNM SSPP** combinando **Organic Driven Development (ODD)** con **Spec-Driven Development (SDD)**.

## Flujo ODD con SDD

1. **Explorar y delimitar:** Revisar `git status`, [AGENTS.md](AGENTS.md), las reglas de [backend](backend/AGENTS.md) o [frontend](frontend/AGENTS.md) y las specs vigentes en `docs/specs/`.
2. **Especificar primero (SDD):** Actualizar el contrato correspondiente en `docs/specs/` (y specs locales del slice) antes de modificar código, DTOs, cookies o persistencia.
3. **Implementar cambio mínimo:** Reutilizar componentes de `frontend/src/shared/components/`, respetar vertical slices y mantener los `AGENTS.md` centrados en reglas de desarrollo.
4. **Seguimiento opcional (`odd/`):** Para tareas extensas, copiar [odd/tasks/TEMPLATE.md](odd/tasks/TEMPLATE.md) a `odd/tasks/<feature>.md`.
5. **Verificar por alcance y cerrar:** Ejecutar las comprobaciones aplicables y reportar cambios, evidencia y pendientes.

## Verificación por alcance

| Alcance | Comprobaciones |
| :--- | :--- |
| Solo documentación | Revisar enlaces locales, comandos reales y `git diff --check` |
| Backend | `dotnet build backend/TecNM.Api.csproj` y `pwsh -File backend.Tests/run-isolated.ps1` |
| Frontend | `pnpm --prefix frontend run build` y `node frontend/scripts/check-layout.mjs` |
| Docker / Proxy | `docker compose config --quiet` y verificación de `/health` y `/api/health` |
| API o cambios transversales | Verificar backend, frontend, contratos en `docs/specs/` y suite aislada |

> **Gestor de paquetes frontend:** Usar estrictamente `pnpm --prefix frontend ...`. Nunca usar `npm` ni `yarn`.

## Seguridad y operaciones

- Nunca subir secretos, archivos `.env`, llaves TLS (`.docker/certs/`) ni respaldos a Git.
- Probar cambios de esquema y migraciones exclusivamente en recursos aislados (`backend.Tests/run-isolated.ps1`).
- Ver también [docs/CONTRIBUTING_FORK.md](docs/CONTRIBUTING_FORK.md) para flujo de ramas y Pull Requests desde un fork.
