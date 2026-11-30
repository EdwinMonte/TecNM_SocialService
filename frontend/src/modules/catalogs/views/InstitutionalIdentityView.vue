<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { http } from '../../../shared/api/http'
import { problemMessage } from '../../../shared/api/problemDetails'
import { UiAlert, UiBadge, UiBasePage, UiButton, UiCard } from '../../../shared/components'

type Authority = {
  id: number
  title: string | null
  fullName: string
  position: string
  isActive: boolean
  createdAt?: string
}

type Logo = {
  id: number
  name: string
  width: number
  height: number
  createdAt: string
}

const roles = {
  institute_director: 'Dirección',
  outreach_division_head: 'Jefatura de Vinculación',
  social_service_head: 'Oficina de Servicio Social',
  internship_coordinator: 'Coordinación de Prácticas',
} as const

type RoleKey = keyof typeof roles

const roleShortLabels: Record<RoleKey, string> = {
  institute_director: 'Dirección',
  outreach_division_head: 'Vinculación',
  social_service_head: 'Servicio Social',
  internship_coordinator: 'Prácticas Prof.',
}

const authorities = ref<Record<string, Authority | null>>({})
const logos = ref<Logo[]>([])
const logoThumbs = ref<Record<number, string>>({})
const roleKey = ref<RoleKey>('institute_director')
const title = ref('')
const fullName = ref('')
const position = ref('')
const name = ref('')
const file = ref<File>()
const uploadInput = ref<HTMLInputElement>()
const history = ref<Authority[]>([])
const logoSearch = ref('')
const busy = ref(false)
const error = ref('')
const message = ref('')
let disposed = false

const activeAuthoritiesCount = computed(
  () => Object.values(authorities.value).filter((a) => Boolean(a)).length,
)

const filteredLogos = computed(() => {
  const q = logoSearch.value.trim().toLowerCase()
  if (!q) return logos.value
  return logos.value.filter(
    (l) => l.name.toLowerCase().includes(q) || String(l.id).includes(q),
  )
})

function formatShortDate(iso?: string): string {
  if (!iso) return '—'
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return '—'
  return new Intl.DateTimeFormat('es-MX', { dateStyle: 'medium' }).format(d)
}

async function run(work: () => Promise<void>): Promise<void> {
  busy.value = true
  error.value = ''
  message.value = ''
  try {
    await work()
  } catch (cause) {
    error.value = problemMessage(cause, 'La operación no pudo completarse.')
  } finally {
    busy.value = false
  }
}

async function csrf() {
  const { data } = await http.get<{ token: string }>('/template-management/csrf')
  return { headers: { 'X-CSRF-TOKEN': data.token } }
}

async function loadHistory(): Promise<void> {
  history.value = (
    await http.get<{ items: Authority[] }>('/institutional-authorities', {
      params: { roleKey: roleKey.value, isActive: false, pageSize: 100 },
    })
  ).data.items
}

function selectRoleTab(target: RoleKey): void {
  if (busy.value || roleKey.value === target) return
  roleKey.value = target
  void run(loadHistory)
}

async function activate(): Promise<void> {
  const { data } = await http.post<Authority>(
    '/institutional-authorities',
    {
      roleKey: roleKey.value,
      title: title.value,
      fullName: fullName.value,
      position: position.value,
    },
    await csrf(),
  )
  authorities.value[roleKey.value] = data
  title.value = fullName.value = position.value = ''
  await loadHistory()
  message.value = 'Titular activado para futuras descargas.'
}

async function upload(): Promise<void> {
  if (!file.value) return
  const body = new FormData()
  body.append('name', name.value)
  body.append('file', file.value)
  const { data } = await http.post<Logo>('/template-management/logos', body, await csrf())
  logos.value.unshift(data)
  name.value = ''
  file.value = undefined
  if (uploadInput.value) uploadInput.value.value = ''
  message.value = 'Revisión disponible en el editor de plantillas.'
}

async function loadAll(): Promise<void> {
  const [active, library] = await Promise.all([
    http.get<Record<string, Authority | null>>('/institutional-authorities/active'),
    http.get<Logo[]>('/template-management/logos'),
  ])
  authorities.value = active.data
  logos.value = library.data
  await loadHistory()
}

watch(
  () => logos.value.slice(0, 16).map((l) => l.id),
  async (ids) => {
    await Promise.all(
      ids
        .filter((id) => !logoThumbs.value[id])
        .map(async (id) => {
          try {
            const { data } = await http.get<Blob>(`/template-management/logos/${id}/image`, {
              responseType: 'blob',
            })
            if (!disposed && !logoThumbs.value[id]) {
              logoThumbs.value[id] = URL.createObjectURL(data)
            }
          } catch {
            /* Miniatura opcional */
          }
        }),
    )
  },
  { immediate: true },
)

onMounted(() => run(loadAll))

onBeforeUnmount(() => {
  disposed = true
  Object.values(logoThumbs.value).forEach(URL.revokeObjectURL)
})
</script>

<template>
  <UiBasePage :fluid="true" class="fullscreen-page">
    <!-- Encabezado Ejecutivo Compacto -->
    <header class="exec-header">
      <div class="exec-header__left">
        <div class="exec-eyebrow">
          <span class="exec-badge">IDENTIDAD INSTITUCIONAL Y FIRMANTES OFICIALES</span>
          <span class="exec-period">· SGC ISO 9001:2015 · Plantel 05DIT0001V</span>
        </div>
        <div class="title-row">
          <h1 class="exec-title">Autoridades y logotipos</h1>
          <div class="header-actions">
            <UiButton variant="secondary" size="sm" :disabled="busy" @click="run(loadAll)">
              Sincronizar
            </UiButton>
          </div>
        </div>
      </div>

      <div class="exec-kpis" aria-label="Indicadores de identidad institucional">
        <div class="mini-kpi mini-kpi--static">
          <span class="mini-kpi__label">Cargos PDF</span>
          <strong class="mini-kpi__value">4</strong>
        </div>
        <div class="mini-kpi mini-kpi--emerald mini-kpi--static">
          <span class="mini-kpi__label">Titulares Activos</span>
          <strong class="mini-kpi__value">{{ activeAuthoritiesCount }}</strong>
        </div>
        <div class="mini-kpi mini-kpi--navy mini-kpi--static">
          <span class="mini-kpi__label">Historial Cargo</span>
          <strong class="mini-kpi__value">{{ history.length }}</strong>
        </div>
        <div class="mini-kpi mini-kpi--gold mini-kpi--static">
          <span class="mini-kpi__label">Revisiones PNG</span>
          <strong class="mini-kpi__value">{{ logos.length }}</strong>
        </div>
      </div>
    </header>

    <UiAlert v-if="error" tone="danger" class="compact-banner">{{ error }}</UiAlert>
    <div v-if="message" role="status" class="identity-status-banner">
      <span class="identity-status-dot" aria-hidden="true" />
      <span class="identity-status-text">{{ message }}</span>
      <button type="button" class="status-close-btn" aria-label="Ocultar aviso" @click="message = ''">
        ✕
      </button>
    </div>

    <!-- Cuadrícula Simétrica 2 Columnas a 100dvh Sin Scroll Exterior -->
    <div class="identity-grid" :aria-busy="busy">
      <!-- Columna Izquierda: Autoridades Institucionales -->
      <UiCard class="pane-card" aria-labelledby="authority-heading">
        <div class="pane-head">
          <div>
            <h2 id="authority-heading" class="pane-title">Autoridades institucionales</h2>
            <p class="pane-sub">Sucesión transaccional de firmantes vigentes en oficios y constancias PDF</p>
          </div>
          <UiBadge tone="info">{{ roles[roleKey] }}</UiBadge>
        </div>

        <!-- Selector accesible + Pestañas rápidas de cargo -->
        <div class="role-toolbar">
          <div class="field-group role-select-col">
            <label for="authority-role-select">Cargo institucional</label>
            <select
              id="authority-role-select"
              v-model="roleKey"
              class="compact-select"
              :disabled="busy"
              @change="run(loadHistory)"
            >
              <option v-for="(label, key) in roles" :key="key" :value="key">{{ label }}</option>
            </select>
          </div>

          <div class="role-pills" role="tablist" aria-label="Cargos institucionales">
            <button
              v-for="(_, key) in roles"
              :key="key"
              type="button"
              class="role-pill-btn"
              :class="{ 'role-pill-btn--active': roleKey === key }"
              :disabled="busy"
              @click="selectRoleTab(key)"
            >
              {{ roleShortLabels[key] }}
            </button>
          </div>
        </div>

        <!-- Recuadro Compacto: Titular Vigente -->
        <div class="active-holder-box">
          <div class="active-holder-box__top">
            <span class="box-tag">TITULAR VIGENTE EN PLANTILLAS</span>
            <UiBadge :tone="authorities[roleKey] ? 'success' : 'warning'">
              {{ authorities[roleKey] ? 'Activo' : 'Pendiente' }}
            </UiBadge>
          </div>
          <template v-if="authorities[roleKey]">
            <strong class="holder-name">
              {{ authorities[roleKey]?.title }} {{ authorities[roleKey]?.fullName }}
            </strong>
            <span class="holder-pos">{{ authorities[roleKey]?.position }}</span>
          </template>
          <span v-else class="holder-empty">Titular pendiente de registrar para este cargo.</span>
        </div>

        <!-- Recuadro Compacto de Edición: Activar Nuevo Titular -->
        <form class="compact-edit-box" @submit.prevent="run(activate)">
          <div class="edit-box-head">
            <span class="box-tag">REGISTRAR REEMPLAZO DE TITULAR</span>
            <span class="box-hint">Desactiva automáticamente al firmante anterior</span>
          </div>

          <div class="authority-form-row-1">
            <div class="field-group">
              <label for="authority-title-input">Título académico</label>
              <input
                id="authority-title-input"
                v-model="title"
                class="compact-input"
                maxlength="32"
                placeholder="Ej. M.I., Ing."
              />
            </div>

            <div class="field-group">
              <label for="authority-name-input">Nombre del nuevo titular</label>
              <input
                id="authority-name-input"
                v-model="fullName"
                class="compact-input"
                maxlength="180"
                placeholder="Nombre completo del titular"
                required
              />
            </div>
          </div>

          <div class="authority-form-row-2">
            <div class="field-group">
              <label for="authority-position-input">Cargo para el PDF</label>
              <input
                id="authority-position-input"
                v-model="position"
                class="compact-input"
                maxlength="180"
                placeholder="Denominación oficial impresa en el formato"
                required
              />
            </div>

            <UiButton type="submit" variant="primary" size="sm" :disabled="busy">
              Activar titular
            </UiButton>
          </div>
        </form>

        <!-- Tabla Interna con Scroll: Titulares Anteriores -->
        <div class="inner-table-section">
          <div class="inner-table-head">
            <span class="box-tag">HISTORIAL DE TITULARES ANTERIORES</span>
            <span class="box-hint">{{ history.length }} registros</span>
          </div>

          <div class="inner-table-scroll">
            <table class="compact-table">
              <thead>
                <tr>
                  <th scope="col">FIRMANTE HISTÓRICO</th>
                  <th scope="col">CARGO IMPRESO</th>
                  <th scope="col">ESTATUS</th>
                </tr>
              </thead>
              <tbody>
                <tr v-if="history.length === 0">
                  <td colspan="3" class="empty-td">
                    Sin rotaciones previas registradas para este cargo.
                  </td>
                </tr>
                <tr v-for="item in history" :key="item.id">
                  <td>
                    <strong>{{ item.title ? `${item.title} ` : '' }}{{ item.fullName }}</strong>
                  </td>
                  <td>{{ item.position }}</td>
                  <td><UiBadge tone="info">Histórico</UiBadge></td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </UiCard>

      <!-- Columna Derecha: Biblioteca de Logotipos PNG -->
      <UiCard class="pane-card" aria-labelledby="logos-heading">
        <div class="pane-head">
          <div>
            <h2 id="logos-heading" class="pane-title">Biblioteca de logotipos</h2>
            <p class="pane-sub">Revisiones PNG inmutables disponibles para encabezados y sellos en plantillas</p>
          </div>
          <UiBadge tone="purple">{{ logos.length }} PNG</UiBadge>
        </div>

        <!-- Recuadro Compacto de Carga de Logotipo -->
        <form class="compact-edit-box" @submit.prevent="run(upload)">
          <div class="edit-box-head">
            <span class="box-tag">CARGAR NUEVA REVISIÓN PNG</span>
            <span class="box-hint">Máx. 2 MB · Fondo transparente recomendado</span>
          </div>

          <div class="logo-upload-grid">
            <div class="field-group">
              <label for="logo-name-input">Nombre del logotipo</label>
              <input
                id="logo-name-input"
                v-model="name"
                class="compact-input"
                maxlength="100"
                placeholder="Ej. Encabezado Oficial 2026"
                required
              />
            </div>

            <div class="field-group">
              <label for="logo-file-input">Archivo PNG</label>
              <input
                id="logo-file-input"
                ref="uploadInput"
                type="file"
                accept="image/png"
                class="compact-file-input"
                required
                @change="file = ($event.target as HTMLInputElement).files?.[0]"
              />
            </div>

            <UiButton type="submit" variant="primary" size="sm" :disabled="busy || !file">
              Cargar revisión
            </UiButton>
          </div>
        </form>

        <!-- Buscador rápido + Tabla Interna con Scroll de Logotipos -->
        <div class="inner-table-section">
          <div class="inner-table-head">
            <span class="box-tag">CATÁLOGO DE REVISIONES REGISTRADAS</span>
            <input
              v-model="logoSearch"
              type="search"
              class="mini-search-input"
              placeholder="Filtrar por nombre o #..."
              aria-label="Filtrar logotipos registrados"
            />
          </div>

          <div class="inner-table-scroll">
            <table class="compact-table">
              <thead>
                <tr>
                  <th scope="col">VISTA</th>
                  <th scope="col">IDENTIFICADOR / NOMBRE</th>
                  <th scope="col">DIMENSIONES</th>
                  <th scope="col">ALTA</th>
                </tr>
              </thead>
              <tbody>
                <tr v-if="filteredLogos.length === 0">
                  <td colspan="4" class="empty-td">No se encontraron logotipos con ese criterio.</td>
                </tr>
                <tr v-for="logo in filteredLogos" :key="logo.id">
                  <td class="td-thumb">
                    <div class="thumb-chip">
                      <img
                        v-if="logoThumbs[logo.id]"
                        :src="logoThumbs[logo.id]"
                        :alt="logo.name"
                      />
                      <span v-else class="thumb-placeholder">PNG</span>
                    </div>
                  </td>
                  <td>
                    <div class="logo-cell-title">
                      <strong>{{ logo.name }}</strong>
                      <span>revisión {{ logo.id }}</span>
                    </div>
                  </td>
                  <td>
                    <code class="dim-pill">{{ logo.width }} × {{ logo.height }} px</code>
                  </td>
                  <td class="td-date">{{ formatShortDate(logo.createdAt) }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </UiCard>
    </div>
  </UiBasePage>
</template>

<style scoped>
/* 100dvh estricto sin scroll exterior */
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
  margin-bottom: 0.5rem;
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
  gap: 0.4rem;
  margin-bottom: 0.1rem;
  flex-wrap: wrap;
}

.exec-badge {
  font-size: 0.63rem;
  font-weight: 800;
  letter-spacing: 0.06em;
  padding: 0.12rem 0.46rem;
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
  line-height: 1.15;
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
  min-width: 98px;
  border-radius: 8px;
  border: 1px solid var(--color-border-medium);
  background: var(--color-surface-white);
  color: var(--color-text-primary);
}

.mini-kpi--static {
  cursor: default;
}

.mini-kpi__label {
  font-size: 0.63rem;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--color-text-secondary);
}

.mini-kpi__value {
  font-size: 1.12rem;
  font-weight: 800;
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

.compact-banner {
  margin-bottom: 0.45rem;
  flex-shrink: 0;
}

.identity-status-banner {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  padding: 0.35rem 0.7rem;
  margin-bottom: 0.45rem;
  border-radius: 7px;
  background: var(--color-success-badge, color-mix(in srgb, var(--color-success) 14%, transparent));
  border: 1px solid var(--color-success-border, color-mix(in srgb, var(--color-success) 38%, transparent));
  color: var(--color-success-text, var(--color-text-primary));
  font-size: 0.76rem;
  font-weight: 600;
  flex-shrink: 0;
}

.identity-status-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--color-success);
  flex-shrink: 0;
}

.identity-status-text {
  flex: 1;
}

.status-close-btn {
  border: 0;
  background: transparent;
  color: inherit;
  font-size: 0.75rem;
  cursor: pointer;
  padding: 0 4px;
}

/* Grid Principal 2 Columnas Fijas */
.identity-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0.7rem;
  flex: 1;
  min-height: 0;
  overflow: hidden;
}

.pane-card {
  height: 100%;
  min-height: 0;
  min-width: 0;
  overflow: hidden;
  padding: 10px 14px !important;
  border: 1px solid var(--color-border);
  background: var(--color-surface-white);
  display: flex;
  flex-direction: column;
  gap: 0.55rem;
}

.pane-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.5rem;
  padding-bottom: 0.4rem;
  border-bottom: 1px solid var(--color-border-light);
  flex-shrink: 0;
}

.pane-title {
  margin: 0;
  font-size: 0.9rem;
  font-weight: 800;
  color: var(--color-text-primary);
}

.pane-sub {
  margin: 0.1rem 0 0;
  font-size: 0.71rem;
  color: var(--color-text-secondary);
}

/* Barra de Cargo */
.role-toolbar {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 0.5rem;
  flex-wrap: wrap;
  flex-shrink: 0;
}

.role-select-col {
  min-width: 175px;
  flex: 1;
}

.role-pills {
  display: inline-flex;
  align-items: center;
  gap: 2px;
  padding: 2px;
  border-radius: 6px;
  background: var(--input-bg);
  border: 1px solid var(--input-border);
}

.role-pill-btn {
  min-height: 26px;
  padding: 0 0.55rem;
  border-radius: 4px;
  border: 1px solid transparent;
  background: transparent;
  color: var(--color-text-secondary);
  font-size: 0.7rem;
  font-weight: 700;
  cursor: pointer;
}

.role-pill-btn--active {
  background: var(--color-primary);
  color: var(--color-white);
  border-color: var(--color-accent);
}

/* Recuadro de Titular Vigente */
.active-holder-box {
  padding: 0.5rem 0.65rem;
  border-radius: 7px;
  border: 1px solid var(--color-border);
  background: var(--surface-toolbar);
  display: flex;
  flex-direction: column;
  gap: 0.14rem;
  flex-shrink: 0;
}

.active-holder-box__top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.4rem;
}

.holder-name {
  font-size: 0.82rem;
  font-weight: 700;
  color: var(--color-text-primary);
}

.holder-pos {
  font-size: 0.73rem;
  color: var(--color-text-secondary);
}

.holder-empty {
  font-size: 0.74rem;
  color: var(--color-text-secondary);
}

/* Recuadros Compactos de Edición */
.compact-edit-box {
  padding: 0.55rem 0.7rem;
  border-radius: 8px;
  border: 1px solid var(--color-border);
  background: var(--color-bg-light);
  display: flex;
  flex-direction: column;
  gap: 0.45rem;
  flex-shrink: 0;
}

.edit-box-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.4rem;
  flex-wrap: wrap;
}

.box-tag {
  font-size: 0.63rem;
  font-weight: 800;
  letter-spacing: 0.05em;
  color: var(--color-accent);
}

.box-hint {
  font-size: 0.68rem;
  color: var(--color-text-secondary);
}

.authority-form-row-1 {
  display: grid;
  grid-template-columns: 118px minmax(0, 1fr);
  gap: 0.45rem;
}

.authority-form-row-2 {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  gap: 0.45rem;
  align-items: end;
}

.logo-upload-grid {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr) auto;
  gap: 0.45rem;
  align-items: end;
}

.field-group {
  display: grid;
  gap: 2px;
  min-width: 0;
}

.field-group label {
  font-size: 0.7rem;
  font-weight: 600;
  color: var(--color-text-secondary);
}

.compact-input,
.compact-select {
  width: 100%;
  min-width: 0;
  min-height: 30px;
  height: 30px;
  padding: 0 0.5rem;
  border-radius: 6px;
  border: 1px solid var(--input-border);
  background: var(--input-bg);
  color: var(--color-text-primary);
  font-size: 0.76rem;
  box-sizing: border-box;
  outline: none;
}

.compact-input:focus,
.compact-select:focus,
.mini-search-input:focus {
  border-color: var(--color-border-focus);
  box-shadow: 0 0 0 2px color-mix(in srgb, var(--color-border-focus) 20%, transparent);
}

.compact-file-input {
  width: 100%;
  min-height: 30px;
  height: 30px;
  padding: 3px 5px;
  border-radius: 6px;
  border: 1px solid var(--input-border);
  background: var(--input-bg);
  color: var(--color-text-primary);
  font-size: 0.72rem;
  box-sizing: border-box;
}

/* Sección de Tabla con Scroll Interno */
.inner-table-section {
  flex: 1;
  min-height: 0;
  border: 1px solid var(--color-border);
  border-radius: 8px;
  background: var(--color-surface-white);
  display: flex;
  flex-direction: column;
  overflow: hidden;
}

.inner-table-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem;
  padding: 0.4rem 0.65rem;
  background: var(--surface-toolbar);
  border-bottom: 1px solid var(--color-border);
  flex-shrink: 0;
}

.mini-search-input {
  width: 165px;
  min-height: 25px;
  height: 25px;
  padding: 0 0.5rem;
  border-radius: 5px;
  border: 1px solid var(--input-border);
  background: var(--input-bg);
  color: var(--color-text-primary);
  font-size: 0.72rem;
  outline: none;
}

.inner-table-scroll {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
}

.compact-table {
  width: 100%;
  border-collapse: collapse;
  text-align: left;
}

.compact-table th {
  padding: 6px 10px;
  font-size: 0.65rem;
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

.compact-table td {
  padding: 5px 10px;
  font-size: 0.75rem;
  border-bottom: 1px solid var(--color-border-light);
  vertical-align: middle;
}

.empty-td {
  text-align: center;
  color: var(--color-text-secondary);
  padding: 1.2rem !important;
}

.td-thumb {
  width: 58px;
}

.thumb-chip {
  width: 48px;
  height: 28px;
  padding: 2px;
  border-radius: 5px;
  border: 1px solid var(--color-border);
  background: #ffffff;
  display: flex;
  align-items: center;
  justify-content: center;
  overflow: hidden;
}

.thumb-chip img {
  max-width: 100%;
  max-height: 100%;
  object-fit: contain;
}

.thumb-placeholder {
  font-size: 0.6rem;
  font-weight: 800;
  color: #64748b;
}

.logo-cell-title {
  display: flex;
  flex-direction: column;
  gap: 1px;
}

.logo-cell-title strong {
  font-size: 0.76rem;
  color: var(--color-text-primary);
}

.logo-cell-title span {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.68rem;
  color: var(--color-text-secondary);
}

.dim-pill {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.69rem;
  padding: 1px 5px;
  border-radius: 4px;
  background: var(--color-bg-light);
  border: 1px solid var(--color-border);
  color: var(--color-text-secondary);
}

.td-date {
  white-space: nowrap;
  font-size: 0.72rem;
  color: var(--color-text-secondary);
}

@media (max-width: 1040px) {
  .logo-upload-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
  .logo-upload-grid :deep(.btn) {
    grid-column: 1 / -1;
    justify-content: center;
  }
}

@media (max-width: 900px) {
  .fullscreen-page {
    height: auto !important;
    max-height: none !important;
    overflow: visible !important;
    padding: 4px 0 12px !important;
  }

  .identity-grid {
    grid-template-columns: minmax(0, 1fr);
    overflow: visible;
  }

  .pane-card {
    height: auto;
    overflow: visible;
  }

  .inner-table-scroll {
    max-height: 260px;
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

  .role-pills {
    width: 100%;
    overflow-x: auto;
  }

  .authority-form-row-1,
  .authority-form-row-2,
  .logo-upload-grid {
    grid-template-columns: minmax(0, 1fr);
  }

  .compact-input,
  .compact-select,
  .compact-file-input {
    min-height: 38px;
    height: 38px;
    font-size: 16px;
  }
}
</style>
