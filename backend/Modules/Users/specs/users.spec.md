# Users backend

Contrato compartido: [spec raíz de usuarios](../../../../docs/specs/users.spec.md).

## Responsabilidades

- `UsersController`: CRUD administrativo de cuentas institucionales (`/api/users`) y catálogo (`/api/roles`), protegido por `[Authorize(Roles = "department_head")]`.
- `UsersService`: validación de unicidad case-insensitive de `email`/`username`, pre-registro sin contraseña (`password_hash = null`), sincronización transaccional de `user_roles`, incremento de `session_version` y protección contra auto-desactivación/auto-eliminación.
- `UsersDTOs`: transporte desacoplado sin exponer `password_hash` ni entidades EF Core.
