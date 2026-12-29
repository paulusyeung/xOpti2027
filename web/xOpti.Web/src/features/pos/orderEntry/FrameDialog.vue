<script setup lang="ts">
import { reactive, ref, watch } from 'vue'
import { useDialogDrag } from '@/composables/useDialogDrag'
import { emptyFrame } from './detailsDefaults'
import type { FrameDetails } from './types'

const props = defineProps<{
  modelValue: boolean
  initial: FrameDetails | null
}>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  apply: [details: FrameDetails]
}>()

const drag = useDialogDrag()
const loaded = ref(false)
const source = ref<'supply' | 'enclosed' | 'follow' | 'lenses'>('supply')
const form = reactive<FrameDetails>(emptyFrame())

watch(() => props.modelValue, (open) => {
  if (!open) return
  Object.assign(form, props.initial ?? emptyFrame())
  source.value = props.initial?.enclosed ? 'enclosed'
    : props.initial?.follow ? 'follow'
      : props.initial?.lenses ? 'lenses' : 'supply'
  loaded.value = false
  drag.reset()
})

function refresh(): void {
  Object.assign(form, props.initial ?? emptyFrame())
  loaded.value = true
}

function close(): void {
  emit('update:modelValue', false)
}

function submit(): void {
  emit('apply', {
    ...form,
    supply: source.value === 'supply',
    enclosed: source.value === 'enclosed',
    follow: source.value === 'follow',
    lenses: source.value === 'lenses',
  })
  close()
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="800"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="frame-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center" @mousedown="drag.onDragStart">
        <span>Order Details - Frame</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="frame-close-icon" @mousedown.stop @click.stop="close" />
      </v-card-title>
      <v-card-text>
        <v-row dense>
          <v-col cols="12" md="3">
            <v-card variant="outlined" class="pa-3 h-100">
              <div class="text-caption text-medium-emphasis mb-2">Frame Source</div>
              <v-radio-group v-model="source" density="compact" hide-details :disabled="!loaded">
                <v-radio label="Supply" value="supply" data-testid="frame-source-supply" />
                <v-radio label="Enclosed" value="enclosed" data-testid="frame-source-enclosed" />
                <v-radio label="Follow" value="follow" data-testid="frame-source-follow" />
                <v-radio label="Lenses" value="lenses" data-testid="frame-source-lenses" />
              </v-radio-group>
            </v-card>
          </v-col>
          <v-col cols="12" md="9">
            <v-card variant="outlined" class="pa-3 h-100">
              <div class="text-caption text-medium-emphasis mb-2">Frame Info</div>
              <v-row dense>
                <v-col cols="12" sm="6">
                  <v-text-field v-model="form.brand" label="Brand" density="compact" hide-details
                    readonly data-testid="frame-brand" />
                </v-col>
                <v-col cols="12" sm="6">
                  <v-text-field v-model="form.model" label="Model" density="compact" hide-details
                    readonly data-testid="frame-model" />
                </v-col>
                <v-col cols="6" sm="3">
                  <v-text-field v-model="form.color" label="Color" density="compact" hide-details
                    :disabled="!loaded" data-testid="frame-color" />
                </v-col>
                <v-col cols="6" sm="3">
                  <v-text-field v-model="form.eyeSize" label="Eye Size" density="compact" hide-details
                    :disabled="!loaded" data-testid="frame-eye-size" />
                </v-col>
                <v-col cols="6" sm="3">
                  <v-text-field v-model.number="form.bridge" label="Bridge" type="number"
                    density="compact" hide-details :disabled="!loaded" data-testid="frame-bridge" />
                </v-col>
                <v-col cols="6" sm="3">
                  <v-text-field v-model.number="form.temple" label="Temple" type="number"
                    density="compact" hide-details :disabled="!loaded" data-testid="frame-temple" />
                </v-col>
              </v-row>
            </v-card>
          </v-col>
        </v-row>

        <v-card variant="outlined" class="pa-3 mt-3">
          <div class="text-caption text-medium-emphasis mb-2">Notes</div>
          <v-row dense>
            <v-col cols="12" sm="6">
              <v-text-field v-model="form.r1" label="R1" density="compact" hide-details
                :disabled="!loaded" data-testid="frame-r1" />
            </v-col>
            <v-col cols="12" sm="6">
              <v-text-field v-model="form.r2" label="R2" density="compact" hide-details
                :disabled="!loaded" data-testid="frame-r2" />
            </v-col>
            <v-col cols="12" sm="6">
              <v-text-field v-model="form.r3" label="R3" density="compact" hide-details
                :disabled="!loaded" data-testid="frame-r3" />
            </v-col>
            <v-col cols="12" sm="6">
              <v-text-field v-model="form.a" label="A" density="compact" hide-details
                :disabled="!loaded" data-testid="frame-a" />
            </v-col>
            <v-col cols="12" sm="6">
              <v-text-field v-model="form.b" label="B" density="compact" hide-details
                :disabled="!loaded" data-testid="frame-b" />
            </v-col>
          </v-row>
          <v-textarea v-model="form.specialInstruction" label="Special Instruction" rows="2"
            density="compact" hide-details class="mt-2" :disabled="!loaded"
            data-testid="frame-special-instruction" />
        </v-card>
      </v-card-text>
      <v-card-actions>
        <v-btn color="primary" variant="tonal" data-testid="frame-refresh"
          :disabled="loaded" @click="refresh">Refresh</v-btn>
        <v-spacer />
        <v-btn data-testid="frame-cancel" :disabled="!loaded" @click="close">Cancel</v-btn>
        <v-btn color="primary" data-testid="frame-ok" :disabled="!loaded" @click="submit">OK</v-btn>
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
