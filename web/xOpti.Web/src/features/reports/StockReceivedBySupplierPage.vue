<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import {
  DEFAULT_INVENTORY_REPORT,
  inventoryReportById,
  type InventoryReportDefinition,
} from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface ReceivedRow {
  rowKind: string
  sortOrder: string
  date: string
  receivedNumber: string
  staffCode: string
  invoiceNumber: string
  purchaseNumber: string
  supplierName: string
  particular: string
  sku: string
  quantity: number
  unitLsp: number
  unitCost: number
  netPurchase: number
  allTax: number
  freight: number
  grossPurchase: number
}

interface SummaryRow {
  [key: string]: unknown
  sortOrder: string
  supplierName: string
  quantity: number
  netPurchase: number
  allTax: number
  freight: number
  grossPurchase: number
}

interface ReceivedResponse {
  dateFrom: string
  dateTo: string
  supplierCode: string | null
  supplierName: string | null
  detailRows: ReceivedRow[]
  summaryRows: SummaryRow[]
  totalQuantity: number
  totalNetPurchase: number
  totalAllTax: number
  totalFreight: number
  totalGrossPurchase: number
}

interface SupplierOption { code: string; name: string }

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  inventoryReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_INVENTORY_REPORT)

const FILTERS_KEY = 'xopti.report.inventory.stock-received-by-supplier.filters'
const DEFAULT_FROM = '2019-12-01'
const DEFAULT_TO = '2019-12-31'
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/

const summaryColumns: GridColumn[] = [
  { key: 'supplierName', title: 'Supplier Name' },
  { key: 'quantity', title: 'Quantity', align: 'end' },
  { key: 'netPurchase', title: 'Net Purchase', align: 'end' },
  { key: 'allTax', title: 'All Tax', align: 'end' },
  { key: 'freight', title: 'Freight', align: 'end' },
  { key: 'grossPurchase', title: 'Gross Purchase', align: 'end' },
]

interface ReceivedFilters {
  supplierMode: string
  supplierCode: string | null
  dateFrom: string
  dateTo: string
}

function readFilters(): ReceivedFilters {
  try {
    const raw = localStorage.getItem(FILTERS_KEY)
    if (!raw) return { supplierMode: 'all', supplierCode: null, dateFrom: DEFAULT_FROM, dateTo: DEFAULT_TO }
    const stored = JSON.parse(raw) as Record<string, unknown>
    const date = (value: unknown, fallback: string) =>
      typeof value === 'string' && ISO_DATE.test(value) ? value : fallback
    const code = typeof stored.supplierCode === 'string' && stored.supplierCode.length > 0
      ? stored.supplierCode
      : null
    return {
      supplierMode: stored.supplierMode === 'selected' && code ? 'selected' : 'all',
      supplierCode: code,
      dateFrom: date(stored.dateFrom, DEFAULT_FROM),
      dateTo: date(stored.dateTo, DEFAULT_TO),
    }
  } catch {
    return { supplierMode: 'all', supplierCode: null, dateFrom: DEFAULT_FROM, dateTo: DEFAULT_TO }
  }
}

const filters = reactive<ReceivedFilters>(readFilters())
const supplierOptions = ref<SupplierOption[]>([])
const detailRows = ref<ReceivedRow[]>([])
const summaryRows = ref<SummaryRow[]>([])
const totals = ref({ quantity: 0, netPurchase: 0, allTax: 0, freight: 0, grossPurchase: 0 })
const search = ref('')
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKeys = ref<Record<string, number>>({})
const activeTab = ref('detail')
const fromMenu = ref(false)
const toMenu = ref(false)
const skuDialogOpen = ref(false)
const selectedSku = ref<string | null>(null)

const summaryItems = computed<SummaryRow[]>(() => [
  ...summaryRows.value,
  {
    sortOrder: '999999',
    supplierName: 'Grand Total',
    quantity: totals.value.quantity,
    netPurchase: totals.value.netPurchase,
    allTax: totals.value.allTax,
    freight: totals.value.freight,
    grossPurchase: totals.value.grossPurchase,
  },
])

function todayIso(value: Date): string {
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
}

function toIsoDate(value: unknown): string | null {
  if (typeof value === 'string' && ISO_DATE.test(value)) return value
  if (value instanceof Date && !Number.isNaN(value.getTime())) return todayIso(value)
  return null
}

function selectDate(which: 'from' | 'to', value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) filters[which === 'from' ? 'dateFrom' : 'dateTo'] = iso
  fromMenu.value = false
  toMenu.value = false
}

function normalizeDates(): void {
  if (filters.dateFrom > filters.dateTo) {
    const from = filters.dateFrom
    filters.dateFrom = filters.dateTo
    filters.dateTo = from
  }
}

function queryParameters(): URLSearchParams {
  const query = new URLSearchParams({
    dateFrom: ISO_DATE.test(filters.dateFrom) ? filters.dateFrom : DEFAULT_FROM,
    dateTo: ISO_DATE.test(filters.dateTo) ? filters.dateTo : DEFAULT_TO,
  })
  if (filters.supplierMode === 'selected' && filters.supplierCode) {
    query.set('supplierCode', filters.supplierCode)
  }
  return query
}

async function handleResponseError(error: Response, fallback: string): Promise<void> {
  const problem = await appErrorFromResponse(error, null)
  errorMessage.value = problem.fieldErrors.Selection?.[0]
    ?? (problem.kind === 'validation' || problem.kind === 'domain-rule'
      ? problem.userMessage : fallback)
}

async function load(): Promise<void> {
  normalizeDates()
  loading.value = true
  errorMessage.value = null
  try {
    const result = await api.request(
      `/api/v1/admin/inventory-reports/stock-received-by-supplier?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The stock received by supplier report could not be loaded.')
      return
    }
    const body = await result.json() as ReceivedResponse
    detailRows.value = body.detailRows
    summaryRows.value = body.summaryRows
    totals.value = {
      quantity: body.totalQuantity,
      netPurchase: body.totalNetPurchase,
      allTax: body.totalAllTax,
      freight: body.totalFreight,
      grossPurchase: body.totalGrossPurchase,
    }
  } catch {
    errorMessage.value = 'The stock received by supplier report could not be loaded.'
  } finally {
    loading.value = false
  }
}

async function loadSupplierOptions(): Promise<void> {
  try {
    const result = await api.request('/api/v1/admin/suppliers?pageSize=200')
    if (!result.ok) {
      await handleResponseError(result, 'The supplier selection list could not be loaded.')
      return
    }
    const body = await result.json() as {
      items: Array<{ supplierCode: string; name: string }>
    }
    supplierOptions.value = body.items.map((item) => ({
      code: item.supplierCode,
      name: item.name,
    }))
  } catch {
    errorMessage.value = 'The supplier selection list could not be loaded.'
  }
}

function applyFilters(): void {
  notice.value = null
  gridKeys.value = {
    detail: (gridKeys.value.detail ?? 0) + 1,
    summary: (gridKeys.value.summary ?? 0) + 1,
  }
}

function resetFilters(): void {
  filters.supplierMode = 'all'
  filters.supplierCode = null
  filters.dateFrom = DEFAULT_FROM
  filters.dateTo = DEFAULT_TO
  applyFilters()
}

async function exportReport(): Promise<void> {
  normalizeDates()
  exporting.value = true
  errorMessage.value = null
  try {
    const result = await api.request(
      `/api/v1/admin/inventory-reports/stock-received-by-supplier/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The stock received by supplier report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Stock Received (By Supplier).xlsx'
    link.click()
    URL.revokeObjectURL(url)
    notice.value = `Excel export generated for ${report.value.title}.`
  } catch {
    errorMessage.value = 'The export failed. Please try again.'
  } finally {
    exporting.value = false
  }
}

function displayDate(value: unknown): string {
  return String(value ?? '')
}

function money(value: unknown): string {
  const amount = Number(value ?? 0)
  if (!Number.isFinite(amount) || amount === 0) return ''
  return amount.toLocaleString('en-CA', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}

function quantity(value: unknown): string {
  const amount = Number(value ?? 0)
  if (!Number.isFinite(amount) || amount === 0) return ''
  const formatted = Math.abs(amount).toLocaleString('en-CA', { maximumFractionDigits: 0 })
  return amount < 0 ? `(${formatted})` : formatted
}

function openSku(sku: unknown): void {
  const value = String(sku ?? '')
  if (!value) return
  selectedSku.value = value
  skuDialogOpen.value = true
}

function particularBefore(value: unknown, sku: unknown): string {
  const text = String(value ?? '')
  const code = String(sku ?? '')
  const at = code ? text.indexOf(code) : -1
  return at < 0 ? text : text.slice(0, at)
}

function particularAfter(value: unknown, sku: unknown): string {
  const text = String(value ?? '')
  const code = String(sku ?? '')
  const at = code ? text.indexOf(code) : -1
  return at < 0 ? '' : text.slice(at + code.length)
}

watch(filters, () => {
  try {
    localStorage.setItem(FILTERS_KEY, JSON.stringify({
      supplierMode: filters.supplierMode,
      supplierCode: filters.supplierCode,
      dateFrom: filters.dateFrom,
      dateTo: filters.dateTo,
    }))
  } catch {
    // A blocked or full localStorage must not break the report.
  }
  void load()
}, { deep: true })

onMounted(() => {
  void loadSupplierOptions()
  void load()
})
</script>

<template>
  <div data-testid="stock-received-by-supplier-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="stock-received-by-supplier-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="stock-received-by-supplier-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="stock-received-by-supplier-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-radio-group v-model="filters.supplierMode" inline density="compact" hide-details
            data-testid="stock-received-by-supplier-mode">
            <v-radio value="all" label="All" />
            <v-radio value="selected" label="Selected" />
          </v-radio-group>
          <v-autocomplete v-model="filters.supplierCode" :items="supplierOptions"
            item-title="name" item-value="code" label="Supplier" clearable
            density="compact" hide-details style="min-width: 240px"
            :disabled="filters.supplierMode !== 'selected'"
            data-testid="stock-received-by-supplier-supplier" />
          <v-menu v-model="fromMenu" :close-on-content-click="false">
            <template #activator="{ props: activatorProps }">
              <v-text-field v-bind="activatorProps"
                v-model="filters.dateFrom"
                label="From Date (yyyy-MM-dd)"
                density="compact" hide-details
                style="max-width: 190px"
                data-testid="stock-received-by-supplier-date-from" />
            </template>
            <v-date-picker data-testid="stock-received-by-supplier-date-from-picker"
              :model-value="filters.dateFrom"
              @update:model-value="selectDate('from', $event)" />
          </v-menu>
          <v-menu v-model="toMenu" :close-on-content-click="false">
            <template #activator="{ props: activatorProps }">
              <v-text-field v-bind="activatorProps"
                v-model="filters.dateTo"
                label="To Date (yyyy-MM-dd)"
                density="compact" hide-details
                style="max-width: 190px"
                data-testid="stock-received-by-supplier-date-to" />
            </template>
            <v-date-picker data-testid="stock-received-by-supplier-date-to-picker"
              :model-value="filters.dateTo"
              @update:model-value="selectDate('to', $event)" />
          </v-menu>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="stock-received-by-supplier-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="stock-received-by-supplier-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="stock-received-by-supplier-export" @click="exportReport">
            Export
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <v-tabs v-model="activeTab" density="compact" color="primary" class="mb-2">
      <v-tab value="detail" data-testid="stock-received-by-supplier-tab-detail">Detail</v-tab>
      <v-tab value="summary" data-testid="stock-received-by-supplier-tab-summary">Summary</v-tab>
    </v-tabs>

    <v-window v-model="activeTab">
      <v-window-item value="detail">
        <DataGridPanel
          :key="`detail-${gridKeys.detail ?? 0}`"
          :view-id="`inventory-report-${report.id}-detail`"
          :columns="report.columns"
          :items="detailRows"
          :loading="loading"
          v-model:search="search"
          hide-search
          item-key="sortOrder"
          :default-sort-key="'sortOrder'"
          :empty-text="'No stock received records.'"
          data-testid="stock-received-by-supplier-grid-detail"
          @refresh="load()"
        >
          <template #cell-date="{ item, value }">
            <strong v-if="item.rowKind === 'daily'">{{ displayDate(value) }}</strong>
            <span v-else>{{ displayDate(value) }}</span>
          </template>
          <template #cell-receivedNumber="{ item, value }">
            <strong v-if="item.rowKind === 'header' || item.rowKind === 'total'">{{ value }}</strong>
            <span v-else>{{ value }}</span>
          </template>
          <template #cell-supplierName="{ item, value }">
            <strong v-if="item.rowKind === 'supplier' || item.rowKind === 'supplierTotal'">{{ value }}</strong>
            <span v-else>{{ value }}</span>
          </template>
          <template #cell-particular="{ item, value }">
            <span v-if="item.sku">
              {{ particularBefore(value, item.sku) }}<v-btn
                variant="text" color="primary" density="compact"
                class="px-0 text-none text-decoration-underline"
                :data-testid="`stock-received-by-supplier-sku-${item.sku}`"
                @click.stop="openSku(item.sku)">{{ item.sku }}</v-btn>{{ particularAfter(value, item.sku) }}
            </span>
            <span v-else>{{ value }}</span>
          </template>
          <template #cell-quantity="{ item, value }">
            <strong v-if="item.rowKind === 'daily' || item.rowKind === 'supplierTotal' || item.rowKind === 'total'">{{ quantity(value) }}</strong>
            <span v-else>{{ quantity(value) }}</span>
          </template>
          <template #cell-unitLsp="{ value }">{{ money(value) }}</template>
          <template #cell-unitCost="{ value }">{{ money(value) }}</template>
          <template #cell-netPurchase="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-allTax="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-freight="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-grossPurchase="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
        </DataGridPanel>
      </v-window-item>

      <v-window-item value="summary">
        <DataGridPanel
          :key="`summary-${gridKeys.summary ?? 0}`"
          :view-id="`inventory-report-${report.id}-summary`"
          :columns="summaryColumns"
          :items="summaryItems"
          :loading="loading"
          v-model:search="search"
          hide-search
          item-key="sortOrder"
          :default-sort-key="'sortOrder'"
          :empty-text="'No stock received by supplier records.'"
          data-testid="stock-received-by-supplier-grid-summary"
          @refresh="load()"
        >
          <template #cell-supplierName="{ item, value }">
            <strong v-if="item.sortOrder === '999999'">{{ value }}</strong>
            <span v-else>{{ value }}</span>
          </template>
          <template #cell-quantity="{ item, value }">
            <strong v-if="item.sortOrder === '999999'">{{ quantity(value) }}</strong>
            <span v-else>{{ quantity(value) }}</span>
          </template>
          <template #cell-netPurchase="{ item, value }">
            <strong v-if="item.sortOrder === '999999'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-allTax="{ item, value }">
            <strong v-if="item.sortOrder === '999999'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-freight="{ item, value }">
            <strong v-if="item.sortOrder === '999999'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-grossPurchase="{ item, value }">
            <strong v-if="item.sortOrder === '999999'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
        </DataGridPanel>
      </v-window-item>
    </v-window>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
