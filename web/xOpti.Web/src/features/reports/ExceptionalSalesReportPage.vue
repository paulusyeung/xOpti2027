<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import {
  EXCEPTIONAL_SALES_REPORT,
  exceptionalSalesReportById,
} from './salesReports'
import type { InventoryReportDefinition } from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface ExceptionalRow {
  rowKind: string
  sortOrder: string
  invoiceNumber: string
  date: string
  staffCode: string
  orderNumber: string
  customerName: string
  particulars: string
  sku: string
  units: number
  salesAmount: number
  costAmounts: number
  margin: number
  marginPct: number
}

interface ExceptionalResponse {
  dateFrom: string
  dateTo: string
  pctBelow: number
  pctAbove: number
  rows: ExceptionalRow[]
  recordsPrinted: number
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  exceptionalSalesReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? EXCEPTIONAL_SALES_REPORT)

const FILTERS_KEY = 'xopti.report.sales.exceptional-sales-report.filters'
const DEFAULT_FROM = '2019-12-01'
const DEFAULT_TO = '2019-12-31'
const DEFAULT_PCT_BELOW = 30
const DEFAULT_PCT_ABOVE = 80
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/

interface ExceptionalFilters {
  dateFrom: string
  dateTo: string
  pctBelow: number
  pctAbove: number
}

function normalizePct(value: unknown, fallback: number): number {
  const number = typeof value === 'number' ? value : Number(value)
  return Number.isFinite(number) ? number : fallback
}

function readFilters(): ExceptionalFilters {
  try {
    const raw = localStorage.getItem(FILTERS_KEY)
    if (!raw) {
      return {
        dateFrom: DEFAULT_FROM, dateTo: DEFAULT_TO,
        pctBelow: DEFAULT_PCT_BELOW, pctAbove: DEFAULT_PCT_ABOVE,
      }
    }
    const stored = JSON.parse(raw) as Record<string, unknown>
    const date = (value: unknown, fallback: string) =>
      typeof value === 'string' && ISO_DATE.test(value) ? value : fallback
    return {
      dateFrom: date(stored.dateFrom, DEFAULT_FROM),
      dateTo: date(stored.dateTo, DEFAULT_TO),
      pctBelow: normalizePct(stored.pctBelow, DEFAULT_PCT_BELOW),
      pctAbove: normalizePct(stored.pctAbove, DEFAULT_PCT_ABOVE),
    }
  } catch {
    return {
      dateFrom: DEFAULT_FROM, dateTo: DEFAULT_TO,
      pctBelow: DEFAULT_PCT_BELOW, pctAbove: DEFAULT_PCT_ABOVE,
    }
  }
}

const filters = reactive<ExceptionalFilters>(readFilters())
const rows = ref<ExceptionalRow[]>([])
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

function normalizeFilters(): void {
  if (filters.dateFrom > filters.dateTo) {
    const from = filters.dateFrom
    filters.dateFrom = filters.dateTo
    filters.dateTo = from
  }
  filters.pctBelow = normalizePct(filters.pctBelow, DEFAULT_PCT_BELOW)
  filters.pctAbove = normalizePct(filters.pctAbove, DEFAULT_PCT_ABOVE)
  if (filters.pctBelow > filters.pctAbove) {
    const below = filters.pctBelow
    filters.pctBelow = filters.pctAbove
    filters.pctAbove = below
  }
}

function queryParameters(): URLSearchParams {
  return new URLSearchParams({
    dateFrom: ISO_DATE.test(filters.dateFrom) ? filters.dateFrom : DEFAULT_FROM,
    dateTo: ISO_DATE.test(filters.dateTo) ? filters.dateTo : DEFAULT_TO,
    pctBelow: String(filters.pctBelow),
    pctAbove: String(filters.pctAbove),
  })
}

async function handleResponseError(error: Response, fallback: string): Promise<void> {
  const problem = await appErrorFromResponse(error, null)
  errorMessage.value = problem.fieldErrors.Selection?.[0]
    ?? (problem.kind === 'validation' || problem.kind === 'domain-rule'
      ? problem.userMessage : fallback)
}

async function load(): Promise<void> {
  normalizeFilters()
  loading.value = true
  errorMessage.value = null
  try {
    const result = await api.request(
      `/api/v1/admin/inventory-reports/exceptional-sales?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The exceptional sales report could not be loaded.')
      return
    }
    rows.value = (await result.json() as ExceptionalResponse).rows
  } catch {
    errorMessage.value = 'The exceptional sales report could not be loaded.'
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
  filters.pctBelow = DEFAULT_PCT_BELOW
  filters.pctAbove = DEFAULT_PCT_ABOVE
  applyFilters()
}

async function exportReport(): Promise<void> {
  normalizeFilters()
  exporting.value = true
  errorMessage.value = null
  try {
    const result = await api.request(
      `/api/v1/admin/inventory-reports/exceptional-sales/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The exceptional sales report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Exceptional Sales Report.xlsx'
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

function quantity(value: unknown): string {
  const amount = Number(value ?? 0)
  if (!Number.isFinite(amount) || amount === 0) return ''
  return amount.toLocaleString('en-CA', { maximumFractionDigits: 0 })
}

function percent(value: unknown): string {
  const amount = Number(value ?? 0)
  if (!Number.isFinite(amount) || amount === 0) return ''
  const formatted = Math.abs(amount).toLocaleString('en-CA',
    { minimumFractionDigits: 2, maximumFractionDigits: 2 })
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
      pctBelow: filters.pctBelow,
      pctAbove: filters.pctAbove,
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
  <div data-testid="exceptional-sales-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="exceptional-sales-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="exceptional-sales-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="exceptional-sales-filters">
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
                data-testid="exceptional-sales-date-from" />
            </template>
            <v-date-picker data-testid="exceptional-sales-date-from-picker"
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
                data-testid="exceptional-sales-date-to" />
            </template>
            <v-date-picker data-testid="exceptional-sales-date-to-picker"
              :model-value="filters.dateTo"
              @update:model-value="selectDate('to', $event)" />
          </v-menu>
          <v-text-field v-model.number="filters.pctBelow"
            label="Margin % Below"
            type="number" step="any"
            density="compact" hide-details
            style="max-width: 150px"
            data-testid="exceptional-sales-pct-below" />
          <v-text-field v-model.number="filters.pctAbove"
            label="Margin % Above"
            type="number" step="any"
            density="compact" hide-details
            style="max-width: 150px"
            data-testid="exceptional-sales-pct-above" />
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="exceptional-sales-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="exceptional-sales-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="exceptional-sales-export" @click="exportReport">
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
      :empty-text="'No exceptional sales records.'"
      data-testid="exceptional-sales-grid"
      @refresh="load()"
    >
      <template #cell-particulars="{ item, value }">
        <span v-if="item.sku">
          {{ particularBefore(value, item.sku) }}<v-btn
            variant="text" color="primary" density="compact"
            class="px-0 text-none text-decoration-underline"
            :data-testid="`exceptional-sales-sku-${item.sku}`"
            @click.stop="openSku(item.sku)">{{ item.sku }}</v-btn>{{ particularAfter(value, item.sku) }}
        </span>
        <span v-else>{{ value }}</span>
      </template>
      <template #cell-units="{ value }">{{ quantity(value) }}</template>
      <template #cell-salesAmount="{ value }">{{ money(value) }}</template>
      <template #cell-costAmounts="{ value }">{{ money(value) }}</template>
      <template #cell-margin="{ value }">{{ money(value) }}</template>
      <template #cell-marginPct="{ value }">{{ percent(value) }}</template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
