<script setup lang="ts">
import { UiBasePage, UiAlert, UiCard } from '../../../shared/components'
</script>
<template>
  <UiBasePage :fluid="true" class="access-denied-page">
    <UiCard class="access-denied-card">
      <span class="exec-badge">ACCESO RESTRINGIDO</span>
      <h1 class="access-denied-title">Acceso no disponible</h1>
      <UiAlert>No tienes acceso a este apartado o no fue posible verificar tu sesión.</UiAlert>
      <div class="access-denied-actions">
        <RouterLink to="/" class="btn secondary access-denied-link">Volver al inicio</RouterLink>
      </div>
    </UiCard>
  </UiBasePage>
</template>

<style scoped>
.access-denied-page {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 70%;
  padding: 12px 4px !important;
}

.access-denied-card {
  width: 100%;
  max-width: 520px;
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}

.exec-badge {
  align-self: flex-start;
  font-size: 0.64rem;
  font-weight: 800;
  letter-spacing: 0.06em;
  padding: 0.12rem 0.48rem;
  border-radius: 5px;
  background: var(--color-accent-light);
  color: var(--color-accent);
  border: 1px solid color-mix(in srgb, var(--color-accent) 40%, transparent);
}

.access-denied-title {
  margin: 0;
  font-size: 1.25rem;
  font-weight: 800;
  color: var(--color-text-primary);
}

.access-denied-actions {
  display: flex;
  justify-content: flex-end;
}

@media (max-width: 640px) {
  .access-denied-title {
    font-size: 1.1rem;
  }

  .access-denied-link {
    width: 100%;
    text-align: center;
  }
}
</style>
