<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { problemMessage } from '../../../shared/api/problemDetails'
import {
  UiAlert,
  UiBadge,
  UiBasePage,
  UiButton,
  UiCard,
  UiDialog,
  UiField,
  UiPageHeader,
  UiToast,
} from '../../../shared/components'
import { sessionUser } from '../../../shared/composables/useSession'
import { ROLE_LABELS } from '../../../app/layouts/mainLayout.config'
import {
  createUser,
  getRoles,
  getUserById,
  getUsers,
  setUserStatus,
  updateUser,
} from '../api/usersApi'
import type { RoleItem, UserListItem } from '../types/users'

const users = ref<UserListItem[]>([])
const roles = ref<RoleItem[]>([])
const isLoading = ref(true)
const isSaving = ref(false)
const errorMessage = ref('')
const toast = ref<InstanceType<typeof UiToast> | null>(null)

const filters = reactive({
  page: 1,
  pageSize: 20,
  search: '',
  role: '',
})
const totalItems = ref(0)
const totalPages = ref(1)

const dialogOpen = ref(false)
const editingId = ref<number | null>(null)
const formError = ref('')
const form = reactive({
  email: '',
  firstName: '',
  firstSurname: '',
  secondSurname: '',
  roles: ['default'] as string[],
})

const isCallerAdmin = computed(() => Boolean(sessionUser.value?.roles.includes('admin')))
const assignableRoles = computed(() =>
  isCallerAdmin.value ? roles.value : roles.value.filter((r) => r.name !== 'admin'),
)

function isProtectedAdminAccount(item: UserListItem): boolean {
  return !isCallerAdmin.value && item.roles.includes('admin')
}

function roleLabel(roleName: string): string {
  return ROLE_LABELS[roleName] ?? roleName
}

function roleTone(roleName: string): 'info' | 'warning' | 'success' | 'purple' | 'danger' {
  if (roleName === 'admin') return 'danger'
  if (roleName === 'department_head') return 'purple'
  if (roleName === 'default') return 'warning'
  if (roleName === 'student') return 'success'
  return 'info'
}

async function loadData(): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''
  try {
    const [usersRes, rolesRes] = await Promise.all([
      getUsers({
        page: filters.page,
        pageSize: filters.pageSize,
        search: filters.search.trim() || undefined,
        role: filters.role || undefined,
      }),
      roles.value.length > 0 ? Promise.resolve(roles.value) : getRoles(),
    ])
    users.value = usersRes.items
    totalItems.value = usersRes.totalItems
    totalPages.value = Math.max(1, usersRes.totalPages)
    roles.value = rolesRes
  } catch (err: any) {
    errorMessage.value = problemMessage(err, 'No se pudo cargar el padrón de usuarios.')
  } finally {
    isLoading.value = false
  }
}

function applyFilters(): void {
  filters.page = 1
  void loadData()
}

function openCreate(): void {
  editingId.value = null
  formError.value = ''
  form.email = ''
  form.firstName = ''
  form.firstSurname = ''
  form.secondSurname = ''
  form.roles = ['default']
  dialogOpen.value = true
}

async function openEdit(item: UserListItem): Promise<void> {
  editingId.value = item.id
  formError.value = ''
  try {
    const detail = await getUserById(item.id)
    form.email = detail.email
    form.firstName = detail.firstName
    form.firstSurname = detail.firstSurname
    form.secondSurname = detail.secondSurname ?? ''
    form.roles = detail.roles.length > 0 ? [...detail.roles] : ['default']
    dialogOpen.value = true
  } catch (err: any) {
    errorMessage.value = problemMessage(err, 'No se pudo cargar el detalle del usuario.')
  }
}

function toggleRole(roleName: string): void {
  if (form.roles.includes(roleName)) {
    if (form.roles.length === 1) return
    form.roles = form.roles.filter((r) => r !== roleName)
  } else {
    form.roles = [...form.roles, roleName]
  }
}

async function submitForm(): Promise<void> {
  if (isSaving.value) return
  isSaving.value = true
  formError.value = ''
  try {
    const payload = {
      email: form.email.trim(),
      firstName: form.firstName.trim(),
      firstSurname: form.firstSurname.trim(),
      secondSurname: form.secondSurname.trim() || null,
      roles: form.roles,
    }
    if (editingId.value === null) {
      await createUser(payload)
      toast.value?.show('Usuario pre-registrado correctamente.')
    } else {
      await updateUser(editingId.value, payload)
      toast.value?.show('Roles y datos del usuario actualizados.')
    }
    dialogOpen.value = false
    await loadData()
  } catch (err: any) {
    formError.value = problemMessage(err, 'No se pudieron guardar los cambios.')
  } finally {
    isSaving.value = false
  }
}

async function toggleStatus(item: UserListItem): Promise<void> {
  if (isSaving.value || item.id === sessionUser.value?.id) return
  isSaving.value = true
  try {
    await setUserStatus(item.id, !item.isActive)
    toast.value?.show(item.isActive ? 'Cuenta desactivada.' : 'Cuenta activada.')
    await loadData()
  } catch (err: any) {
    errorMessage.value = problemMessage(err, 'No se pudo cambiar el estado de la cuenta.')
  } finally {
    isSaving.value = false
  }
}

onMounted(() => {
  void loadData()
})
</script>

<template>
  <UiBasePage :fluid="true" class="users-page">
    <div class="users-header">
      <UiPageHeader
        title="Usuarios y Roles"
        description="Administra los perfiles operativos de cuentas autenticadas mediante TecNM_LoginControl."
      />
      <UiButton variant="primary" @click="openCreate">Pre-registrar usuario</UiButton>
    </div>

    <UiAlert v-if="errorMessage" tone="danger" class="users-alert">{{ errorMessage }}</UiAlert>

    <UiCard class="users-filters-card">
      <form class="users-filters" @submit.prevent="applyFilters">
        <UiField label="Buscar" for="users-search">
          <input
            id="users-search"
            v-model="filters.search"
            type="search"
            placeholder="Nombre o correo institucional..."
          />
        </UiField>
        <UiField label="Rol" for="users-role">
          <select id="users-role" v-model="filters.role" @change="applyFilters">
            <option value="">Todos los roles</option>
            <option v-for="r in roles" :key="r.id" :value="r.name">
              {{ roleLabel(r.name) }}
            </option>
          </select>
        </UiField>
        <div class="users-filters__actions">
          <UiButton type="submit" variant="secondary">Filtrar</UiButton>
          <UiButton
            type="button"
            variant="secondary"
            @click="filters.role = 'default'; applyFilters()"
          >
            Solo pendientes (default)
          </UiButton>
        </div>
      </form>
    </UiCard>

    <UiCard class="users-table-card">
      <div v-if="isLoading" class="users-empty">Cargando usuarios...</div>
      <div v-else-if="users.length === 0" class="users-empty">
        No se encontraron usuarios con los criterios seleccionados.
      </div>
      <div v-else class="table-wrap">
        <table class="users-table">
          <thead>
            <tr>
              <th>Nombre</th>
              <th>Correo institucional</th>
              <th>Roles</th>
              <th>LoginControl</th>
              <th>Estado</th>
              <th>Acciones</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="item in users" :key="item.id">
              <td><strong>{{ item.fullName }}</strong></td>
              <td><code>{{ item.email }}</code></td>
              <td>
                <div class="roles-list">
                  <UiBadge v-for="r in item.roles" :key="r" :tone="roleTone(r)">
                    {{ roleLabel(r) }}
                  </UiBadge>
                </div>
              </td>
              <td>
                <UiBadge :tone="item.isLinkedToLoginControl ? 'success' : 'info'">
                  {{ item.isLinkedToLoginControl ? 'Vinculado' : 'Pre-registrado' }}
                </UiBadge>
              </td>
              <td>
                <UiBadge :tone="item.isActive ? 'success' : 'danger'">
                  {{ item.isActive ? 'Activo' : 'Inactivo' }}
                </UiBadge>
              </td>
              <td>
                <div class="row-actions">
                  <UiButton
                    size="sm"
                    variant="secondary"
                    :disabled="isProtectedAdminAccount(item)"
                    @click="openEdit(item)"
                  >
                    Editar roles
                  </UiButton>
                  <UiButton
                    v-if="item.id !== sessionUser?.id"
                    size="sm"
                    variant="secondary"
                    :disabled="isSaving || isProtectedAdminAccount(item)"
                    @click="toggleStatus(item)"
                  >
                    {{ item.isActive ? 'Desactivar' : 'Activar' }}
                  </UiButton>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <div v-if="totalPages > 1" class="users-pagination">
        <span>Mostrando página {{ filters.page }} de {{ totalPages }} ({{ totalItems }} registros)</span>
        <div class="users-pagination__buttons">
          <UiButton
            size="sm"
            variant="secondary"
            :disabled="filters.page <= 1"
            @click="filters.page--; loadData()"
          >
            Anterior
          </UiButton>
          <UiButton
            size="sm"
            variant="secondary"
            :disabled="filters.page >= totalPages"
            @click="filters.page++; loadData()"
          >
            Siguiente
          </UiButton>
        </div>
      </div>
    </UiCard>

    <UiDialog v-model="dialogOpen" :title="editingId === null ? 'Pre-registrar usuario institucional' : 'Editar usuario y roles'">
      <UiAlert v-if="formError" tone="danger" class="users-alert">{{ formError }}</UiAlert>
      <form class="users-form" @submit.prevent="submitForm">
        <UiField label="Correo institucional" for="user-email" required>
          <input id="user-email" v-model="form.email" type="email" required placeholder="usuario@monclova.tecnm.mx" />
        </UiField>
        <UiField label="Nombre(s)" for="user-first-name" required>
          <input id="user-first-name" v-model="form.firstName" type="text" required />
        </UiField>
        <UiField label="Apellido paterno" for="user-first-surname" required>
          <input id="user-first-surname" v-model="form.firstSurname" type="text" required />
        </UiField>
        <UiField label="Apellido materno" for="user-second-surname">
          <input id="user-second-surname" v-model="form.secondSurname" type="text" />
        </UiField>
        <fieldset class="roles-fieldset">
          <legend>Roles asignados</legend>
          <label v-for="r in assignableRoles" :key="r.id" class="role-option">
            <input
              type="checkbox"
              :checked="form.roles.includes(r.name)"
              @change="toggleRole(r.name)"
            />
            <span>{{ roleLabel(r.name) }}</span>
          </label>
        </fieldset>
        <div class="users-form__actions">
          <UiButton type="button" variant="secondary" @click="dialogOpen = false">Cancelar</UiButton>
          <UiButton type="submit" variant="primary" :loading="isSaving">Guardar</UiButton>
        </div>
      </form>
    </UiDialog>

    <UiToast ref="toast" />
  </UiBasePage>
</template>

<style scoped>
.users-page {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}
.users-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  flex-wrap: wrap;
  gap: 1rem;
}
.users-alert {
  margin: 0;
}
.users-filters {
  display: grid;
  grid-template-columns: minmax(220px, 1.4fr) minmax(180px, 1fr) auto;
  gap: 0.75rem;
  align-items: end;
}
.users-filters__actions {
  display: flex;
  gap: 0.5rem;
  flex-wrap: wrap;
}
.table-wrap {
  width: 100%;
  overflow-x: auto;
}
.users-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.9rem;
}
.users-table th,
.users-table td {
  text-align: left;
  padding: 0.65rem 0.75rem;
  border-bottom: 1px solid var(--color-border);
  vertical-align: middle;
}
.users-table th {
  font-weight: 600;
  color: var(--color-text-secondary);
}
.users-empty {
  padding: 1.5rem;
  text-align: center;
  color: var(--color-text-muted);
}
.roles-list,
.row-actions,
.users-pagination__buttons,
.users-form__actions {
  display: flex;
  gap: 0.4rem;
  flex-wrap: wrap;
  align-items: center;
}
.users-pagination {
  display: flex;
  justify-content: space-between;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.75rem;
  margin-top: 1rem;
  font-size: 0.875rem;
  color: var(--color-text-muted);
}
.users-form {
  display: flex;
  flex-direction: column;
  gap: 0.85rem;
}
.roles-fieldset {
  border: 1px solid var(--color-border);
  border-radius: 8px;
  padding: 0.75rem;
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}
.role-option {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  cursor: pointer;
}
.users-form__actions {
  justify-content: flex-end;
  margin-top: 0.5rem;
}
@media (max-width: 768px) {
  .users-filters {
    grid-template-columns: 1fr;
  }
}
</style>
