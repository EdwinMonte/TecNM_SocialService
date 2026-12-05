<script setup lang="ts">
import { isAxiosError } from 'axios'
import {
  computed,
  onBeforeUnmount,
  onMounted,
  reactive,
  ref,
  watch,
  watch as watchValidation,
} from 'vue'
import { problemMessage } from '../../../shared/api/problemDetails'
import {
  UiAlert,
  UiBadge,
  UiBasePage,
  UiButton,
  UiCard,
  UiDialog,
  UiField,
  UiFormErrors,
  UiToast,
} from '../../../shared/components'
import { useFormValidation } from '../../../shared/composables/useFormValidation'
import { hasRole } from '../../../shared/composables/useSession'
import { validateFields } from '../../../shared/utils/validationRules'
import {
  createActivityType,
  deleteActivityType,
  getActivityTypes,
  updateActivityType,
  updateActivityTypeStatus,
} from '../api/careersApi'
import type { ActivityAppliesTo, ActivityType } from '../types/careers'

const canWrite = computed(() =>
  hasRole('admin', 'department_head', 'social_service_officer', 'internship_coordinator'),
)

const appliesLabels: Record<ActivityAppliesTo, string> = {
  both: 'Servicio Social y Prácticas',
  social_service: 'Solo Servicio Social',
  internship: 'Solo Prácticas Profesionales',
}

const appliesShortLabels: Record<ActivityAppliesTo, string> = {
  both: 'SS + PP',
  social_service: 'SS',
  internship: 'PP',
}

function getAppliesTone(value: ActivityAppliesTo): 'info' | 'purple' | 'success' {
  if (value === 'both') return 'info'
  if (value === 'social_service') return 'purple'
  return 'success'
}

const items = ref<ActivityType[]>([])
const kpiPool = ref<ActivityType[]>([])
const isLoading = ref(true)
const loadError = ref('')
const toast = ref<InstanceType<typeof UiToast> | null>(null)

// Filtros, autocompletado y paginación estandarizada (10 registros por página)
const searchQuery = ref('')
const appliesFilter = ref<'' | ActivityAppliesTo>('')
const statusFilter = ref<'all' | 'active' | 'inactive'>('all')
const currentPage = ref(1)
const pageSize = 10
const totalItems = ref(0)
const totalPages = ref(1)

const autocompleteSuggestions = ref<ActivityType[]>([])
const isAutocompleteOpen = ref(false)
let searchDebounce: ReturnType<typeof setTimeout> | null = null
let loadSequence = 0
let kpiRafId = 0

const hasActiveFilters = computed(
  () =>
    Boolean(
      searchQuery.value.trim() || appliesFilter.value !== '' || statusFilter.value !== 'all',
    ),
)

// Contadores KPI animados
const animatedStats = reactive({
  total: 0,
  active: 0,
  socialService: 0,
  internship: 0,
})

function updateAnimatedKpis(): void {
  const source = kpiPool.value.length > 0 ? kpiPool.value : items.value
  const targets = {
    total: kpiPool.value.length > 0 ? kpiPool.value.length : totalItems.value,
    active: source.filter((a) => a.isActive).length,
    socialService: source.filter(
      (a) => a.appliesTo === 'social_service' || a.appliesTo === 'both',
    ).length,
    internship: source.filter((a) => a.appliesTo === 'internship' || a.appliesTo === 'both')
      .length,
  }

  if (kpiRafId) {
    cancelAnimationFrame(kpiRafId)
    kpiRafId = 0
  }

  const prefersReduced =
    typeof window !== 'undefined' &&
    typeof window.matchMedia === 'function' &&
    window.matchMedia('(prefers-reduced-motion: reduce)').matches

  if (
    prefersReduced ||
    (animatedStats.total === targets.total &&
      animatedStats.active === targets.active &&
      animatedStats.socialService === targets.socialService &&
      animatedStats.internship === targets.internship)
  ) {
    Object.assign(animatedStats, targets)
    return
  }

  const startValues = { ...animatedStats }
  const duration = 420
  const start = performance.now()

  function tick(now: number): void {
    const progress = Math.min((now - start) / duration, 1)
    const ease = 1 - Math.pow(1 - progress, 4)

    animatedStats.total = Math.round(
      startValues.total + (targets.total - startValues.total) * ease,
    )
    animatedStats.active = Math.round(
      startValues.active + (targets.active - startValues.active) * ease,
    )
    animatedStats.socialService = Math.round(
      startValues.socialService + (targets.socialService - startValues.socialService) * ease,
    )
    animatedStats.internship = Math.round(
      startValues.internship + (targets.internship - startValues.internship) * ease,
    )

    if (progress < 1) {
      kpiRafId = requestAnimationFrame(tick)
    } else {
      kpiRafId = 0
    }
  }

  kpiRafId = requestAnimationFrame(tick)
}

function normalizeText(value: string): string {
  return value
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .trim()
    .toLowerCase()
}

function filterSuggestionsSmart(list: ActivityType[], rawQuery: string): ActivityType[] {
  const q = normalizeText(rawQuery)
  if (!q) return []

  const exactCode = list.filter((item) => normalizeText(item.code) === q)
  if (exactCode.length > 0) return exactCode

  const codePrefix = list.filter((item) => normalizeText(item.code).startsWith(q))
  const nameMatches = list.filter(
    (item) =>
      !normalizeText(item.code).startsWith(q) &&
      (normalizeText(item.name).includes(q) || normalizeText(item.code).includes(q)),
  )
  return [...codePrefix, ...nameMatches]
}

async function loadKpiPool(): Promise<void> {
  try {
    const data = await getActivityTypes({ page: 1, pageSize: 100, sort: 'name' })
    kpiPool.value = data.items || []
    updateAnimatedKpis()
  } catch {
    // El manejo principal de error se realiza en loadActivityTypes
  }
}

async function loadActivityTypes(): Promise<void> {
  const seq = ++loadSequence
  isLoading.value = true
  loadError.value = ''

  try {
    const isActiveParam =
      statusFilter.value === 'active'
        ? true
        : statusFilter.value === 'inactive'
          ? false
          : null

    const data = await getActivityTypes({
      page: currentPage.value,
      pageSize,
      search: searchQuery.value.trim() || undefined,
      appliesTo: appliesFilter.value || undefined,
      isActive: isActiveParam,
      sort: 'name',
    })

    if (seq !== loadSequence) return

    items.value = data.items || []
    totalItems.value = data.totalItems ?? items.value.length
    totalPages.value = Math.max(
      1,
      data.totalPages || Math.ceil((data.totalItems || 0) / pageSize),
    )
    updateAnimatedKpis()
  } catch (err) {
    if (seq !== loadSequence) return
    items.value = []
    totalItems.value = 0
    totalPages.value = 1
    loadError.value = problemMessage(
      err,
      'No se pudo cargar el catálogo de tipos de actividad.',
    )
  } finally {
    if (seq === loadSequence) {
      isLoading.value = false
    }
  }
}

async function syncCatalog(): Promise<void> {
  await Promise.all([loadKpiPool(), loadActivityTypes()])
}

function updateSuggestions(query: string): void {
  const q = query.trim()
  if (!q) {
    autocompleteSuggestions.value = []
    isAutocompleteOpen.value = false
    return
  }

  const pool = kpiPool.value.length > 0 ? kpiPool.value : items.value
  autocompleteSuggestions.value = filterSuggestionsSmart(pool, q).slice(0, 6)
  isAutocompleteOpen.value = autocompleteSuggestions.value.length > 0
}

function handleSearchInput(): void {
  if (searchDebounce) clearTimeout(searchDebounce)
  searchDebounce = setTimeout(() => {
    currentPage.value = 1
    updateSuggestions(searchQuery.value)
    void loadActivityTypes()
  }, 280)
}

function selectSuggestion(item: ActivityType): void {
  if (searchDebounce) clearTimeout(searchDebounce)
  searchQuery.value = item.code
  isAutocompleteOpen.value = false
  currentPage.value = 1
  void loadActivityTypes()
}

function clearSearch(): void {
  if (searchDebounce) clearTimeout(searchDebounce)
  searchQuery.value = ''
  autocompleteSuggestions.value = []
  isAutocompleteOpen.value = false
  currentPage.value = 1
  void loadActivityTypes()
}

function resetAllFilters(): void {
  if (searchDebounce) clearTimeout(searchDebounce)
  searchQuery.value = ''
  appliesFilter.value = ''
  statusFilter.value = 'all'
  autocompleteSuggestions.value = []
  isAutocompleteOpen.value = false
  currentPage.value = 1
  void loadActivityTypes()
}

function handleSearchFocus(): void {
  if (searchQuery.value.trim().length > 0 && autocompleteSuggestions.value.length > 0) {
    isAutocompleteOpen.value = true
  }
}

function handleSearchBlur(): void {
  setTimeout(() => {
    isAutocompleteOpen.value = false
  }, 180)
}

function toggleAppliesKpi(scope: 'social_service' | 'internship'): void {
  appliesFilter.value = appliesFilter.value === scope ? '' : scope
}

watch([statusFilter, appliesFilter], () => {
  currentPage.value = 1
  void loadActivityTypes()
})

watch(currentPage, () => {
  void loadActivityTypes()
})

const quickCodeList = computed(() => (kpiPool.value.length > 0 ? kpiPool.value : items.value))

// Modal de Creación / Edición
const dialogOpen = ref(false)
const isEditing = ref(false)
const editingId = ref<number | null>(null)
const isSaving = ref(false)
const formError = ref('')

const form = reactive<{
  code: string
  name: string
  appliesTo: ActivityAppliesTo
  description: string
}>({
  code: '',
  name: '',
  appliesTo: 'both',
  description: '',
})

const dialogTitle = computed(() =>
  isEditing.value ? 'Editar Tipo de Actividad' : 'Registrar Nuevo Tipo de Actividad',
)

const activityValidation = useFormValidation(() =>
  validateFields(
    {
      code: form.code.trim().toUpperCase(),
      name: form.name,
      appliesTo: form.appliesTo,
      description: form.description,
    },
    {
      code: {
        required: true,
        max: 32,
        pattern: /^[A-Z0-9_-]+$/,
        message: 'Usa mayúsculas, números, guiones o guiones bajos (1 a 32 caracteres).',
      },
      name: { required: true, max: 150 },
      appliesTo: { required: true, choices: ['both', 'social_service', 'internship'] },
      description: { max: 500 },
    },
  ),
)

watchValidation(dialogOpen, () => activityValidation.reset())

function openCreateModal(): void {
  isEditing.value = false
  editingId.value = null
  form.code = ''
  form.name = ''
  form.appliesTo = 'both'
  form.description = ''
  formError.value = ''
  dialogOpen.value = true
}

function openEditModal(item: ActivityType): void {
  isEditing.value = true
  editingId.value = item.id
  form.code = item.code
  form.name = item.name
  form.appliesTo = item.appliesTo
  form.description = item.description ?? ''
  formError.value = ''
  dialogOpen.value = true
}

async function handleSave(): Promise<void> {
  if (isSaving.value) return
  if (!activityValidation.validate()) return

  formError.value = ''
  isSaving.value = true

  const code = form.code.trim().toUpperCase()
  const payload = {
    code,
    name: form.name.trim(),
    appliesTo: form.appliesTo,
    description: form.description.trim() || null,
  }

  try {
    if (isEditing.value && editingId.value !== null) {
      await updateActivityType(editingId.value, payload)
      toast.value?.show(`Tipo de actividad "${code}" actualizado correctamente.`)
    } else {
      await createActivityType(payload)
      toast.value?.show(`Tipo de actividad "${code}" registrado exitosamente.`)
    }

    dialogOpen.value = false
    await syncCatalog()
  } catch (error) {
    activityValidation.apply(error, 'No se pudo guardar el tipo de actividad.')
    formError.value = problemMessage(error, 'No se pudo guardar el tipo de actividad.')
  } finally {
    isSaving.value = false
  }
}

// Toggle de estado Activo / Inactivo
const togglingId = ref<number | null>(null)

async function handleToggleStatus(item: ActivityType): Promise<void> {
  if (togglingId.value !== null) return
  togglingId.value = item.id
  const nextStatus = !item.isActive

  try {
    await updateActivityTypeStatus(item.id, nextStatus)
    toast.value?.show(
      `Actividad "${item.code}" ${nextStatus ? 'habilitada' : 'desactivada'} correctamente.`,
    )
    await syncCatalog()
  } catch (error) {
    toast.value?.show(problemMessage(error, 'No fue posible cambiar el estado del registro.'))
  } finally {
    togglingId.value = null
  }
}

// Modal de Confirmación de Baja
const deleteDialogOpen = ref(false)
const itemToDelete = ref<ActivityType | null>(null)
const deleteError = ref('')
const isDeleting = ref(false)

function openDeleteModal(item: ActivityType): void {
  itemToDelete.value = item
  deleteError.value = ''
  deleteDialogOpen.value = true
}

async function handleConfirmDelete(): Promise<void> {
  if (!itemToDelete.value || isDeleting.value) return

  isDeleting.value = true
  deleteError.value = ''

  try {
    const removedCode = itemToDelete.value.code
    await deleteActivityType(itemToDelete.value.id)
    deleteDialogOpen.value = false
    if (items.value.length === 1 && currentPage.value > 1) {
      currentPage.value--
    }
    toast.value?.show(`Tipo de actividad "${removedCode}" eliminado del catálogo.`)
    await syncCatalog()
  } catch (error) {
    if (isAxiosError(error) && error.response?.status === 409) {
      deleteError.value =
        'No se puede eliminar este tipo de actividad porque ya está vinculado a trámites registrados. Puedes desactivarlo desde la tabla.'
    } else {
      deleteError.value = problemMessage(
        error,
        'Ocurrió un error al eliminar el tipo de actividad.',
      )
    }
  } finally {
    isDeleting.value = false
  }
}

onBeforeUnmount(() => {
  if (searchDebounce) clearTimeout(searchDebounce)
  if (kpiRafId) cancelAnimationFrame(kpiRafId)
  loadSequence++
})

onMounted(async () => {
  await syncCatalog()
})
</script>

<template>
  <UiBasePage :fluid="true" class="fullscreen-page">
    <!-- Encabezado Ejecutivo Compacto con 4 KPIs Interactivos -->
    <header class="exec-header">
      <div class="exec-header__left">
        <div class="exec-eyebrow">
          <span class="exec-badge">CATÁLOGO OFICIAL DE ACTIVIDADES VINCULADAS</span>
          <span class="exec-period">· Clasificación SGC &amp; Reportes · Plantel 05DIT0001V</span>
        </div>
        <div class="title-row">
          <h1 class="exec-title">Catálogo de Tipos de Actividad</h1>
          <div class="header-actions">
            <UiButton variant="secondary" size="sm" :disabled="isLoading" @click="syncCatalog">
              Sincronizar
            </UiButton>
            <UiButton v-if="canWrite" variant="primary" size="sm" @click="openCreateModal">
              + Nuevo Tipo
            </UiButton>
          </div>
        </div>
      </div>

      <!-- 4 KPIs interactivos con superficie neutra y borde dorado activo -->
      <div class="exec-kpis" aria-label="Indicadores de tipos de actividad">
        <button
          type="button"
          class="mini-kpi"
          :class="{ 'mini-kpi--active': statusFilter === 'all' && appliesFilter === '' }"
          @click="resetAllFilters"
        >
          <span class="mini-kpi__label">Registrados</span>
          <strong class="mini-kpi__value">{{ animatedStats.total }}</strong>
        </button>

        <button
          type="button"
          class="mini-kpi mini-kpi--emerald"
          :class="{ 'mini-kpi--active': statusFilter === 'active' }"
          @click="statusFilter = statusFilter === 'active' ? 'all' : 'active'"
        >
          <span class="mini-kpi__label">Habilitados</span>
          <strong class="mini-kpi__value">{{ animatedStats.active }}</strong>
        </button>

        <button
          type="button"
          class="mini-kpi mini-kpi--navy"
          :class="{ 'mini-kpi--active': appliesFilter === 'social_service' }"
          @click="toggleAppliesKpi('social_service')"
        >
          <span class="mini-kpi__label">Servicio Social</span>
          <strong class="mini-kpi__value">{{ animatedStats.socialService }}</strong>
        </button>

        <button
          type="button"
          class="mini-kpi mini-kpi--gold"
          :class="{ 'mini-kpi--active': appliesFilter === 'internship' }"
          @click="toggleAppliesKpi('internship')"
        >
          <span class="mini-kpi__label">Prácticas Prof.</span>
          <strong class="mini-kpi__value">{{ animatedStats.internship }}</strong>
        </button>
      </div>
    </header>

    <UiAlert v-if="loadError" tone="danger" class="compact-alert">
      <div class="error-row">
        <span>{{ loadError }}</span>
        <UiButton variant="secondary" size="sm" @click="syncCatalog">Reintentar</UiButton>
      </div>
    </UiAlert>

    <!-- Área Principal en 2 Columnas a Pantalla Completa -->
    <div class="workspace-grid">
      <!-- Columna Izquierda: Tabla Paginada y Filtros -->
      <UiCard class="tray-card">
        <div class="filters-bar">
          <!-- Buscador con Autocompletado -->
          <div class="search-box">
            <label class="filter-label" for="activity-types-search-input">
              Buscar por Clave Oficial o Nombre de Actividad
            </label>
            <div class="autocomplete-container">
              <div class="input-wrapper">
                <svg
                  viewBox="0 0 24 24"
                  aria-hidden="true"
                  class="search-icon"
                  width="15"
                  height="15"
                  stroke="currentColor"
                  stroke-width="2"
                  fill="none"
                >
                  <circle cx="11" cy="11" r="8" />
                  <line x1="21" y1="21" x2="16.65" y2="16.65" />
                </svg>
                <input
                  id="activity-types-search-input"
                  v-model="searchQuery"
                  type="search"
                  class="modern-input"
                  placeholder="Ej. ACT-TI, Desarrollo de Software, Mantenimiento..."
                  aria-label="Buscar tipo de actividad por clave o nombre"
                  autocomplete="off"
                  @input="handleSearchInput"
                  @focus="handleSearchFocus"
                  @blur="handleSearchBlur"
                  @keyup.enter="isAutocompleteOpen = false; currentPage = 1; loadActivityTypes()"
                />
                <button
                  v-if="searchQuery"
                  type="button"
                  class="clear-search-btn"
                  aria-label="Limpiar búsqueda"
                  @click="clearSearch"
                >
                  ✕
                </button>
              </div>

              <!-- Sugerencias Autocomplete -->
              <div
                v-if="isAutocompleteOpen && autocompleteSuggestions.length > 0"
                class="suggestions-dropdown"
                role="listbox"
              >
                <div
                  v-for="suggestion in autocompleteSuggestions"
                  :key="suggestion.id"
                  class="suggestion-item"
                  role="option"
                  @mousedown.prevent="selectSuggestion(suggestion)"
                >
                  <div class="suggestion-left">
                    <span class="suggestion-code">{{ suggestion.code }}</span>
                    <span class="suggestion-name">{{ suggestion.name }}</span>
                  </div>
                  <div class="suggestion-right">
                    <span class="suggestion-scope">
                      {{ appliesShortLabels[suggestion.appliesTo] }}
                    </span>
                    <UiBadge :tone="suggestion.isActive ? 'success' : 'danger'">
                      {{ suggestion.isActive ? 'Activo' : 'Inactivo' }}
                    </UiBadge>
                  </div>
                </div>
              </div>
            </div>
          </div>

          <!-- Filtro de Proceso / Alcance -->
          <div class="scope-box">
            <label class="filter-label" for="activity-types-scope-select">Proceso aplicable</label>
            <div class="select-wrapper">
              <select
                id="activity-types-scope-select"
                v-model="appliesFilter"
                class="modern-select"
                aria-label="Filtrar por proceso aplicable"
              >
                <option value="">Todos los procesos</option>
                <option value="both">Servicio Social y Prácticas</option>
                <option value="social_service">Servicio Social (incluye ambos)</option>
                <option value="internship">Prácticas Prof. (incluye ambos)</option>
              </select>
            </div>
          </div>

          <!-- Pestañas de Estatus -->
          <div class="toolbar-right">
            <span class="filter-label">Estatus</span>
            <div class="status-tabs-row">
              <div class="status-tabs" role="tablist" aria-label="Filtrar actividades por estado">
                <button
                  type="button"
                  class="status-tab"
                  :class="{ 'status-tab--active': statusFilter === 'all' }"
                  @click="statusFilter = 'all'"
                >
                  Todos
                </button>
                <button
                  type="button"
                  class="status-tab"
                  :class="{ 'status-tab--active': statusFilter === 'active' }"
                  @click="statusFilter = 'active'"
                >
                  Activos
                </button>
                <button
                  type="button"
                  class="status-tab"
                  :class="{ 'status-tab--active': statusFilter === 'inactive' }"
                  @click="statusFilter = 'inactive'"
                >
                  Inactivos
                </button>
              </div>

              <UiButton
                v-if="hasActiveFilters"
                variant="secondary"
                size="sm"
                @click="resetAllFilters"
              >
                Limpiar
              </UiButton>
            </div>
          </div>
        </div>

        <!-- Tabla con scroll interno y encabezados fijos -->
        <div class="tray-table-wrap" role="region" aria-label="Catálogo de Tipos de Actividad">
          <table class="tray-table">
            <thead>
              <tr>
                <th scope="col">CLAVE OFICIAL</th>
                <th scope="col">TIPO DE ACTIVIDAD &amp; DESCRIPCIÓN</th>
                <th scope="col">ALCANCE DE PROCESO</th>
                <th scope="col">ESTADO</th>
                <th scope="col" class="th-actions">ACCIONES</th>
              </tr>
            </thead>
            <TransitionGroup name="tray-row" tag="tbody">
              <tr v-if="isLoading" key="loading">
                <td colspan="5" class="empty-cell">Cargando catálogo de tipos de actividad…</td>
              </tr>
              <tr v-else-if="items.length === 0" key="empty">
                <td colspan="5" class="empty-cell">
                  <div class="empty-catalog">
                    <p>
                      {{
                        hasActiveFilters
                          ? 'No se encontraron tipos de actividad con los filtros seleccionados.'
                          : 'Aún no hay tipos de actividad registrados en el catálogo.'
                      }}
                    </p>
                    <UiButton
                      v-if="hasActiveFilters"
                      variant="secondary"
                      size="sm"
                      @click="resetAllFilters"
                    >
                      Restablecer filtros
                    </UiButton>
                    <UiButton
                      v-else-if="canWrite"
                      variant="primary"
                      size="sm"
                      @click="openCreateModal"
                    >
                      + Registrar primer tipo de actividad
                    </UiButton>
                  </div>
                </td>
              </tr>
              <tr v-for="row in items" :key="row.id" class="tray-tr">
                <td>
                  <span class="code-pill">{{ row.code }}</span>
                </td>

                <td>
                  <div class="cell-program">
                    <strong>{{ row.name }}</strong>
                    <span>
                      {{
                        row.description ||
                        'Clasificación estándar empleada en apertura de trámites e indicadores SGC.'
                      }}
                    </span>
                  </div>
                </td>

                <td>
                  <UiBadge :tone="getAppliesTone(row.appliesTo)">
                    {{ appliesLabels[row.appliesTo] || row.appliesTo }}
                  </UiBadge>
                </td>

                <td>
                  <UiBadge :tone="row.isActive ? 'success' : 'danger'">
                    {{ row.isActive ? 'Activo' : 'Inactivo' }}
                  </UiBadge>
                </td>

                <td class="td-actions">
                  <div v-if="canWrite" class="row-actions">
                    <UiButton variant="secondary" size="sm" @click="openEditModal(row)">
                      Editar
                    </UiButton>
                    <UiButton
                      variant="secondary"
                      size="sm"
                      :disabled="togglingId === row.id"
                      @click="handleToggleStatus(row)"
                    >
                      {{ row.isActive ? 'Desactivar' : 'Activar' }}
                    </UiButton>
                    <UiButton variant="danger" size="sm" @click="openDeleteModal(row)">
                      Baja
                    </UiButton>
                  </div>
                  <span v-else class="readonly-pill">Solo lectura</span>
                </td>
              </tr>
            </TransitionGroup>
          </table>
        </div>

        <!-- Barra de Paginación Estandarizada (10 registros por página) -->
        <footer class="pagination-bar">
          <span class="pagination-info">
            Mostrando <strong>{{ items.length }}</strong> de
            <strong>{{ totalItems }}</strong> tipos de actividad · Página
            <strong>{{ currentPage }}</strong> de <strong>{{ totalPages }}</strong>
          </span>

          <div class="pagination-controls">
            <UiButton
              variant="secondary"
              size="sm"
              :disabled="currentPage <= 1 || isLoading"
              @click="currentPage--"
            >
              Anterior
            </UiButton>
            <UiButton
              variant="secondary"
              size="sm"
              :disabled="currentPage >= totalPages || isLoading"
              @click="currentPage++"
            >
              Siguiente
            </UiButton>
          </div>
        </footer>
      </UiCard>

      <!-- Columna Derecha: Alcance Estadístico y Filtro Rápido por Clave -->
      <aside class="right-stack">
        <UiCard class="side-card">
          <div class="side-card__head">
            <div class="side-card__title-group">
              <svg viewBox="0 0 24 24" aria-hidden="true" class="side-card__icon">
                <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" />
                <path d="m9 12 2 2 4-4" />
              </svg>
              <h2 class="side-card__title">CRITERIOS DE CLASIFICACIÓN</h2>
            </div>
            <span class="official-tag">SGC / 911</span>
          </div>

          <div class="rules-stack">
            <article class="rule-card">
              <div class="rule-card__top">
                <span class="rule-badge rule-badge--navy">TRAZABILIDAD ANALÍTICA</span>
                <strong class="rule-pct">Ciclo Escolar</strong>
              </div>
              <h3 class="rule-title">Agrupación en reportes y tableros</h3>
              <p class="rule-desc">
                Los tipos activos alimentan las listas de selección en trámites y desglosan el
                impacto técnico y comunitario en Estadístico Semestral y Ciclo Escolar.
              </p>
            </article>

            <article class="rule-card">
              <div class="rule-card__top">
                <span class="rule-badge rule-badge--gold">INTEGRIDAD HISTÓRICA</span>
                <strong class="rule-pct rule-pct--gold">Protección FK</strong>
              </div>
              <h3 class="rule-title">Desactivación sin perder historial</h3>
              <p class="rule-desc">
                Las claves asociadas a expedientes existentes conservan su vínculo; desactívalas
                cuando ya no deban ofrecerse en nuevas aperturas.
              </p>
            </article>
          </div>
        </UiCard>

        <UiCard class="side-card side-card--codes">
          <div class="side-card__head">
            <h2 class="side-card__title">CLAVES REGISTRADAS</h2>
            <span class="side-card__meta">Filtro rápido</span>
          </div>

          <div v-if="quickCodeList.length === 0" class="side-empty">
            Sin claves cargadas todavía.
          </div>
          <div v-else class="quick-codes">
            <button
              v-for="item in quickCodeList"
              :key="item.id"
              type="button"
              class="code-chip-btn"
              :class="{ 'code-chip-btn--selected': searchQuery.toUpperCase() === item.code }"
              @click="
                searchQuery = searchQuery.toUpperCase() === item.code ? '' : item.code;
                currentPage = 1;
                loadActivityTypes()
              "
            >
              <span class="code-chip-btn__sigla">{{ item.code }}</span>
              <span class="code-chip-btn__name">{{ item.name }}</span>
              <span class="code-chip-btn__cr">{{ appliesShortLabels[item.appliesTo] }}</span>
            </button>
          </div>
        </UiCard>
      </aside>
    </div>

    <!-- Modal de Creación / Edición -->
    <UiDialog v-model="dialogOpen" :title="dialogTitle" size="md">
      <form novalidate class="dialog-form" @submit.prevent="handleSave">
        <UiAlert
          v-if="formError && !activityValidation.hasErrors.value"
          tone="danger"
          title="No se pudo guardar el registro"
        >
          {{ formError }}
        </UiAlert>

        <UiFormErrors :validation="activityValidation" />

        <div class="dialog-section-box">
          <div class="dialog-section-head">
            <span class="dialog-section-tag">IDENTIFICACIÓN Y ALCANCE</span>
            <span class="dialog-section-meta">Campos obligatorios *</span>
          </div>

          <div class="dialog-grid-2">
            <UiField
              v-model="form.code"
              label="Clave Oficial"
              hint="Mayúsculas, números o guion (1–32)"
              placeholder="Ej. ACT-TI"
              required
              v-bind="activityValidation.field('code', 'Clave Oficial')"
            />

            <UiField
              v-model="form.appliesTo"
              label="Proceso Aplicable"
              as="select"
              hint="Trámites donde se habilita"
              required
              v-bind="activityValidation.field('appliesTo', 'Proceso Aplicable')"
            >
              <template #options>
                <option value="both">Servicio Social y Prácticas</option>
                <option value="social_service">Solo Servicio Social</option>
                <option value="internship">Solo Prácticas Profesionales</option>
              </template>
            </UiField>
          </div>

          <UiField
            v-model="form.name"
            label="Nombre del Tipo de Actividad"
            placeholder="Ej. Desarrollo de Software y Soluciones TI"
            required
            v-bind="activityValidation.field('name', 'Nombre del Tipo de Actividad')"
          />
        </div>

        <div class="dialog-section-box">
          <div class="dialog-section-head">
            <span class="dialog-section-tag">DETALLE OPERATIVO</span>
            <span class="dialog-section-meta">Opcional</span>
          </div>

          <UiField
            v-model="form.description"
            label="Descripción de Actividades"
            as="textarea"
            placeholder="Describe brevemente qué actividades comprende esta categoría..."
            v-bind="activityValidation.field('description', 'Descripción Operativa')"
          />
        </div>
      </form>

      <template #actions>
        <UiButton variant="secondary" size="sm" :disabled="isSaving" @click="dialogOpen = false">
          Cancelar
        </UiButton>
        <UiButton variant="primary" size="sm" :loading="isSaving" @click="handleSave">
          {{ isEditing ? 'Guardar Cambios' : 'Registrar Tipo' }}
        </UiButton>
      </template>
    </UiDialog>

    <!-- Modal de Confirmación de Baja -->
    <UiDialog v-model="deleteDialogOpen" title="Confirmar Baja de Tipo de Actividad" size="sm">
      <UiAlert v-if="deleteError" tone="danger" title="Operación restringida">
        {{ deleteError }}
      </UiAlert>

      <p v-if="itemToDelete" class="delete-confirm-copy">
        ¿Confirmas eliminar del catálogo el tipo de actividad
        <strong>{{ itemToDelete.name }} ({{ itemToDelete.code }})</strong>? Si únicamente deseas
        ocultarlo para nuevas aperturas, usa la opción <strong>Desactivar</strong>.
      </p>

      <template #actions>
        <UiButton
          variant="secondary"
          size="sm"
          :disabled="isDeleting"
          @click="deleteDialogOpen = false"
        >
          Cancelar
        </UiButton>
        <UiButton
          variant="danger"
          size="sm"
          :loading="isDeleting"
          @click="handleConfirmDelete"
        >
          Confirmar Baja
        </UiButton>
      </template>
    </UiDialog>

    <UiToast ref="toast" />
  </UiBasePage>
</template>

<style scoped>
/* Estructura a pantalla completa (100dvh) sin scroll exterior */
.fullscreen-page {
  display: flex;
  flex-direction: column;
  height: 100%;
  max-height: 100%;
  min-height: 0;
  overflow: hidden;
  padding: 2px 2px 0 !important;
}

.exec-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.85rem;
  margin-bottom: 0.65rem;
  flex-wrap: wrap;
  flex-shrink: 0;
}

.exec-header__left {
  flex: 1;
  min-width: 280px;
}

.exec-eyebrow {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  margin-bottom: 0.15rem;
  flex-wrap: wrap;
}

.exec-badge {
  font-size: 0.65rem;
  font-weight: 800;
  letter-spacing: 0.06em;
  padding: 0.14rem 0.5rem;
  border-radius: 5px;
  background: var(--color-accent-light);
  color: var(--color-accent);
  border: 1px solid color-mix(in srgb, var(--color-accent) 40%, transparent);
}

.exec-period {
  font-size: 0.74rem;
  font-weight: 600;
  color: var(--color-text-secondary);
}

.title-row {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
}

.exec-title {
  font-size: 1.22rem;
  font-weight: 800;
  margin: 0;
  color: var(--color-text-primary);
  letter-spacing: -0.015em;
  line-height: 1.2;
}

.header-actions {
  display: flex;
  align-items: center;
  gap: 0.4rem;
}

.compact-alert {
  margin-bottom: 0.6rem;
  flex-shrink: 0;
}

.error-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  flex-wrap: wrap;
}

/* 4 KPIs con superficie neutra y borde dorado activo */
.exec-kpis {
  display: flex;
  gap: 0.5rem;
  flex-wrap: wrap;
}

.mini-kpi {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  padding: 0.42rem 0.85rem;
  min-width: 108px;
  border-radius: 8px;
  border: 1px solid var(--color-border-medium);
  background: var(--color-surface-white);
  color: var(--color-text-primary);
  cursor: pointer;
  transition:
    background-color 180ms ease,
    border-color 180ms ease,
    box-shadow 180ms ease;
}

.mini-kpi:hover {
  background: var(--secondary-hover);
  border-color: color-mix(in srgb, var(--color-accent) 70%, var(--color-border-medium));
}

.mini-kpi__label {
  font-size: 0.65rem;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--color-text-secondary);
}

.mini-kpi__value {
  font-size: 1.18rem;
  font-weight: 800;
  color: var(--color-text-primary);
  line-height: 1.15;
  font-variant-numeric: tabular-nums;
}

.mini-kpi--emerald .mini-kpi__value {
  color: var(--color-success);
}

.mini-kpi--gold .mini-kpi__value {
  color: var(--color-warning);
}

.mini-kpi--navy .mini-kpi__value {
  color: var(--color-info);
}

.mini-kpi--active {
  background: var(--kpi-active-bg);
  border-color: var(--color-accent) !important;
  box-shadow: 0 0 0 1px var(--color-accent) !important;
}

/* Grid Principal de 2 Columnas a Pantalla Completa */
.workspace-grid {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 295px;
  gap: 0.75rem;
  flex: 1;
  min-height: 0;
}

.tray-card {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-height: 0;
  padding: 12px 16px !important;
  border: 1px solid var(--color-border);
  background: var(--color-surface-white);
}

/* Barra de filtros */
.filters-bar {
  display: flex;
  gap: 0.7rem;
  flex-wrap: wrap;
  align-items: flex-end;
  margin-bottom: 0.6rem;
  padding: 0.55rem 0.75rem;
  border-radius: 8px;
  background: var(--surface-toolbar);
  border: 1px solid var(--color-border);
  flex-shrink: 0;
}

.search-box {
  flex: 1.5;
  min-width: 220px;
  display: flex;
  flex-direction: column;
  gap: 0.22rem;
}

.scope-box {
  min-width: 195px;
  display: flex;
  flex-direction: column;
  gap: 0.22rem;
}

.toolbar-right {
  display: flex;
  flex-direction: column;
  gap: 0.22rem;
}

.status-tabs-row {
  display: flex;
  align-items: center;
  gap: 0.45rem;
}

.filter-label {
  font-size: 0.72rem;
  font-weight: 600;
  color: var(--color-text-secondary);
}

.input-wrapper,
.select-wrapper {
  position: relative;
  display: flex;
  align-items: center;
  width: 100%;
}

.search-icon {
  position: absolute;
  left: 0.75rem;
  color: var(--color-text-secondary);
  pointer-events: none;
  z-index: 2;
}

input.modern-input,
select.modern-select {
  width: 100%;
  min-height: 34px;
  height: 34px;
  border-radius: 7px;
  border: 1px solid var(--input-border) !important;
  background: var(--input-bg) !important;
  font-size: 0.81rem;
  color: var(--color-text-primary) !important;
  outline: none;
  box-sizing: border-box;
  transition:
    border-color 160ms ease,
    background-color 160ms ease,
    box-shadow 160ms ease;
}

input.modern-input {
  padding: 0 2rem 0 2.35rem !important;
}

select.modern-select {
  padding: 0 0.65rem !important;
  cursor: pointer;
}

input.modern-input::-webkit-search-cancel-button,
input.modern-input::-webkit-search-decoration {
  -webkit-appearance: none;
  appearance: none;
  display: none;
}

input.modern-input:hover,
select.modern-select:hover {
  border-color: var(--color-gray-400) !important;
}

input.modern-input:focus,
select.modern-select:focus {
  border-color: var(--color-border-focus) !important;
  box-shadow: 0 0 0 2px color-mix(in srgb, var(--color-border-focus) 22%, transparent);
}

.autocomplete-container {
  position: relative;
  width: 100%;
}

.clear-search-btn {
  position: absolute;
  right: 0.55rem;
  background: transparent;
  border: none;
  color: var(--color-primary);
  cursor: pointer;
  font-size: 0.85rem;
  font-weight: 800;
  padding: 0.2rem 0.3rem;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  border-radius: 4px;
  transition:
    background-color 140ms ease,
    color 140ms ease;
}

.clear-search-btn:hover {
  color: var(--color-primary-hover);
  background: var(--color-primary-subtle);
}

.suggestions-dropdown {
  position: absolute;
  top: calc(100% + 4px);
  left: 0;
  right: 0;
  background: var(--floating-bg);
  border: 1px solid var(--floating-border);
  border-radius: 8px;
  box-shadow: var(--floating-shadow);
  z-index: 999;
  max-height: 220px;
  overflow-y: auto;
  box-sizing: border-box;
}

.suggestion-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem;
  padding: 0.45rem 0.75rem;
  cursor: pointer;
  border-bottom: 1px solid var(--color-border-light);
  transition: background-color 140ms ease;
}

.suggestion-item:last-child {
  border-bottom: none;
}

.suggestion-item:hover {
  background: var(--color-primary-subtle);
}

.suggestion-left {
  display: flex;
  flex-direction: column;
  gap: 0.08rem;
  min-width: 0;
}

.suggestion-code {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-weight: 700;
  font-size: 0.78rem;
  color: var(--color-info-text);
}

.suggestion-name {
  font-size: 0.8rem;
  color: var(--color-text-primary);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.suggestion-right {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  flex-shrink: 0;
}

.suggestion-scope {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.7rem;
  font-weight: 700;
  color: var(--color-text-secondary);
}

/* Pestañas de Estatus */
.status-tabs {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  padding: 3px;
  height: 34px;
  border-radius: 7px;
  background: var(--input-bg);
  border: 1px solid var(--input-border);
}

.status-tab {
  min-height: 26px !important;
  height: 26px;
  padding: 0 10px;
  border: 1px solid transparent;
  border-radius: 5px;
  background: transparent;
  color: var(--color-text-secondary);
  font-size: 0.75rem;
  font-weight: 600;
  cursor: pointer;
  transition:
    background-color 150ms ease,
    color 150ms ease,
    border-color 150ms ease;
}

.status-tab:hover {
  color: var(--color-text-primary);
  background: var(--secondary-hover);
}

.status-tab--active {
  background: var(--color-primary);
  color: var(--color-white);
  border-color: var(--color-accent);
}

/* Tabla con scroll interno y encabezados fijos */
.tray-table-wrap {
  flex: 1;
  min-height: 0;
  overflow: auto;
  margin: 0 -16px;
  border-top: 1px solid var(--color-border);
}

.tray-table {
  width: 100%;
  border-collapse: collapse;
  text-align: left;
  white-space: normal;
}

.tray-table th {
  padding: 7px 14px;
  font-size: 0.68rem;
  font-weight: 700;
  letter-spacing: 0.05em;
  text-transform: uppercase;
  background: var(--surface-table-head);
  color: var(--color-text-secondary);
  border-bottom: 1px solid var(--color-border-medium);
  position: sticky;
  top: 0;
  z-index: 1;
}

.tray-table td {
  padding: 7px 14px;
  font-size: 0.8rem;
  vertical-align: middle;
  border-bottom: 1px solid var(--color-border-light);
}

.tray-tr {
  transition: background-color 150ms ease;
}

.tray-tr:hover {
  background: var(--color-primary-subtle);
}

.code-pill {
  display: inline-block;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.74rem;
  font-weight: 800;
  padding: 0.14rem 0.5rem;
  border-radius: 5px;
  background: var(--color-info-badge);
  color: var(--color-info-text);
  border: 1px solid var(--color-info-border);
}

.cell-program {
  display: flex;
  flex-direction: column;
  gap: 0.12rem;
}

.cell-program strong {
  font-size: 0.82rem;
  font-weight: 600;
  color: var(--color-text-primary);
}

.cell-program span {
  font-size: 0.73rem;
  color: var(--color-text-secondary);
  line-height: 1.35;
}

.th-actions,
.td-actions {
  width: 215px;
  text-align: center;
  white-space: nowrap;
}

.row-actions {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 0.35rem;
}

.readonly-pill {
  font-size: 0.74rem;
  font-weight: 600;
  color: var(--color-text-secondary);
}

.empty-cell {
  padding: 2rem 1rem !important;
  text-align: center;
  color: var(--color-text-secondary);
}

.empty-catalog {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.6rem;
}

.pagination-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.75rem;
  padding-top: 0.6rem;
  margin-top: auto;
  border-top: 1px solid var(--color-border);
  flex-wrap: wrap;
  flex-shrink: 0;
}

.pagination-info {
  font-size: 0.78rem;
  color: var(--color-text-secondary);
}

.pagination-controls {
  display: flex;
  gap: 0.4rem;
}

/* Columna Derecha Compacta */
.right-stack {
  display: flex;
  flex-direction: column;
  gap: 0.65rem;
  min-height: 0;
  overflow: hidden;
}

.side-card {
  padding: 10px 12px !important;
  border: 1px solid var(--color-border);
  background: var(--color-surface-white);
  display: flex;
  flex-direction: column;
  min-height: 0;
}

.side-card--codes {
  flex: 1;
}

.side-card__head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem;
  padding-bottom: 0.45rem;
  margin-bottom: 0.45rem;
  border-bottom: 1px solid var(--color-border-light);
  flex-shrink: 0;
}

.side-card__title-group {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
}

.side-card__icon {
  width: 15px;
  height: 15px;
  fill: none;
  stroke: var(--color-accent);
  stroke-width: 2;
}

.side-card__title {
  margin: 0;
  font-size: 0.72rem;
  font-weight: 800;
  letter-spacing: 0.06em;
  color: var(--color-text-primary);
}

.side-card__meta,
.official-tag {
  font-size: 0.68rem;
  font-weight: 700;
  color: var(--color-text-secondary);
}

.rules-stack {
  display: flex;
  flex-direction: column;
  gap: 0.45rem;
}

.rule-card {
  padding: 0.5rem 0.65rem;
  border-radius: 7px;
  border: 1px solid var(--color-border);
  background: var(--color-bg-light);
}

.rule-card__top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.4rem;
  margin-bottom: 0.2rem;
}

.rule-badge {
  font-size: 0.64rem;
  font-weight: 800;
  letter-spacing: 0.05em;
  padding: 0.08rem 0.38rem;
  border-radius: 4px;
}

.rule-badge--navy {
  background: var(--color-info-badge);
  color: var(--color-info-text);
  border: 1px solid var(--color-info-border);
}

.rule-badge--gold {
  background: var(--color-warning-badge);
  color: var(--color-warning-text);
  border: 1px solid var(--color-warning-border);
}

.rule-pct {
  font-size: 0.7rem;
  font-weight: 700;
  color: var(--color-info-text);
}

.rule-pct--gold {
  color: var(--color-warning-text);
}

.rule-title {
  margin: 0 0 0.15rem;
  font-size: 0.76rem;
  font-weight: 700;
  color: var(--color-text-primary);
}

.rule-desc {
  margin: 0;
  font-size: 0.71rem;
  line-height: 1.3;
  color: var(--color-text-secondary);
}

.side-empty {
  font-size: 0.76rem;
  color: var(--color-text-secondary);
  padding: 0.5rem 0.2rem;
}

.quick-codes {
  display: flex;
  flex-direction: column;
  gap: 0.32rem;
  overflow-y: auto;
  min-height: 0;
  padding-right: 2px;
}

.code-chip-btn {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  width: 100%;
  min-height: 30px !important;
  padding: 0.28rem 0.5rem;
  border-radius: 6px;
  border: 1px solid var(--color-border);
  background: var(--color-bg-light);
  color: var(--color-text-primary);
  text-align: left;
  cursor: pointer;
  transition:
    background-color 150ms ease,
    border-color 150ms ease;
}

.code-chip-btn:hover {
  background: var(--secondary-hover);
  border-color: var(--color-accent);
}

.code-chip-btn--selected {
  background: var(--kpi-active-bg);
  border-color: var(--color-accent) !important;
  box-shadow: 0 0 0 1px var(--color-accent);
}

.code-chip-btn__sigla {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.68rem;
  font-weight: 800;
  padding: 0.08rem 0.35rem;
  border-radius: 4px;
  background: var(--color-info-badge);
  color: var(--color-info-text);
  border: 1px solid var(--color-info-border);
  flex-shrink: 0;
}

.code-chip-btn__name {
  flex: 1;
  min-width: 0;
  font-size: 0.73rem;
  font-weight: 600;
  color: var(--color-text-primary);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.code-chip-btn__cr {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.68rem;
  font-weight: 700;
  color: var(--color-text-secondary);
  flex-shrink: 0;
}

/* Modales compactos en recuadros organizados */
.dialog-form {
  display: flex;
  flex-direction: column;
  gap: 0.65rem;
}

.dialog-section-box {
  display: flex;
  flex-direction: column;
  gap: 0.55rem;
  padding: 0.65rem 0.75rem;
  border-radius: 8px;
  border: 1px solid var(--color-border);
  background: var(--color-bg-light);
}

.dialog-section-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem;
  padding-bottom: 0.35rem;
  border-bottom: 1px solid var(--color-border-light);
}

.dialog-section-tag {
  font-size: 0.65rem;
  font-weight: 800;
  letter-spacing: 0.06em;
  color: var(--color-accent);
}

.dialog-section-meta {
  font-size: 0.68rem;
  font-weight: 600;
  color: var(--color-text-secondary);
}

.dialog-grid-2 {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0.6rem;
  align-items: start;
}

.dialog-form :deep(.field) {
  margin-bottom: 0;
  gap: 3px;
  font-size: 12.5px;
}

.dialog-form :deep(.hint) {
  font-size: 11px;
  line-height: 1.25;
}

.dialog-form :deep(input),
.dialog-form :deep(select) {
  min-height: 34px;
  height: 34px;
  padding: 4px 9px;
  font-size: 12.5px;
  border-radius: 6px;
  outline: none;
}

.dialog-form :deep(textarea) {
  min-height: 58px;
  padding: 6px 9px;
  font-size: 12.5px;
  border-radius: 6px;
  resize: vertical;
  outline: none;
}

.dialog-form :deep(input:focus),
.dialog-form :deep(select:focus),
.dialog-form :deep(textarea:focus) {
  outline: none;
  border-color: var(--color-border-focus);
  box-shadow: 0 0 0 3px color-mix(in srgb, var(--color-border-focus) 22%, transparent);
}

.delete-confirm-copy {
  margin: 0;
  font-size: 0.88rem;
  line-height: 1.5;
  color: var(--color-text-primary);
}

.tray-row-enter-active,
.tray-row-leave-active {
  transition:
    opacity 180ms ease,
    transform 180ms ease;
}

.tray-row-enter-from,
.tray-row-leave-to {
  opacity: 0;
  transform: translateY(4px);
}

@media (max-width: 1100px) {
  .workspace-grid {
    grid-template-columns: minmax(0, 1fr);
  }
  .right-stack {
    display: none;
  }
}

@media (max-width: 900px) {
  .fullscreen-page {
    height: auto !important;
    overflow: visible !important;
    padding: 4px 0 12px !important;
    min-width: 0;
    max-width: 100%;
  }

  .workspace-grid {
    min-width: 0;
    max-width: 100%;
  }

  .tray-card {
    min-width: 0;
    max-width: 100%;
    overflow: hidden;
    padding: 10px 12px !important;
  }

  .tray-table-wrap {
    margin: 0 -12px;
    max-width: calc(100% + 24px);
    overflow-x: auto;
    -webkit-overflow-scrolling: touch;
  }

  .tray-table {
    min-width: 620px;
  }
}

@media (max-width: 640px) {
  .exec-header {
    flex-direction: column;
    align-items: stretch;
    gap: 0.6rem;
  }

  .exec-header__left {
    min-width: 0;
  }

  .title-row {
    justify-content: space-between;
  }

  .exec-title {
    font-size: 1.05rem;
  }

  .exec-kpis {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    width: 100%;
    gap: 0.45rem;
  }

  .mini-kpi {
    min-width: 0;
    padding: 0.45rem 0.65rem;
  }

  .filters-bar {
    flex-direction: column;
    align-items: stretch;
    gap: 0.6rem;
    padding: 0.6rem;
  }

  .search-box,
  .scope-box,
  .toolbar-right {
    min-width: 0;
    width: 100%;
    flex: 1 1 auto;
  }

  .status-tabs-row {
    flex-wrap: wrap;
    width: 100%;
  }

  .status-tabs {
    display: flex;
    flex: 1;
    width: 100%;
    height: auto;
    min-height: 36px;
  }

  .status-tab {
    flex: 1;
    min-height: 30px !important;
    height: 30px;
    text-align: center;
  }

  input.modern-input,
  select.modern-select,
  .dialog-form :deep(input),
  .dialog-form :deep(select),
  .dialog-form :deep(textarea) {
    min-height: 40px;
    font-size: 16px;
  }

  .dialog-grid-2 {
    grid-template-columns: 1fr;
  }

  .pagination-bar {
    flex-direction: column;
    align-items: stretch;
    gap: 0.5rem;
  }

  .pagination-info {
    text-align: center;
  }

  .pagination-controls {
    width: 100%;
  }

  .pagination-controls :deep(.btn) {
    flex: 1;
  }
}
</style>
