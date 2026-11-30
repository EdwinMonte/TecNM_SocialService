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
  UiPageHeader,
  UiTable,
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

const columns = [
  { key: 'occurredAt' as const, label: 'Fecha y hora' },
  { key: 'operation' as const, label: 'Acción' },
  { key: 'module' as const, label: 'Módulo / Entidad' },
  { key: 'recordPk' as const, label: 'Registro' },
  { key: 'actorUsername' as const, label: 'Usuario' },
  { key: 'changedFields' as const, label: 'Resumen' },
  { key: 'id' as const, label: 'Detalle' },
]

const items = ref<AuditLogItem[]>([])
const isLoading = ref(true)
const errorMessage = ref('')

const page = ref(1)
const pageSize = ref(25)
const totalCount = ref(0)
const totalPages = ref(0)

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
    totalPages.value = response.totalPages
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
  if (target < 1 || (totalPages.value > 0 && target > totalPages.value)) return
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
  <UiBasePage>
    <UiPageHeader
      title="Bitácora de Auditoría"
      description="Registro inmutable en base de datos de altas, modificaciones y bajas en entidades críticas. Consulta en modo solo lectura sobre réplica."
    >
      <div class="audit-header-actions">
        <UiBadge tone="info">Solo lectura</UiBadge>
        <UiButton variant="secondary" :disabled="isLoading" @click="fetchLogs">
          Actualizar
        </UiButton>
      </div>
    </UiPageHeader>

    <UiCard class="audit-filters-card">
      <div class="audit-filters-grid">
        <label class="audit-filter-field audit-filter-search">
          <span class="audit-filter-label">Buscador general</span>
          <input
            v-model="searchQuery"
            type="search"
            class="audit-input"
            placeholder="Tabla, ID de registro, usuario, correo o Request ID..."
            aria-label="Buscar en bitácora de auditoría"
          />
        </label>

        <label class="audit-filter-field">
          <span class="audit-filter-label">Módulo</span>
          <select v-model="selectedModule" class="audit-input" aria-label="Filtrar por módulo">
            <option v-for="opt in MODULE_OPTIONS" :key="opt.value" :value="opt.value">
              {{ opt.label }}
            </option>
          </select>
        </label>

        <label class="audit-filter-field">
          <span class="audit-filter-label">Acción</span>
          <select v-model="selectedOperation" class="audit-input" aria-label="Filtrar por acción">
            <option value="">Todas las acciones</option>
            <option value="INSERT">Inserción</option>
            <option value="UPDATE">Actualización</option>
            <option value="SOFT_DELETE">Borrado lógico</option>
            <option value="DELETE">Borrado físico</option>
          </select>
        </label>

        <label class="audit-filter-field">
          <span class="audit-filter-label">Usuario / Actor</span>
          <input
            v-model="actorFilter"
            type="text"
            class="audit-input"
            placeholder="Usuario, correo o rol BD..."
            aria-label="Filtrar por usuario o actor"
          />
        </label>

        <label class="audit-filter-field">
          <span class="audit-filter-label">Desde</span>
          <input v-model="dateFrom" type="date" class="audit-input" aria-label="Fecha inicial" />
        </label>

        <label class="audit-filter-field">
          <span class="audit-filter-label">Hasta</span>
          <input v-model="dateTo" type="date" class="audit-input" aria-label="Fecha final" />
        </label>
      </div>

      <div class="audit-filters-footer">
        <span class="audit-count-summary">
          {{ isLoading ? 'Consultando registros...' : `${totalCount} evento(s) encontrado(s)` }}
        </span>
        <div class="audit-filters-footer-actions">
          <label class="audit-pagesize-label">
            <span>Filas:</span>
            <select v-model.number="pageSize" class="audit-input audit-input-compact" aria-label="Registros por página">
              <option :value="10">10</option>
              <option :value="25">25</option>
              <option :value="50">50</option>
            </select>
          </label>
          <UiButton v-if="hasActiveFilters" variant="secondary" @click="clearFilters">
            Limpiar filtros
          </UiButton>
        </div>
      </div>
    </UiCard>

    <UiAlert v-if="errorMessage" tone="danger">{{ errorMessage }}</UiAlert>

    <UiCard class="audit-table-card">
      <div v-if="isLoading && items.length === 0" class="audit-empty-state">
        Cargando eventos de auditoría...
      </div>

      <div v-else-if="!isLoading && items.length === 0" class="audit-empty-state">
        No se encontraron eventos de auditoría con los filtros aplicados.
      </div>

      <UiTable
        v-else
        label="Tabla de eventos de auditoría"
        :columns="columns"
        :rows="items"
        :selected="selectedLog?.id"
      >
        <template #cell-occurredAt="{ row }">
          <span class="audit-mono">{{ formatDateTime(row.occurredAt) }}</span>
        </template>

        <template #cell-operation="{ row }">
          <UiBadge :tone="OPERATION_META[row.operation]?.tone ?? 'info'">
            {{ OPERATION_META[row.operation]?.label ?? row.operation }}
          </UiBadge>
        </template>

        <template #cell-module="{ row }">
          <div class="audit-entity-cell">
            <strong>{{ MODULE_LABELS[row.module] ?? row.module }}</strong>
            <span class="audit-subtle audit-mono">{{ row.tableName }}</span>
          </div>
        </template>

        <template #cell-recordPk="{ row }">
          <span class="audit-mono">#{{ row.recordPk }}</span>
        </template>

        <template #cell-actorUsername="{ row }">
          <div class="audit-entity-cell">
            <span>{{ row.actorEmail || row.actorUsername || `BD: ${row.dbUser}` }}</span>
            <span v-if="row.actorEmail || row.actorUsername" class="audit-subtle">
              BD: {{ row.dbUser }}<template v-if="row.actorUserId"> · ID {{ row.actorUserId }}</template>
            </span>
          </div>
        </template>

        <template #cell-changedFields="{ row }">
          <span class="audit-summary-text">{{ summarizeChange(row) }}</span>
        </template>

        <template #cell-id="{ row }">
          <UiButton variant="secondary" @click="openDetail(row)">Ver detalle</UiButton>
        </template>
      </UiTable>

      <div v-if="totalPages > 1" class="audit-pagination">
        <span class="audit-subtle">
          Página {{ page }} de {{ totalPages }} ({{ totalCount }} registros)
        </span>
        <div class="audit-pagination-buttons">
          <UiButton variant="secondary" :disabled="page <= 1 || isLoading" @click="goToPage(page - 1)">
            Anterior
          </UiButton>
          <UiButton variant="secondary" :disabled="page >= totalPages || isLoading" @click="goToPage(page + 1)">
            Siguiente
          </UiButton>
        </div>
      </div>
    </UiCard>

    <UiDialog v-model="detailOpen" title="Detalle del evento de auditoría" size="lg">
      <div v-if="selectedLog" class="audit-detail">
        <div class="audit-meta-grid">
          <div class="audit-meta-item">
            <span class="audit-meta-label">Evento / Acción</span>
            <div class="audit-meta-value-inline">
              <span class="audit-mono">#{{ selectedLog.id }}</span>
              <UiBadge :tone="OPERATION_META[selectedLog.operation]?.tone ?? 'info'">
                {{ OPERATION_META[selectedLog.operation]?.label ?? selectedLog.operation }}
              </UiBadge>
            </div>
          </div>

          <div class="audit-meta-item">
            <span class="audit-meta-label">Fecha y hora</span>
            <span class="audit-mono">{{ formatDateTime(selectedLog.occurredAt) }}</span>
          </div>

          <div class="audit-meta-item">
            <span class="audit-meta-label">Módulo / Tabla</span>
            <span>{{ MODULE_LABELS[selectedLog.module] ?? selectedLog.module }} ({{ selectedLog.tableName }})</span>
          </div>

          <div class="audit-meta-item">
            <span class="audit-meta-label">Registro (PK)</span>
            <span class="audit-mono">{{ selectedLog.recordPk }}</span>
          </div>

          <div class="audit-meta-item">
            <span class="audit-meta-label">Usuario de aplicación</span>
            <span>
              {{ selectedLog.actorEmail || selectedLog.actorUsername || 'Operación sin sesión HTTP' }}
              <template v-if="selectedLog.actorUserId"> (ID {{ selectedLog.actorUserId }})</template>
            </span>
          </div>

          <div class="audit-meta-item">
            <span class="audit-meta-label">Usuario de BD / Transacción</span>
            <span class="audit-mono">{{ selectedLog.dbUser }} · tx {{ selectedLog.transactionId }}</span>
          </div>

          <div v-if="selectedLog.requestId" class="audit-meta-item">
            <span class="audit-meta-label">Request ID</span>
            <span class="audit-mono">{{ selectedLog.requestId }}</span>
          </div>

          <div v-if="selectedLog.clientAddr || selectedLog.applicationName" class="audit-meta-item">
            <span class="audit-meta-label">Origen</span>
            <span class="audit-mono">
              {{ selectedLog.clientAddr || 'local' }}
              <template v-if="selectedLog.applicationName"> · {{ selectedLog.applicationName }}</template>
            </span>
          </div>
        </div>

        <section class="audit-diff-section">
          <h3>Detalle de cambios</h3>
          <div v-if="diffRows.length === 0" class="audit-subtle">
            No se registraron diferencias de columnas.
          </div>
          <div v-else class="table-wrap" tabindex="0" role="region" aria-label="Comparativa de campos modificados">
            <table class="audit-diff-table">
              <thead>
                <tr>
                  <th scope="col">Campo</th>
                  <th scope="col">Valor anterior</th>
                  <th scope="col">Valor nuevo</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="diff in diffRows" :key="diff.field">
                  <td class="audit-mono">{{ diff.field }}</td>
                  <td class="audit-value-cell audit-value-old">{{ diff.before }}</td>
                  <td class="audit-value-cell audit-value-new">{{ diff.after }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </section>
      </div>

      <template #footer>
        <UiButton variant="secondary" @click="detailOpen = false">Cerrar</UiButton>
      </template>
    </UiDialog>
  </UiBasePage>
</template>

<style scoped>
.audit-header-actions {
  display: flex;
  align-items: center;
  gap: 0.75rem;
}

.audit-filters-card,
.audit-table-card {
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.audit-filters-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
  gap: 0.875rem;
}

.audit-filter-search {
  grid-column: span 2;
}

@media (max-width: 720px) {
  .audit-filter-search {
    grid-column: span 1;
  }
}

.audit-filter-field {
  display: flex;
  flex-direction: column;
  gap: 0.35rem;
}

.audit-filter-label {
  font-size: 0.8125rem;
  font-weight: 600;
  color: var(--color-text-secondary, #475569);
}

.audit-input {
  width: 100%;
  min-height: 2.35rem;
  padding: 0.45rem 0.65rem;
  border: 1px solid var(--color-border, #cbd5e1);
  border-radius: 8px;
  background: var(--color-surface, #ffffff);
  color: var(--color-text-primary, #0f172a);
  font: inherit;
  font-size: 0.875rem;
}

.audit-input-compact {
  width: auto;
  min-height: 2rem;
  padding: 0.25rem 0.5rem;
}

.audit-filters-footer {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  padding-top: 0.5rem;
  border-top: 1px solid var(--color-border-subtle, #e2e8f0);
}

.audit-filters-footer-actions {
  display: flex;
  align-items: center;
  gap: 0.75rem;
}

.audit-pagesize-label {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  font-size: 0.85rem;
  color: var(--color-text-secondary, #475569);
}

.audit-count-summary {
  font-size: 0.875rem;
  font-weight: 500;
  color: var(--color-text-secondary, #475569);
}

.audit-entity-cell {
  display: flex;
  flex-direction: column;
  gap: 0.15rem;
}

.audit-subtle {
  font-size: 0.8rem;
  color: var(--color-text-secondary, #64748b);
}

.audit-mono {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.82rem;
}

.audit-summary-text {
  font-size: 0.85rem;
}

.audit-empty-state {
  padding: 2rem 1rem;
  text-align: center;
  color: var(--color-text-secondary, #64748b);
}

.audit-pagination {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  padding-top: 0.5rem;
}

.audit-pagination-buttons {
  display: flex;
  gap: 0.5rem;
}

.audit-detail {
  display: flex;
  flex-direction: column;
  gap: 1.25rem;
}

.audit-meta-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 0.75rem 1rem;
  padding: 0.875rem;
  border: 1px solid var(--color-border-subtle, #e2e8f0);
  border-radius: 10px;
  background: var(--color-surface-muted, #f8fafc);
}

.audit-meta-item {
  display: flex;
  flex-direction: column;
  gap: 0.2rem;
}

.audit-meta-label {
  font-size: 0.75rem;
  font-weight: 600;
  color: var(--color-text-secondary, #64748b);
}

.audit-meta-value-inline {
  display: flex;
  align-items: center;
  gap: 0.5rem;
}

.audit-diff-section {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}

.audit-diff-section h3 {
  margin: 0;
  font-size: 0.95rem;
}

.audit-diff-table {
  width: 100%;
  border-collapse: collapse;
}

.audit-value-cell {
  max-width: 280px;
  word-break: break-word;
  white-space: pre-wrap;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.8rem;
}

.audit-value-old {
  color: var(--color-danger-text, #991b1b);
}

.audit-value-new {
  color: var(--color-success-text, #166534);
}
</style>
