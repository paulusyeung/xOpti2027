<script setup lang="ts">
import { onMounted, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { useDialogDrag } from '@/composables/useDialogDrag'
import { emptyLens, toIsoDate } from './detailsDefaults'
import type { LensDetails } from './types'

const props = defineProps<{
  modelValue: boolean
  initial: LensDetails | null
  customerId: number | null
}>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  apply: [details: LensDetails]
  retrieve: [found: boolean]
  store: [details: LensDetails]
}>()

const drag = useDialogDrag()
const loaded = ref(false)
const dateMenu = ref(false)
const actionError = ref<string | null>(null)
const form = reactive<LensDetails>(emptyLens())
const sides = ['right', 'left'] as const
const rxColumns = ['Sphere', 'Cylinder', 'Axis', 'PD Dist', 'PD Near', 'Prism', 'Add']
const rxFields = ['sphere', 'cylinder', 'axis', 'pdDist', 'pdNear', 'prism', 'add'] as const
const noteColumns = [
  { label: 'Lens Style', class: 'lens-style' },
  { label: 'Seg ht', class: 'lens-seg' },
  { label: 'OC', class: 'lens-oc' },
  { label: 'Base', class: 'lens-base' },
  { label: 'Vertex Dist', class: 'lens-vd' },
]
const noteFields = ['style', 'segHeight', 'oc', 'base', 'vd'] as const

const doctorOptions = ref<string[]>([])
const doctorIdsByName = new Map<string, number>()
const typeOptions = ref<string[]>([])
const coatingOptions = ref<string[]>([])
const hardeningOptions = ['Standard', 'Hard Coat', 'AR Coat', 'UV', 'Anti-Scratch']

function withCurrent(options: string[], current: string): string[] {
  return current && !options.includes(current) ? [current, ...options] : options
}

async function loadReference(kind: 'Doctor' | 'Category' | 'Add', target: ReturnType<typeof ref<string[]>>): Promise<void> {
  try {
    const page = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
      params: { path: { kind }, query: { pageSize: 100 } },
    }))
    target.value = (page.items as Array<{ name: string }>).map((item) => item.name).filter(Boolean)
  } catch {
    target.value = []
  }
}

async function loadDoctors(): Promise<void> {
  try {
    const page = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
      params: { path: { kind: 'Doctor' }, query: { pageSize: 100 } },
    }))
    const doctors = page.items as Array<{ key: string; name: string }>
    doctorIdsByName.clear()
    for (const doctor of doctors) {
      const id = Number(doctor.key)
      if (doctor.name && Number.isInteger(id) && id > 0) doctorIdsByName.set(doctor.name, id)
    }
    doctorOptions.value = doctors.map((doctor) => doctor.name).filter(Boolean)
  } catch {
    doctorOptions.value = []
    doctorIdsByName.clear()
  }
}

async function loadOptions(): Promise<void> {
  await Promise.all([
    loadDoctors(),
    loadReference('Category', typeOptions),
    loadReference('Add', coatingOptions),
  ])
}

function updateDoctor(name: string | null): void {
  form.issuedByDoctor = name ?? ''
  form.issuedByDoctorId = name ? doctorIdsByName.get(name) ?? null : null
}

function selectIssuedOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) form.issuedOn = iso
  dateMenu.value = false
}

watch(() => props.modelValue, (open) => {
  if (!open) return
  const base = emptyLens()
  const initial = props.initial
  Object.assign(base, initial ?? {})
  base.right = { ...base.right, ...(initial?.right ?? {}) }
  base.left = { ...base.left, ...(initial?.left ?? {}) }
  Object.assign(form, base)
  loaded.value = false
  dateMenu.value = false
  drag.reset()
})

function refresh(): void {
  const base = emptyLens()
  const initial = props.initial
  Object.assign(base, initial ?? {})
  base.right = { ...base.right, ...(initial?.right ?? {}) }
  base.left = { ...base.left, ...(initial?.left ?? {}) }
  Object.assign(form, base)
  loaded.value = true
}

function close(): void {
  emit('update:modelValue', false)
}

function submit(): void {
  emit('apply', JSON.parse(JSON.stringify(form)) as LensDetails)
  close()
}

function store(): void {
  emit('store', JSON.parse(JSON.stringify(form)) as LensDetails)
}

async function retrieve(): Promise<void> {
  actionError.value = null
  if (!props.customerId) {
    actionError.value = 'Select a customer before retrieving a prescription.'
    return
  }
  try {
    const coding = await unwrap(await api.client.GET(
      '/api/v1/customers/{customerId}/prescription-coding',
      { params: { path: { customerId: props.customerId } } },
    )) as { lens?: Record<string, unknown> | null }
    const lens = coding.lens
    if (!lens) {
      emit('retrieve', false)
      return
    }

    const text = (value: unknown): string => value == null ? '' : String(value)
    const numberText = (value: unknown): string => value == null ? '' : String(value)
    form.issuedOn = typeof lens.issuedOn === 'string'
      ? lens.issuedOn.slice(0, 10)
      : form.issuedOn
    form.issuedByDoctorId = Number(lens.issuedByDr ?? 0) || null
    form.issuedByDoctor = text(lens.prescriberName)
    for (const [side, prefix] of [['right', 'right'], ['left', 'left']] as const) {
      const eye = form[side]
      eye.sphere = numberText(lens[`${prefix}Sphere`])
      eye.cylinder = numberText(lens[`${prefix}Cylinder`])
      eye.axis = numberText(lens[`${prefix}Axis`])
      eye.pdDist = numberText(lens[`${prefix}PdDist`])
      eye.pdNear = numberText(lens[`${prefix}PdNear`])
      eye.prism = numberText(lens[`${prefix}Prism`])
      eye.add = numberText(lens[`${prefix}Add`])
      eye.pupil = numberText(lens[`${prefix}Pupil`])
    }
    emit('retrieve', true)
  } catch {
    actionError.value = 'Unable to retrieve the customer lens prescription.'
  }
}

onMounted(() => {
  void loadOptions()
})
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="880"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="lens-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center" @mousedown="drag.onDragStart">
        <span>Order Details - Lens</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="lens-close-icon" @mousedown.stop @click.stop="close" />
      </v-card-title>
      <v-card-text class="lens-body">
        <div class="lens-content">
          <v-alert v-if="actionError" type="error" density="compact" class="mb-2">
            {{ actionError }}
          </v-alert>
          <v-card variant="outlined" class="pa-3">
            <div class="text-caption text-medium-emphasis mb-2">Prescription</div>
            <div class="d-flex align-center ga-3 mb-2">
              <v-menu v-model="dateMenu" :close-on-content-click="false">
                <template #activator="{ props: activatorProps }">
                  <v-text-field v-bind="activatorProps" v-model="form.issuedOn"
                    label="Issued on (yyyy-MM-dd)" density="compact" hide-details class="lens-date"
                    :disabled="!loaded" data-testid="lens-issued-on" />
                </template>
                <v-date-picker :model-value="form.issuedOn" data-testid="lens-issued-on-picker"
                  @update:model-value="selectIssuedOn" />
              </v-menu>
              <v-select v-model="form.issuedByDoctor"
                :items="withCurrent(doctorOptions, form.issuedByDoctor)"
                label="Issued by Doctor" density="compact" hide-details class="lens-doctor"
                :disabled="!loaded" data-testid="lens-doctor"
                @update:model-value="updateDoctor" />
            </div>
            <div class="lens-rx-row">
              <span class="lens-eye-label" />
              <span v-for="column in rxColumns" :key="column"
                class="lens-rx-field text-caption text-center">{{ column }}</span>
            </div>
            <div v-for="side in sides" :key="side" class="lens-rx-row">
              <span class="lens-eye-label font-weight-bold">{{ side === 'right' ? 'R' : 'L' }}</span>
              <v-text-field v-for="field in rxFields" :key="field" v-model="form[side][field]"
                density="compact" hide-details variant="outlined" class="lens-rx-field"
                :disabled="!loaded" :data-testid="`lens-${side}-${field}`" />
            </div>
          </v-card>

          <v-card variant="outlined" class="pa-3 mt-3">
            <div class="text-caption text-medium-emphasis mb-2">Notes</div>
            <div class="lens-notes-row">
              <span class="lens-eye-label" />
              <span v-for="column in noteColumns" :key="column.label"
                :class="[column.class, 'text-caption text-center']">{{ column.label }}</span>
            </div>
            <div v-for="side in sides" :key="side" class="lens-notes-row">
              <span class="lens-eye-label font-weight-bold">{{ side === 'right' ? 'R' : 'L' }}</span>
              <v-text-field v-for="(field, index) in noteFields" :key="field"
                v-model="form[side][field]" density="compact" hide-details variant="outlined"
                :class="noteColumns[index]!.class" :disabled="!loaded"
                :data-testid="`lens-${side}-${field}`" />
            </div>

            <div class="lens-notes-bottom mt-3">
              <div class="lens-notes-pairs">
                <div class="d-flex ga-3 mb-2">
                  <v-select v-model="form.type" :items="withCurrent(typeOptions, form.type)"
                    label="Type" density="compact" hide-details class="lens-pair"
                    :disabled="!loaded" data-testid="lens-type" />
                  <v-select v-model="form.coating" :items="withCurrent(coatingOptions, form.coating)"
                    label="Coating" density="compact" hide-details class="lens-pair"
                    :disabled="!loaded" data-testid="lens-coating" />
                </div>
                <div class="d-flex ga-3 mb-2">
                  <v-select v-model="form.hardening" :items="withCurrent(hardeningOptions, form.hardening)"
                    label="Hardening" density="compact" hide-details class="lens-pair"
                    :disabled="!loaded" data-testid="lens-hardening" />
                  <v-text-field v-model="form.tint" label="Tint" density="compact" hide-details
                    class="lens-pair" :disabled="!loaded" data-testid="lens-tint" />
                </div>
                <div class="d-flex ga-3">
                  <v-text-field v-model="form.material" label="Material" density="compact"
                    hide-details class="lens-pair" :disabled="!loaded" data-testid="lens-material" />
                  <v-text-field v-model="form.others" label="Others" density="compact" hide-details
                    class="lens-pair" :disabled="!loaded" data-testid="lens-others" />
                </div>
              </div>
              <div class="lens-flags">
                <v-checkbox v-model="form.hardCoat" label="Hard Coat" density="compact" hide-details
                  :disabled="!loaded" data-testid="lens-hard-coat" />
                <v-checkbox v-model="form.arCoat" label="AR Coat" density="compact" hide-details
                  :disabled="!loaded" data-testid="lens-ar-coat" />
                <v-checkbox v-model="form.uv" label="UV" density="compact" hide-details
                  :disabled="!loaded" data-testid="lens-uv" />
              </div>
            </div>
          </v-card>
        </div>

        <div class="lens-actions">
          <v-btn color="primary" variant="tonal" data-testid="lens-refresh"
            @click="refresh">Refresh</v-btn>
          <v-btn variant="tonal" :disabled="!loaded" data-testid="lens-ok"
            @click="submit">OK</v-btn>
          <v-btn variant="tonal" :disabled="!loaded" data-testid="lens-cancel"
            @click="close">Cancel</v-btn>
          <v-btn variant="tonal" :disabled="!loaded" data-testid="lens-retrieve"
            @click="retrieve">Retrieve</v-btn>
          <v-btn variant="tonal" :disabled="!loaded" data-testid="lens-store"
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

.lens-body {
  display: flex;
  align-items: flex-start;
  gap: 12px;
}

.lens-content {
  flex: 1 1 auto;
  min-width: 0;
}

.lens-actions {
  flex: 0 0 96px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.lens-date {
  width: 165px;
  flex: 0 0 165px;
}

.lens-doctor {
  width: 255px;
  flex: 0 0 255px;
}

.lens-rx-row,
.lens-notes-row {
  display: flex;
  align-items: center;
  gap: 6px;
}

.lens-eye-label {
  flex: 0 0 22px;
}

.lens-rx-field {
  width: 82px;
  flex: 0 0 82px;
}

.lens-style {
  width: 240px;
  flex: 0 0 240px;
}

.lens-seg {
  width: 80px;
  flex: 0 0 80px;
}

.lens-oc,
.lens-base {
  width: 70px;
  flex: 0 0 70px;
}

.lens-vd {
  width: 120px;
  flex: 0 0 120px;
}

.lens-notes-bottom {
  display: flex;
  align-items: flex-start;
  gap: 16px;
}

.lens-notes-pairs {
  flex: 1 1 auto;
}

.lens-pair {
  width: 215px;
  flex: 0 0 215px;
}

.lens-flags {
  flex: 0 0 150px;
  display: flex;
  flex-direction: column;
}
</style>
