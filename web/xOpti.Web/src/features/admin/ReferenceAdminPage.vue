<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import { DEFAULT_REFERENCE_PAGE, referencePageByPath } from '@/router/referencePages'
import ReferenceRecordDialog from './ReferenceRecordDialog.vue'
import BranchRecordDialog, { type BranchFormPayload, type BranchFormRecord } from './BranchRecordDialog.vue'
import PaymentRecordDialog, { type PaymentFormPayload, type PaymentFormRecord } from './PaymentRecordDialog.vue'
import DoctorRecordDialog, { type DoctorFormPayload, type DoctorFormRecord } from './DoctorRecordDialog.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface ReferenceItem {
  kind: string
  key: string
  name: string
  parent?: string | null
  detail?: string | null
  phoneCode?: string | null
  retired?: boolean
  departmentName?: string | null
  className?: string | null
  costingMethod?: string | null
  inventoryMethod?: string | null
  taxMethod?: string | null
  contactPerson?: string | null
  jobTitle?: string | null
  address1?: string | null
  address2?: string | null
  province?: string | null
  postalCode?: string | null
  country?: string | null
  phone?: string | null
  fax?: string | null
  nameShort?: string | null
  exchangeRate?: number
  alertLevel?: number
  emergency?: string | null
  id?: number
}

interface DialogPayload {
  key: string
  name: string
  parent: string | null
  phoneCode: string | null
  reason: string
  confirmReferenced: boolean
  costingMethod?: string | null
  inventoryMethod?: string | null
  taxMethod?: string | null
}

const route = useRoute()

const page = computed(() => referencePageByPath(route.path) ?? DEFAULT_REFERENCE_PAGE)
const kind = computed(() => page.value.kind)

const columns = computed<GridColumn[]>(() => {
  if (page.value.extraColumns?.length) {
    return [
      { key: 'key', title: page.value.keyLabel, sortable: true },
      { key: 'name', title: page.value.nameLabel, sortable: true },
      ...page.value.extraColumns.map((column) => ({ ...column, sortable: true })),
    ]
  }
  return [
    { key: 'key', title: page.value.keyLabel, sortable: true },
    { key: 'name', title: page.value.nameLabel, sortable: true },
    ...(page.value.parentLabel ? [{ key: 'parent', title: page.value.parentLabel, sortable: true }] : []),
    ...(page.value.phoneCodeLabel ? [{ key: 'phoneCode', title: page.value.phoneCodeLabel, sortable: true }] : []),
    ...(page.value.detailLabel ? [{ key: 'detail', title: page.value.detailLabel, sortable: true }] : []),
  ]
})

const search = ref('')
const loading = ref(true)
const saving = ref(false)
const forbidden = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const fieldErrors = ref<Record<string, string[]>>({})
const items = ref<ReferenceItem[]>([])
const total = ref(0)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: 'key' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})
const showRetired = ref(false)
const exporting = ref(false)

const dialogOpen = ref(false)
const dialogMode = ref<'view' | 'edit' | 'create' | 'retire'>('view')
const dialogRecord = ref<ReferenceItem | null>(null)

const form = reactive({
  summaryFlag: false,
  costingMethod: '1',
  inventoryMethod: '1',
  taxMethod: '1',
})

const isCategory = computed(() => kind.value === 'Category')
const isPayment = computed(() => kind.value === 'PaymentMethod')
const isBranch = computed(() => kind.value === 'Branch')
const branchDetail = ref<BranchFormRecord | null>(null)
const paymentDetail = ref<PaymentFormRecord | null>(null)
const isDoctor = computed(() => kind.value === 'Doctor')
const doctorDetail = ref<DoctorFormRecord | null>(null)

function handleError(error: unknown): void {
  if (error instanceof AppError) {
    if (error.kind === 'authorization' || error.kind === 'unauthenticated') {
      forbidden.value = true
      return
    }
    if (error.kind === 'validation') {
      fieldErrors.value = Object.fromEntries(
        Object.entries(error.fieldErrors).map(([field, messages]) => [field, [...messages]]),
      )
      errorMessage.value = error.userMessage
      return
    }
    errorMessage.value = error.userMessage
    return
  }
  errorMessage.value = 'The request failed. Please try again.'
}

function clearMessages(): void {
  fieldErrors.value = {}
  errorMessage.value = null
}

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    if (isDoctor.value) {
      const result = await unwrap(await api.client.GET('/api/v1/admin/doctors', {
        params: {
          query: {
            search: (search.value ?? '').trim() || undefined,
            cursor: undefined,
            pageSize: pagination.value.pageSize,
            includeRetired: showRetired.value,
          },
        },
      }))
      items.value = result.items.map((item) => ({
        ...item,
        kind: 'Doctor',
        id: Number(item.id),
        key: String(item.id),
        name: item.name ?? '',
        cityCode: item.cityCode == null ? null : Number(item.cityCode),
        fax: item.fax ?? null,
        emergency: item.emergency ?? null,
        retired: item.retired,
        status: item.retired ? 'Retired' : 'Active',
      }))
      total.value = Number(result.totalCount ?? 0)
    } else if (isPayment.value) {
      const result = await unwrap(await api.client.GET('/api/v1/admin/payment-methods', {
        params: {
          query: {
            search: (search.value ?? '').trim() || undefined,
            cursor: undefined,
            pageSize: pagination.value.pageSize,
            includeRetired: showRetired.value,
          },
        },
      }))
      items.value = result.items.map((item) => ({
        ...item,
        kind: 'PaymentMethod',
        key: item.code,
        name: item.nameLong,
        exchangeRate: Number(item.exchangeRate),
        alertLevel: Number(item.alertLevel),
        retired: item.retired,
        status: item.retired ? 'Retired' : 'Active',
      }))
      total.value = Number(result.totalCount ?? 0)
    } else if (isBranch.value) {
      const result = await unwrap(await api.client.GET('/api/v1/admin/branches', {
        params: {
          query: {
            search: (search.value ?? '').trim() || undefined,
            cursor: undefined,
            pageSize: pagination.value.pageSize,
            includeRetired: showRetired.value,
          },
        },
      }))
      items.value = result.items.map((item) => ({
        ...item,
        kind: 'Branch',
        key: item.branchCode,
        name: item.branchName,
        retired: item.retired,
        status: item.retired ? 'Retired' : 'Active',
      }))
      total.value = Number(result.totalCount ?? 0)
    } else {
      const result = await unwrap(
        await api.client.GET('/api/v1/admin/reference/{kind}', {
          params: {
            path: { kind: kind.value },
            query: {
              search: (search.value ?? '').trim() || undefined,
              page: pagination.value.page,
              pageSize: pagination.value.pageSize,
              sortBy: pagination.value.sortKey ?? undefined,
              sortDirection: pagination.value.sortDirection,
              includeRetired: showRetired.value,
            },
          },
        }),
      )
      items.value = (result.items as ReferenceItem[]).map((item) => ({
        ...item,
        status: item.retired ? 'Retired' : 'Active',
      }))
      total.value = Number(result.totalCount ?? 0)
    }
  } catch (error) {
    handleError(error)
  } finally {
    loading.value = false
  }
}

function onGridFetch(params: {
  page: number
  pageSize: number
  sortKey: string | null
  sortDirection: 'asc' | 'desc'
}): void {
  pagination.value = {
    page: params.page,
    pageSize: params.pageSize,
    sortKey: params.sortKey,
    sortDirection: params.sortDirection,
  }
  void load()
}

function toggleShowRetired(): void {
  showRetired.value = !showRetired.value
  void load()
}

async function exportListing(): Promise<void> {
  exporting.value = true
  clearMessages()
  try {
    const query = new URLSearchParams()
    const term = (search.value ?? '').trim()
    if (term) query.set('search', term)
    query.set('includeRetired', String(showRetired.value))
    if (pagination.value.sortKey) query.set('sortBy', pagination.value.sortKey)
    query.set('sortDirection', pagination.value.sortDirection)

    const response = await api.request(
      `/api/v1/admin/reference/${kind.value}/export?${query.toString()}`)
    if (!response.ok) {
      errorMessage.value = 'The export failed. Please try again.'
      return
    }

    const blob = await response.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = exportFileName(response) ?? `${page.value.id}.xlsx`
    link.click()
    URL.revokeObjectURL(url)
    notice.value = `Export generated for ${page.value.title.toLowerCase()}.`
  } catch (error) {
    handleError(error)
  } finally {
    exporting.value = false
  }
}

function exportFileName(response: Response): string | null {
  const disposition = response.headers.get('content-disposition')
  if (!disposition) return null
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
  if (encoded?.[1]) return decodeURIComponent(encoded[1])
  return /filename="?([^";]+)"?/i.exec(disposition)?.[1] ?? null
}

async function restoreRecord(item: ReferenceItem): Promise<void> {
  saving.value = true
  clearMessages()
  try {
    await unwrap(
      await api.client.POST('/api/v1/admin/reference/{kind}/unretire', {
        params: { path: { kind: kind.value } },
        body: { key: item.key, reason: 'Restored via reference administration' },
      }),
    )
    notice.value = `${page.value.nameLabel} '${item.key}' restored.`
    dialogOpen.value = false
    await load()
  } catch (error) {
    handleError(error)
  } finally {
    saving.value = false
  }
}
function openCreate(): void {
  clearMessages()
  dialogMode.value = 'create'
  dialogRecord.value = null
  branchDetail.value = null
  paymentDetail.value = null
  doctorDetail.value = null
  dialogOpen.value = true
}

async function openEdit(item: ReferenceItem): Promise<void> {
  clearMessages()
  dialogMode.value = 'edit'
  dialogRecord.value = item
  try {
    if (isBranch.value) {
      branchDetail.value = await unwrap(await api.client.GET('/api/v1/admin/branches/{code}', {
        params: { path: { code: item.key } },
      }))
    } else if (isPayment.value) {
      const record = await unwrap(await api.client.GET('/api/v1/admin/payment-methods/{code}', {
        params: { path: { code: item.key } },
      }))
      paymentDetail.value = {
        ...record,
        exchangeRate: Number(record.exchangeRate),
        alertLevel: Number(record.alertLevel),
      }
    } else if (isDoctor.value) {
      const record = await unwrap(await api.client.GET('/api/v1/admin/doctors/{id}', {
        params: { path: { id: Number(item.key) } },
      }))
      doctorDetail.value = {
        ...record,
        id: Number(record.id),
        cityCode: record.cityCode == null ? null : Number(record.cityCode),
      }
    }
  } catch (error) {
    handleError(error)
    return
  }
  dialogOpen.value = true
}

function openRetire(item: ReferenceItem): void {
  clearMessages()
  dialogMode.value = 'retire'
  dialogRecord.value = item
  dialogOpen.value = true
}

function mutationBody(payload: DialogPayload) {
  return {
    key: payload.key,
    name: payload.name,
    parent: payload.parent,
    summaryFlag: form.summaryFlag || null,
    costingMethod: isCategory.value ? payload.costingMethod ?? null : null,
    inventoryMethod: isCategory.value ? payload.inventoryMethod ?? null : null,
    taxMethod: isCategory.value ? payload.taxMethod ?? null : null,
    phoneCode: payload.phoneCode,
    reason: payload.reason,
  }
}

async function submitDoctor(payload: DoctorFormPayload): Promise<void> {
  saving.value = true
  clearMessages()
  try {
    const body = {
      name: payload.name,
      address: payload.address,
      cityCode: payload.cityCode,
      province: payload.province,
      country: payload.country,
      phone: payload.phone,
      postalCode: payload.postalCode,
      fax: payload.fax,
      emergency: payload.emergency,
      reason: payload.reason ?? 'doctor maintenance',
    }
    if (dialogMode.value === 'create') {
      const created = await unwrap(await api.client.POST('/api/v1/admin/doctors', { body }))
      notice.value = `Doctor '${created.name}' created.`
    } else if (dialogRecord.value) {
      await unwrap(await api.client.PUT('/api/v1/admin/doctors/{id}', {
        params: { path: { id: Number(dialogRecord.value.key) } },
        body,
      }))
      notice.value = `Doctor '${payload.name}' updated.`
    }
    dialogOpen.value = false
    await load()
  } catch (error) {
    handleError(error)
  } finally {
    saving.value = false
  }
}

async function submitPayment(payload: PaymentFormPayload): Promise<void> {
  saving.value = true
  clearMessages()
  try {
    if (dialogMode.value === 'create') {
      const created = await unwrap(await api.client.POST('/api/v1/admin/payment-methods', {
        body: payload,
      }))
      notice.value = `Payment '${created.code}' created.`
    } else if (dialogRecord.value) {
      await unwrap(await api.client.PUT('/api/v1/admin/payment-methods/{code}', {
        params: { path: { code: dialogRecord.value.key } },
        body: payload,
      }))
      notice.value = `Payment '${dialogRecord.value.key}' updated.`
    }
    dialogOpen.value = false
    await load()
  } catch (error) {
    handleError(error)
  } finally {
    saving.value = false
  }
}

async function submitBranch(payload: BranchFormPayload): Promise<void> {
  saving.value = true
  clearMessages()
  try {
    if (dialogMode.value === 'create') {
      const created = await unwrap(await api.client.POST('/api/v1/admin/branches', { body: payload }))
      notice.value = `Branch '${created.branchCode}' created.`
    } else if (dialogRecord.value) {
      await unwrap(await api.client.PUT('/api/v1/admin/branches/{code}', {
        params: { path: { code: dialogRecord.value.key } },
        body: payload,
      }))
      notice.value = `Branch '${dialogRecord.value.key}' updated.`
    }
    dialogOpen.value = false
    await load()
  } catch (error) {
    handleError(error)
  } finally {
    saving.value = false
  }
}

async function submit(payload: DialogPayload): Promise<void> {
  saving.value = true
  clearMessages()
  try {
    if (dialogMode.value === 'create') {
      const created = await unwrap(
        await api.client.POST('/api/v1/admin/reference/{kind}', {
          params: { path: { kind: kind.value } },
          body: mutationBody(payload) as never,
        }),
      )
      notice.value = `${page.value.nameLabel} '${created.key}' created.`
    } else if (dialogMode.value === 'edit') {
      await unwrap(
        await api.client.PUT('/api/v1/admin/reference/{kind}', {
          params: { path: { kind: kind.value } },
          body: mutationBody(payload) as never,
        }),
      )
      notice.value = `${page.value.nameLabel} '${payload.key}' updated.`
    } else if (dialogMode.value === 'retire' && dialogRecord.value) {
      await unwrap(
        await api.client.POST('/api/v1/admin/reference/{kind}/retire', {
          params: { path: { kind: kind.value } },
          body: {
            key: dialogRecord.value.key,
            reason: payload.reason,
            confirmReferenced: payload.confirmReferenced,
          },
        }),
      )
      notice.value = `${page.value.nameLabel} '${dialogRecord.value.key}' retired.`
    }

    dialogOpen.value = false
    if (dialogMode.value === 'retire') showRetired.value = true
    await load()
  } catch (error) {
    handleError(error)
  } finally {
    saving.value = false
  }
}

watch(() => route.fullPath, () => {
  dialogOpen.value = false
  dialogRecord.value = null
  search.value = ''
  showRetired.value = false
  pagination.value = { page: 1, pageSize: pagination.value.pageSize, sortKey: 'key', sortDirection: 'asc' }
  items.value = []
  notice.value = null
  clearMessages()
  void load()
})

onMounted(() => load())
</script>

<template>
  <div data-testid="reference-admin-page">
    <v-alert v-if="forbidden" type="error" variant="tonal" class="mb-4" data-testid="reference-forbidden">
      You do not have permission to administer reference data.
    </v-alert>
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="reference-notice" @dismiss="notice = null" />
    <AppChatBubble v-else-if="errorMessage && !dialogOpen" :message="errorMessage" tone="error" test-id="reference-error" @dismiss="errorMessage = null" />

    <DataGridPanel
      v-if="!forbidden"
      :key="page.id"
      :view-id="page.id"
      :columns="columns"
      :items="items"
      :total="total"
      v-model:search="search"
      :search-label="`Search ${page.nameLabel.toLowerCase()}`"
      :loading="loading"
      :empty-text="`No ${page.title.toLowerCase()} records.`"
      data-testid="reference-grid"
      @refresh="load()"
      @fetch="onGridFetch"
      @open="openEdit($event as unknown as ReferenceItem)"
    >
      <template #toolbar-actions>
        <v-btn
          variant="outlined"
          size="small"
          prepend-icon="mdi-archive-outline"
          :color="showRetired ? 'primary' : undefined"
          data-testid="reference-show-retired"
          @click="toggleShowRetired"
        >
          {{ showRetired ? 'Hide retired' : 'Show retired' }}
        </v-btn>
        <v-btn
          v-if="page.reportListing"
          variant="outlined"
          size="small"
          prepend-icon="mdi-file-excel-outline"
          :loading="exporting"
          :disabled="forbidden"
          data-testid="reference-export"
          @click="exportListing"
        >
          Export
        </v-btn>
        <v-btn
          color="primary"
          size="small"
          prepend-icon="mdi-plus"
          data-testid="reference-create-open"
          :disabled="forbidden"
          @click="openCreate"
        >
          {{ page.createLabel ?? `New ${page.nameLabel}` }}
        </v-btn>
      </template>
      <template #cell-name="{ value, item }">
        {{ value ?? '—' }}
        <v-chip v-if="item.retired" size="x-small" color="warning" class="ml-1">Retired</v-chip>
      </template>
    </DataGridPanel>

    <DoctorRecordDialog
      v-if="isDoctor && dialogMode !== 'retire'"
      v-model="dialogOpen"
      :mode="dialogMode"
      :record="doctorDetail"
      :saving="saving"
      :field-errors="fieldErrors"
      :error-message="errorMessage"
      @save="submitDoctor"
      @retire="openRetire(dialogRecord!)"
      @restore="restoreRecord(dialogRecord!)"
    />
    <PaymentRecordDialog
      v-else-if="isPayment && dialogMode !== 'retire'"
      v-model="dialogOpen"
      :mode="dialogMode"
      :record="paymentDetail"
      :saving="saving"
      :field-errors="fieldErrors"
      :error-message="errorMessage"
      @save="submitPayment"
      @retire="openRetire(dialogRecord!)"
      @restore="restoreRecord(dialogRecord!)"
    />
    <BranchRecordDialog
      v-else-if="isBranch && dialogMode !== 'retire'"
      v-model="dialogOpen"
      :mode="dialogMode"
      :record="branchDetail"
      :saving="saving"
      :field-errors="fieldErrors"
      :error-message="errorMessage"
      @save="submitBranch"
      @retire="openRetire(dialogRecord!)"
      @restore="restoreRecord(dialogRecord!)"
    />
    <ReferenceRecordDialog
      v-else
      v-model="dialogOpen"
      :page="page"
      :mode="dialogMode"
      :record="dialogRecord"
      :saving="saving"
      :field-errors="fieldErrors"
      :error-message="errorMessage"
      @save="submit"
      @edit="dialogMode = 'edit'"
      @retire="openRetire(dialogRecord!)"
      @restore="restoreRecord(dialogRecord!)"
    />
  </div>
</template>
