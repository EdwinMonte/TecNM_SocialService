# Contrato: Usuarios y roles

> **Estado:** Vigente v1.0 (SSO sin contraseñas). Convenciones en [api-conventions.spec.md](./api-conventions.spec.md). Tablas: `users`, `roles`, `user_roles`.

## Acceso

Todo el módulo: `admin` y `department_head`. Jerarquía estricta: solo `admin` puede asignar/revocar el rol `admin` o modificar/desactivar/eliminar cuentas con rol `admin`.

## DTOs

```ts
interface UserListItem {
  id: number;
  username: string;
  email: string;
  fullName: string;        // first_name + first_surname + second_surname
  roles: string[];
  isActive: boolean;
  isLinkedToLoginControl: boolean; // external_id !== null
  studentId: number | null; // students.user_id vinculado
}

interface UserDetail extends UserListItem {
  firstName: string;
  firstSurname: string;
  secondSurname: string | null;
  googleEmail: string | null;
  microsoftEmail: string | null;
  createdAt: string;
  updatedAt: string;
}

interface CreateUserRequest {
  email: string;           // Correo institucional (se usa también como username normalizado)
  firstName: string;
  firstSurname: string;
  secondSurname: string | null;
  roles: string[];
}

interface UpdateUserRequest {
  email: string;
  firstName: string;
  firstSurname: string;
  secondSurname: string | null;
  roles: string[];
}

interface RoleItem { id: number; name: string; description: string | null; }
```

## Validación

| Campo | Regla |
| :--- | :--- |
| `email` | Requerido, correo válido, máx. 254, único sin distinguir mayúsculas (`users.duplicated_email`) |
| `firstName` | Requerido, 1–100 |
| `firstSurname` | Requerido, 1–70 |
| `secondSurname` | Opcional, máx. 70 |
| `roles` | Mínimo 1; valores de `roles.name` existentes (`default`, `student`, `social_service_officer`, `internship_coordinator`, `department_head`, `admin`) |

## Endpoints

| Método y ruta | Entrada | Éxito | Errores |
| :--- | :--- | :--- | :--- |
| `GET /api/users` | `page`, `pageSize`, `search` (username, email, nombre), `role`, `isActive`, `sort` (`username`, `createdAt`) | `200 PagedResponse<UserListItem>` | `403` |
| `GET /api/users/{id}` | — | `200 UserDetail` | `404` |
| `POST /api/users` | `CreateUserRequest` | `201 UserDetail` | `400`, `409` |
| `PUT /api/users/{id}` | `UpdateUserRequest` | `200 UserDetail` | `400`, `404`, `409` |
| `PATCH /api/users/{id}/status` | `{ isActive }` | `200 UserDetail` | `404`, `422 users.cannot_deactivate_self` |
| `DELETE /api/users/{id}` | — | `204` | `404`, `422 users.cannot_delete_self` |
| `GET /api/roles` | — | `200 RoleItem[]` | `403` |

## Reglas

- No existen contraseñas ni endpoints `/password`; la autenticación se realiza exclusivamente en `TecNM_LoginControl`.
- Los roles se sincronizan reemplazando el conjunto completo en `user_roles` dentro de una transacción.
- Cambiar correo, roles o estado activo incrementa `users.session_version` para forzar renovación/revocación de sesiones.
- Un usuario `admin` o `department_head` no puede desactivarse, borrarse ni retirar su propio rol administrativo.
- Un usuario `department_head` (sin rol `admin`) recibe `403` si intenta asignar/revocar el rol `admin` o modificar/desactivar/eliminar una cuenta con rol `admin`.
- Borrado lógico de usuario no borra `students`; `students.user_id` queda intacto.
