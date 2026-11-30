<script setup lang="ts">
import { computed } from 'vue'
import type { Report911Response } from '../types/reports'

const props = defineProps<{
  rep911: Report911Response
  tramiteType: 'social_service' | 'internship'
}>()

const sectorLabels: Record<string, string> = {
  educational: 'Educativo (TecNM)',
  public: 'Sector Público',
  private: 'Sector Privado',
  social: 'Sector Social',
}

const sizeLabels: Record<string, string> = {
  micro: 'Micro',
  small: 'Pequeña',
  medium: 'Mediana',
  large: 'Grande',
  not_applicable: 'No aplica (Público / Educativo / Social)',
}

const shiftLabels: Record<string, string> = {
  morning: 'Matutino',
  afternoon: 'Vespertino',
  night: 'Nocturno',
}

const nonZeroCareerSector = computed(() =>
  props.rep911.byCareerAndGender.filter((r) => r.total > 0),
)

const sectorTotals = computed(() =>
  props.rep911.byCompanySector.reduce(
    (acc, sec) => {
      acc.male += sec.male
      acc.female += sec.female
      acc.total += sec.total
      acc.withDisability += sec.withDisability
      return acc
    },
    { male: 0, female: 0, total: 0, withDisability: 0 },
  ),
)

const maxCompanySizeTotal = computed(() =>
  Math.max(1, ...props.rep911.byCompanySize.map((sz) => sz.total)),
)
</script>

<template>
  <div class="grid-911">
    <!-- Fila 1 Izquierda: Sección XII — Liberados por Sector -->
    <section class="panel-911">
      <div class="panel-head">
        <div>
          <h2 class="panel-title">Sección XII — Liberados por Sector</h2>
          <span class="panel-sub">Desglose oficial SEP / TecNM por sexo, sector y discapacidad</span>
        </div>
        <span class="panel-pill">{{ sectorTotals.total }} liberados</span>
      </div>

      <div class="panel-table-wrap">
        <table class="stats-table">
          <thead>
            <tr>
              <th>Sector</th>
              <th class="th-center">Hombres</th>
              <th class="th-center">Mujeres</th>
              <th class="th-center">Total</th>
              <th class="th-center">Disc.</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="sec in rep911.byCompanySector" :key="sec.sector" class="stats-tr">
              <td class="sector-name">{{ sectorLabels[sec.sector] || sec.sector }}</td>
              <td class="td-center num">{{ sec.male }}</td>
              <td class="td-center num">{{ sec.female }}</td>
              <td class="td-center num strong">{{ sec.total }}</td>
              <td class="td-center num">{{ sec.withDisability }}</td>
            </tr>
            <tr class="totals-tr">
              <td><strong>Total</strong></td>
              <td class="td-center num">{{ sectorTotals.male }}</td>
              <td class="td-center num">{{ sectorTotals.female }}</td>
              <td class="td-center num strong">{{ sectorTotals.total }}</td>
              <td class="td-center num">{{ sectorTotals.withDisability }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <!-- Fila 1 Derecha: Impacto, Inclusión y Turnos (compacto, sin cortes) -->
    <section class="panel-911">
      <div class="panel-head">
        <div>
          <h2 class="panel-title">Impacto, Inclusión y Turnos (911.10)</h2>
          <span class="panel-sub">Cobertura comunitaria, atención inclusiva y turnos</span>
        </div>
      </div>

      <div class="impact-list">
        <div class="impact-row">
          <span class="impact-label">Estudiantes con Discapacidad (H / M / Total)</span>
          <strong class="impact-value">
            {{ rep911.withDisability.male }} / {{ rep911.withDisability.female }} / {{ rep911.withDisability.total }}
          </strong>
        </div>

        <div v-if="tramiteType === 'social_service'" class="impact-row">
          <span class="impact-label">Trámites con Actividades de Inclusión</span>
          <strong class="impact-value">{{ rep911.withInclusionActivities }}</strong>
        </div>

        <div v-if="tramiteType === 'social_service'" class="impact-row impact-row--highlight">
          <span class="impact-label">Total de Ciudadanos Beneficiados</span>
          <strong class="impact-value">{{ rep911.totalBeneficiaries }} personas</strong>
        </div>

        <div v-if="rep911.byShift.length > 0" class="shifts-grid">
          <div v-for="sh in rep911.byShift" :key="sh.shift" class="shift-pill">
            <span class="shift-pill__label">{{ shiftLabels[sh.shift] || sh.shift }}</span>
            <strong class="shift-pill__val">{{ sh.total }}</strong>
          </div>
        </div>
      </div>
    </section>

    <!-- Fila 2 Izquierda: Matriz Carrera × Sector -->
    <section class="panel-911">
      <div class="panel-head">
        <div>
          <h2 class="panel-title">Sección XII — Matriz Carrera × Sector</h2>
          <span class="panel-sub">Combinaciones con registros liberados en el periodo o ciclo</span>
        </div>
        <span class="panel-pill">{{ nonZeroCareerSector.length }} filas</span>
      </div>

      <div class="panel-table-wrap">
        <table class="stats-table">
          <thead>
            <tr>
              <th>Carrera</th>
              <th>Sector</th>
              <th class="th-center">H</th>
              <th class="th-center">M</th>
              <th class="th-center">NE</th>
              <th class="th-center">Total</th>
              <th class="th-center">Disc.</th>
            </tr>
          </thead>
          <tbody>
            <tr v-if="nonZeroCareerSector.length === 0">
              <td colspan="7" class="td-center empty-msg">Sin registros liberados en este alcance.</td>
            </tr>
            <tr
              v-for="row in nonZeroCareerSector"
              :key="`${row.careerCode}-${row.sector}`"
              class="stats-tr"
            >
              <td>
                <span class="career-badge">{{ row.careerCode }}</span>
              </td>
              <td>{{ sectorLabels[row.sector] || row.sector }}</td>
              <td class="td-center num">{{ row.male }}</td>
              <td class="td-center num">{{ row.female }}</td>
              <td class="td-center num">{{ row.unspecified }}</td>
              <td class="td-center num strong">{{ row.total }}</td>
              <td class="td-center num">{{ row.withDisability }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <!-- Fila 2 Derecha: Sección XIII — Tamaño de Empresa -->
    <section class="panel-911">
      <div class="panel-head">
        <div>
          <h2 class="panel-title">Sección XIII — Colocados por Tamaño de Empresa</h2>
          <span class="panel-sub">Universo de estudiantes con Carta de Aceptación (CA = SI)</span>
        </div>
      </div>

      <div class="panel-table-wrap">
        <table class="stats-table">
          <thead>
            <tr>
              <th>Tamaño de Empresa</th>
              <th class="th-bar">Distribución</th>
              <th class="th-center">Colocados</th>
            </tr>
          </thead>
          <tbody>
            <tr v-if="rep911.byCompanySize.length === 0">
              <td colspan="3" class="td-center empty-msg">Sin registros colocados en este alcance.</td>
            </tr>
            <tr v-for="sz in rep911.byCompanySize" :key="sz.companySize" class="stats-tr">
              <td class="sector-name">{{ sizeLabels[sz.companySize] || sz.companySize }}</td>
              <td class="td-bar">
                <div class="mini-bar-track">
                  <div
                    class="mini-bar-fill"
                    :style="{ width: `${Math.round((sz.total / maxCompanySizeTotal) * 100)}%` }"
                  />
                </div>
              </td>
              <td class="td-center num strong">{{ sz.total }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>
  </div>
</template>

<style scoped>
.grid-911 {
  display: grid;
  grid-template-columns: minmax(0, 1.32fr) minmax(0, 1fr);
  gap: 0.75rem;
  align-items: start;
}

.panel-911 {
  display: flex;
  flex-direction: column;
  padding: 0.75rem 0.9rem;
  border-radius: 10px;
  border: 1px solid var(--color-border);
  background: var(--surface-toolbar);
  min-width: 0;
}

.panel-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.5rem;
  padding-bottom: 0.45rem;
  margin-bottom: 0.55rem;
  border-bottom: 1px solid var(--color-border-light);
}

.panel-title {
  margin: 0;
  font-size: 0.84rem;
  font-weight: 800;
  color: var(--color-text-primary);
}

.panel-sub {
  display: block;
  margin-top: 1px;
  font-size: 0.71rem;
  color: var(--color-text-secondary);
}

.panel-pill {
  flex-shrink: 0;
  font-size: 0.67rem;
  font-weight: 700;
  padding: 0.14rem 0.48rem;
  border-radius: 99px;
  background: var(--color-surface-white);
  border: 1px solid var(--color-border);
  color: var(--color-text-secondary);
  white-space: nowrap;
}

.panel-table-wrap {
  border-radius: 7px;
  overflow-x: auto;
  border: 1px solid var(--color-border);
  background: var(--color-surface-white);
}

.stats-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.77rem;
}

.stats-table th {
  padding: 6px 8px;
  font-size: 0.64rem;
  font-weight: 700;
  letter-spacing: 0.04em;
  text-transform: uppercase;
  background: var(--surface-table-head);
  color: var(--color-text-secondary);
  border-bottom: 1px solid var(--color-border-medium);
  text-align: left;
  white-space: nowrap;
}

.stats-table td {
  padding: 6px 8px;
  border-bottom: 1px solid var(--color-border-light);
  color: var(--color-text-primary);
}

.totals-tr td {
  background: var(--surface-toolbar);
  border-top: 1px solid var(--color-border-medium);
  border-bottom: none;
}

.th-center,
.td-center {
  text-align: center !important;
  white-space: nowrap;
}

.th-bar,
.td-bar {
  width: 110px;
}

.mini-bar-track {
  height: 6px;
  border-radius: 99px;
  background: var(--color-border-light);
  overflow: hidden;
}

.mini-bar-fill {
  height: 100%;
  border-radius: 99px;
  background: var(--color-primary);
}

.num {
  font-variant-numeric: tabular-nums;
}

.strong {
  font-weight: 700;
}

.sector-name {
  font-weight: 600;
}

.career-badge {
  display: inline-block;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.69rem;
  font-weight: 800;
  padding: 0.06rem 0.36rem;
  border-radius: 4px;
  background: var(--color-info-badge);
  color: var(--color-info-text);
  border: 1px solid var(--color-info-border);
}

.impact-list {
  display: flex;
  flex-direction: column;
  gap: 0.42rem;
}

.impact-row {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 0.75rem;
  padding: 0.5rem 0.7rem;
  border-radius: 7px;
  background: var(--color-surface-white);
  border: 1px solid var(--color-border);
}

.impact-row--highlight {
  background: var(--kpi-active-bg);
  border-color: var(--color-accent);
}

.impact-label {
  font-size: 0.76rem;
  font-weight: 600;
  color: var(--color-text-secondary);
}

.impact-value {
  font-size: 0.84rem;
  font-weight: 800;
  color: var(--color-text-primary);
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}

.shifts-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(105px, 1fr));
  gap: 0.42rem;
  margin-top: 0.1rem;
}

.shift-pill {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 1px;
  padding: 0.42rem 0.65rem;
  border-radius: 7px;
  background: var(--color-surface-white);
  border: 1px solid var(--color-border);
}

.shift-pill__label {
  font-size: 0.66rem;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--color-text-secondary);
}

.shift-pill__val {
  font-size: 0.96rem;
  font-weight: 800;
  color: var(--color-text-primary);
  font-variant-numeric: tabular-nums;
}

.empty-msg {
  padding: 1.1rem !important;
  color: var(--color-text-secondary);
  font-size: 0.78rem;
}

@media (max-width: 1050px) {
  .grid-911 {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
