<script setup lang="ts">
import { ref, watch } from 'vue'
import { useDialogDrag } from '@/composables/useDialogDrag'

const props = defineProps<{ modelValue: boolean }>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  confirm: [orderNumber: string]
}>()

const drag = useDialogDrag()
const orderNumber = ref('')
const error = ref<string | null>(null)

watch(() => props.modelValue, (open) => {
  if (open) {
    orderNumber.value = ''
    error.value = null
    drag.reset()
  }
})

function close(): void {
  emit('update:modelValue', false)
}

function submit(): void {
  const value = orderNumber.value.trim().replace(/^SA/i, '')
  if (!value) {
    error.value = 'Enter an order number.'
    return
  }
  emit('confirm', value.toUpperCase())
  close()
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="460"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="order-lookup-dialog">
      <v-card-title class="dialog-drag-handle" @mousedown="drag.onDragStart">
        Order Number Lookup
      </v-card-title>
      <v-card-text>
        <p class="text-body-1 mb-3">Which Order Number to Lookup?</p>
        <v-text-field
          v-model="orderNumber"
          label="Order Number"
          density="compact"
          hide-details
          autofocus
          data-testid="order-lookup-number"
          @keyup.enter.prevent="submit"
        />
        <v-alert v-if="error" type="error" variant="tonal" density="compact" class="mt-3">
          {{ error }}
        </v-alert>
      </v-card-text>
      <v-card-actions>
        <v-spacer />
        <v-btn data-testid="order-lookup-cancel" @click="close">Cancel</v-btn>
        <v-btn color="primary" data-testid="order-lookup-ok" @click="submit">OK</v-btn>
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
