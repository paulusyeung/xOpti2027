<script setup lang="ts">
import { onBeforeUnmount, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import type { ReferencePage } from '@/router/referencePages'

interface RecordLike {
  key: string
  name: string
  parent?: string | null
  detail?: string | null
  phoneCode?: string | null
  retired?: boolean
  costingMethod?: string | null
  inventoryMethod?: string | null
  taxMethod?: string | null
  departmentName?: string | null
  className?: string | null
}

interface SelectOption {
  value: string
  title: string
  parent?: string | null
}

const props = withDefaults(defineProps<{
  modelValue: boolean
  page: ReferencePage
  mode: 'view' | 'edit' | 'create' | 'retire'
  record?: RecordLike | null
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
  save: [payload: {
    key: string
    name: string
    parent: string | null
    phoneCode: string | null
    reason: string
    confirmReferenced: boolean
    costingMethod?: string | null
    inventoryMethod?: string | null
    taxMethod?: string | null
  }]
  edit: []
  retire: []
  restore: []
}>()

let dragCard: HTMLElement | null = null
let dragStartX = 0
let dragStartY = 0
let dragOffsetX = 0
let dragOffsetY = 0

function onDragMove(event: MouseEvent): void {
  dragOffsetX = event.clientX - dragStartX
  dragOffsetY = event.clientY - dragStartY
  if (dragCard) {
    dragCard.style.transform = `translate(${dragOffsetX}px, ${dragOffsetY}px)`
  }
}

function onDragEnd(): void {
  document.removeEventListener('mousemove', onDragMove)
  document.removeEventListener('mouseup', onDragEnd)
}

function onDragStart(event: MouseEvent): void {
  if ((event.target as HTMLElement).closest('button')) return
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>(
    '[data-testid^="reference-form-"], [data-testid="reference-retire-form"]',
  )
  if (!dragCard) return
  dragStartX = event.clientX - dragOffsetX
  dragStartY = event.clientY - dragOffsetY
  document.addEventListener('mousemove', onDragMove)
  document.addEventListener('mouseup', onDragEnd)
}

onBeforeUnmount(() => {
  onDragEnd()
})

watch(() => props.modelValue, (open) => {
  if (!open) return
  dragOffsetX = 0
  dragOffsetY = 0
  if (dragCard) dragCard.style.transform = ''
})

const form = reactive({
  key: '',
  name: '',
  parent: '',
  phoneCode: '',
  provinceCode: '',
  countryCode: '',
  departmentCode: '',
  classCode: '',
  costingMethod: '',
  inventoryMethod: '',
  taxMethod: '',
  reason: '',
  confirmReferenced: false,
})

const countryOptions = ref<SelectOption[]>([])
const provinceOptions = ref<SelectOption[]>([])
const allProvinceOptions = ref<SelectOption[]>([])
const departmentOptions = ref<SelectOption[]>([])
const allClassOptions = ref<SelectOption[]>([])
const classOptions = ref<SelectOption[]>([])
const costingOptions = ref<SelectOption[]>([])
const inventoryOptions = ref<SelectOption[]>([])
const taxOptions = ref<SelectOption[]>([])
const optionsLoading = ref(false)

async function fetchOptions(
  kind: 'Country' | 'Province' | 'Department' | 'Class' | 'CostingMethod' | 'InventoryMethod' | 'TaxMethod',
  country?: string,
): Promise<SelectOption[]> {
  const result = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
    params: {
      path: { kind },
      query: { pageSize: 200, ...(country ? { country } : {}) },
    },
  }))
  return result.items.map((item) => ({ value: item.key, title: item.name }))
}

async function loadProvinceOptions(countryCode: string): Promise<void> {
  if (allProvinceOptions.value.length === 0) {
    allProvinceOptions.value = await fetchOptions('Province')
  }
  if (!countryCode) {
    provinceOptions.value = allProvinceOptions.value
    return
  }
  const filtered = await fetchOptions('Province', countryCode)
  // The migrated province table has no country column; when the selected
  // country has no cities yet, keep the full list selectable.
  provinceOptions.value = filtered.length > 0 ? filtered : allProvinceOptions.value
}

async function loadLocationOptions(): Promise<void> {
  optionsLoading.value = true
  try {
    if (countryOptions.value.length === 0) {
      countryOptions.value = await fetchOptions('Country')
    }
    await loadProvinceOptions(form.countryCode)
  } catch {
    // Leave the selects empty when the lookup fails; save still reports errors.
  } finally {
    optionsLoading.value = false
  }
}

async function onCountryChange(value: string | null): Promise<void> {
  form.countryCode = value ?? ''
  optionsLoading.value = true
  try {
    await loadProvinceOptions(form.countryCode)
    if (!provinceOptions.value.some((option) => option.value === form.provinceCode)) {
      form.provinceCode = ''
    }
  } catch {
    // Keep the previous province options when the lookup fails.
  } finally {
    optionsLoading.value = false
  }
}

async function loadDepartmentOptions(): Promise<void> {
  if (departmentOptions.value.length > 0) return
  optionsLoading.value = true
  try {
    const result = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
      params: { path: { kind: 'Department' }, query: { pageSize: 200 } },
    }))
    departmentOptions.value = result.items.map((item) => ({ value: item.key, title: item.name }))
  } catch {
    // Leave the select empty when the lookup fails.
  } finally {
    optionsLoading.value = false
  }
}

function onDepartmentChange(value: string | null): void {
  form.parent = value ?? ''
  if (value && props.mode === 'create' && form.key.includes('/')) {
    const parts = form.key.split('/')
    form.key = `${value}/${parts.slice(1).join('/')}`
  }
}

function optionCodeByName(options: SelectOption[], name?: string | null): string | null {
  return options.find((option) => option.title === name)?.value ?? null
}

async function loadClassOptions(department: string): Promise<void> {
  if (allClassOptions.value.length === 0) {
    const result = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
      params: { path: { kind: 'Class' }, query: { pageSize: 200 } },
    }))
    allClassOptions.value = result.items.map((item) => ({
      value: item.key,
      title: item.name,
      parent: item.parent,
    }))
  }
  classOptions.value = department
    ? allClassOptions.value.filter((option) => option.parent === department)
    : allClassOptions.value
}

function updateCategoryKey(): void {
  const parts = form.key.split('/')
  const categoryCode = parts.length >= 3 ? parts[2] : ''
  const classCode = form.classCode.includes('/') ? form.classCode.split('/')[1] : form.classCode
  form.key = [form.departmentCode, classCode, categoryCode].filter(Boolean).join('/')
}

function onCategoryDepartmentChange(value: string | null): void {
  form.departmentCode = value ?? ''
  form.classCode = ''
  updateCategoryKey()
  void loadClassOptions(form.departmentCode)
}

function onCategoryClassChange(value: string | null): void {
  form.classCode = value ?? ''
  updateCategoryKey()
}

async function loadCategoryOptions(): Promise<void> {
  optionsLoading.value = true
  try {
    if (departmentOptions.value.length === 0) {
      departmentOptions.value = await fetchOptions('Department')
    }
    if (costingOptions.value.length === 0) costingOptions.value = await fetchOptions('CostingMethod')
    if (inventoryOptions.value.length === 0) inventoryOptions.value = await fetchOptions('InventoryMethod')
    if (taxOptions.value.length === 0) taxOptions.value = await fetchOptions('TaxMethod')
    await loadClassOptions(form.departmentCode)
    form.costingMethod = optionCodeByName(costingOptions.value, props.record?.costingMethod) ?? form.costingMethod
    form.inventoryMethod = optionCodeByName(inventoryOptions.value, props.record?.inventoryMethod) ?? form.inventoryMethod
    form.taxMethod = optionCodeByName(taxOptions.value, props.record?.taxMethod) ?? form.taxMethod
  } catch {
    // Leave the selects empty when lookups fail.
  } finally {
    optionsLoading.value = false
  }
}

watch(
  () => [props.modelValue, props.mode, props.record] as const,
  ([open, mode, record]) => {
    if (!open) return
    form.key = record?.key ?? ''
    form.name = record?.name ?? ''
    form.parent = record?.parent ?? ''
    form.phoneCode = record?.phoneCode ?? ''
    const [provinceCode = '', countryCode = ''] = (record?.parent ?? '').split('/')
    form.provinceCode = provinceCode
    form.countryCode = countryCode
    if (props.page.kind === 'Category') {
      const [departmentCode = '', classCode = '', categoryCode = ''] = (record?.key ?? '').split('/')
      form.departmentCode = departmentCode
      form.classCode = [departmentCode, classCode].filter(Boolean).join('/')
      form.key = [departmentCode, classCode, categoryCode].filter(Boolean).join('/')
      form.costingMethod = ''
      form.inventoryMethod = ''
      form.taxMethod = ''
    }
    form.reason = ''
    form.confirmReferenced = false
    if (mode === 'view') {
      form.confirmReferenced = false
    }
    if (props.page.kind === 'City') void loadLocationOptions()
    if (props.page.kind === 'Class') void loadDepartmentOptions()
    if (props.page.kind === 'Category') void loadCategoryOptions()
  },
  { immediate: true },
)

function close(): void {
  emit('update:modelValue', false)
}

function submit(): void {
  const cityParent = form.provinceCode && form.countryCode
    ? `${form.provinceCode}/${form.countryCode}`
    : null
  const hasPhoneCode = props.page.kind === 'City' || props.page.kind === 'Country'
  emit('save', {
    key: form.key,
    name: form.name,
    parent: props.page.kind === 'City' ? cityParent : form.parent || null,
    phoneCode: hasPhoneCode ? form.phoneCode.trim() || null : null,
    reason: form.reason,
    confirmReferenced: form.confirmReferenced,
    costingMethod: props.page.kind === 'Category' ? form.costingMethod || null : null,
    inventoryMethod: props.page.kind === 'Category' ? form.inventoryMethod || null : null,
    taxMethod: props.page.kind === 'Category' ? form.taxMethod || null : null,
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
    <v-card
      rounded="xl"
      elevation="6"
      :data-testid="mode === 'retire' ? 'reference-retire-form' : `reference-form-${mode}`"
    >
      <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
        <v-icon :icon="mode === 'create' ? 'mdi-plus-box-outline' : 'mdi-file-document-edit-outline'" />
        <span>
          {{ mode === 'create' ? `New ${page.nameLabel}` : mode === 'retire' ? `Retire ${record?.key}` : `${page.title} · ${record?.key}` }}
        </span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close" @click="close" />
      </v-card-title>

      <v-card-text>
        <v-alert v-if="errorMessage" type="error" variant="tonal" class="mb-4" data-testid="reference-dialog-error">
          {{ errorMessage }}
        </v-alert>

        <v-alert
          v-if="Object.keys(fieldErrors).length > 0"
          type="error"
          variant="tonal"
          class="mb-4"
          data-testid="reference-referenced-hint"
        >
          <div v-for="(messages, field) in fieldErrors" :key="field">{{ messages.join(' ') }}</div>
        </v-alert>

        <v-row dense>
          <v-col cols="12" sm="4">
            <v-text-field
              v-model="form.key"
              :label="page.keyLabel"
              :disabled="mode === 'edit' || mode === 'view' || mode === 'retire'"
              data-testid="reference-key"
            />
          </v-col>
          <v-col cols="12" sm="8">
            <v-text-field
              v-model="form.name"
              :label="page.nameLabel"
              :readonly="mode === 'view' || mode === 'retire'"
              data-testid="reference-name"
            />
          </v-col>
          <template v-if="page.kind === 'City'">
            <v-col cols="12" sm="6">
              <v-select
                v-model="form.provinceCode"
                :items="provinceOptions"
                item-title="title"
                item-value="value"
                label="Province"
                :readonly="mode === 'view' || mode === 'retire'"
                :loading="optionsLoading"
                data-testid="reference-province"
              />
            </v-col>
            <v-col cols="12" sm="6">
              <v-select
                :model-value="form.countryCode"
                :items="countryOptions"
                item-title="title"
                item-value="value"
                label="Country"
                :readonly="mode === 'view' || mode === 'retire'"
                :loading="optionsLoading"
                data-testid="reference-country"
                @update:model-value="onCountryChange"
              />
            </v-col>
          </template>
          <template v-else-if="page.kind === 'Class'">
            <v-col cols="12">
              <v-select
                :model-value="form.parent"
                :items="departmentOptions"
                item-title="title"
                item-value="value"
                label="Department"
                :readonly="mode === 'view' || mode === 'retire'"
                :loading="optionsLoading"
                data-testid="reference-department"
                @update:model-value="onDepartmentChange"
              />
            </v-col>
          </template>
          <template v-else-if="page.kind === 'Category'">
            <v-col cols="12" sm="6">
              <v-select
                :model-value="form.departmentCode"
                :items="departmentOptions"
                item-title="title"
                item-value="value"
                label="Department"
                :readonly="mode !== 'create'"
                :loading="optionsLoading"
                data-testid="reference-department"
                @update:model-value="onCategoryDepartmentChange"
              />
            </v-col>
            <v-col cols="12" sm="6">
              <v-select
                :model-value="form.classCode"
                :items="classOptions"
                item-title="title"
                item-value="value"
                label="Class"
                :readonly="mode !== 'create'"
                :loading="optionsLoading"
                data-testid="reference-class"
                @update:model-value="onCategoryClassChange"
              />
            </v-col>
            <v-col cols="12" sm="4">
              <v-select
                v-model="form.costingMethod"
                :items="costingOptions"
                item-title="title"
                item-value="value"
                label="Costing Method"
                :readonly="mode === 'view' || mode === 'retire'"
                data-testid="reference-costing-method"
              />
            </v-col>
            <v-col cols="12" sm="4">
              <v-select
                v-model="form.inventoryMethod"
                :items="inventoryOptions"
                item-title="title"
                item-value="value"
                label="Inventory Method"
                :readonly="mode === 'view' || mode === 'retire'"
                data-testid="reference-inventory-method"
              />
            </v-col>
            <v-col cols="12" sm="4">
              <v-select
                v-model="form.taxMethod"
                :items="taxOptions"
                item-title="title"
                item-value="value"
                label="Tax Method"
                :readonly="mode === 'view' || mode === 'retire'"
                data-testid="reference-tax-method"
              />
            </v-col>
          </template>
          <template v-else-if="page.parentLabel">
            <v-col cols="12">
              <v-text-field
                v-model="form.parent"
                :label="page.parentLabel"
                :readonly="mode === 'view' || mode === 'retire'"
                data-testid="reference-parent"
              />
            </v-col>
          </template>
          <v-col v-if="page.kind === 'City' || page.kind === 'Country'" cols="12" sm="4">
            <v-text-field
              v-model="form.phoneCode"
              label="Phone Code"
              maxlength="4"
              :readonly="mode === 'view' || mode === 'retire'"
              data-testid="reference-phone-code"
            />
          </v-col>
          <v-col v-if="page.detailLabel && mode === 'view' && page.kind !== 'Category'" cols="12">
            <v-text-field :label="page.detailLabel" :model-value="record?.detail ?? ''" readonly />
          </v-col>
          <v-col v-if="mode === 'view'" cols="12">
            <v-text-field label="Reference type" :model-value="page.kind" readonly />
          </v-col>
        </v-row>

        <template v-if="mode === 'retire'">
          <v-alert type="warning" variant="tonal" class="mb-4">
            Retiring "{{ record?.name }}" hides it from selection. Existing transactions remain intact.
          </v-alert>
          <v-checkbox
            v-model="form.confirmReferenced"
            label="Also retire when referenced by existing records"
            data-testid="reference-confirm-referenced"
          />
        </template>

        <v-text-field
          v-if="mode !== 'view'"
          v-model="form.reason"
          :label="mode === 'retire' ? 'Retirement reason' : 'Reason (optional)'"
          data-testid="reference-reason"
          class="mt-2"
        />
      </v-card-text>

      <v-card-actions>
        <v-btn
          v-if="record?.retired"
          color="success"
          variant="text"
          class="mr-auto"
          prepend-icon="mdi-restore"
          data-testid="reference-restore"
          @click="emit('restore')"
        >
          Restore
        </v-btn>
        <v-btn
          v-if="mode === 'edit' || mode === 'view'"
          color="error"
          variant="text"
          class="mr-auto"
          prepend-icon="mdi-delete-outline"
          data-testid="reference-retire"
          @click="emit('retire')"
        >
          Retire
        </v-btn>
        <v-spacer />
        <v-btn v-if="mode === 'view'" variant="text" data-testid="reference-cancel" @click="close">
          Close
        </v-btn>
        <v-btn v-if="mode === 'view'" color="primary" prepend-icon="mdi-pencil" data-testid="reference-edit-record" @click="emit('edit')">
          Edit
        </v-btn>
        <template v-else>
          <v-btn variant="text" data-testid="reference-cancel" @click="close">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="saving"
            data-testid="reference-submit"
            @click="submit"
          >
            {{ mode === 'retire' ? 'Retire' : 'Save' }}
          </v-btn>
        </template>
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
