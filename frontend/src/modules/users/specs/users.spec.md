# Usuarios y roles (Frontend)

Contrato compartido: [spec raíz de usuarios](../../../../../docs/specs/users.spec.md).

## Responsabilidades

- `api/usersApi.ts`: cliente HTTP tipado sobre `shared/api/http.ts` para `GET/POST/PUT/PATCH/DELETE /api/users` y `GET /api/roles`.
- `views/UsersListView.vue`: vista exclusiva de `department_head` dentro de `UiBasePage` (`fluid=true`).
  - Listado paginado con búsqueda y filtro rápido por rol (incluyendo `default` para identificar nuevos ingresos desde `TecNM_LoginControl`).
  - Modal de alta previa por correo institucional + nombres + roles (sin contraseña).
  - Modal de edición de datos y roles (reemplazo del conjunto completo).
  - Acción de activar/desactivar cuenta con confirmación y bloqueo sobre la propia sesión.
- `routes.ts`: ruta `/users` protegida con `meta: { requiresAuth: true, roles: ['department_head'], title: 'Usuarios y Roles' }`.
- `index.ts`: exportar únicamente `usersRoutes`.

## Interfaz

- Reutilizar `UiBasePage`, `UiCard`, `UiTable`, `UiField`, `UiDialog`, `UiBadge`, `UiButton`, `UiAlert` y `UiToast`.
- Bloquear envíos duplicados durante peticiones mutativas.
- Textos en español de México (`es-MX`), accesible por teclado y responsive desde 375 px en modo claro/oscuro.
