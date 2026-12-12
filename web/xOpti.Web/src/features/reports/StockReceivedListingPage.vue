<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import {
  DEFAULT_INVENTORY_REPORT,
  inventoryReportById,
  type InventoryReportDefinition,
} from './inventoryReports'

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

interface ReceivedResponse {
  dateFrom: string
  dateTo: string
  rows: ReceivedRow[]
  totalQuantity: number
  totalNetPurchase: number
  totalAllTax: number
  totalFreight: number
  totalGrossPurchase: number
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  inventoryReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_INVENTORY_REPORT)

const FILTERS_KEY = 'xopti.report.inventory.stock-received.filters'
const DEFAULT_FROM = '2019-12-01'
const DEFAULT_TO = '2019-12-31'
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/

interface ReceivedFilters {
  dateFrom: string
  dateTo: string
}

function readFilters(): ReceivedFilters {
  try {
    const raw = localStorage.getItem(FILTERS_KEY)
    if (!raw) return { dateFrom: DEFAULT_FROM, dateTo: DEFAULT_TO }
    const stored = JSON.parse(raw) as Record<string, unknown>
    const date = (value: unknown, fallback: string) =>
      typeof value === 'string' && ISO_DATE.test(value) ? value : fallback
    return {
      dateFrom: date(stored.dateFrom, DEFAULT_FROM),
      dateTo: date(stored.dateTo, DEFAULT_TO),
    }
  } catch {
    return { dateFrom: DEFAULT_FROM, dateTo: DEFAULT_TO }
  }
}

const filters = reactive<ReceivedFilters>(readFilters())
const rows = ref<ReceivedRow[]>([])
const search = ref('')
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const fromMenu = ref(false)
const toMenu = ref(false)
const skuDialogOpen = ref(false)
const selectedSku = ref<string | null>(null)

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
  return new URLSearchParams({
    dateFrom: ISO_DATE.test(filters.dateFrom) ? filters.dateFrom : DEFAULT_FROM,
    dateTo: ISO_DATE.test(filters.dateTo) ? filters.dateTo : DEFAULT_TO,
  })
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
      `/api/v1/admin/inventory-reports/stock-received?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The stock received report could not be loaded.')
      return
    }
    rows.value = (await result.json() as ReceivedResponse).rows
  } catch {
    errorMessage.value = 'The stock received report could not be loaded.'
  } finally {
    loading.value = false
  }
}

function applyFilters(): void {
  notice.value = null
  gridKey.value += 1
}

function resetFilters(): void {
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
      `/api/v1/admin/inventory-reports/stock-received/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The stock received report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Stock Received.xlsx'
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
  const text = String(value ?? '')
  if (!ISO_DATE.test(text)) return text
  const [year, month, day] = text.split('-').map(Number)
  return new Date(year!, month! - 1, day!).toLocaleDateString('en-US', {
    month: 'short', day: '2-digit', year: 'numeric',
  })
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
      dateFrom: filters.dateFrom,
      dateTo: filters.dateTo,
    }))
  } catch {
    // A blocked or full localStorage must not break the report.
  }
  void load()
}, { deep: true })

onMounted(() => {
  void load()
})
</script>

<template>
  <div data-testid="stock-received-page">
    <v-alert v-if="errorMessage" type="error" variant="tonal" class="mb-4" data-testid="stock-received-error">
      {{ errorMessage }}
    </v-alert>
    <v-alert v-if="notice" type="success" variant="tonal" class="mb-4" data-testid="stock-received-notice">
      {{ notice }}
    </v-alert>

    <v-card variant="outlined" class="mb-4" data-testid="stock-received-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-menu v-model="fromMenu" :close-on-content-click="false">
            <template #activator="{ props: activatorProps }">
              <v-text-field v-bind="activatorProps"
                v-model="filters.dateFrom"
                label="From Date (yyyy-MM-dd)"
                density="compact" hide-details
                style="max-width: 190px"
                data-testid="stock-received-date-from" />
            </template>
            <v-date-picker data-testid="stock-received-date-from-picker"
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
                data-testid="stock-received-date-to" />
            </template>
            <v-date-picker data-testid="stock-received-date-to-picker"
              :model-value="filters.dateTo"
              @update:model-value="selectDate('to', $event)" />
          </v-menu>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="stock-received-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="stock-received-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="stock-received-export" @click="exportReport">
            Export
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <DataGridPanel
      :key="gridKey"
      :view-id="`inventory-report-${report.id}`"
      :columns="report.columns"
      :items="rows"
      :loading="loading"
      v-model:search="search"
      hide-search
      item-key="sortOrder"
      :default-sort-key="'sortOrder'"
      :empty-text="'No stock received records.'"
      data-testid="stock-received-grid"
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
      <template #cell-particular="{ item, value }">
        <span v-if="item.sku">
          {{ particularBefore(value, item.sku) }}<v-btn
            variant="text" color="primary" density="compact"
            class="px-0 text-none text-decoration-underline"
            :data-testid="`stock-received-sku-${item.sku}`"
            @click.stop="openSku(item.sku)">{{ item.sku }}</v-btn>{{ particularAfter(value, item.sku) }}
        </span>
        <span v-else>{{ value }}</span>
      </template>
      <template #cell-quantity="{ item, value }">
        <strong v-if="item.rowKind === 'daily' || item.rowKind === 'total'">{{ quantity(value) }}</strong>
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

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
