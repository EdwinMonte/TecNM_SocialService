<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { http } from '../../../shared/api/http'
import { UiAlert, UiButton } from '../../../shared/components'
import type { LogoPlacement, Placement, TemplateVersion } from '../types/templateManagement'
import TemplateCanvas from './TemplateCanvas.vue'

const props = defineProps<{ draft: TemplateVersion; source: Blob; busy: boolean }>()
const emit = defineEmits<{ changed: []; save: [LogoPlacement[]] }>()

const placements = ref(props.draft.logos.map((item) => ({ ...item })))
const library = ref<{ id: number; name: string; width?: number; height?: number }[]>([])
const images = ref<Record<number, string>>({})
const selected = ref(0)
const page = ref(0)
const error = ref('')
const dirty = ref(false)
let disposed = false

const zones = computed(() => props.draft.layout.logoZones ?? [])
const logo = computed(() => placements.value[selected.value])
const activeZone = computed(() =>
  logo.value ? zones.value[logo.value.slot] : zones.value[selected.value],
)

const boxes = computed<Placement[]>(() =>
  placements.value.map((item) => ({
    ...item,
    page: zones.value[item.slot]?.page ?? 0,
    alignment: 'center',
    fontSize: null,
    minFontSize: null,
    rows: null,
  })),
)

const imageSources = computed(() => placements.value.map((item) => images.value[item.logoId]))
const selectedPreviewSrc = computed(() =>
  logo.value ? images.value[logo.value.logoId] : undefined,
)

function change(): void {
  dirty.value = true
  emit('changed')
}

function select(index: number): void {
  selected.value = index
  page.value = boxes.value[index]?.page ?? page.value
}

function setPlacement(index: number, value: Placement): void {
  const item = placements.value[index]
  if (!item || props.busy) return
  Object.assign(item, { x: value.x, y: value.y, width: value.width, height: value.height })
  change()
}

function fitToZoneBounds(): void {
  const item = logo.value
  const zone = activeZone.value
  if (!item || !zone || props.busy) return
  item.x = zone.x
  item.y = zone.y
  item.width = zone.width
  item.height = zone.height
  change()
}

watch(
  () => placements.value.map((item) => item.logoId),
  async (ids) => {
    try {
      await Promise.all(
        [...new Set(ids)]
          .filter((id) => !images.value[id])
          .map(async (id) => {
            const { data } = await http.get<Blob>(`/template-management/logos/${id}/image`, {
              responseType: 'blob',
            })
            if (!disposed && !images.value[id]) images.value[id] = URL.createObjectURL(data)
          }),
      )
    } catch {
      if (!disposed) error.value = 'No se pudo abrir un logotipo.'
    }
  },
  { immediate: true },
)

onMounted(async () => {
  try {
    library.value = (await http.get('/template-management/logos')).data
  } catch {
    error.value = 'No se pudo cargar la biblioteca.'
  }
})

onBeforeUnmount(() => {
  disposed = true
  Object.values(images.value).forEach(URL.revokeObjectURL)
})
</script>

<template>
  <div class="logo-editor">
    <TemplateCanvas
      v-model:page="page"
      :blob="source"
      :page-sizes="draft.layout.pageSizes"
      :fields="boxes"
      :selected="selected"
      :image-sources="imageSources"
      :bounds="zones"
      @select="select"
      @placement="setPlacement"
    />

    <fieldset class="logo-controls" :disabled="busy">
      <legend>Logotipos del formato</legend>

      <UiAlert v-if="error" tone="danger">{{ error }}</UiAlert>

      <div class="inspector-box">
        <span class="inspector-box__tag">SELECCIÓN DE ZONA E IMAGEN</span>
        <div class="field-group">
          <label for="logo-zone-select">Zona</label>
          <select
            id="logo-zone-select"
            class="studio-select"
            :value="selected"
            @change="select(Number(($event.target as HTMLSelectElement).value))"
          >
            <option v-for="(zone, index) in zones" :key="index" :value="index">
              {{ zone.name }} · pág. {{ zone.page + 1 }}
            </option>
          </select>
        </div>

        <template v-if="logo">
          <div class="field-group">
            <label for="logo-revision-select">Revisión del logotipo</label>
            <select
              id="logo-revision-select"
              v-model.number="logo.logoId"
              class="studio-select"
              @change="change"
            >
              <option v-for="item in library" :key="item.id" :value="item.id">
                {{ item.name }} · rev. {{ item.id }}
              </option>
            </select>
          </div>

          <div v-if="selectedPreviewSrc" class="logo-preview-box">
            <img :src="selectedPreviewSrc" alt="Vista previa del logotipo" />
          </div>
        </template>
      </div>

      <div v-if="logo" class="inspector-box">
        <div class="inspector-box__row">
          <span class="inspector-box__tag">POSICIÓN Y TAMAÑO (PT)</span>
          <button
            v-if="activeZone"
            type="button"
            class="mini-link-btn"
            @click="fitToZoneBounds"
          >
            Ajustar a zona
          </button>
        </div>

        <div class="logo-coordinates">
          <div class="field-group">
            <label for="logo-coord-x">X (pt)</label>
            <input
              id="logo-coord-x"
              v-model.number="logo.x"
              class="studio-input"
              type="number"
              step=".1"
              @input="change"
            />
          </div>
          <div class="field-group">
            <label for="logo-coord-y">Y (pt)</label>
            <input
              id="logo-coord-y"
              v-model.number="logo.y"
              class="studio-input"
              type="number"
              step=".1"
              @input="change"
            />
          </div>
          <div class="field-group">
            <label for="logo-coord-w">Ancho (pt)</label>
            <input
              id="logo-coord-w"
              v-model.number="logo.width"
              class="studio-input"
              type="number"
              step=".1"
              @input="change"
            />
          </div>
          <div class="field-group">
            <label for="logo-coord-h">Alto (pt)</label>
            <input
              id="logo-coord-h"
              v-model.number="logo.height"
              class="studio-input"
              type="number"
              step=".1"
              @input="change"
            />
          </div>
        </div>
      </div>

      <div class="logo-save-bar">
        <UiButton
          variant="primary"
          size="sm"
          :disabled="!dirty"
          @click="emit('save', placements)"
        >
          Guardar logotipos
        </UiButton>
      </div>
    </fieldset>
  </div>
</template>

<style scoped>
.logo-editor {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 295px;
  gap: 0.65rem;
  height: 100%;
  min-height: 0;
  min-width: 0;
}

.logo-controls {
  display: flex;
  flex-direction: column;
  gap: 0.55rem;
  height: 100%;
  min-height: 0;
  min-width: 0;
  overflow-y: auto;
  margin: 0;
  border: 1px solid var(--color-border);
  border-radius: 8px;
  background: var(--surface-toolbar);
  padding: 0.65rem 0.75rem;
}

.logo-controls legend {
  padding: 0 0.35rem;
  font-size: 0.68rem;
  font-weight: 800;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: var(--color-text-primary);
}

.inspector-box {
  display: flex;
  flex-direction: column;
  gap: 0.45rem;
  padding: 0.55rem 0.65rem;
  border-radius: 7px;
  border: 1px solid var(--color-border);
  background: var(--color-surface-white);
}

.inspector-box__row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.4rem;
}

.inspector-box__tag {
  font-size: 0.63rem;
  font-weight: 800;
  letter-spacing: 0.05em;
  color: var(--color-accent);
}

.mini-link-btn {
  border: 1px solid var(--color-border-medium);
  background: var(--color-bg-light);
  color: var(--color-text-primary);
  font-size: 0.68rem;
  font-weight: 700;
  padding: 2px 7px;
  border-radius: 5px;
  cursor: pointer;
}

.mini-link-btn:hover {
  border-color: var(--color-accent);
  background: var(--secondary-hover);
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

.studio-input,
.studio-select {
  width: 100%;
  min-width: 0;
  min-height: 30px;
  height: 30px;
  padding: 0 0.5rem;
  border-radius: 6px;
  border: 1px solid var(--input-border);
  background: var(--input-bg);
  color: var(--color-text-primary);
  font-size: 0.77rem;
  box-sizing: border-box;
  outline: none;
}

.studio-input:focus,
.studio-select:focus {
  border-color: var(--color-border-focus);
  box-shadow: 0 0 0 2px color-mix(in srgb, var(--color-border-focus) 20%, transparent);
}

.logo-preview-box {
  height: 54px;
  padding: 0.35rem;
  border-radius: 6px;
  border: 1px dashed var(--color-border-medium);
  background: #ffffff;
  display: flex;
  align-items: center;
  justify-content: center;
}

.logo-preview-box img {
  max-width: 100%;
  max-height: 100%;
  object-fit: contain;
}

.logo-coordinates {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0.45rem;
}

.logo-save-bar {
  margin-top: auto;
  padding-top: 0.4rem;
}

.logo-save-bar :deep(.btn) {
  width: 100%;
  justify-content: center;
}

@media (max-width: 900px) {
  .logo-editor {
    grid-template-columns: minmax(0, 1fr);
    height: auto;
  }
  .logo-controls {
    height: auto;
    overflow: visible;
  }
}

@media (max-width: 640px) {
  .studio-input,
  .studio-select {
    min-height: 38px;
    height: 38px;
    font-size: 16px;
  }
}
</style>
