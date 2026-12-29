<script setup lang="ts">
import { onMounted, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { useDialogDrag } from '@/composables/useDialogDrag'
import { emptyContact, toIsoDate } from './detailsDefaults'
import type { ContactDetails } from './types'

const props = defineProps<{
  modelValue: boolean
  initial: ContactDetails | null
}>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  apply: [details: ContactDetails]
  retrieve: []
  store: [details: ContactDetails]
}>()

const drag = useDialogDrag()
const loaded = ref(false)
const dateMenu = ref(false)
const form = reactive<ContactDetails>(emptyContact())
const doctorOptions = ref<string[]>([])
const sides = ['right', 'left'] as const
const rxColumns = ['Sphere', 'Cylinder', 'Axis', 'K-reading V', 'K-reading H', 'Palp', 'Corn', 'Pupil']
const rxFields = [
  'sphere', 'cylinder', 'axis', 'kReadingV', 'kReadingH', 'palp', 'corn', 'pupil',
] as const
const historyFields = [
  { key: 'history', label: 'History' },
  { key: 'medical', label: 'Medical' },
  { key: 'allergy', label: 'Allergy' },
] as const
const reasonFields = [
  { key: 'reason', label: 'Reason' },
  { key: 'evaluation', label: 'Evaluation' },
  { key: 'test', label: 'Test' },
] as const

async function loadDoctorOptions(): Promise<void> {
  try {
    const page = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
      params: { path: { kind: 'Doctor' }, query: { pageSize: 100 } },
    }))
    doctorOptions.value = (page.items as Array<{ name: string }>).map((item) => item.name).filter(Boolean)
  } catch {
    doctorOptions.value = []
  }
}

function withCurrent(options: string[], current: string): string[] {
  return current && !options.includes(current) ? [current, ...options] : options
}

function selectIssuedOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) form.issuedOn = iso
  dateMenu.value = false
}

function loadInitial(): void {
  const base = emptyContact()
  const initial = props.initial
  Object.assign(base, initial ?? {})
  base.right = { ...base.right, ...(initial?.right ?? {}) }
  base.left = { ...base.left, ...(initial?.left ?? {}) }
  Object.assign(form, base)
}

watch(() => props.modelValue, (open) => {
  if (!open) return
  loadInitial()
  loaded.value = false
  dateMenu.value = false
  drag.reset()
})

function refresh(): void {
  loadInitial()
  loaded.value = true
}

function close(): void {
  emit('update:modelValue', false)
}

function submit(): void {
  emit('apply', JSON.parse(JSON.stringify(form)) as ContactDetails)
  close()
}

function store(): void {
  emit('store', JSON.parse(JSON.stringify(form)) as ContactDetails)
}

onMounted(() => {
  void loadDoctorOptions()
})
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="940"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="contact-lens-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center" @mousedown="drag.onDragStart">
        <span>Order Details - Contact Lens/Disposal Lens</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="contact-close-icon" @mousedown.stop @click.stop="close" />
      </v-card-title>
      <v-card-text class="contact-body">
        <div class="contact-content">
          <v-card variant="outlined" class="pa-3">
            <div class="text-caption text-medium-emphasis mb-2">Prescription</div>
            <div class="d-flex align-center ga-3 mb-2">
              <v-menu v-model="dateMenu" :close-on-content-click="false">
                <template #activator="{ props: activatorProps }">
                  <v-text-field v-bind="activatorProps" v-model="form.issuedOn"
                    label="Issued on (yyyy-MM-dd)" density="compact" hide-details class="contact-date"
                    :disabled="!loaded" data-testid="contact-issued-on" />
                </template>
                <v-date-picker :model-value="form.issuedOn" data-testid="contact-issued-on-picker"
                  @update:model-value="selectIssuedOn" />
              </v-menu>
              <v-select v-model="form.issuedByDoctor"
                :items="withCurrent(doctorOptions, form.issuedByDoctor)"
                label="Issued by Doctor" density="compact" hide-details class="contact-doctor"
                :disabled="!loaded" data-testid="contact-doctor" />
            </div>
            <div class="contact-rx-row">
              <span class="contact-eye-label" />
              <span v-for="column in rxColumns" :key="column"
                class="contact-rx-field text-caption text-center">{{ column }}</span>
            </div>
            <div v-for="side in sides" :key="side" class="contact-rx-row">
              <span class="contact-eye-label font-weight-bold">{{ side === 'right' ? 'R' : 'L' }}</span>
              <v-text-field v-for="field in rxFields" :key="field" v-model="form[side][field]"
                density="compact" hide-details variant="outlined" class="contact-rx-field"
                :disabled="!loaded" :data-testid="`contact-${side}-${field}`" />
            </div>

            <div class="contact-history-grid mt-3">
              <template v-for="index in 3" :key="index">
                <span class="contact-field-label">{{ historyFields[index - 1]!.label }}</span>
                <v-text-field v-model="form[historyFields[index - 1]!.key]" hide-details
                  density="compact" variant="outlined" class="contact-history"
                  :aria-label="historyFields[index - 1]!.label" :disabled="!loaded"
                  :data-testid="`contact-${historyFields[index - 1]!.key}`" />
                <span />
                <span class="contact-field-label">{{ reasonFields[index - 1]!.label }}</span>
                <v-text-field v-model="form[reasonFields[index - 1]!.key]" hide-details
                  density="compact" variant="outlined" class="contact-reason"
                  :aria-label="reasonFields[index - 1]!.label" :disabled="!loaded"
                  :data-testid="`contact-${reasonFields[index - 1]!.key}`" />
              </template>
            </div>
          </v-card>

          <v-card variant="outlined" class="pa-3 mt-3">
            <div class="text-caption text-medium-emphasis mb-2">Notes</div>
            <div class="d-flex align-center ga-2">
              <span class="contact-field-label contact-field-label--wide">Special<br>Instruction</span>
              <v-textarea v-model="form.specialInstruction" rows="2" density="compact"
                hide-details variant="outlined" class="contact-notes"
                aria-label="Special Instruction" :disabled="!loaded"
                data-testid="contact-special-instruction" />
            </div>
          </v-card>
        </div>

        <div class="contact-actions">
          <v-btn color="primary" variant="tonal" data-testid="contact-refresh"
            @click="refresh">Refresh</v-btn>
          <v-btn variant="tonal" :disabled="!loaded" data-testid="contact-ok"
            @click="submit">OK</v-btn>
          <v-btn variant="tonal" :disabled="!loaded" data-testid="contact-cancel"
            @click="close">Cancel</v-btn>
          <v-btn variant="tonal" :disabled="!loaded" data-testid="contact-retrieve"
            @click="emit('retrieve')">Retrieve</v-btn>
          <v-btn variant="tonal" :disabled="!loaded" data-testid="contact-store"
            @click="store">Store</v-btn>
        </div>
      </v-card-text>
    </v-card>
  </v-dialog>
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}

.contact-body {
  display: flex;
  align-items: flex-start;
  gap: 12px;
}

.contact-content {
  flex: 1 1 auto;
  min-width: 0;
}

.contact-actions {
  flex: 0 0 96px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.contact-date {
  width: 230px;
  flex: 0 0 230px;
}

.contact-doctor {
  width: 280px;
  flex: 0 0 280px;
}

.contact-rx-row {
  display: flex;
  align-items: center;
  gap: 6px;
}

.contact-eye-label {
  flex: 0 0 22px;
}

.contact-rx-field {
  width: 86px;
  flex: 0 0 86px;
}

.contact-history-grid {
  display: grid;
  grid-template-columns: 72px 240px 20px 76px 210px;
  align-items: center;
  column-gap: 8px;
  row-gap: 4px;
}

.contact-field-label {
  flex: 0 0 72px;
  font-size: 0.85rem;
  white-space: nowrap;
}

.contact-field-label--wide {
  flex: 0 0 72px;
  white-space: normal;
  line-height: 1.15;
}

.contact-history,
.contact-reason {
  width: 100%;
}

.contact-notes {
  width: 240px;
  flex: 0 0 240px;
}
</style>
