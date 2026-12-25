<script setup lang="ts">
import { onMounted, reactive, ref, watch } from 'vue'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import { getRuntimeConfig } from '@/runtime/config'
import type { WptDataRow } from 'webpivottable'
import WptPivotView from './WptPivotView.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface OrderInProgressRow {
  customer: string
  orderNo: string
  year: number
  quarter: number
  month: number
  day: string
  grossSale: number
  deposit: number
  balance: number
}

interface OrderInProgressResponse {
  dateFrom: string
  dateTo: string
  rows: OrderInProgressRow[]
  truncated: boolean
  rowCap: number
}

const config = getRuntimeConfig()

const FILTERS_KEY = 'xopti.olap.order-in-progress.filters'
const PIVOT_KEY = 'xopti.olap.order-in-progress.pivot'

function readSavedSheet(): string | null {
  try {
    return localStorage.getItem(PIVOT_KEY)
  } catch {
    return null
  }
}
const DEFAULT_FROM = '2019-12-01'
const DEFAULT_TO = '2019-12-31'
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/

interface OrderInProgressFilters {
  dateFrom: string
  dateTo: string
}

function readFilters(): OrderInProgressFilters {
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

const savedSheet = ref<string | null>(readSavedSheet())

function persistSheet(sheetJson: string): void {
  savedSheet.value = sheetJson
  try {
    localStorage.setItem(PIVOT_KEY, sheetJson)
  } catch {
    // A blocked or full localStorage must not break the report.
  }
}

const filters = reactive<OrderInProgressFilters>(readFilters())
const pivotRows = ref<WptDataRow[] | null>(null)
const truncated = ref(false)
const rowCap = ref(0)
const loading = ref(false)
const errorMessage = ref<string | null>(null)
const loadSeq = ref(0)
const fromMenu = ref(false)
const toMenu = ref(false)

// Legacy OLAP Layout page (OLAPOrderInProgress.Frm): Year/Quarter/
// Month/Day on columns, Customer/Order No on rows, and the
// Gross Sale/Deposit/Balance measures. The legacy number format was
// "(#,##0.00;(#,##0.00))", so negatives render in parentheses.
const moneyFormat = {
  category: 'NUMBER',
  decimal: 2,
  separatorFlag: true,
  negative: 'PARENTHESES',
}

const pivotConfig: Record<string, unknown> = {
  displayMode: 'grid',
  rows: ['Customer', 'Order No'],
  columns: ['Year', 'Quarter', 'Month', 'Day'],
  values: [
    { field: 'Gross Sale', aggregation: 'SUM', format: moneyFormat },
    { field: 'Deposit', aggregation: 'SUM', format: moneyFormat },
    { field: 'Balance', aggregation: 'SUM', format: moneyFormat },
  ],
  grid: { compactForm: false },
  showRowTotals: true,
  showColTotals: true,
  // Start with both hierarchies collapsed to their top level.
  expandRows: false,
  expandCols: false,
}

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
  if (!ISO_DATE.test(filters.dateFrom)) filters.dateFrom = DEFAULT_FROM
  if (!ISO_DATE.test(filters.dateTo)) filters.dateTo = DEFAULT_TO
  if (filters.dateFrom > filters.dateTo) {
    const from = filters.dateFrom
    filters.dateFrom = filters.dateTo
    filters.dateTo = from
  }
}

function dimension(value: string): string {
  return value.trim() ? value : '(Blank)'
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
      `/api/v1/admin/inventory-reports/olap-order-in-progress?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The order in progress report could not be loaded.')
      return
    }
    const body = await result.json() as OrderInProgressResponse
    truncated.value = body.truncated
    rowCap.value = body.rowCap
    pivotRows.value = body.rows.map((row) => ({
      Customer: dimension(row.customer),
      'Order No': row.orderNo,
      Year: row.year,
      Quarter: row.quarter,
      Month: row.month,
      Day: row.day,
      'Gross Sale': row.grossSale,
      Deposit: row.deposit,
      Balance: row.balance,
    }))
    loadSeq.value += 1
  } catch {
    errorMessage.value = 'The order in progress report could not be loaded.'
  } finally {
    loading.value = false
  }
}

function applyFilters(): void {
  void load()
}

function resetFilters(): void {
  filters.dateFrom = DEFAULT_FROM
  filters.dateTo = DEFAULT_TO
  // Reset also forgets the customized pivot layout.
  savedSheet.value = null
  try {
    localStorage.removeItem(PIVOT_KEY)
  } catch {
    // Ignore unavailable storage.
  }
  void load()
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
}, { deep: true })

onMounted(() => {
  void load()
})
</script>

<template>
  <div data-testid="order-in-progress-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="order-in-progress-error" @dismiss="errorMessage = null" />
    <v-alert v-if="truncated" type="warning" variant="tonal" class="mb-4" data-testid="order-in-progress-truncated">
      The result reached the {{ rowCap }} row cap. Narrow the date range to see the full period.
    </v-alert>

    <v-card variant="outlined" class="mb-4" data-testid="order-in-progress-filters">
      <v-card-item>
        <v-card-title>Order In Progress</v-card-title>
        <v-card-subtitle>Open sales orders with gross sale, deposit and balance by customer and period for a selected date range.</v-card-subtitle>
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
                data-testid="order-in-progress-date-from" />
            </template>
            <v-date-picker data-testid="order-in-progress-date-from-picker"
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
                data-testid="order-in-progress-date-to" />
            </template>
            <v-date-picker data-testid="order-in-progress-date-to-picker"
              :model-value="filters.dateTo"
              @update:model-value="selectDate('to', $event)" />
          </v-menu>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="order-in-progress-run"
            :loading="loading" @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="order-in-progress-reset"
            @click="resetFilters">Reset</v-btn>
        </div>
      </v-card-text>
    </v-card>

    <div v-if="pivotRows !== null" class="text-caption text-medium-emphasis mb-2"
      data-testid="order-in-progress-row-count">
      {{ pivotRows.length }} orders
    </div>
    <div v-if="pivotRows !== null && pivotRows.length === 0"
      class="text-body-2 text-medium-emphasis py-6 text-center" data-testid="order-in-progress-empty">
      No orders in progress for the selected period.
    </div>

    <WptPivotView
      v-if="pivotRows !== null && pivotRows.length > 0"
      :key="loadSeq"
      :license-key="config.wptLicenseKey"
      :fixture-rows="pivotRows"
      :pivot-config="pivotConfig"
      :restore-sheet="savedSheet"
      :sheet-change="persistSheet"
      collapse-axes
      height="max(560px, calc(100vh - 330px))"
    />
  </div>
</template>
