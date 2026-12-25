<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import {
  RECEIPTS_REPORT,
  receiptsReportById,
} from './salesReports'
import type { InventoryReportDefinition } from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface ReceiptRow {
  rowKind: string
  sortOrder: string
  date: string
  orderNumber: string
  invoiceNumber: string
  particulars: string
  depositToSales: number
  balanceReceived: number
  depositReceived: number
  rowTotal: number
}

interface SummaryRow {
  rowKind: string
  sortOrder: string
  date: string
  depositMethod: string
  originalTender: number
  equivalentAmounts: number
  changeAmounts: number
  netEquivalentTender: number
}

interface ReceiptsResponse {
  dateFrom: string
  dateTo: string
  rows: ReceiptRow[]
  summaryRows: SummaryRow[]
  totalDepositToSales: number
  totalBalanceReceived: number
  totalDepositReceived: number
  totalRow: number
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  receiptsReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? RECEIPTS_REPORT)

const FILTERS_KEY = 'xopti.report.sales.receipts-report.filters'
const DEFAULT_FROM = '2019-12-01'
const DEFAULT_TO = '2019-12-31'
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/

interface ReceiptsFilters {
  dateFrom: string
  dateTo: string
}

function readFilters(): ReceiptsFilters {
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

const filters = reactive<ReceiptsFilters>(readFilters())
const rows = ref<ReceiptRow[]>([])
const summaryRows = ref<SummaryRow[]>([])

interface TenderCell {
  originalTender: number
  equivalentAmounts: number
  changeAmounts: number
  netEquivalentTender: number
}

const ZERO_TENDER_CELL: TenderCell = {
  originalTender: 0, equivalentAmounts: 0, changeAmounts: 0, netEquivalentTender: 0,
}

function tenderCell(row: SummaryRow): TenderCell {
  return {
    originalTender: row.originalTender,
    equivalentAmounts: row.equivalentAmounts,
    changeAmounts: row.changeAmounts,
    netEquivalentTender: row.netEquivalentTender,
  }
}

/** Payment methods in column order (alphabetical, as in the Crystal cross-tab). */
const summaryMethods = computed(() => [...new Set(
  summaryRows.value
    .filter((row) => row.rowKind === 'detail')
    .map((row) => row.depositMethod),
)].sort((a, b) => a.localeCompare(b)))

/**
 * Pivots the long-form summary rows into the Crystal cross-tab layout:
 * one row per date, one column per payment method, each cell stacking
 * Original / Equivalent / Change / Net tender amounts.
 */
const matrixRows = computed(() => {
  const matrix: { date: string; rowKind: string; cells: TenderCell[]; total: TenderCell }[] = []
  for (const daily of summaryRows.value.filter((row) => row.rowKind === 'daily')) {
    const cells = summaryMethods.value.map((method) => {
      const detail = summaryRows.value.find((row) =>
        row.rowKind === 'detail' && row.date === daily.date && row.depositMethod === method)
      return detail ? tenderCell(detail) : { ...ZERO_TENDER_CELL }
    })
    matrix.push({ date: daily.date, rowKind: 'daily', cells, total: tenderCell(daily) })
  }
  const grand = summaryRows.value.find((row) => row.rowKind === 'total')
  if (grand) {
    const cells = summaryMethods.value.map((method) => {
      const cell = { ...ZERO_TENDER_CELL }
      for (const detail of summaryRows.value) {
        if (detail.rowKind === 'detail' && detail.depositMethod === method) {
          cell.originalTender += detail.originalTender
          cell.equivalentAmounts += detail.equivalentAmounts
          cell.changeAmounts += detail.changeAmounts
          cell.netEquivalentTender += detail.netEquivalentTender
        }
      }
      return cell
    })
    matrix.push({ date: 'Total', rowKind: 'total', cells, total: tenderCell(grand) })
  }
  return matrix
})

function tenderText(value: number): string {
  return Number(value ?? 0).toLocaleString('en-CA',
    { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}
const activeTab = ref('detail')
const search = ref('')
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const fromMenu = ref(false)
const toMenu = ref(false)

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
      `/api/v1/admin/inventory-reports/receipts?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The receipts report could not be loaded.')
      return
    }
    const body = await result.json() as ReceiptsResponse
    rows.value = body.rows
    summaryRows.value = body.summaryRows
  } catch {
    errorMessage.value = 'The receipts report could not be loaded.'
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
      `/api/v1/admin/inventory-reports/receipts/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The receipts report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Receipts Report.xlsx'
    link.click()
    URL.revokeObjectURL(url)
    notice.value = `Excel export generated for ${report.value.title}.`
  } catch {
    errorMessage.value = 'The export failed. Please try again.'
  } finally {
    exporting.value = false
  }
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
  <div data-testid="receipts-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="receipts-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="receipts-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="receipts-filters">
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
                data-testid="receipts-date-from" />
            </template>
            <v-date-picker data-testid="receipts-date-from-picker"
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
                data-testid="receipts-date-to" />
            </template>
            <v-date-picker data-testid="receipts-date-to-picker"
              :model-value="filters.dateTo"
              @update:model-value="selectDate('to', $event)" />
          </v-menu>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="receipts-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="receipts-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="receipts-export" @click="exportReport">
            Export
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <v-tabs v-model="activeTab" density="compact" color="primary" class="mb-2">
      <v-tab value="detail" data-testid="receipts-tab-detail">Detail</v-tab>
      <v-tab value="summary" data-testid="receipts-tab-summary">Summary</v-tab>
    </v-tabs>
    <v-window v-model="activeTab">
      <v-window-item value="detail">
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
          :empty-text="'No receipt records.'"
          data-testid="receipts-grid"
          @refresh="load()"
        >
          <template #cell-date="{ item, value }">
            <strong v-if="item.rowKind === 'daily'" style="white-space: nowrap">{{ value }}</strong>
            <span v-else style="white-space: nowrap">{{ value }}</span>
          </template>
          <template #cell-particulars="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ value }}</strong>
            <span v-else>{{ value }}</span>
          </template>
          <template #cell-depositToSales="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-balanceReceived="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-depositReceived="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
          <template #cell-rowTotal="{ item, value }">
            <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
            <span v-else>{{ money(value) }}</span>
          </template>
        </DataGridPanel>
      </v-window-item>
      <v-window-item value="summary">
        <v-card variant="outlined" data-testid="receipts-summary-grid">
          <v-card-text>
            <div class="d-flex flex-wrap ga-6 mb-3 text-caption">
              <span><span class="xt-swatch xt-original-swatch" /> <em>Original Tender</em></span>
              <span><span class="xt-swatch xt-equivalent-swatch" /> <u>Equivalent Amounts</u></span>
              <span><span class="xt-swatch xt-change-swatch" /> <span class="xt-change">(Change Amounts)</span></span>
              <span><span class="xt-swatch xt-net-swatch" /> Net Equivalent Tender</span>
            </div>
            <v-table density="compact">
              <thead>
                <tr>
                  <th class="text-center" style="min-width: 120px">Date</th>
                  <th v-for="method in summaryMethods" :key="method" class="text-center">{{ method }}</th>
                  <th class="text-center">Total</th>
                </tr>
              </thead>
              <tbody>
                <template v-if="matrixRows.length">
                  <tr v-for="matrixRow in matrixRows" :key="matrixRow.date">
                    <td><strong>{{ matrixRow.date }}</strong></td>
                    <td v-for="(cell, index) in matrixRow.cells" :key="index">
                      <div class="xt-original">{{ tenderText(cell.originalTender) }}</div>
                      <div class="xt-equivalent">{{ tenderText(cell.equivalentAmounts) }}</div>
                      <div class="xt-change">{{ tenderText(cell.changeAmounts) }}</div>
                      <div class="xt-net">{{ tenderText(cell.netEquivalentTender) }}</div>
                    </td>
                    <td>
                      <div class="xt-original">{{ tenderText(matrixRow.total.originalTender) }}</div>
                      <div class="xt-equivalent">{{ tenderText(matrixRow.total.equivalentAmounts) }}</div>
                      <div class="xt-change">{{ tenderText(matrixRow.total.changeAmounts) }}</div>
                      <div class="xt-net">{{ tenderText(matrixRow.total.netEquivalentTender) }}</div>
                    </td>
                  </tr>
                </template>
                <tr v-else>
                  <td :colspan="summaryMethods.length + 2" class="text-center text-medium-emphasis pa-6">
                    No tender summary records.
                  </td>
                </tr>
              </tbody>
            </v-table>
          </v-card-text>
        </v-card>
      </v-window-item>
    </v-window>
  </div>
</template>

<style scoped>
.xt-swatch {
  display: inline-block;
  width: 12px;
  height: 12px;
  margin-right: 6px;
  vertical-align: -2px;
  border: 1px solid rgba(0, 0, 0, 0.4);
}

.xt-original-swatch {
  background: #1565c0;
}

.xt-equivalent-swatch {
  background: #212121;
}

.xt-change-swatch {
  background: #d32f2f;
}

.xt-net-swatch {
  background: transparent;
  border: 1px solid currentColor;
}

.xt-original {
  color: #1565c0;
  font-style: italic;
  text-align: right;
}

.xt-equivalent {
  text-align: right;
  text-decoration: underline;
}

.xt-change {
  color: #d32f2f;
  text-align: right;
}

.xt-net {
  text-align: right;
  border: 1px solid currentColor;
  padding: 0 4px;
}
</style>
