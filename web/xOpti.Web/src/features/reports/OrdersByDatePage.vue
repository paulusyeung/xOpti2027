<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import {
  ORDERS_BY_DATE_REPORT,
  ordersByDateReportById,
} from './salesReports'
import type { InventoryReportDefinition } from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface OrderRow {
  rowKind: string
  sortOrder: string
  date: string
  orderNumber: string
  staffCode: string
  particulars: string
  skus: string[]
  depositMethod: string
  invoiceNumber: string
  orderAmount: number
  depositReceived: number
  balanceDue: number
  salesAmount: number
  salesDeposit: number
}

interface OrdersResponse {
  dateFrom: string
  dateTo: string
  rows: OrderRow[]
  totalOrderAmount: number
  totalDepositReceived: number
  totalBalanceDue: number
  totalSalesAmount: number
  totalSalesDeposit: number
  orderCount: number
  voidCount: number
  averageGrossSalesPerOrder: number
  grossSalesTotal: number
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  ordersByDateReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? ORDERS_BY_DATE_REPORT)

const FILTERS_KEY = 'xopti.report.sales.orders-by-date.filters'
const DEFAULT_FROM = '2019-12-01'
const DEFAULT_TO = '2019-12-31'
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/

interface OrdersFilters {
  dateFrom: string
  dateTo: string
}

function readFilters(): OrdersFilters {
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

const filters = reactive<OrdersFilters>(readFilters())
const rows = ref<OrderRow[]>([])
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
      `/api/v1/admin/inventory-reports/orders-by-date?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The orders report could not be loaded.')
      return
    }
    rows.value = (await result.json() as OrdersResponse).rows
  } catch {
    errorMessage.value = 'The orders report could not be loaded.'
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
      `/api/v1/admin/inventory-reports/orders-by-date/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The orders report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Orders Report (By Date).xlsx'
    link.click()
    URL.revokeObjectURL(url)
    notice.value = `Excel export generated for ${report.value.title}.`
  } catch {
    errorMessage.value = 'The export failed. Please try again.'
  } finally {
    exporting.value = false
  }
}

function openSku(sku: unknown): void {
  const value = String(sku ?? '')
  if (!value) return
  selectedSku.value = value
  skuDialogOpen.value = true
}

function hasLinkableSkus(item: unknown): boolean {
  const skus = (item as OrderRow).skus
  return Array.isArray(skus) && skus.length > 0
}

interface ParticularSegment { text: string; sku?: string }

/** Splits the aggregated Particular text at each shown SKU, in order. */
function particularSegments(value: unknown, skus: unknown): ParticularSegment[] {
  const text = String(value ?? '')
  const codes = Array.isArray(skus) ? skus.map((sku) => String(sku)).filter(Boolean) : []
  const segments: ParticularSegment[] = []
  let cursor = 0
  for (const code of codes) {
    const at = text.indexOf(code, cursor)
    if (at < 0) continue
    if (at > cursor) segments.push({ text: text.slice(cursor, at) })
    segments.push({ text: code, sku: code })
    cursor = at + code.length
  }
  if (cursor < text.length) segments.push({ text: text.slice(cursor) })
  if (segments.length === 0 && text) segments.push({ text })
  return segments
}

function money(value: unknown): string {
  const amount = Number(value ?? 0)
  if (!Number.isFinite(amount) || amount === 0) return ''
  return amount.toLocaleString('en-CA', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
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
  <div data-testid="orders-by-date-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="orders-by-date-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="orders-by-date-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="orders-by-date-filters">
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
                data-testid="orders-by-date-date-from" />
            </template>
            <v-date-picker data-testid="orders-by-date-date-from-picker"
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
                data-testid="orders-by-date-date-to" />
            </template>
            <v-date-picker data-testid="orders-by-date-date-to-picker"
              :model-value="filters.dateTo"
              @update:model-value="selectDate('to', $event)" />
          </v-menu>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="orders-by-date-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="orders-by-date-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="orders-by-date-export" @click="exportReport">
            Export
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <DataGridPanel
      :key="gridKey"
      :view-id="`sales-report-${report.id}`"
      :columns="report.columns"
      :items="rows"
      :loading="loading"
      v-model:search="search"
      hide-search
      item-key="sortOrder"
      :default-sort-key="'sortOrder'"
      exclude-total-rows-from-count
      :empty-text="'No order records.'"
      data-testid="orders-by-date-grid"
      @refresh="load()"
    >
      <template #cell-date="{ item, value }">
        <strong v-if="item.rowKind === 'daily'" style="white-space: nowrap">{{ value }}</strong>
        <span v-else style="white-space: nowrap">{{ value }}</span>
      </template>
      <template #cell-particulars="{ item, value }">
        <strong v-if="item.rowKind === 'total'">{{ value }}</strong>
        <span v-else-if="hasLinkableSkus(item)">
          <template v-for="(segment, index) in particularSegments(value, item.skus)" :key="index">
            <v-btn v-if="segment.sku"
              variant="text" color="primary" density="compact"
              class="px-0 text-none text-decoration-underline"
              :data-testid="`orders-by-date-sku-${segment.sku}-${item.sortOrder}`"
              @click.stop="openSku(segment.sku)">{{ segment.sku }}</v-btn>
            <template v-else>{{ segment.text }}</template>
          </template>
        </span>
        <span v-else>{{ value }}</span>
      </template>
      <template #cell-orderAmount="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-depositReceived="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-balanceDue="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-salesAmount="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-salesDeposit="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
