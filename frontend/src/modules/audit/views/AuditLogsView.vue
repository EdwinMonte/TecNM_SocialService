<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { problemMessage } from '../../../shared/api/problemDetails'
import {
  UiAlert,
  UiBadge,
  UiBasePage,
  UiButton,
  UiCard,
  UiDialog,
} from '../../../shared/components'
import { getAuditLogs } from '../api/auditApi'
import type { AuditLogItem, AuditOperation } from '../types/audit'

const MODULE_OPTIONS = [
  { value: '', label: 'Todos los módulos' },
  { value: 'security', label: 'Seguridad y Usuarios' },
  { value: 'students', label: 'Padrón de Alumnos' },
  { value: 'companies', label: 'Empresas y Convenios' },
  { value: 'social_service', label: 'Servicio Social' },
  { value: 'internships', label: 'Prácticas Profesionales' },
  { value: 'documents', label: 'Expediente y Plantillas' },
  { value: 'quality', label: 'Calidad (PNC)' },
  { value: 'catalogs', label: 'Catálogos y Folios' },
] as const

const OPERATION_META: Record<
  AuditOperation,
  { label: string; tone: 'success' | 'info' | 'warning' | 'danger' }
> = {
  INSERT: { label: 'Inserción', tone: 'success' },
  UPDATE: { label: 'Actualización', tone: 'info' },
  SOFT_DELETE: { label: 'Borrado lógico', tone: 'warning' },
  DELETE: { label: 'Borrado físico', tone: 'danger' },
}

const MODULE_LABELS: Record<string, string> = {
  security: 'Seguridad y Usuarios',
  students: 'Padrón de Alumnos',
  companies: 'Empresas y Convenios',
  social_service: 'Servicio Social',
  internships: 'Prácticas Profesionales',
  documents: 'Expediente y Plantillas',
  quality: 'Calidad (PNC)',
  catalogs: 'Catálogos y Folios',
  other: 'Otros',
}

const items = ref<AuditLogItem[]>([])
const isLoading = ref(true)
const errorMessage = ref('')

const page = ref(1)
const pageSize = ref(10)
const totalCount = ref(0)
const totalPages = ref(1)

const searchQuery = ref('')
const selectedModule = ref('')
const selectedOperation = ref<AuditOperation | ''>('')
const actorFilter = ref('')
const dateFrom = ref('')
const dateTo = ref('')

const detailOpen = ref(false)
const selectedLog = ref<AuditLogItem | null>(null)

let debounceTimer: ReturnType<typeof setTimeout> | null = null
let activeRequestId = 0

const hasActiveFilters = computed(() =>
  Boolean(
    searchQuery.value.trim() ||
      selectedModule.value ||
      selectedOperation.value ||
      actorFilter.value.trim() ||
      dateFrom.value ||
      dateTo.value,
  ),
)

const pageCounts = computed(() => {
  let inserts = 0
  let updates = 0
  let deletes = 0
  for (const row of items.value) {
    if (row.operation === 'INSERT') inserts += 1
    else if (row.operation === 'UPDATE') updates += 1
    else deletes += 1
  }
  return { inserts, updates, deletes }
})

const rangeStart = computed(() => (totalCount.value === 0 ? 0 : (page.value - 1) * pageSize.value + 1))
const rangeEnd = computed(() => Math.min(page.value * pageSize.value, totalCount.value))

const diffRows = computed(() => {
  const log = selectedLog.value
  if (!log) return []

  const oldObj = log.oldValues ?? {}
  const newObj = log.newValues ?? {}

  const keys =
    log.changedFields.length > 0
      ? log.changedFields
      : Array.from(new Set([...Object.keys(oldObj), ...Object.keys(newObj)])).sort()

  return keys.map((field) => ({
    field,
    before: formatValue(oldObj[field]),
    after: formatValue(newObj[field]),
  }))
})

function formatDateTime(iso: string): string {
  const parsed = new Date(iso)
  if (Number.isNaN(parsed.getTime())) return iso
  return new Intl.DateTimeFormat('es-MX', {
    dateStyle: 'short',
    timeStyle: 'medium',
  }).format(parsed)
}

function formatValue(value: unknown): string {
  if (value === undefined) return '—'
  if (value === null) return 'null'
  if (typeof value === 'string') return value
  if (typeof value === 'boolean') return value ? 'true' : 'false'
  if (typeof value === 'number') return String(value)
  return JSON.stringify(value)
}

function summarizeChange(row: AuditLogItem): string {
  if (row.operation === 'INSERT') {
    const count = row.newValues ? Object.keys(row.newValues).length : 0
    return `Alta de registro (${count} campos)`
  }
  if (row.operation === 'DELETE') {
    return 'Eliminación física en BD'
  }
  if (row.changedFields.length === 0) {
    return row.operation === 'SOFT_DELETE' ? 'Baja lógica aplicada' : 'Sin campos detallados'
  }
  const preview = row.changedFields.slice(0, 3).join(', ')
  const rest = row.changedFields.length - 3
  return rest > 0 ? `${preview} (+${rest} más)` : preview
}

function buildIsoBoundary(dateStr: string, endOfDay: boolean): string | undefined {
  if (!dateStr) return undefined
  const time = endOfDay ? 'T23:59:59.999' : 'T00:00:00.000'
  const parsed = new Date(`${dateStr}${time}`)
  return Number.isNaN(parsed.getTime()) ? undefined : parsed.toISOString()
}

async function fetchLogs(): Promise<void> {
  const requestId = ++activeRequestId
  isLoading.value = true
  errorMessage.value = ''

  try {
    const response = await getAuditLogs({
      page: page.value,
      pageSize: pageSize.value,
      search: searchQuery.value,
      module: selectedModule.value,
      operation: selectedOperation.value,
      actor: actorFilter.value,
      from: buildIsoBoundary(dateFrom.value, false),
      to: buildIsoBoundary(dateTo.value, true),
    })

    if (requestId !== activeRequestId) return
    items.value = response.items
    totalCount.value = response.totalItems
    totalPages.value = Math.max(1, response.totalPages)
  } catch (error) {
    if (requestId !== activeRequestId) return
    errorMessage.value = problemMessage(error, 'No se pudo cargar la bitácora de auditoría.')
  } finally {
    if (requestId === activeRequestId) {
      isLoading.value = false
    }
  }
}

function scheduleFetch(resetPage = true): void {
  if (resetPage) page.value = 1
  if (debounceTimer) clearTimeout(debounceTimer)
  debounceTimer = setTimeout(() => {
    void fetchLogs()
  }, 280)
}

function setOperationQuickFilter(op: AuditOperation | ''): void {
  selectedOperation.value = selectedOperation.value === op ? '' : op
}

function clearFilters(): void {
  searchQuery.value = ''
  selectedModule.value = ''
  selectedOperation.value = ''
  actorFilter.value = ''
  dateFrom.value = ''
  dateTo.value = ''
  page.value = 1
  void fetchLogs()
}

function openDetail(row: AuditLogItem): void {
  selectedLog.value = row
  detailOpen.value = true
}

function goToPage(target: number): void {
  if (target < 1 || target > totalPages.value) return
  page.value = target
  void fetchLogs()
}

watch([searchQuery, actorFilter], () => scheduleFetch(true))
watch([selectedModule, selectedOperation, dateFrom, dateTo, pageSize], () => {
  page.value = 1
  void fetchLogs()
})

onMounted(() => {
  void fetchLogs()
})

onBeforeUnmount(() => {
  if (debounceTimer) clearTimeout(debounceTimer)
})
</script>

<template>
  <UiBasePage :fluid="true" class="fullscreen-page">
    <!-- Encabezado Ejecutivo Compacto + 4 KPIs -->
    <header class="exec-header">
      <div class="exec-header__left">
        <div class="exec-eyebrow">
          <span class="exec-badge">REGISTRO INMUTABLE · SOLO LECTURA</span>
          <span class="exec-period">· Triggers PL/pgSQL · Réplica PostgreSQL</span>
        </div>
        <div class="title-row">
          <h1 class="exec-title">Bitácora de Auditoría</h1>
          <div class="header-actions">
            <UiButton variant="secondary" size="sm" :disabled="isLoading" @click="fetchLogs">
              {{ isLoading ? 'Sincronizando...' : 'Sincronizar' }}
            </UiButton>
          </div>
        </div>
      </div>

      <div class="exec-kpis" role="group" aria-label="Resumen de eventos de auditoría">
        <button
          type="button"
          class="mini-kpi"
          :class="{ 'mini-kpi--active': selectedOperation === '' }"
          @click="selectedOperation = ''"
        >
          <span class="mini-kpi__label">TOTAL EVENTOS</span>
          <strong class="mini-kpi__value">{{ totalCount }}</strong>
        </button>

        <button
          type="button"
          class="mini-kpi"
          :class="{ 'mini-kpi--active': selectedOperation === 'INSERT' }"
          @click="setOperationQuickFilter('INSERT')"
        >
          <span class="mini-kpi__label">INSERCIONES</span>
          <strong class="mini-kpi__value mini-kpi__value--green">{{ pageCounts.inserts }}</strong>
        </button>

        <button
          type="button"
          class="mini-kpi"
          :class="{ 'mini-kpi--active': selectedOperation === 'UPDATE' }"
          @click="setOperationQuickFilter('UPDATE')"
        >
          <span class="mini-kpi__label">CAMBIOS</span>
          <strong class="mini-kpi__value mini-kpi__value--blue">{{ pageCounts.updates }}</strong>
        </button>

        <button
          type="button"
          class="mini-kpi"
          :class="{ 'mini-kpi--active': selectedOperation === 'SOFT_DELETE' }"
          @click="setOperationQuickFilter('SOFT_DELETE')"
        >
          <span class="mini-kpi__label">BAJAS</span>
          <strong class="mini-kpi__value mini-kpi__value--amber">{{ pageCounts.deletes }}</strong>
        </button>
      </div>
    </header>

    <UiAlert v-if="errorMessage" tone="danger" class="compact-alert">
      <div class="error-row">
        <span>{{ errorMessage }}</span>
        <UiButton variant="secondary" size="sm" @click="fetchLogs">Reintentar</UiButton>
      </div>
    </UiAlert>

    <!-- Bandeja Principal Fija a 100dvh sin Scroll Exterior -->
    <UiCard class="tray-card">
      <!-- Barra de Filtros Compacta -->
      <div class="filters-bar">
        <div class="filter-field filter-field--search">
          <label for="audit-search-input" class="filter-label">Buscador general</label>
          <div class="search-input-wrap">
            <svg class="search-icon" viewBox="0 0 24 24" aria-hidden="true">
              <circle cx="11" cy="11" r="7" />
              <path d="M20 20l-3.5-3.5" />
            </svg>
            <input
              id="audit-search-input"
              v-model="searchQuery"
              type="search"
              class="compact-input compact-input--icon"
              placeholder="Tabla, ID, usuario, correo o Request ID..."
              aria-label="Buscar en bitácora de auditoría"
            />
          </div>
        </div>

        <div class="filter-field filter-field--module">
          <label for="audit-module-select" class="filter-label">Módulo</label>
          <select
            id="audit-module-select"
            v-model="selectedModule"
            class="compact-select"
            aria-label="Filtrar por módulo"
          >
            <option v-for="opt in MODULE_OPTIONS" :key="opt.value" :value="opt.value">
              {{ opt.label }}
            </option>
          </select>
        </div>

        <div class="filter-field filter-field--op">
          <label for="audit-op-select" class="filter-label">Acción</label>
          <select
            id="audit-op-select"
            v-model="selectedOperation"
            class="compact-select"
            aria-label="Filtrar por acción"
          >
            <option value="">Todas las acciones</option>
            <option value="INSERT">Inserción</option>
            <option value="UPDATE">Actualización</option>
            <option value="SOFT_DELETE">Borrado lógico</option>
            <option value="DELETE">Borrado físico</option>
          </select>
        </div>

        <div class="filter-field filter-field--actor">
          <label for="audit-actor-input" class="filter-label">Usuario / Actor</label>
          <input
            id="audit-actor-input"
            v-model="actorFilter"
            type="text"
            class="compact-input"
            placeholder="Usuario o rol BD..."
            aria-label="Filtrar por usuario o actor"
          />
        </div>

        <div class="filter-field filter-field--date">
          <label for="audit-from-input" class="filter-label">Desde</label>
          <input
            id="audit-from-input"
            v-model="dateFrom"
            type="date"
            class="compact-input"
            aria-label="Fecha inicial"
          />
        </div>

        <div class="filter-field filter-field--date">
          <label for="audit-to-input" class="filter-label">Hasta</label>
          <input
            id="audit-to-input"
            v-model="dateTo"
            type="date"
            class="compact-input"
            aria-label="Fecha final"
          />
        </div>

        <div v-if="hasActiveFilters" class="filter-clear-wrap">
          <UiButton variant="secondary" size="sm" @click="clearFilters">Limpiar</UiButton>
        </div>
      </div>

      <!-- Tabla con Scroll Interno Exclusivo -->
      <div class="tray-table-wrap" role="region" aria-label="Tabla de eventos de auditoría">
        <div v-if="isLoading && items.length === 0" class="empty-state">
          Cargando eventos de auditoría...
        </div>

        <div v-else-if="!isLoading && items.length === 0" class="empty-state">
          <strong>No se encontraron eventos de auditoría</strong>
          <p>Ajusta los filtros o el rango de fechas para consultar otros registros.</p>
        </div>

        <table v-else class="tray-table">
          <thead>
            <tr>
              <th scope="col">FECHA Y HORA</th>
              <th scope="col">ACCIÓN</th>
              <th scope="col">MÓDULO / ENTIDAD</th>
              <th scope="col">REGISTRO</th>
              <th scope="col">USUARIO / ACTOR</th>
              <th scope="col">RESUMEN DE CAMBIOS</th>
              <th scope="col" class="th-center">DETALLE</th>
            </tr>
          </thead>
          <tbody>
            <tr
              v-for="row in items"
              :key="row.id"
              :class="{ 'row-selected': selectedLog?.id === row.id && detailOpen }"
            >
              <td class="td-nowrap">
                <span class="mono-text">{{ formatDateTime(row.occurredAt) }}</span>
              </td>
              <td class="td-nowrap">
                <UiBadge :tone="OPERATION_META[row.operation]?.tone ?? 'info'">
                  {{ OPERATION_META[row.operation]?.label ?? row.operation }}
                </UiBadge>
              </td>
              <td>
                <div class="entity-cell">
                  <strong>{{ MODULE_LABELS[row.module] ?? row.module }}</strong>
                  <span class="subtle-mono">{{ row.tableName }}</span>
                </div>
              </td>
              <td class="td-nowrap">
                <span class="pk-pill">#{{ row.recordPk }}</span>
              </td>
              <td>
                <div class="entity-cell">
                  <span class="actor-main">
                    {{ row.actorEmail || row.actorUsername || `BD: ${row.dbUser}` }}
                  </span>
                  <span v-if="row.actorEmail || row.actorUsername" class="subtle-text">
                    BD: {{ row.dbUser }}<template v-if="row.actorUserId"> · ID {{ row.actorUserId }}</template>
                  </span>
                </div>
              </td>
              <td>
                <span class="summary-text">{{ summarizeChange(row) }}</span>
              </td>
              <td class="td-center">
                <UiButton variant="secondary" size="sm" @click="openDetail(row)">
                  Ver detalle
                </UiButton>
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- Paginación Fija Inferior -->
      <footer class="pagination-bar">
        <span class="pagination-meta">
          <template v-if="isLoading">Consultando eventos...</template>
          <template v-else-if="totalCount === 0">Sin registros que mostrar</template>
          <template v-else>
            Mostrando <strong>{{ rangeStart }}–{{ rangeEnd }}</strong> de
            <strong>{{ totalCount }}</strong> eventos · Página {{ page }} de {{ totalPages }}
          </template>
        </span>

        <div class="pagination-controls">
          <label class="pagesize-inline">
            <span>Filas:</span>
            <select
              v-model.number="pageSize"
              class="compact-select pagesize-select"
              aria-label="Registros por página"
            >
              <option :value="10">10</option>
              <option :value="25">25</option>
              <option :value="50">50</option>
            </select>
          </label>

          <UiButton
            variant="secondary"
            size="sm"
            :disabled="page <= 1 || isLoading"
            @click="goToPage(page - 1)"
          >
            Anterior
          </UiButton>
          <UiButton
            variant="secondary"
            size="sm"
            :disabled="page >= totalPages || isLoading"
            @click="goToPage(page + 1)"
          >
            Siguiente
          </UiButton>
        </div>
      </footer>
    </UiCard>

    <!-- Modal Compacto de Detalle del Evento -->
    <UiDialog v-model="detailOpen" title="Detalle del evento de auditoría" size="lg">
      <div v-if="selectedLog" class="audit-detail">
        <div class="detail-box">
          <div class="detail-box__head">
            <span class="detail-box__tag">METADATOS DEL EVENTO</span>
            <div class="detail-box__badges">
              <span class="pk-pill">#{{ selectedLog.id }}</span>
              <UiBadge :tone="OPERATION_META[selectedLog.operation]?.tone ?? 'info'">
                {{ OPERATION_META[selectedLog.operation]?.label ?? selectedLog.operation }}
              </UiBadge>
            </div>
          </div>

          <div class="meta-grid">
            <div class="meta-item">
              <span class="meta-label">Fecha y hora</span>
              <span class="mono-text">{{ formatDateTime(selectedLog.occurredAt) }}</span>
            </div>

            <div class="meta-item">
              <span class="meta-label">Módulo / Tabla</span>
              <span>
                {{ MODULE_LABELS[selectedLog.module] ?? selectedLog.module }}
                <code class="inline-code">{{ selectedLog.tableName }}</code>
              </span>
            </div>

            <div class="meta-item">
              <span class="meta-label">Registro (PK)</span>
              <span class="mono-text">#{{ selectedLog.recordPk }}</span>
            </div>

            <div class="meta-item">
              <span class="meta-label">Usuario de aplicación</span>
              <span>
                {{ selectedLog.actorEmail || selectedLog.actorUsername || 'Sin sesión HTTP' }}
                <template v-if="selectedLog.actorUserId"> (ID {{ selectedLog.actorUserId }})</template>
              </span>
            </div>

            <div class="meta-item">
              <span class="meta-label">Usuario BD / Transacción</span>
              <span class="mono-text">{{ selectedLog.dbUser }} · tx {{ selectedLog.transactionId }}</span>
            </div>

            <div v-if="selectedLog.requestId" class="meta-item">
              <span class="meta-label">Request ID</span>
              <span class="mono-text">{{ selectedLog.requestId }}</span>
            </div>

            <div v-if="selectedLog.clientAddr || selectedLog.applicationName" class="meta-item">
              <span class="meta-label">Origen</span>
              <span class="mono-text">
                {{ selectedLog.clientAddr || 'local' }}
                <template v-if="selectedLog.applicationName"> · {{ selectedLog.applicationName }}</template>
              </span>
            </div>
          </div>
        </div>

        <div class="detail-box">
          <div class="detail-box__head">
            <span class="detail-box__tag">COMPARATIVA DE CAMBIOS</span>
            <span class="subtle-text">{{ diffRows.length }} campo(s)</span>
          </div>

          <p v-if="diffRows.length === 0" class="empty-diff-copy">
            No se registraron diferencias de columnas en este evento.
          </p>

          <div
            v-else
            class="diff-table-wrap"
            tabindex="0"
            role="region"
            aria-label="Comparativa de campos modificados"
          >
            <table class="diff-table">
              <thead>
                <tr>
                  <th scope="col">CAMPO</th>
                  <th scope="col">VALOR ANTERIOR</th>
                  <th scope="col">VALOR NUEVO</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="diff in diffRows" :key="diff.field">
                  <td class="mono-text diff-field">{{ diff.field }}</td>
                  <td class="diff-value diff-value--old">{{ diff.before }}</td>
                  <td class="diff-value diff-value--new">{{ diff.after }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </div>

      <template #footer>
        <UiButton variant="secondary" size="sm" @click="detailOpen = false">Cerrar</UiButton>
      </template>
    </UiDialog>
  </UiBasePage>
</template>

<style scoped>
/* Estructura fija a 100dvh sin scroll exterior en escritorio */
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
  gap: 0.75rem;
  margin-bottom: 0.55rem;
  flex-wrap: wrap;
  flex-shrink: 0;
}

.exec-header__left {
  flex: 1;
  min-width: 260px;
}

.exec-eyebrow {
  display: flex;
  align-items: center;
  gap: 0.45rem;
  margin-bottom: 0.14rem;
  flex-wrap: wrap;
}

.exec-badge {
  font-size: 0.64rem;
  font-weight: 800;
  letter-spacing: 0.06em;
  padding: 0.12rem 0.48rem;
  border-radius: 5px;
  background: var(--color-accent-light);
  color: var(--color-accent);
  border: 1px solid color-mix(in srgb, var(--color-accent) 40%, transparent);
}

.exec-period {
  font-size: 0.72rem;
  font-weight: 600;
  color: var(--color-text-secondary);
}

.title-row {
  display: flex;
  align-items: center;
  gap: 0.65rem;
  flex-wrap: wrap;
}

.exec-title {
  font-size: 1.18rem;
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

.exec-kpis {
  display: flex;
  gap: 0.45rem;
  flex-wrap: wrap;
}

.mini-kpi {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  padding: 0.36rem 0.75rem;
  min-width: 102px;
  border-radius: 8px;
  border: 1px solid var(--color-border-medium);
  background: var(--color-surface-white);
  color: var(--color-text-primary);
  cursor: pointer;
  transition:
    background-color 160ms ease,
    border-color 160ms ease,
    box-shadow 160ms ease;
}

.mini-kpi:hover {
  background: var(--secondary-hover);
  border-color: color-mix(in srgb, var(--color-accent) 70%, var(--color-border-medium));
}

.mini-kpi--active {
  background: var(--kpi-active-bg);
  border-color: var(--color-accent) !important;
  box-shadow: 0 0 0 1px var(--color-accent);
}

.mini-kpi__label {
  font-size: 0.63rem;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--color-text-secondary);
}

.mini-kpi__value {
  font-size: 1.1rem;
  font-weight: 800;
  line-height: 1.15;
  color: var(--color-text-primary);
}

.mini-kpi__value--green {
  color: var(--color-success-strong, var(--color-success));
}

.mini-kpi__value--blue {
  color: var(--color-info-text, var(--color-info));
}

.mini-kpi__value--amber {
  color: var(--color-warning-strong, var(--color-warning));
}

.compact-alert {
  margin-bottom: 0.5rem;
  flex-shrink: 0;
}

.error-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.65rem;
  flex-wrap: wrap;
}

/* Tarjeta Principal */
.tray-card {
  flex: 1;
  min-height: 0;
  display: flex;
  flex-direction: column;
  overflow: hidden;
  padding: 10px 14px 8px !important;
  border: 1px solid var(--color-border);
  background: var(--color-surface-white);
  gap: 0.55rem;
}

/* Barra de Filtros Compacta */
.filters-bar {
  display: flex;
  align-items: flex-end;
  gap: 0.5rem;
  flex-wrap: wrap;
  padding: 0.5rem 0.65rem;
  border-radius: 8px;
  background: var(--surface-toolbar);
  border: 1px solid var(--color-border);
  flex-shrink: 0;
}

.filter-field {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}

.filter-field--search {
  flex: 2 1 220px;
}

.filter-field--module {
  flex: 1.1 1 155px;
}

.filter-field--op {
  flex: 0.9 1 135px;
}

.filter-field--actor {
  flex: 1 1 140px;
}

.filter-field--date {
  flex: 0.75 1 124px;
}

.filter-label {
  font-size: 0.68rem;
  font-weight: 700;
  color: var(--color-text-secondary);
}

.search-input-wrap {
  position: relative;
  display: flex;
  align-items: center;
}

.search-icon {
  position: absolute;
  left: 9px;
  width: 14px;
  height: 14px;
  fill: none;
  stroke: var(--color-text-muted);
  stroke-width: 2;
  pointer-events: none;
}

.compact-input,
.compact-select {
  width: 100%;
  min-width: 0;
  min-height: 32px;
  height: 32px;
  padding: 0 0.55rem;
  border-radius: 6px;
  border: 1px solid var(--input-border);
  background: var(--input-bg);
  color: var(--color-text-primary);
  font-size: 0.78rem;
  box-sizing: border-box;
}

.compact-input--icon {
  padding-left: 1.85rem;
}

.filter-clear-wrap {
  flex-shrink: 0;
  display: flex;
  align-items: flex-end;
}

/* Tabla con Scroll Interno */
.tray-table-wrap {
  flex: 1;
  min-height: 0;
  overflow: auto;
  border: 1px solid var(--color-border);
  border-radius: 8px;
  background: var(--color-surface-white);
}

.tray-table {
  width: 100%;
  border-collapse: collapse;
  text-align: left;
}

.tray-table th {
  padding: 7px 10px;
  font-size: 0.66rem;
  font-weight: 700;
  letter-spacing: 0.05em;
  text-transform: uppercase;
  background: var(--surface-table-head);
  color: var(--color-text-secondary);
  border-bottom: 1px solid var(--color-border-medium);
  position: sticky;
  top: 0;
  z-index: 1;
  white-space: nowrap;
}

.tray-table td {
  padding: 6px 10px;
  font-size: 0.77rem;
  border-bottom: 1px solid var(--color-border-light);
  color: var(--color-text-primary);
  vertical-align: middle;
}

.tray-table tbody tr:hover {
  background: var(--color-primary-subtle);
}

.tray-table tbody tr.row-selected {
  background: var(--kpi-active-bg);
}

.td-nowrap {
  white-space: nowrap;
}

.th-center,
.td-center {
  text-align: center;
  white-space: nowrap;
  width: 112px;
}

.entity-cell {
  display: flex;
  flex-direction: column;
  gap: 1px;
  min-width: 0;
}

.entity-cell strong {
  font-size: 0.78rem;
  color: var(--color-text-primary);
}

.actor-main {
  font-size: 0.77rem;
  font-weight: 600;
  color: var(--color-text-primary);
}

.subtle-text {
  font-size: 0.7rem;
  color: var(--color-text-secondary);
}

.subtle-mono {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.69rem;
  color: var(--color-text-secondary);
}

.mono-text {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.75rem;
  color: var(--color-text-primary);
}

.pk-pill {
  display: inline-block;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.71rem;
  font-weight: 700;
  padding: 0.08rem 0.42rem;
  border-radius: 5px;
  background: var(--color-bg-light);
  border: 1px solid var(--color-border);
  color: var(--color-text-primary);
}

.summary-text {
  font-size: 0.76rem;
  color: var(--color-text-secondary);
}

.empty-state {
  padding: 2.25rem 1rem;
  text-align: center;
  color: var(--color-text-secondary);
  font-size: 0.84rem;
}

.empty-state strong {
  display: block;
  margin-bottom: 0.2rem;
  color: var(--color-text-primary);
}

.empty-state p {
  margin: 0;
  font-size: 0.78rem;
}

/* Paginación Fija Inferior */
.pagination-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.65rem;
  flex-wrap: wrap;
  padding-top: 0.35rem;
  border-top: 1px solid var(--color-border-light);
  flex-shrink: 0;
}

.pagination-meta {
  font-size: 0.75rem;
  color: var(--color-text-secondary);
}

.pagination-meta strong {
  color: var(--color-text-primary);
}

.pagination-controls {
  display: flex;
  align-items: center;
  gap: 0.45rem;
}

.pagesize-inline {
  display: inline-flex;
  align-items: center;
  gap: 0.35rem;
  font-size: 0.74rem;
  font-weight: 600;
  color: var(--color-text-secondary);
  margin-right: 0.25rem;
}

.pagesize-select {
  width: 64px;
  min-height: 28px;
  height: 28px;
  padding: 0 0.4rem;
  font-size: 0.74rem;
}

/* Modal de Detalle Compacto */
.audit-detail {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}

.detail-box {
  display: flex;
  flex-direction: column;
  gap: 0.55rem;
  padding: 0.65rem 0.75rem;
  border-radius: 8px;
  border: 1px solid var(--color-border);
  background: var(--color-bg-light);
}

.detail-box__head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem;
  padding-bottom: 0.35rem;
  border-bottom: 1px solid var(--color-border-light);
}

.detail-box__tag {
  font-size: 0.65rem;
  font-weight: 800;
  letter-spacing: 0.06em;
  color: var(--color-accent);
}

.detail-box__badges {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
}

.meta-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(190px, 1fr));
  gap: 0.55rem 0.85rem;
}

.meta-item {
  display: flex;
  flex-direction: column;
  gap: 2px;
  font-size: 0.78rem;
  color: var(--color-text-primary);
}

.meta-label {
  font-size: 0.68rem;
  font-weight: 700;
  color: var(--color-text-secondary);
}

.inline-code {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.71rem;
  padding: 0.05rem 0.35rem;
  border-radius: 4px;
  background: var(--color-surface-white);
  border: 1px solid var(--color-border);
  margin-left: 0.25rem;
}

.empty-diff-copy {
  margin: 0;
  font-size: 0.78rem;
  color: var(--color-text-secondary);
}

.diff-table-wrap {
  max-height: 40vh;
  overflow: auto;
  border: 1px solid var(--color-border);
  border-radius: 7px;
  background: var(--color-surface-white);
}

.diff-table {
  width: 100%;
  border-collapse: collapse;
  text-align: left;
}

.diff-table th {
  padding: 6px 10px;
  font-size: 0.65rem;
  font-weight: 700;
  letter-spacing: 0.05em;
  background: var(--surface-table-head);
  color: var(--color-text-secondary);
  border-bottom: 1px solid var(--color-border-medium);
  position: sticky;
  top: 0;
  z-index: 1;
}

.diff-table td {
  padding: 6px 10px;
  font-size: 0.76rem;
  border-bottom: 1px solid var(--color-border-light);
  vertical-align: top;
}

.diff-field {
  font-weight: 700;
  white-space: nowrap;
}

.diff-value {
  max-width: 280px;
  word-break: break-word;
  white-space: pre-wrap;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.74rem;
}

.diff-value--old {
  color: var(--color-danger-text);
  background: color-mix(in srgb, var(--color-danger-bg) 55%, transparent);
}

.diff-value--new {
  color: var(--color-success-text);
  background: color-mix(in srgb, var(--color-success-bg) 55%, transparent);
}

@media (max-width: 900px) {
  .fullscreen-page {
    height: auto !important;
    max-height: none !important;
    overflow: visible !important;
    padding: 4px 0 12px !important;
  }

  .tray-card {
    overflow: visible;
    padding: 10px 12px !important;
  }

  .tray-table-wrap {
    max-height: none;
    overflow-x: auto;
    -webkit-overflow-scrolling: touch;
  }

  .tray-table {
    min-width: 760px;
  }
}

@media (max-width: 640px) {
  .exec-header {
    flex-direction: column;
    align-items: stretch;
  }

  .exec-kpis {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    width: 100%;
  }

  .mini-kpi {
    min-width: 0;
  }

  .filters-bar {
    flex-direction: column;
    align-items: stretch;
  }

  .filter-field {
    flex: 1 1 auto !important;
  }

  .compact-input,
  .compact-select {
    min-height: 38px;
    height: 38px;
    font-size: 16px;
  }

  .pagination-bar {
    flex-direction: column;
    align-items: stretch;
  }

  .pagination-controls {
    justify-content: space-between;
  }
}
</style>
