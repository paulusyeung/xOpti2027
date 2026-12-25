<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import CustomerInfoDialog from '@/features/customers/CustomerInfoDialog.vue'
import {
  DEFAULT_CUSTOMER_REPORT,
  customerReportById,
  type CustomerReportDefinition,
} from './customerReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface CustomerReportRow {
  customerId: number
  vipCard: string | null
  netPurchase: number
  purchaseAmount: number
  refundAmount: number
  markdownSave: number
  couponSave: number
  name: string | null
  birthday: string | null
  country: string | null
  address: string | null
  homePhone: string | null
  officePhone: string | null
  joinDate: string | null
  lastPurchase: string | null
  insuranceDate: string | null
  vipDiscountPct: number | null
  prescriptionReminder: string | null
}

interface CustomerReportResponse {
  items: CustomerReportRow[]
  totalCount: number
}

interface CountryOption { code: string; name: string }

interface OptionsResponse {
  countries: CountryOption[]
  lastNames: string[]
}

const route = useRoute()

const report = computed<CustomerReportDefinition>(() =>
  customerReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_CUSTOMER_REPORT)

const filters = reactive({
  days: 30,
  includeZeroPurchase: true,
  country: null as string | null,
  lastName: null as string | null,
})
const countries = ref<CountryOption[]>([])
const lastNames = ref<string[]>([])
const search = ref('')
const items = ref<CustomerReportRow[]>([])
const total = ref(0)
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: report.value.defaultSortKey as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})
const customerDialogOpen = ref(false)
const selectedCustomerId = ref<number | null>(null)

function resetFilterState(): void {
  filters.days = 30
  filters.includeZeroPurchase = true
  filters.country = null
  filters.lastName = null
}

function queryParameters(includePaging: boolean): URLSearchParams {
  const query = new URLSearchParams()
  query.set('days', String(filters.days))
  query.set('includeZeroPurchase', String(filters.includeZeroPurchase))
  if (filters.country) query.set('country', filters.country)
  if (filters.lastName) query.set('lastName', filters.lastName)
  if (includePaging) {
    query.set('page', String(pagination.value.page))
    query.set('pageSize', String(pagination.value.pageSize))
  }
  if (pagination.value.sortKey) {
    query.set('sortBy', pagination.value.sortKey)
    query.set('sortDirection', pagination.value.sortDirection)
  }
  return query
}

function handleResponseError(response: Response): void {
  errorMessage.value = response.status === 403
    ? 'You do not have permission to run customer reports.'
    : 'The customer report could not be loaded.'
}

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const query = queryParameters(true)
    const response = await api.request(
      `/api/v1/admin/customer-reports/${report.value.kind}?${query.toString()}`)
    if (!response.ok) {
      handleResponseError(response)
      return
    }

    const body = await response.json() as CustomerReportResponse
    items.value = body.items
    total.value = body.totalCount
  } catch {
    errorMessage.value = 'The customer report could not be loaded.'
  } finally {
    loading.value = false
  }
}

async function loadOptions(): Promise<void> {
  if (report.value.filter !== 'general') return
  try {
    const response = await api.request('/api/v1/admin/customer-reports/options')
    if (!response.ok) {
      handleResponseError(response)
      return
    }

    const body = await response.json() as OptionsResponse
    countries.value = body.countries
    lastNames.value = body.lastNames
  } catch {
    errorMessage.value = 'The report selection lists could not be loaded.'
  }
}

function onGridFetch(params: {
  page: number
  pageSize: number
  sortKey: string | null
  sortDirection: 'asc' | 'desc'
}): void {
  pagination.value = { ...params }
  void load()
}

function applyFilters(): void {
  const days = Number(filters.days)
  filters.days = Number.isFinite(days) ? Math.min(150, Math.max(0, Math.trunc(days))) : 30
  pagination.value = {
    page: 1,
    pageSize: pagination.value.pageSize,
    sortKey: report.value.defaultSortKey,
    sortDirection: 'asc',
  }
  notice.value = null
  gridKey.value += 1
}

function resetFilters(): void {
  resetFilterState()
  applyFilters()
}

function openCustomer(item: Record<string, unknown>): void {
  const customerId = Number(item.customerId)
  if (!Number.isFinite(customerId)) return
  selectedCustomerId.value = customerId
  customerDialogOpen.value = true
}

async function exportReport(): Promise<void> {
  exporting.value = true
  errorMessage.value = null
  try {
    const query = queryParameters(false)
    const response = await api.request(
      `/api/v1/admin/customer-reports/${report.value.kind}/export?${query.toString()}`)
    if (!response.ok) {
      handleResponseError(response)
      return
    }

    const blob = await response.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = exportFileName(response) ?? `${report.value.title}.xlsx`
    link.click()
    URL.revokeObjectURL(url)
    notice.value = `Export generated for ${report.value.title}.`
  } catch {
    errorMessage.value = 'The export failed. Please try again.'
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

const currencyFormatter = new Intl.NumberFormat('en-CA', {
  style: 'currency',
  currency: 'CAD',
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
})

function money(value: unknown): string {
  const amount = Number(value ?? 0)
  return !Number.isFinite(amount) || amount === 0 ? '' : currencyFormatter.format(amount)
}

function percent(value: unknown): string {
  const amount = Number(value ?? 0)
  return Number.isFinite(amount) ? amount.toFixed(2) : ''
}

watch(() => report.value.id, () => {
  resetFilterState()
  items.value = []
  total.value = 0
  errorMessage.value = null
  notice.value = null
  pagination.value = {
    page: 1,
    pageSize: pagination.value.pageSize,
    sortKey: report.value.defaultSortKey,
    sortDirection: 'asc',
  }
  gridKey.value += 1
  void loadOptions()
})

onMounted(() => {
  void loadOptions()
})
</script>

<template>
  <div data-testid="customer-report-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="customer-report-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="customer-report-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="customer-report-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text v-if="report.filter !== 'none'">
        <div class="d-flex align-center flex-wrap ga-4">
          <template v-if="report.filter === 'days'">
            <v-text-field
              v-model.number="filters.days"
              label="Days between today and the report date"
              type="number"
              min="0"
              max="150"
              density="compact"
              hide-details
              style="max-width: 280px"
              data-testid="customer-report-days"
            />
            <div>
              <div class="text-caption mb-1">Including customers with zero purchasing amount</div>
              <v-radio-group
                v-model="filters.includeZeroPurchase"
                inline
                hide-details
                density="compact"
                data-testid="customer-report-zero-purchase"
              >
                <v-radio label="Yes" :value="true" />
                <v-radio label="No" :value="false" />
              </v-radio-group>
            </div>
          </template>
          <template v-else>
            <v-autocomplete
              v-model="filters.country"
              :items="countries"
              item-title="name"
              item-value="code"
              label="Select Country"
              clearable
              density="compact"
              hide-details
              style="min-width: 260px"
              data-testid="customer-report-country"
            />
            <v-autocomplete
              v-model="filters.lastName"
              :items="lastNames"
              label="Select Customer Last Name"
              clearable
              density="compact"
              hide-details
              style="min-width: 260px"
              data-testid="customer-report-last-name"
            />
          </template>
          <v-spacer />
          <v-btn
            color="primary"
            prepend-icon="mdi-play"
            data-testid="customer-report-run"
            @click="applyFilters"
          >
            Run report
          </v-btn>
          <v-btn
            variant="text"
            prepend-icon="mdi-restore"
            data-testid="customer-report-reset"
            @click="resetFilters"
          >
            Reset
          </v-btn>
        </div>
      </v-card-text>
      <v-card-text v-else class="text-body-2 text-medium-emphasis">
        This legacy report has no selection screen; run it with the current data.
      </v-card-text>
    </v-card>

    <DataGridPanel
      :key="`${report.id}-${gridKey}`"
      :view-id="`customer-report-${report.id}`"
      :columns="report.columns"
      :items="items"
      v-model:search="search"
      :total="total"
      :loading="loading"
      hide-search
      item-key="customerId"
      link-key="customerId"
      :default-sort-key="report.defaultSortKey"
      :empty-text="`No ${report.title.toLowerCase()} records.`"
      data-testid="customer-report-grid"
      @refresh="load()"
      @fetch="onGridFetch"
      @open="openCustomer($event)"
    >
      <template #toolbar-actions>
        <v-btn
          variant="outlined"
          size="small"
          prepend-icon="mdi-file-excel-outline"
          :loading="exporting"
          data-testid="customer-report-export"
          @click="exportReport"
        >
          Export
        </v-btn>
      </template>
      <template #cell-netPurchase="{ value }">{{ money(value) }}</template>
      <template #cell-purchaseAmount="{ value }">{{ money(value) }}</template>
      <template #cell-refundAmount="{ value }">{{ money(value) }}</template>
      <template #cell-markdownSave="{ value }">{{ money(value) }}</template>
      <template #cell-couponSave="{ value }">{{ money(value) }}</template>
      <template #cell-vipDiscountPct="{ value }">{{ percent(value) }}</template>
    </DataGridPanel>

    <CustomerInfoDialog v-model="customerDialogOpen" :customer-id="selectedCustomerId" />
  </div>
</template>
