<script setup lang="ts">
import type { PDFDocumentProxy, RenderTask } from 'pdfjs-dist'
import { computed, onBeforeUnmount, ref, shallowRef, watch } from 'vue'
import { UiAlert, UiButton } from '../../../shared/components'
import type { LogoZone, Placement } from '../types/templateManagement'

const props = defineProps<{
  blob: Blob
  pageSizes: { width: number; height: number }[]
  fields: (Placement | null)[]
  selected: number
  bounds?: LogoZone[]
  imageSources?: (string | undefined)[]
}>()

const page = defineModel<number>('page', { required: true })
const emit = defineEmits<{ select: [number]; placement: [number, Placement] }>()

const canvas = ref<HTMLCanvasElement>()
const document = shallowRef<PDFDocumentProxy>()
const zoom = ref(1)
const error = ref('')
const ready = ref(false)

let renderTask: RenderTask | undefined
let rendering = Promise.resolve()
let loaded = 0
let drag: { x: number; y: number; field: Placement; index: number; resize: boolean } | undefined

const pageSizeLabel = computed(() => {
  const size = props.pageSizes[page.value]
  if (!size) return ''
  return `${Math.round(size.width)} × ${Math.round(size.height)} pt`
})

function render(): void {
  const instance = document.value
  const target = canvas.value
  const pageNumber = page.value
  const scale = zoom.value
  ready.value = false
  renderTask?.cancel()
  rendering = rendering
    .catch(() => {})
    .then(async () => {
      if (
        !instance ||
        !target ||
        instance !== document.value ||
        pageNumber !== page.value ||
        scale !== zoom.value
      ) {
        return
      }
      const pdfPage = await instance.getPage(pageNumber + 1)
      if (instance !== document.value || pageNumber !== page.value || scale !== zoom.value) return
      const viewport = pdfPage.getViewport({ scale })
      const ratio = Math.min(
        window.devicePixelRatio || 1,
        Math.sqrt(8_000_000 / (viewport.width * viewport.height)),
      )
      target.width = Math.max(1, Math.round(viewport.width * ratio))
      target.height = Math.max(1, Math.round(viewport.height * ratio))
      renderTask = pdfPage.render({
        canvas: target,
        viewport,
        transform: [ratio, 0, 0, ratio, 0, 0],
        annotationMode: 0,
      })
      await renderTask.promise
      if (instance === document.value && pageNumber === page.value && scale === zoom.value) {
        ready.value = true
      }
    })
    .catch((cause: unknown) => {
      if (cause instanceof Error && cause.name !== 'RenderingCancelledException') {
        error.value = 'No se pudo dibujar la página.'
      }
    })
}

watch(
  () => props.blob,
  async (blob) => {
    const request = ++loaded
    const previous = document.value
    document.value = undefined
    error.value = ''
    renderTask?.cancel()
    try {
      await previous?.destroy()
      const [pdf, worker, data] = await Promise.all([
        import('pdfjs-dist'),
        import('pdfjs-dist/build/pdf.worker.min.mjs?url'),
        blob.arrayBuffer(),
      ])
      if (request !== loaded) return
      pdf.GlobalWorkerOptions.workerSrc = worker.default
      const result = await pdf.getDocument({ data, isEvalSupported: false, enableXfa: false })
        .promise
      if (request !== loaded) await result.destroy()
      else document.value = result
    } catch {
      if (request === loaded) error.value = 'No se pudo abrir el PDF en el editor.'
    }
  },
  { immediate: true },
)

watch([document, canvas, page, zoom], render)

onBeforeUnmount(() => {
  loaded++
  renderTask?.cancel()
  void document.value?.destroy()
})

function clampCoord(value: number, min: number, max: number): number {
  return Math.round(Math.max(min, Math.min(max, value)) * 100) / 100
}

function start(event: PointerEvent, index: number, field: Placement, resize: boolean): void {
  if (event.button !== 0) return
  emit('select', index)
  drag = { x: event.clientX, y: event.clientY, field, index, resize }
  ;(event.currentTarget as HTMLElement).setPointerCapture(event.pointerId)
}

function move(event: PointerEvent): void {
  const size = props.pageSizes[page.value]
  if (!drag || !size) return
  const { field, index, resize } = drag
  const zone = props.bounds?.[index] ?? { x: 0, y: 0, width: size.width, height: size.height }
  const dx = (event.clientX - drag.x) / zoom.value
  const dy = (event.clientY - drag.y) / zoom.value
  const x = resize ? field.x : clampCoord(field.x + dx, zone.x, zone.x + zone.width - field.width)
  const y = resize
    ? field.y
    : clampCoord(field.y + dy, zone.y, zone.y + zone.height - field.height)
  const width = resize ? clampCoord(field.width + dx, 5, zone.x + zone.width - x) : field.width
  const height = resize ? clampCoord(field.height + dy, 5, zone.y + zone.height - y) : field.height
  const rows =
    field.rows?.map((row) => ({
      x: x + ((row.x - field.x) * width) / field.width,
      width: (row.width * width) / field.width,
      baseline: y + ((row.baseline - field.y) * height) / field.height,
    })) ?? null
  emit('placement', index, { ...field, x, y, width, height, rows })
}

function nudgeKeydown(event: KeyboardEvent, index: number, field: Placement): void {
  const size = props.pageSizes[page.value]
  if (!size) return
  const step = event.shiftKey ? 5 : 0.5
  let dx = 0
  let dy = 0
  if (event.key === 'ArrowLeft') dx = -step
  else if (event.key === 'ArrowRight') dx = step
  else if (event.key === 'ArrowUp') dy = -step
  else if (event.key === 'ArrowDown') dy = step
  else return

  event.preventDefault()
  emit('select', index)
  const zone = props.bounds?.[index] ?? { x: 0, y: 0, width: size.width, height: size.height }
  const x = clampCoord(field.x + dx, zone.x, zone.x + zone.width - field.width)
  const y = clampCoord(field.y + dy, zone.y, zone.y + zone.height - field.height)
  const rows =
    field.rows?.map((row) => ({
      x: row.x + (x - field.x),
      width: row.width,
      baseline: row.baseline + (y - field.y),
    })) ?? null
  emit('placement', index, { ...field, x, y, rows })
}
</script>

<template>
  <section class="paper-pane" aria-label="Página de la plantilla">
    <div class="canvas-toolbar">
      <div class="canvas-toolbar__group">
        <label class="canvas-page-label">
          <span>Página</span>
          <select v-model.number="page" class="canvas-page-select">
            <option v-for="(_, i) in pageSizes" :key="i" :value="i">
              {{ i + 1 }} / {{ pageSizes.length }}
            </option>
          </select>
        </label>
        <span v-if="pageSizeLabel" class="canvas-geom-pill">{{ pageSizeLabel }}</span>
        <span class="canvas-tip">Arrastra cajas o usa flechas (Shift = 5 pt)</span>
      </div>

      <div class="canvas-toolbar__zoom">
        <UiButton
          variant="secondary"
          size="sm"
          aria-label="Alejar"
          :disabled="zoom <= 0.5"
          @click="zoom = Math.max(0.5, zoom - 0.25)"
        >
          −
        </UiButton>
        <button
          type="button"
          class="zoom-readout-btn"
          title="Restablecer zoom al 100%"
          aria-live="polite"
          @click="zoom = 1"
        >
          {{ Math.round(zoom * 100) }} %
        </button>
        <UiButton
          variant="secondary"
          size="sm"
          aria-label="Acercar"
          :disabled="zoom >= 2"
          @click="zoom = Math.min(2, zoom + 0.25)"
        >
          +
        </UiButton>
      </div>
    </div>

    <UiAlert v-if="error" tone="danger" class="canvas-error">{{ error }}</UiAlert>

    <div v-else class="paper-scroll" :aria-busy="!ready">
      <p v-if="!ready" role="status" class="loading-page">Renderizando página PDF…</p>
      <div
        v-if="pageSizes[page]"
        class="paper"
        :style="{
          width: pageSizes[page]!.width * zoom + 'px',
          height: pageSizes[page]!.height * zoom + 'px',
        }"
      >
        <canvas ref="canvas" aria-hidden="true" />
        <template v-for="(field, i) in fields" :key="i">
          <div
            v-if="ready && field && field.page === page"
            class="field-box"
            :class="{ selected: selected === i }"
            :style="{
              left: field.x * zoom + 'px',
              top: field.y * zoom + 'px',
              width: field.width * zoom + 'px',
              height: field.height * zoom + 'px',
            }"
          >
            <img v-if="imageSources?.[i]" class="logo-overlay" :src="imageSources[i]" alt="" />
            <button
              type="button"
              class="field-move"
              :aria-label="'Seleccionar campo ' + (i + 1)"
              @click="emit('select', i)"
              @keydown="nudgeKeydown($event, i, field)"
              @pointerdown="start($event, i, field, false)"
              @pointermove="move"
              @pointerup="drag = undefined"
              @lostpointercapture="drag = undefined"
            >
              <span class="field-tag">{{ i + 1 }}</span>
            </button>
            <span
              v-for="(row, index) in field.rows ?? []"
              :key="index"
              class="baseline"
              :style="{
                left: (row.x - field.x) * zoom + 'px',
                top: (row.baseline - field.y) * zoom + 'px',
                width: row.width * zoom + 'px',
              }"
            />
            <button
              v-if="selected === i"
              type="button"
              class="field-resize"
              aria-label="Redimensionar. También disponible en los controles numéricos"
              @pointerdown="start($event, i, field, true)"
              @pointermove="move"
              @pointerup="drag = undefined"
              @lostpointercapture="drag = undefined"
            />
          </div>
        </template>
      </div>
    </div>
  </section>
</template>

<style scoped>
.paper-pane {
  height: 100%;
  min-height: 0;
  min-width: 0;
  border: 1px solid var(--color-border);
  border-radius: 8px;
  background: var(--color-surface-white);
  overflow: hidden;
  display: flex;
  flex-direction: column;
}

.canvas-toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  flex-wrap: wrap;
  gap: 0.45rem;
  padding: 5px 10px;
  background: var(--surface-toolbar);
  border-bottom: 1px solid var(--color-border);
  flex-shrink: 0;
}

.canvas-toolbar__group,
.canvas-toolbar__zoom {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  flex-wrap: wrap;
}

.canvas-toolbar__zoom :deep(.btn) {
  min-height: 26px !important;
  height: 26px;
  padding: 0 8px;
}

.canvas-page-label {
  display: inline-flex;
  align-items: center;
  gap: 0.35rem;
  font-size: 0.72rem;
  font-weight: 700;
  color: var(--color-text-secondary);
}

.canvas-page-select {
  min-height: 26px;
  height: 26px;
  padding: 0 0.45rem;
  border-radius: 5px;
  border: 1px solid var(--input-border);
  background: var(--input-bg);
  color: var(--color-text-primary);
  font-size: 0.74rem;
  font-weight: 600;
  cursor: pointer;
}

.canvas-geom-pill {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.68rem;
  font-weight: 700;
  padding: 0.1rem 0.42rem;
  border-radius: 4px;
  background: var(--color-info-badge);
  color: var(--color-info-text);
  border: 1px solid var(--color-info-border);
}

.canvas-tip {
  font-size: 0.69rem;
  color: var(--color-text-secondary);
}

.zoom-readout-btn {
  min-width: 50px;
  height: 26px;
  padding: 0 0.45rem;
  border-radius: 5px;
  border: 1px solid var(--color-border-medium);
  background: var(--color-surface-white);
  color: var(--color-text-primary);
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.72rem;
  font-weight: 700;
  cursor: pointer;
}

.zoom-readout-btn:hover {
  background: var(--secondary-hover);
  border-color: var(--color-accent);
}

.canvas-error {
  margin: 0.5rem;
}

.paper-scroll {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 0.75rem;
  background: color-mix(in srgb, var(--color-border-medium) 55%, var(--color-bg-light));
}

.paper {
  position: relative;
  margin-inline: auto;
  background: #ffffff;
  color: #10384a;
  box-shadow: 0 6px 20px rgba(15, 23, 42, 0.16);
  border-radius: 2px;
}

.loading-page {
  margin: 0 0 0.4rem;
  font-size: 0.76rem;
  font-weight: 600;
  color: var(--color-text-secondary);
  text-align: center;
}

canvas {
  display: block;
  width: 100%;
  height: 100%;
}

.field-box {
  position: absolute;
  outline: 1.5px solid #0284c7;
  background: rgba(14, 165, 233, 0.14);
}

.field-box:hover {
  background: rgba(14, 165, 233, 0.24);
}

.field-box.selected {
  z-index: 2;
  outline: 2px solid #1b396a;
  background: rgba(27, 57, 106, 0.16);
  box-shadow: 0 0 0 2px rgba(180, 142, 75, 0.45);
}

.field-move {
  position: absolute;
  inset: 0;
  width: 100%;
  border: 0;
  text-align: left;
  padding: 0;
  background: transparent;
  color: #10384a;
  cursor: move;
  touch-action: none;
  display: flex;
  align-items: flex-start;
}

.field-tag {
  display: inline-block;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 0.6rem;
  font-weight: 800;
  line-height: 1;
  padding: 2px 4px;
  background: #0284c7;
  color: #ffffff;
  border-bottom-right-radius: 4px;
  pointer-events: none;
}

.field-box.selected .field-tag {
  background: #1b396a;
}

.field-resize {
  position: absolute;
  right: -5px;
  bottom: -5px;
  width: 12px;
  height: 12px;
  padding: 0;
  border-radius: 3px;
  border: 2px solid #ffffff;
  background: #1b396a;
  cursor: nwse-resize;
  touch-action: none;
}

.baseline {
  position: absolute;
  border-top: 1px dashed #1b396a;
  pointer-events: none;
}

.logo-overlay {
  position: absolute;
  inset: 0;
  width: 100%;
  height: 100%;
  object-fit: contain;
  pointer-events: none;
}

@media (max-width: 900px) {
  .paper-scroll {
    max-height: 58vh;
  }
  .canvas-tip {
    display: none;
  }
}
</style>
