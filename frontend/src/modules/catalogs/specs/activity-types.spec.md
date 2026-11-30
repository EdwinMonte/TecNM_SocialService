# Especificación Frontend: Catálogo de Tipos de Actividad

## Propósito

Vista administrativa homologada (`/catalogs/activity-types`) para consultar, clasificar, crear, editar, activar/desactivar y dar de baja tipos de actividad institucionales aplicables a Servicio Social y Prácticas Profesionales, consumiendo `/api/activity-types`.

## Contrato Backend de Referencia

Basado en `docs/specs/catalogs.spec.md`:
- `GET /api/activity-types?page=1&pageSize=10&search=&appliesTo=&isActive=&sort=name`: Lista paginada `PagedResponse<ActivityType>`.
- `POST /api/activity-types`: Alta con `ActivityTypeRequest` (`code`, `name`, `appliesTo`, `description`).
- `PUT /api/activity-types/{id}`: Edición con `ActivityTypeRequest`.
- `PATCH /api/activity-types/{id}/status`: Cambio de estatus activo/inactivo (`isActive`).
- `DELETE /api/activity-types/{id}`: Baja validando integridad referencial (`409 activity_types.in_use`).

## Requerimientos de UI y Accesibilidad

1. **Estructura Ejecutiva Homologada:**
   - Contenedor raíz `UiBasePage` con `:fluid="true"` y clase `fullscreen-page` (`100dvh` en escritorio con scroll interno de tabla y flujo vertical natural en móvil `<= 900px`).
   - Encabezado `.exec-header` con insignia institucional, botones `Sincronizar` y `+ Nuevo Tipo` (visible para roles con permiso de escritura `department_head`, `social_service_officer`, `internship_coordinator`) y 4 KPIs interactivos (`Registrados`, `Habilitados`, `Servicio Social`, `Prácticas Prof.`) con resaltado de borde dorado en el filtro activo.

2. **Búsqueda, Autocompletado y Filtros:**
   - Buscador con autocompletado interactivo, debounce de `280 ms` por clave o nombre y botón `✕` para limpiar.
   - Selector de alcance de proceso (`Todos`, `Ambos procesos`, `Solo Servicio Social`, `Solo Prácticas Profesionales`).
   - Pestañas segmentadas de estado (`Todos`, `Activos`, `Inactivos`) y botón `Limpiar` cuando existan filtros activos.

3. **Tabla, Estados y Paginación (`pageSize = 10`):**
   - Tabla con encabezado fijo (`CLAVE OFICIAL`, `TIPO DE ACTIVIDAD & DESCRIPCIÓN`, `ALCANCE DE PROCESO`, `ESTADO`, `ACCIONES`).
   - Estados estandarizados de carga, error recuperable (`UiAlert` + `Reintentar`) y resultados vacíos con botón `Restablecer filtros`.
   - Barra de paginación inferior fija (`Mostrando X de Y tipos de actividad · Página P de T`, `Anterior`, `Siguiente`).
   - Panel lateral auxiliar con guía normativa de alcance y chips de filtro rápido por clave.

4. **Modales y Confirmaciones (`UiDialog`, `useFormValidation`, `UiToast`):**
   - Modal de alta/edición con validación reactiva (`code` `^[A-Z0-9_-]{1,32}$`, `name` 1–150, `appliesTo`, `description`) y mapeo RFC 7807 (`ProblemDetails`).
   - Modal institucional de confirmación de baja (`UiDialog`) en sustitución de `window.confirm`, informando con claridad cuando exista restricción `409 activity_types.in_use`.
   - Retroalimentación inmediata con `UiToast`.
