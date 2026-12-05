<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { problemMessage } from '../../../shared/api/problemDetails'
import { hasRole } from '../../../shared/composables/useSession'
import {
  UiAlert,
  UiBadge,
  UiBasePage,
  UiButton,
  UiCard,
  UiDialog,
  UiField,
  UiToast,
} from '../../../shared/components'
import {
  activateAcademicPeriod,
  createAcademicPeriod,
  deleteAcademicPeriod,
  getAcademicPeriods,
  updateAcademicPeriod,
} from '../api/careersApi'
import type { AcademicPeriod } from '../types/careers'

const canManage = computed(() => hasRole('admin', 'department_head'))

const periods = ref<AcademicPeriod[]>([])
const allPeriodsSummary = ref<AcademicPeriod[]>([])
const isLoading = ref(true)
const errorMessage = ref('')
const toast = ref<InstanceType<typeof UiToast> | null>(null)

const searchQuery = ref('')
const statusFilter = ref<'all' | 'active' | 'inactive'>('all')
const currentPage = ref(1)
const totalPages = ref(1)
const totalItems = ref(0)
const pageSize = 10

const activePeriod = computed(() => allPeriodsSummary.value.find((p) => p.isActive) ?? null)
const distinctSchoolYears = computed(
  () => new Set(allPeriodsSummary.value.map((p) => p.schoolYear).filter(Boolean)).size,
)

// Modal crear / editar
const isFormOpen = ref(false)
const isSaving = ref(false)
const editingId = ref<number | null>(null)
const formError = ref('')
const activateOnCreate = ref(true)

const form = reactive({
  code: '',
  name: '',
  startDate: '',
  endDate: '',
  schoolYear: '',
})

// Modal eliminar
const isDeleteOpen = ref(false)
const isDeleting = ref(false)
const deleteTarget = ref<AcademicPeriod | null>(null)
const activatingId = ref<number | null>(null)

async function loadSummary(): Promise<void> {
  try {
    const res = await getAcademicPeriods({ page: 1, pageSize: 100, sort: '-startDate' })
    allPeriodsSummary.value = res.items
  } catch {
    // El error principal se maneja en loadPeriods
  }
}

async function loadPeriods(page = currentPage.value): Promise<void> {
  isLoading.value = true
  errorMessage.value = ''
  try {
    const isActive =
      statusFilter.value === 'active'
        ? true
        : statusFilter.value === 'inactive'
          ? false
          : undefined
    const res = await getAcademicPeriods({
      page,
      pageSize,
      search: searchQuery.value.trim() || undefined,
      isActive,
      sort: '-startDate',
    })
    periods.value = res.items
    currentPage.value = res.page
    totalPages.value = Math.max(1, res.totalPages)
    totalItems.value = res.totalItems
  } catch (err: any) {
    errorMessage.value = problemMessage(err, 'No se pudieron cargar los periodos académicos.')
  } finally {
    isLoading.value = false
  }
}

async function refreshAll(page = currentPage.value): Promise<void> {
  await Promise.all([loadSummary(), loadPeriods(page)])
}

function handleSearch(): void {
  currentPage.value = 1
  void loadPeriods(1)
}

function openCreateModal(): void {
  editingId.value = null
  form.code = ''
  form.name = ''
  form.startDate = ''
  form.endDate = ''
  form.schoolYear = ''
  formError.value = ''
  activateOnCreate.value = !activePeriod.value
  isFormOpen.value = true
}

function openEditModal(period: AcademicPeriod): void {
  editingId.value = period.id
  form.code = period.code
  form.name = period.name
  form.startDate = period.startDate
  form.endDate = period.endDate
  form.schoolYear = period.schoolYear
  formError.value = ''
  activateOnCreate.value = false
  isFormOpen.value = true
}

function validateForm(): string | null {
  const code = form.code.trim().toUpperCase()
  const name = form.name.trim()
  const schoolYear = form.schoolYear.trim()

  if (!code || code.length > 32) {
    return 'La clave del periodo es obligatoria (máximo 32 caracteres).'
  }
  if (!name || name.length > 100) {
    return 'El nombre del periodo es obligatorio (máximo 100 caracteres).'
  }
  if (!form.startDate || !form.endDate) {
    return 'Las fechas de inicio y fin son obligatorias.'
  }
  if (form.startDate > form.endDate) {
    return 'La fecha de fin no puede ser anterior a la fecha de inicio.'
  }
  if (schoolYear && !/^\d{4}-\d{4}$/.test(schoolYear)) {
    return 'El ciclo escolar debe tener el formato YYYY-YYYY (por ejemplo 2025-2026).'
  }
  return null
}

async function handleSave(): Promise<void> {
  const validationError = validateForm()
  if (validationError) {
    formError.value = validationError
    return
  }

  isSaving.value = true
  formError.value = ''
  const payload = {
    code: form.code.trim().toUpperCase(),
    name: form.name.trim(),
    startDate: form.startDate,
    endDate: form.endDate,
    schoolYear: form.schoolYear.trim() || null,
  }

  try {
    if (editingId.value !== null) {
      await updateAcademicPeriod(editingId.value, payload)
      toast.value?.show('Periodo académico actualizado correctamente.')
    } else {
      const created = await createAcademicPeriod(payload)
      if (activateOnCreate.value) {
        await activateAcademicPeriod(created.id)
        toast.value?.show(`Periodo ${created.code} creado y activado como vigente.`)
      } else {
        toast.value?.show(`Periodo ${created.code} creado correctamente.`)
      }
    }
    isFormOpen.value = false
    await refreshAll(1)
  } catch (err: any) {
    formError.value = problemMessage(err, 'No se pudo guardar el periodo académico.')
  } finally {
    isSaving.value = false
  }
}

async function handleActivate(period: AcademicPeriod): Promise<void> {
  if (period.isActive) return
  activatingId.value = period.id
  errorMessage.value = ''
  try {
    await activateAcademicPeriod(period.id)
    toast.value?.show(`Periodo ${period.code} establecido como activo.`)
    await refreshAll(currentPage.value)
  } catch (err: any) {
    errorMessage.value = problemMessage(err, 'No se pudo activar el periodo académico.')
  } finally {
    activatingId.value = null
  }
}

function openDeleteModal(period: AcademicPeriod): void {
  deleteTarget.value = period
  isDeleteOpen.value = true
}

async function confirmDelete(): Promise<void> {
  if (!deleteTarget.value) return
  isDeleting.value = true
  try {
    const code = deleteTarget.value.code
    await deleteAcademicPeriod(deleteTarget.value.id)
    isDeleteOpen.value = false
    deleteTarget.value = null
    toast.value?.show(`Periodo ${code} eliminado.`)
    await refreshAll(currentPage.value)
  } catch (err: any) {
    errorMessage.value = problemMessage(
      err,
      'No se pudo eliminar el periodo porque tiene trámites asociados.',
    )
    isDeleteOpen.value = false
  } finally {
    isDeleting.value = false
  }
}

function formatDate(iso: string): string {
  if (!iso) return '—'
  const parts = iso.split('-')
  if (parts.length !== 3) return iso
  return `${parts[2]}/${parts[1]}/${parts[0]}`
}

onMounted(() => {
  void refreshAll(1)
})
</script>

<template>
  <UiBasePage :fluid="true" class="periods-page">
    <UiToast ref="toast" />

    <header class="exec-header">
      <div class="exec-header__left">
        <div class="exec-eyebrow">
          <span class="exec-badge">CATÁLOGO OFICIAL</span>
          <span class="exec-period">· Calendario Semestral y Ciclo Escolar</span>
        </div>
        <div class="title-row">
          <h1 class="exec-title">Periodos Académicos</h1>
          <UiButton v-if="canManage" variant="primary" size="sm" @click="openCreateModal">
            + Nuevo Periodo
          </UiButton>
        </div>
      </div>

      <div class="kpi-strip">
        <div class="kpi-tile">
          <span class="kpi-label">REGISTRADOS</span>
          <strong class="kpi-value">{{ allPeriodsSummary.length }}</strong>
        </div>
        <div class="kpi-tile kpi-tile--accent">
          <span class="kpi-label">PERIODO ACTIVO</span>
          <strong class="kpi-value">{{ activePeriod ? activePeriod.code : 'Sin activar' }}</strong>
        </div>
        <div class="kpi-tile">
          <span class="kpi-label">CICLOS ESCOLARES</span>
          <strong class="kpi-value">{{ distinctSchoolYears }}</strong>
        </div>
      </div>
    </header>

    <UiAlert v-if="errorMessage" tone="danger">{{ errorMessage }}</UiAlert>

    <UiAlert v-if="!isLoading && !activePeriod" tone="info">
      No hay un periodo académico activo actualmente.
      <template v-if="canManage">
        Registra o activa el periodo vigente para habilitar reportes, seguimiento y nuevas aperturas.
      </template>
      <template v-else>
        Solicita a Jefatura de Vinculación o Administración la activación del periodo vigente.
      </template>
    </UiAlert>

    <UiCard class="table-card">
      <div class="toolbar">
        <input
          v-model="searchQuery"
          type="search"
          class="search-input"
          placeholder="Buscar por clave (ej. AD26) o nombre..."
          @keyup.enter="handleSearch"
        />
        <select v-model="statusFilter" class="filter-select" @change="handleSearch">
          <option value="all">Todos los estados</option>
          <option value="active">Solo activo</option>
          <option value="inactive">Inactivos</option>
        </select>
        <UiButton variant="secondary" size="sm" :disabled="isLoading" @click="handleSearch">
          Buscar
        </UiButton>
      </div>

      <div v-if="isLoading" class="empty-state">Cargando periodos académicos...</div>

      <div v-else-if="periods.length === 0" class="empty-state">
        <p>No se encontraron periodos académicos registrados.</p>
        <UiButton v-if="canManage" variant="primary" size="sm" @click="openCreateModal">
          Registrar primer periodo
        </UiButton>
      </div>

      <div v-else class="table-wrap">
        <table class="data-table">
          <thead>
            <tr>
              <th>Clave</th>
              <th>Nombre del Periodo</th>
              <th>Ciclo Escolar</th>
              <th>Vigencia</th>
              <th>Estado</th>
              <th v-if="canManage" class="col-actions">Acciones</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="period in periods" :key="period.id">
              <td>
                <code class="code-pill">{{ period.code }}</code>
              </td>
              <td>
                <strong>{{ period.name }}</strong>
              </td>
              <td>{{ period.schoolYear }}</td>
              <td>{{ formatDate(period.startDate) }} – {{ formatDate(period.endDate) }}</td>
              <td>
                <UiBadge :tone="period.isActive ? 'success' : 'info'">
                  {{ period.isActive ? 'Activo' : 'Inactivo' }}
                </UiBadge>
              </td>
              <td v-if="canManage" class="col-actions">
                <div class="row-actions">
                  <UiButton
                    v-if="!period.isActive"
                    variant="primary"
                    size="sm"
                    :disabled="activatingId === period.id"
                    @click="handleActivate(period)"
                  >
                    {{ activatingId === period.id ? 'Activando...' : 'Activar' }}
                  </UiButton>
                  <UiButton variant="secondary" size="sm" @click="openEditModal(period)">
                    Editar
                  </UiButton>
                  <UiButton
                    variant="secondary"
                    size="sm"
                    :disabled="period.isActive"
                    :title="period.isActive ? 'Activa otro periodo antes de eliminar el vigente' : 'Eliminar periodo'"
                    @click="openDeleteModal(period)"
                  >
                    Eliminar
                  </UiButton>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <footer v-if="totalPages > 1" class="pagination-bar">
        <span class="pagination-meta">
          Mostrando {{ periods.length }} de {{ totalItems }} periodos · Página {{ currentPage }} de {{ totalPages }}
        </span>
        <div class="pagination-actions">
          <UiButton
            variant="secondary"
            size="sm"
            :disabled="currentPage <= 1 || isLoading"
            @click="loadPeriods(currentPage - 1)"
          >
            Anterior
          </UiButton>
          <UiButton
            variant="secondary"
            size="sm"
            :disabled="currentPage >= totalPages || isLoading"
            @click="loadPeriods(currentPage + 1)"
          >
            Siguiente
          </UiButton>
        </div>
      </footer>
    </UiCard>

    <UiDialog
      v-model="isFormOpen"
      :title="editingId !== null ? 'Editar Periodo Académico' : 'Nuevo Periodo Académico'"
      size="md"
    >
      <form class="period-form" @submit.prevent="handleSave">
        <UiAlert v-if="formError" tone="danger">{{ formError }}</UiAlert>

        <div class="form-grid">
          <UiField label="Clave *" hint="Ej. EJ26, AD26">
            <input
              v-model="form.code"
              type="text"
              maxlength="32"
              required
              placeholder="AD26"
              class="form-input"
            />
          </UiField>

          <UiField label="Ciclo Escolar" hint="Opcional (ej. 2026-2027)">
            <input
              v-model="form.schoolYear"
              type="text"
              maxlength="9"
              placeholder="Autocalculado si se omite"
              class="form-input"
            />
          </UiField>
        </div>

        <UiField label="Nombre del Periodo *" hint="Ej. Agosto - Diciembre 2026">
          <input
            v-model="form.name"
            type="text"
            maxlength="100"
            required
            placeholder="Agosto - Diciembre 2026"
            class="form-input"
          />
        </UiField>

        <div class="form-grid">
          <UiField label="Fecha de Inicio *">
            <input v-model="form.startDate" type="date" required class="form-input" />
          </UiField>
          <UiField label="Fecha de Fin *">
            <input v-model="form.endDate" type="date" required class="form-input" />
          </UiField>
        </div>

        <label v-if="editingId === null" class="activate-checkbox">
          <input v-model="activateOnCreate" type="checkbox" />
          <span>Activar inmediatamente como periodo en curso al guardar</span>
        </label>

        <div class="dialog-actions">
          <UiButton type="button" variant="secondary" :disabled="isSaving" @click="isFormOpen = false">
            Cancelar
          </UiButton>
          <UiButton type="submit" variant="primary" :disabled="isSaving">
            {{ isSaving ? 'Guardando...' : 'Guardar periodo' }}
          </UiButton>
        </div>
      </form>
    </UiDialog>

    <UiDialog v-model="isDeleteOpen" title="Eliminar Periodo Académico" size="sm">
      <div class="delete-body">
        <p>
          ¿Deseas eliminar el periodo <strong>{{ deleteTarget?.code }} · {{ deleteTarget?.name }}</strong>?
          Esta acción fallará si ya tiene trámites o expedientes asociados.
        </p>
        <div class="dialog-actions">
          <UiButton variant="secondary" :disabled="isDeleting" @click="isDeleteOpen = false">
            Cancelar
          </UiButton>
          <UiButton variant="danger" :disabled="isDeleting" @click="confirmDelete">
            {{ isDeleting ? 'Eliminando...' : 'Eliminar' }}
          </UiButton>
        </div>
      </div>
    </UiDialog>
  </UiBasePage>
</template>

<style scoped>
.periods-page {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.exec-header {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  align-items: flex-end;
  gap: 1rem;
}

.exec-eyebrow {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 0.75rem;
  color: var(--color-text-muted);
  margin-bottom: 0.25rem;
}

.exec-badge {
  background: var(--color-surface-muted, #f1f5f9);
  border: 1px solid var(--color-border);
  border-radius: 6px;
  padding: 0.15rem 0.5rem;
  font-weight: 700;
  letter-spacing: 0.04em;
}

.title-row {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
}

.exec-title {
  margin: 0;
  font-size: 1.5rem;
  font-weight: 700;
}

.kpi-strip {
  display: flex;
  gap: 0.75rem;
  flex-wrap: wrap;
}

.kpi-tile {
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: 10px;
  padding: 0.6rem 1rem;
  min-width: 130px;
  display: flex;
  flex-direction: column;
}

.kpi-tile--accent {
  border-color: var(--color-primary, #1b396a);
}

.kpi-label {
  font-size: 0.7rem;
  font-weight: 700;
  color: var(--color-text-muted);
  letter-spacing: 0.04em;
}

.kpi-value {
  font-size: 1.25rem;
  font-weight: 700;
}

.table-card {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.toolbar {
  display: flex;
  gap: 0.75rem;
  flex-wrap: wrap;
  align-items: center;
}

.search-input,
.filter-select,
.form-input {
  border: 1px solid var(--color-border);
  border-radius: 8px;
  padding: 0.5rem 0.75rem;
  background: var(--color-surface);
  color: var(--color-text);
  font-size: 0.875rem;
}

.search-input {
  flex: 1;
  min-width: 220px;
}

.form-input {
  width: 100%;
  box-sizing: border-box;
}

.table-wrap {
  overflow-x: auto;
}

.data-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.875rem;
}

.data-table th,
.data-table td {
  padding: 0.75rem 0.85rem;
  border-bottom: 1px solid var(--color-border);
  text-align: left;
}

.data-table th {
  font-size: 0.75rem;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--color-text-muted);
}

.col-actions {
  text-align: right;
  white-space: nowrap;
}

.row-actions {
  display: inline-flex;
  gap: 0.4rem;
  justify-content: flex-end;
}

.code-pill {
  font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
  font-weight: 700;
  padding: 0.15rem 0.45rem;
  border-radius: 6px;
  background: var(--color-surface-muted, #f1f5f9);
}

.empty-state {
  padding: 2rem 1rem;
  text-align: center;
  color: var(--color-text-muted);
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.75rem;
}

.pagination-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 1rem;
  flex-wrap: wrap;
  padding-top: 0.5rem;
}

.pagination-meta {
  font-size: 0.8rem;
  color: var(--color-text-muted);
}

.pagination-actions {
  display: flex;
  gap: 0.5rem;
}

.period-form,
.delete-body {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
  gap: 0.75rem;
}

.activate-checkbox {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 0.875rem;
  cursor: pointer;
}

.dialog-actions {
  display: flex;
  justify-content: flex-end;
  gap: 0.5rem;
  margin-top: 0.5rem;
}
</style>
