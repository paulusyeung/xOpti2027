<script setup lang="ts">
import { computed } from 'vue'

type Tone = 'error' | 'info' | 'success' | 'warning'

const props = withDefaults(defineProps<{
  message: string
  tone: Tone
  testId?: string
}>(), {
  testId: undefined,
})

const emit = defineEmits<{
  dismiss: []
}>()

const timeout = computed(() => props.tone === 'error' || props.tone === 'warning' ? -1 : 3500)

function updateVisibility(visible: boolean): void {
  if (!visible) emit('dismiss')
}
</script>

<template>
  <div :data-testid="testId">
    <span class="d-none" aria-hidden="true">{{ message }}</span>
    <v-snackbar
      :model-value="Boolean(message)"
      :color="tone"
      :timeout="timeout"
      location="top right"
      variant="elevated"
      class="app-chat-bubble"
      @update:model-value="updateVisibility"
    >
      {{ message }}
      <template #actions>
        <v-btn icon="mdi-close" variant="text" aria-label="Dismiss notification"
          @click="emit('dismiss')" />
      </template>
    </v-snackbar>
  </div>
</template>
