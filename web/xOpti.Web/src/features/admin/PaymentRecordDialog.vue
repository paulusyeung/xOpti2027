<script setup lang="ts">
import { onBeforeUnmount, reactive, watch } from 'vue'

export interface PaymentFormRecord {
  code: string
  nameLong: string
  nameShort: string
  exchangeRate: number
  alertLevel: number
  retired?: boolean
}

export interface PaymentFormPayload {
  code: string
  nameLong: string
  nameShort: string
  exchangeRate: number
  alertLevel: number
  reason: string | null
}

const props = withDefaults(defineProps<{
  modelValue: boolean
  mode: 'view' | 'edit' | 'create'
  record?: PaymentFormRecord | null
  saving?: boolean
  fieldErrors?: Record<string, string[]>
  errorMessage?: string | null
}>(), {
  record: null,
  saving: false,
  fieldErrors: () => ({}),
  errorMessage: null,
})

const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  save: [payload: PaymentFormPayload]
  retire: []
  restore: []
}>()

const form = reactive({
  code: '',
  nameLong: '',
  nameShort: '',
  exchangeRate: 1,
  alertLevel: 0,
  reason: '',
})

let dragCard: HTMLElement | null = null
let dragStartX = 0
let dragStartY = 0
let dragOffsetX = 0
let dragOffsetY = 0

function onDragMove(event: MouseEvent): void {
  dragOffsetX = event.clientX - dragStartX
  dragOffsetY = event.clientY - dragStartY
  if (dragCard) dragCard.style.transform = `translate(${dragOffsetX}px, ${dragOffsetY}px)`
}

function onDragEnd(): void {
  document.removeEventListener('mousemove', onDragMove)
  document.removeEventListener('mouseup', onDragEnd)
}

function onDragStart(event: MouseEvent): void {
  if ((event.target as HTMLElement).closest('button, input, .v-field')) return
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="payment-record-dialog"]')
  if (!dragCard) return
  dragStartX = event.clientX - dragOffsetX
  dragStartY = event.clientY - dragOffsetY
  document.addEventListener('mousemove', onDragMove)
  document.addEventListener('mouseup', onDragEnd)
}

onBeforeUnmount(onDragEnd)

watch(() => props.modelValue, (open) => {
  if (!open) return
  dragOffsetX = 0
  dragOffsetY = 0
  if (dragCard) dragCard.style.transform = ''
})

watch(
  () => [props.modelValue, props.mode, props.record] as const,
  ([open, mode, record]) => {
    if (!open) return
    form.code = mode === 'create' ? '' : record?.code ?? ''
    form.nameLong = record?.nameLong ?? ''
    form.nameShort = record?.nameShort ?? ''
    form.exchangeRate = record?.exchangeRate ?? 1
    form.alertLevel = record?.alertLevel ?? 0
    form.reason = ''
  },
  { immediate: true },
)

function errorFor(field: string): string[] {
  return props.fieldErrors[field] ?? []
}

function submit(): void {
  emit('save', {
    code: form.code,
    nameLong: form.nameLong,
    nameShort: form.nameShort.toUpperCase(),
    exchangeRate: Number(form.exchangeRate),
    alertLevel: Number(form.alertLevel),
    reason: form.reason || null,
  })
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="min(100%, 680px)"
    scrollable
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card rounded="xl" elevation="6" data-testid="payment-record-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
        <v-icon icon="mdi-credit-card-outline" />
        <span>{{ mode === 'create' ? 'New Payment' : `Payment ${record?.code ?? ''}` }}</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          @click="emit('update:modelValue', false)" />
      </v-card-title>

      <v-card-text>
        <v-alert v-if="errorMessage" type="error" variant="tonal" class="mb-3"
          data-testid="payment-dialog-error">
          {{ errorMessage }}
        </v-alert>

        <div class="payment-record-fields">
          <v-text-field v-model="form.code" label="Payment Code:" maxlength="1"
            :disabled="mode !== 'create'" hide-details="auto" style="max-width: 120px"
            :error-messages="errorFor('Code')" data-testid="payment-code" />
          <v-text-field v-model="form.nameLong" label="Payment Name: Long" maxlength="20"
            :readonly="mode === 'view'" hide-details="auto" style="max-width: 440px"
            :error-messages="errorFor('Input.NameLong')" data-testid="payment-name-long" />
          <v-text-field v-model="form.nameShort" label="Payment Name Short" maxlength="3"
            :readonly="mode === 'view'" hide-details="auto" style="max-width: 160px"
            :error-messages="errorFor('Input.NameShort')" data-testid="payment-name-short" />
          <v-text-field v-model.number="form.exchangeRate" label="Exchange Rate:" type="number"
            step="0.0001" min="0" :readonly="mode === 'view'" hide-details="auto"
            style="max-width: 220px" :error-messages="errorFor('Input.ExchangeRate')"
            data-testid="payment-exchange-rate" />
          <v-text-field v-model.number="form.alertLevel" label="Alert Level: ($)" type="number"
            step="0.01" min="0" :readonly="mode === 'view'" hide-details="auto"
            style="max-width: 220px" :error-messages="errorFor('Input.AlertLevel')"
            data-testid="payment-alert-level" />
        </div>

        <v-text-field v-if="mode !== 'view'" v-model="form.reason"
          label="Reason (optional, recorded in the audit trail)"
          hide-details="auto" class="mt-3" data-testid="payment-reason"
          :error-messages="errorFor('Reason')" />
      </v-card-text>

      <v-card-actions>
        <template v-if="mode !== 'create'">
          <v-btn v-if="record?.retired" color="success" variant="text" class="mr-auto"
            prepend-icon="mdi-restore" data-testid="payment-record-restore" @click="emit('restore')">
            Restore
          </v-btn>
          <v-btn v-else color="error" variant="text" class="mr-auto"
            prepend-icon="mdi-delete-outline" data-testid="payment-record-retire" @click="emit('retire')">
            Retire
          </v-btn>
        </template>
        <v-spacer />
        <v-btn variant="text" data-testid="payment-record-cancel"
          @click="emit('update:modelValue', false)">Close</v-btn>
        <v-btn v-if="mode !== 'view'" color="primary" :loading="saving"
          data-testid="payment-record-save" @click="submit">
          {{ mode === 'create' ? 'Create' : 'Save changes' }}
        </v-btn>
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}

.payment-record-fields :deep(.v-input) {
  margin-bottom: 8px;
}

.payment-record-fields :deep(.v-field__input) {
  text-align: left;
}
</style>
