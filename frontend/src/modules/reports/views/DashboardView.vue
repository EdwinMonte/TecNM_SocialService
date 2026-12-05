<script setup lang="ts">
import { problemCode, problemMessage } from '../../../shared/api/problemDetails'
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { UiAlert, UiBasePage, UiButton, UiCard } from '../../../shared/components'
import { useRealtimeRefresh } from '../../../shared/composables/useRealtime'
import { hasRole } from '../../../shared/composables/useSession'
import { getDashboardMetrics } from '../api/reportsApi'
import type { DashboardMetrics } from '../types/reports'

const router = useRouter()
const canManagePeriods = computed(() => hasRole('admin', 'department_head'))
const data = ref<DashboardMetrics | null>(null)
const isLoading = ref(true)
const errorMessage = ref('')
const isMissingPeriods = ref(false)

async function loadData() {
  isLoading.value = true
  errorMessage.value = ''
  isMissingPeriods.value = false
  try {
    data.value = await getDashboardMetrics()
  } catch (err: any) {
    if (problemCode(err) === 'academic_periods.not_found') {
      data.value = null
      isMissingPeriods.value = true
    } else {
      errorMessage.value = problemMessage(err, 'Error al cargar métricas de Vinculación')
    }
  } finally {
    isLoading.value = false
  }
}

onMounted(() => {
  loadData()
})

useRealtimeRefresh(
  () => true,
  () => loadData(),
)
</script>

<template>
  <UiBasePage :fluid="true" class="fullscreen-page">
    <header class="exec-header">
      <div class="exec-header__left">
        <div class="exec-eyebrow">
          <span class="exec-badge">INDICADORES OPERATIVOS</span>
          <span class="exec-period">· Servicio Social, Prácticas Profesionales y Calidad</span>
        </div>
        <div class="title-row">
          <h1 class="exec-title">Panel de Control de Vinculación</h1>
          <UiButton variant="secondary" size="sm" :disabled="isLoading" @click="loadData">
            {{ isLoading ? 'Actualizando...' : 'Actualizar' }}
          </UiButton>
        </div>
      </div>
    </header>

    <UiAlert v-if="isMissingPeriods" tone="info" class="compact-alert">
      <div style="display: flex; align-items: center; justify-content: space-between; gap: 0.75rem; flex-wrap: wrap;">
        <span>
          Aún no hay periodos académicos registrados.
          <template v-if="canManagePeriods">
            Registra y activa el periodo vigente para habilitar los indicadores operativos.
          </template>
          <template v-else>
            Solicita a Jefatura de Vinculación o Administración el alta del periodo vigente.
          </template>
        </span>
        <UiButton
          v-if="canManagePeriods"
          variant="primary"
          size="sm"
          @click="router.push('/catalogs/academic-periods')"
        >
          Configurar periodos académicos
        </UiButton>
      </div>
    </UiAlert>

    <UiAlert v-else-if="errorMessage" tone="danger" class="compact-alert">{{ errorMessage }}</UiAlert>

    <div v-if="isLoading" class="loading-box">Cargando indicadores...</div>

    <div v-else-if="data" class="dashboard-content">
      <div class="metrics-grid">
        <UiCard class="metric-card">
          <span class="metric-label">REVISIONES PENDIENTES</span>
          <strong class="metric-value metric-value--danger">{{ data.pendingDocumentReviews }}</strong>
          <small class="metric-sub">Documentos en espera de dictamen</small>
        </UiCard>

        <UiCard class="metric-card">
          <span class="metric-label">CONVENIOS POR VENCER</span>
          <strong class="metric-value metric-value--warning">{{ data.agreementsExpiringSoon }}</strong>
          <small class="metric-sub">Próximos a vencer en &lt; 30 días</small>
        </UiCard>

        <UiCard class="metric-card">
          <span class="metric-label">INCIDENCIAS PNC (ISO 9001)</span>
          <strong class="metric-value metric-value--purple">{{ data.openNonConformances }}</strong>
          <small class="metric-sub">Productos No Conformes abiertos</small>
        </UiCard>
      </div>

      <div class="dashboard-status-grid">
        <UiCard title="Servicio Social por Estatus" class="status-card">
          <div class="status-list">
            <div v-for="(count, status) in data.socialService" :key="status" class="status-row">
              <span class="status-name">{{ status }}</span>
              <strong class="status-count">{{ count }}</strong>
            </div>
          </div>
        </UiCard>

        <UiCard title="Prácticas Profesionales por Estatus" class="status-card">
          <div class="status-list">
            <div v-for="(count, status) in data.internships" :key="status" class="status-row">
              <span class="status-name">{{ status }}</span>
              <strong class="status-count">{{ count }}</strong>
            </div>
          </div>
        </UiCard>
      </div>
    </div>
  </UiBasePage>
</template>

<style scoped>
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
  margin-bottom: 0.65rem;
  flex-shrink: 0;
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
}

.compact-alert {
  margin-bottom: 0.6rem;
  flex-shrink: 0;
}

.loading-box {
  padding: 2rem;
  text-align: center;
  color: var(--color-text-secondary);
}

.dashboard-content {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  display: flex;
  flex-direction: column;
  gap: 0.85rem;
}

.metrics-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 0.75rem;
  flex-shrink: 0;
}

.metric-card {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
}

.metric-label {
  font-size: 0.72rem;
  font-weight: 700;
  letter-spacing: 0.04em;
  color: var(--color-text-secondary);
}

.metric-value {
  font-size: 1.85rem;
  font-weight: 800;
  line-height: 1.15;
}

.metric-value--danger {
  color: var(--color-danger-strong, var(--color-danger));
}

.metric-value--warning {
  color: var(--color-warning-strong, var(--color-warning));
}

.metric-value--purple {
  color: var(--color-purple);
}

.metric-sub {
  font-size: 0.76rem;
  color: var(--color-text-secondary);
}

.dashboard-status-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0.75rem;
}

.status-list {
  display: flex;
  flex-direction: column;
}

.status-row {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 0.45rem 0;
  border-bottom: 1px solid var(--color-border-light);
  font-size: 0.84rem;
}

.status-row:last-child {
  border-bottom: none;
}

.status-name {
  text-transform: capitalize;
  color: var(--color-text-secondary);
}

.status-count {
  color: var(--color-text-primary);
  font-variant-numeric: tabular-nums;
}

@media (max-width: 900px) {
  .fullscreen-page {
    height: auto !important;
    max-height: none !important;
    overflow: visible !important;
    padding: 4px 0 12px !important;
  }

  .dashboard-status-grid {
    grid-template-columns: 1fr;
  }
}
</style>
