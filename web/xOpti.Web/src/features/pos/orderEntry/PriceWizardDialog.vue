<script setup lang="ts">
import { ref, watch } from 'vue'
import { useDialogDrag } from '@/composables/useDialogDrag'

const props = defineProps<{ modelValue: boolean }>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  apply: [payload: { priceWanted: number; taxIncluded: boolean; allItems: boolean }]
}>()

const drag = useDialogDrag()
const priceWanted = ref<string>('')
const taxIncluded = ref(true)
const allItems = ref(true)
const error = ref<string | null>(null)

watch(() => props.modelValue, (open) => {
  if (open) {
    priceWanted.value = ''
    taxIncluded.value = true
    allItems.value = true
    error.value = null
    drag.reset()
  }
})

function close(): void {
  emit('update:modelValue', false)
}

function submit(): void {
  const value = Number(priceWanted.value)
  if (!priceWanted.value.trim() || !Number.isFinite(value) || value <= 0) {
    error.value = 'Enter a positive price.'
    return
  }
  emit('apply', { priceWanted: value, taxIncluded: taxIncluded.value, allItems: allItems.value })
  close()
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="420"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="price-wizard-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center" @mousedown="drag.onDragStart">
        <span>Price Wizard</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="price-wizard-close-icon" @mousedown.stop @click.stop="close" />
      </v-card-title>
      <v-card-text>
        <div class="d-flex align-center ga-3 mb-3">
          <span class="text-body-1">Price Wanted:</span>
          <v-text-field
            v-model="priceWanted"
            density="compact"
            hide-details
            variant="outlined"
            autofocus
            data-testid="price-wanted"
            @keyup.enter.prevent="submit"
          />
        </div>
        <v-alert v-if="error" type="error" variant="tonal" density="compact" class="mb-3">
          {{ error }}
        </v-alert>

        <v-card variant="outlined" class="mb-3">
          <v-card-subtitle class="pt-2">Sales Tax</v-card-subtitle>
          <v-card-text class="pt-0">
            <v-radio-group v-model="taxIncluded" density="compact" hide-details>
              <v-radio label="Included" :value="true" data-testid="price-tax-included" />
              <v-radio label="Not Included" :value="false" data-testid="price-tax-excluded" />
            </v-radio-group>
          </v-card-text>
        </v-card>

        <v-card variant="outlined">
          <v-card-subtitle class="pt-2">Selection</v-card-subtitle>
          <v-card-text class="pt-0">
            <v-radio-group v-model="allItems" density="compact" hide-details>
              <v-radio label="All Items" :value="true" data-testid="price-select-all" />
              <v-radio label="Selected Items" :value="false" data-testid="price-select-some" />
            </v-radio-group>
          </v-card-text>
        </v-card>
      </v-card-text>
      <v-card-actions>
        <v-spacer />
        <v-btn data-testid="price-wizard-cancel" @click="close">Cancel</v-btn>
        <v-btn color="primary" data-testid="price-wizard-ok" @click="submit">OK</v-btn>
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
