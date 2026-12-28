<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'

interface CodingOption {
  key: string
  name: string
  parent?: string | null
  phoneCode?: string | null
}

interface DoctorCodingOptions {
  cities: CodingOption[]
  provinces: CodingOption[]
  countries: CodingOption[]
}

export interface DoctorFormRecord {
  id: number
  name?: string | null
  address?: string | null
  cityCode?: number | null
  province?: string | null
  country?: string | null
  phone?: string | null
  postalCode?: string | null
  fax?: string | null
  emergency?: string | null
  retired?: boolean
}

export interface DoctorFormPayload {
  name: string
  address: string | null
  cityCode: number | null
  province: string | null
  country: string | null
  phone: string | null
  postalCode: string | null
  fax: string | null
  emergency: string | null
  reason: string | null
}

const props = withDefaults(defineProps<{
  modelValue: boolean
  mode: 'view' | 'edit' | 'create'
  record?: DoctorFormRecord | null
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
  save: [payload: DoctorFormPayload]
  retire: []
  restore: []
}>()

const form = reactive({
  name: '',
  address: '',
  cityCode: '',
  postalCode: '',
  phone: '',
  fax: '',
  emergency: '',
  reason: '',
})

const options = ref<DoctorCodingOptions>({ cities: [], provinces: [], countries: [] })

function withCurrentOption(list: CodingOption[], current: string | null | undefined): CodingOption[] {
  if (!current || list.some((option) => option.key === current)) return list
  return [{ key: current, name: current }, ...list]
}

const cityOptions = computed(() => withCurrentOption(options.value.cities, form.cityCode))
const selectedCity = computed(() => cityOptions.value.find(
  (option) => option.key === form.cityCode) ?? null)
const provinceCode = computed(() => selectedCity.value?.parent?.split('/')[0] || null)
const countryCode = computed(() => selectedCity.value?.parent?.split('/')[1] || null)
const provinceName = computed(() => options.value.provinces.find(
  (option) => option.key === provinceCode.value)?.name ?? '')
const countryName = computed(() => options.value.countries.find(
  (option) => option.key === countryCode.value)?.name ?? '')
const countryPhoneCode = computed(() => options.value.countries.find(
  (option) => option.key === countryCode.value)?.phoneCode ?? '')
const cityPhoneCode = computed(() => selectedCity.value?.phoneCode ?? '')

async function loadOptions(): Promise<void> {
  try {
    options.value = await unwrap(await api.client.GET('/api/v1/admin/doctors/coding-options'))
  } catch {
    // Leave location selectors empty if the lookup fails.
  }
}

onMounted(() => { void loadOptions() })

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
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="doctor-record-dialog"]')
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
    form.name = mode === 'create' ? '' : record?.name ?? ''
    form.address = record?.address ?? ''
    form.cityCode = record?.cityCode != null ? String(record.cityCode) : ''
    form.postalCode = record?.postalCode ?? ''
    form.phone = record?.phone ?? ''
    form.fax = record?.fax ?? ''
    form.emergency = record?.emergency ?? ''
    form.reason = ''
  },
  { immediate: true },
)

function errorFor(field: string): string[] {
  return props.fieldErrors[field] ?? []
}

function submit(): void {
  emit('save', {
    name: form.name,
    address: form.address || null,
    cityCode: form.cityCode ? Number(form.cityCode) : null,
    province: provinceCode.value,
    country: countryCode.value,
    phone: form.phone || null,
    postalCode: form.postalCode || null,
    fax: form.fax || null,
    emergency: form.emergency || null,
    reason: form.reason || 'doctor maintenance',
  })
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="min(100%, 960px)"
    scrollable
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card rounded="xl" elevation="6" data-testid="doctor-record-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
        <v-icon icon="mdi-stethoscope" />
        <span>
          {{ mode === 'create'
            ? 'New Doctor'
            : (record ? `Doctor ${record.id}` : 'Doctor') }}
        </span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          @click="emit('update:modelValue', false)" />
      </v-card-title>

      <v-card-text>
        <v-alert v-if="errorMessage" type="error" variant="tonal" class="mb-3"
          data-testid="doctor-dialog-error">
          {{ errorMessage }}
        </v-alert>

        <div class="doctor-record-fields">
          <v-text-field v-model="form.name" label="Doctor Name" maxlength="40"
            :readonly="mode === 'view'" hide-details="auto" style="max-width: 360px"
            :error-messages="errorFor('Input.Name')" data-testid="doctor-name" />

          <v-row dense class="doctor-record-row">
            <v-col cols="12" md="6">
              <div class="text-subtitle-2 mb-2">Business</div>
              <v-textarea v-model="form.address" label="Address" maxlength="128" rows="2"
                :readonly="mode === 'view'" hide-details="auto" data-testid="doctor-address" />
              <v-autocomplete v-model="form.cityCode" :items="cityOptions"
                item-title="name" item-value="key" label="City" clearable
                :readonly="mode === 'view'" hide-details="auto" data-testid="doctor-city" />
              <v-text-field :model-value="provinceName" label="Province" readonly
                hide-details="auto" data-testid="doctor-province" />
              <v-text-field :model-value="countryName" label="Country" readonly
                hide-details="auto" data-testid="doctor-country" />
              <v-text-field v-model="form.postalCode" label="Postal Code" maxlength="7"
                :readonly="mode === 'view'" hide-details="auto" style="max-width: 180px"
                data-testid="doctor-postal-code" />
            </v-col>

            <v-col cols="12" md="6">
              <div class="text-subtitle-2 mb-2">Phone</div>
              <v-text-field :model-value="countryPhoneCode" label="Country Code" readonly
                hide-details="auto" style="max-width: 120px"
                data-testid="doctor-country-phone-code" />
              <v-text-field :model-value="cityPhoneCode" label="City Code" readonly
                hide-details="auto" style="max-width: 120px"
                data-testid="doctor-city-phone-code" />
              <v-text-field v-model="form.phone" label="Phone" maxlength="10"
                :readonly="mode === 'view'" hide-details="auto" style="max-width: 220px"
                data-testid="doctor-phone" />
              <v-text-field v-model="form.fax" label="Fax" maxlength="10"
                :readonly="mode === 'view'" hide-details="auto" style="max-width: 220px"
                data-testid="doctor-fax" />
              <v-text-field v-model="form.emergency" label="Emergency" maxlength="15"
                :readonly="mode === 'view'" hide-details="auto" style="max-width: 220px"
                data-testid="doctor-emergency" />
            </v-col>
          </v-row>

          <v-text-field v-if="mode !== 'view'" v-model="form.reason"
            label="Reason (optional, recorded in the audit trail)"
            hide-details="auto" class="mt-2" data-testid="doctor-reason"
            :error-messages="errorFor('Reason')" />
        </div>
      </v-card-text>

      <v-card-actions>
        <template v-if="mode !== 'create'">
          <v-btn v-if="record?.retired" color="success" variant="text" class="mr-auto"
            prepend-icon="mdi-restore" data-testid="doctor-record-restore" @click="emit('restore')">
            Restore
          </v-btn>
          <v-btn v-else color="error" variant="text" class="mr-auto"
            prepend-icon="mdi-delete-outline" data-testid="doctor-record-retire" @click="emit('retire')">
            Retire
          </v-btn>
        </template>
        <v-spacer />
        <v-btn variant="text" data-testid="doctor-record-cancel"
          @click="emit('update:modelValue', false)">Close</v-btn>
        <v-btn v-if="mode !== 'view'" color="primary" :loading="saving"
          data-testid="doctor-record-save" @click="submit">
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

.doctor-record-fields :deep(.v-field__input) {
  text-align: left;
}

.doctor-record-fields :deep(.v-input) {
  margin-bottom: 8px;
}

.doctor-record-row :deep(.v-row) {
  margin-top: 3px !important;
  margin-bottom: 3px !important;
  margin-left: 0 !important;
  margin-right: 0 !important;
}

.doctor-record-row :deep(.v-col) {
  padding-top: 3px !important;
  padding-bottom: 3px !important;
  padding-left: 8px !important;
  padding-right: 8px !important;
}
</style>
