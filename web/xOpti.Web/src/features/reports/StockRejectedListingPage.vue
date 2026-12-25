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
import AppChatBubble from '@/components/AppChatBubble.vue'

interface RejectedRow {
  rowKind: string
  sortOrder: string
  date: string
  rejectNumber: string
  staffCode: string
  purchaseNumber: string
  supplierName: string
  particular: string
  sku: string
  quantity: number
  unitCost: number
  netAmount: number
  gst: number
  pst: number
  grossAmount: number
}

interface RejectedResponse {
  dateFrom: string
  dateTo: string
  rows: RejectedRow[]
  totalQuantity: number
  totalNetAmount: number
  totalGst: number
  totalPst: number
  totalGrossAmount: number
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  inventoryReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_INVENTORY_REPORT)

const FILTERS_KEY = 'xopti.report.inventory.stock-rejected.filters'
const DEFAULT_FROM = '2019-12-01'
const DEFAULT_TO = '2019-12-31'
const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/

interface RejectedFilters {
  dateFrom: string
  dateTo: string
}

function readFilters(): RejectedFilters {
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

const filters = reactive<RejectedFilters>(readFilters())
const rows = ref<RejectedRow[]>([])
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
      `/api/v1/admin/inventory-reports/stock-rejected?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The stock rejected report could not be loaded.')
      return
    }
    rows.value = (await result.json() as RejectedResponse).rows
  } catch {
    errorMessage.value = 'The stock rejected report could not be loaded.'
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
      `/api/v1/admin/inventory-reports/stock-rejected/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The stock rejected report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Stock Rejected.xlsx'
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
  <div data-testid="stock-rejected-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="stock-rejected-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="stock-rejected-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="stock-rejected-filters">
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
                data-testid="stock-rejected-date-from" />
            </template>
            <v-date-picker data-testid="stock-rejected-date-from-picker"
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
                data-testid="stock-rejected-date-to" />
            </template>
            <v-date-picker data-testid="stock-rejected-date-to-picker"
              :model-value="filters.dateTo"
              @update:model-value="selectDate('to', $event)" />
          </v-menu>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="stock-rejected-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="stock-rejected-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="stock-rejected-export" @click="exportReport">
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
      :empty-text="'No stock rejected records.'"
      data-testid="stock-rejected-grid"
      @refresh="load()"
    >
      <template #cell-date="{ item, value }">
        <strong v-if="item.rowKind === 'daily'">{{ value }}</strong>
        <span v-else>{{ value }}</span>
      </template>
      <template #cell-rejectNumber="{ item, value }">
        <strong v-if="item.rowKind === 'total'">{{ value }}</strong>
        <span v-else>{{ value }}</span>
      </template>
      <template #cell-particular="{ item, value }">
        <span v-if="item.sku">
          {{ particularBefore(value, item.sku) }}<v-btn
            variant="text" color="primary" density="compact"
            class="px-0 text-none text-decoration-underline"
            :data-testid="`stock-rejected-sku-${item.sku}`"
            @click.stop="openSku(item.sku)">{{ item.sku }}</v-btn>{{ particularAfter(value, item.sku) }}
        </span>
        <span v-else>{{ value }}</span>
      </template>
      <template #cell-quantity="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ quantity(value) }}</strong>
        <span v-else>{{ quantity(value) }}</span>
      </template>
      <template #cell-unitCost="{ value }">{{ money(value) }}</template>
      <template #cell-netAmount="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-gst="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-pst="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-grossAmount="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
