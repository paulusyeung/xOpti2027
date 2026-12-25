<script setup lang="ts">
import { onMounted, reactive, ref, watch } from 'vue'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import { getRuntimeConfig } from '@/runtime/config'
import type { WptDataRow } from 'webpivottable'
import WptPivotView from './WptPivotView.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface SalesByCostRow {
  department: string
  class: string
  category: string
  supplier: string
  brand: string
  model: string
  color: string
  size: string
  year: number
  quarter: number
  month: number
  qty: number
  cost: number
  sales: number
  margin: number
}

interface SalesByCostResponse {
  dateFrom: string
  dateTo: string
  rows: SalesByCostRow[]
  truncated: boolean
  rowCap: number
}

const config = getRuntimeConfig()

const FILTERS_KEY = 'xopti.olap.sales-by-cost.filters'
const PIVOT_KEY = 'xopti.olap.sales-by-cost.pivot'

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

interface SalesByCostFilters {
  dateFrom: string
  dateTo: string
}

function readFilters(): SalesByCostFilters {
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

const filters = reactive<SalesByCostFilters>(readFilters())
const pivotRows = ref<WptDataRow[] | null>(null)
const truncated = ref(false)
const rowCap = ref(0)
const loading = ref(false)
const errorMessage = ref<string | null>(null)
const loadSeq = ref(0)
const fromMenu = ref(false)
const toMenu = ref(false)

// Legacy OLAP Layout page: Year/Quarter/Month on columns,
// Department…Size on rows, Qty/Cost/Sales/Margin plus the calculated
// Ratio field. Legacy computed Ratio as Margin*100/Sales of the
// aggregated cells (formatted "% #.00"); here the calculated field
// holds Margin*100/Sales and the NUMBER formatter adds the "% "
// prefix to match the legacy display.
const pivotConfig: Record<string, unknown> = {
  displayMode: 'grid',
  // Supplier/Brand/Model/Color/Size stay in the Fields List for users
  // who want to drag them onto Rows later.
  rows: ['Department', 'Class', 'Category'],
  columns: ['Year', 'Quarter', 'Month'],
  values: [
    { field: 'Qty', aggregation: 'SUM', format: { category: 'NUMBER', decimal: 0, separatorFlag: true } },
    { field: 'Cost', aggregation: 'SUM', format: { category: 'NUMBER', decimal: 2, separatorFlag: true } },
    { field: 'Sales', aggregation: 'SUM', format: { category: 'NUMBER', decimal: 2, separatorFlag: true } },
    { field: 'Margin', aggregation: 'SUM', format: { category: 'NUMBER', decimal: 2, separatorFlag: true } },
    {
      field: 'Ratio',
      aggregation: 'SUM',
      format: { category: 'NUMBER', decimal: 2, separatorFlag: true },
      formatter: ratioFormatter,
    },
  ],
  grid: { compactForm: false },
  showRowTotals: true,
  showColTotals: true,
  // Start with both hierarchies collapsed to their top level.
  expandRows: false,
  expandCols: false,
}

const calculatedFields = [{ name: 'Ratio', formula: '{Margin}*100/{Sales}' }]

// Legacy Ratio display: "% #.00" (percent sign prefix, two decimals).
function ratioFormatter(value: unknown): string {
  const amount = Number(value)
  if (!Number.isFinite(amount)) return ''
  return `% ${amount.toLocaleString('en-CA', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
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
      `/api/v1/admin/inventory-reports/olap-sales-by-cost?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The sales by cost report could not be loaded.')
      return
    }
    const body = await result.json() as SalesByCostResponse
    truncated.value = body.truncated
    rowCap.value = body.rowCap
    pivotRows.value = body.rows.map((row) => ({
      // Sale lines whose SKU has no inventory/dimension rows group
      // under an explicit (Blank) label instead of an empty row.
      Department: dimension(row.department),
      Class: dimension(row.class),
      Category: dimension(row.category),
      Supplier: dimension(row.supplier),
      Brand: dimension(row.brand),
      Model: dimension(row.model),
      Color: dimension(row.color),
      Size: dimension(row.size),
      Year: row.year,
      Quarter: row.quarter,
      Month: row.month,
      Qty: row.qty,
      Cost: row.cost,
      Sales: row.sales,
      Margin: row.margin,
    }))
    loadSeq.value += 1
  } catch {
    errorMessage.value = 'The sales by cost report could not be loaded.'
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
  <div data-testid="sales-by-cost-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="sales-by-cost-error" @dismiss="errorMessage = null" />
    <v-alert v-if="truncated" type="warning" variant="tonal" class="mb-4" data-testid="sales-by-cost-truncated">
      The result reached the {{ rowCap }} row cap. Narrow the date range to see the full period.
    </v-alert>

    <v-card variant="outlined" class="mb-4" data-testid="sales-by-cost-filters">
      <v-card-item>
        <v-card-title>Sales by Cost</v-card-title>
        <v-card-subtitle>Sales, cost and margin by department through size and period for a selected date range.</v-card-subtitle>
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
                data-testid="sales-by-cost-date-from" />
            </template>
            <v-date-picker data-testid="sales-by-cost-date-from-picker"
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
                data-testid="sales-by-cost-date-to" />
            </template>
            <v-date-picker data-testid="sales-by-cost-date-to-picker"
              :model-value="filters.dateTo"
              @update:model-value="selectDate('to', $event)" />
          </v-menu>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="sales-by-cost-run"
            :loading="loading" @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="sales-by-cost-reset"
            @click="resetFilters">Reset</v-btn>
        </div>
      </v-card-text>
    </v-card>

    <div v-if="pivotRows !== null" class="text-caption text-medium-emphasis mb-2"
      data-testid="sales-by-cost-row-count">
      {{ pivotRows.length }} sale lines
    </div>
    <div v-if="pivotRows !== null && pivotRows.length === 0"
      class="text-body-2 text-medium-emphasis py-6 text-center" data-testid="sales-by-cost-empty">
      No sales records for the selected period.
    </div>

    <WptPivotView
      v-if="pivotRows !== null && pivotRows.length > 0"
      :key="loadSeq"
      :license-key="config.wptLicenseKey"
      :fixture-rows="pivotRows"
      :pivot-config="pivotConfig"
      :calculated-fields="calculatedFields"
      :hide-subtotals-for="['Class']"
      :restore-sheet="savedSheet"
      :sheet-change="persistSheet"
      collapse-axes
      height="max(560px, calc(100vh - 330px))"
    />
  </div>
</template>
