<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import {
  INVOICE_LIST_BY_INVOICE_NO_REPORT,
  invoiceListByInvoiceNoReportById,
} from './salesReports'
import type { InventoryReportDefinition } from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface InvoiceRow {
  rowKind: string
  sortOrder: string
  invoiceNumber: string
  date: string
  staffCode: string
  orderNumber: string
  particulars: string
  skus: string[]
  salesAmount: number
  gst: number
  pst: number
  grossSales: number
  depositToSales: number
  paymentReceived: number
}

interface InvoiceResponse {
  txNumberFrom: string
  txNumberTo: string
  includePst: boolean
  rows: InvoiceRow[]
  totalSalesAmount: number
  totalGst: number
  totalPst: number
  totalGrossSales: number
  totalDepositToSales: number
  totalPaymentReceived: number
  invoiceCount: number
  refundCount: number
  averageGrossSalesPerInvoice: number
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  invoiceListByInvoiceNoReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? INVOICE_LIST_BY_INVOICE_NO_REPORT)

const FILTERS_KEY = 'xopti.report.sales.invoice-list-by-invoice-no.filters'
// Numeric parts only, like the legacy form's separate "RC" prefix box:
// the fields hold digits, and "RC" is displayed as a prefix.
const DEFAULT_FROM = '00191305'
const DEFAULT_TO = '00191338'

interface InvoiceFilters {
  txNumberFrom: string
  txNumberTo: string
}

/** Extracts the digit part of a stored value (old values may carry "RC"). */
function storedDigits(value: unknown, fallback: string): string {
  if (typeof value !== 'string') return fallback
  let digits = value.trim().toUpperCase()
  if (digits.startsWith('RC')) digits = digits.slice(2)
  digits = digits.replace(/\D/g, '')
  // Legacy numbers are 1-8 digits; anything longer is a garbled value
  // (digits typed into a prefilled number) — fall back to the default.
  return digits.length >= 1 && digits.length <= 8 ? digits : fallback
}

function readFilters(): InvoiceFilters {
  try {
    const raw = localStorage.getItem(FILTERS_KEY)
    if (!raw) return { txNumberFrom: DEFAULT_FROM, txNumberTo: DEFAULT_TO }
    const stored = JSON.parse(raw) as Record<string, unknown>
    return {
      txNumberFrom: storedDigits(stored.txNumberFrom, DEFAULT_FROM),
      txNumberTo: storedDigits(stored.txNumberTo, DEFAULT_TO),
    }
  } catch {
    return { txNumberFrom: DEFAULT_FROM, txNumberTo: DEFAULT_TO }
  }
}

const filters = reactive<InvoiceFilters>(readFilters())
const rows = ref<InvoiceRow[]>([])
const includePst = ref(false)
const search = ref('')
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const skuDialogOpen = ref(false)
const selectedSku = ref<string | null>(null)

const detailColumns = computed<GridColumn[]>(() =>
  report.value.columns
    .map((column) => column.key === 'gst'
      ? { ...column, title: includePst.value ? 'GST' : 'HST' }
      : column)
    .filter((column) => column.key !== 'pst' || includePst.value))

// Mirrors frmAskTxNumber: the number is zero-padded to eight digits.
// Applied only when leaving a field or running/exporting — never while
// typing, so the text is not rewritten under the caret. The backend
// applies the same padding for queries.
function normalizeTxNumber(value: unknown): string {
  const digits = String(value ?? '').replace(/\D/g, '')
  if (!digits) return ''
  // Keep the most recent (rightmost) eight digits if a paste brought more.
  return digits.length > 8 ? digits.slice(-8) : digits.padStart(8, '0')
}

function normalizeFilters(): void {
  filters.txNumberFrom = normalizeTxNumber(filters.txNumberFrom) || DEFAULT_FROM
  filters.txNumberTo = normalizeTxNumber(filters.txNumberTo) || DEFAULT_TO
  if (filters.txNumberFrom > filters.txNumberTo) {
    const from = filters.txNumberFrom
    filters.txNumberFrom = filters.txNumberTo
    filters.txNumberTo = from
  }
}

/** Selects the field content on focus/click (like the legacy form), so typing replaces it. */
function selectInput(event: FocusEvent | MouseEvent): void {
  const input = event.target as HTMLInputElement
  // Deferred: Vuetify restores the caret after focus, which would undo an
  // immediate select() before the first keystroke.
  setTimeout(() => input.select(), 0)
}

/** Keeps the fields numeric-only (max eight digits) while typing. */
function allowDigits(event: KeyboardEvent): void {
  if (event.ctrlKey || event.metaKey || event.altKey) return
  if (event.key.length === 1 && !/\d/.test(event.key)) {
    event.preventDefault()
    return
  }
  if (event.key.length !== 1) return
  const input = event.target as HTMLInputElement
  const digitCount = input.value.replace(/\D/g, '').length
  const replacesSelection = input.selectionStart !== input.selectionEnd
  if (digitCount >= 8 && !replacesSelection) event.preventDefault()
}

function queryParameters(): URLSearchParams {
  const from = (filters.txNumberFrom.replace(/\D/g, '') || DEFAULT_FROM)
  const to = (filters.txNumberTo.replace(/\D/g, '') || DEFAULT_TO)
  return new URLSearchParams({
    txNumberFrom: `RC${from}`,
    txNumberTo: `RC${to}`,
  })
}

async function handleResponseError(error: Response, fallback: string): Promise<void> {
  const problem = await appErrorFromResponse(error, null)
  errorMessage.value = problem.fieldErrors.Selection?.[0]
    ?? (problem.kind === 'validation' || problem.kind === 'domain-rule'
      ? problem.userMessage : fallback)
}

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const result = await api.request(
      `/api/v1/admin/inventory-reports/invoice-list-by-invoice-no?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The invoice list report could not be loaded.')
      return
    }
    const body = await result.json() as InvoiceResponse
    rows.value = body.rows
    includePst.value = body.includePst ?? false
  } catch {
    errorMessage.value = 'The invoice list report could not be loaded.'
  } finally {
    loading.value = false
  }
}

let loadTimer: ReturnType<typeof setTimeout> | undefined

function cancelScheduledLoad(): void {
  if (loadTimer) {
    clearTimeout(loadTimer)
    loadTimer = undefined
  }
}

function scheduleLoad(): void {
  cancelScheduledLoad()
  loadTimer = setTimeout(() => {
    loadTimer = undefined
    void load()
  }, 500)
}

function applyFilters(): void {
  cancelScheduledLoad()
  normalizeFilters()
  notice.value = null
  gridKey.value += 1
  void load()
}

function resetFilters(): void {
  filters.txNumberFrom = DEFAULT_FROM
  filters.txNumberTo = DEFAULT_TO
  applyFilters()
}

async function exportReport(): Promise<void> {
  cancelScheduledLoad()
  normalizeFilters()
  exporting.value = true
  errorMessage.value = null
  try {
    const result = await api.request(
      `/api/v1/admin/inventory-reports/invoice-list-by-invoice-no/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The invoice list report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Invoice List (By Invoice No.).xlsx'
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
  const skus = (item as InvoiceRow).skus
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
      txNumberFrom: filters.txNumberFrom,
      txNumberTo: filters.txNumberTo,
    }))
  } catch {
    // A blocked or full localStorage must not break the report.
  }
  // Debounced so typing a number does not fire a query per keystroke;
  // the value itself is left untouched until blur/Run/Export.
  scheduleLoad()
}, { deep: true })

onMounted(() => {
  void load()
})

onBeforeUnmount(() => {
  cancelScheduledLoad()
})
</script>

<template>
  <div data-testid="invoice-list-by-invoice-no-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="invoice-list-by-invoice-no-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="invoice-list-by-invoice-no-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="invoice-list-by-invoice-no-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-text-field v-model="filters.txNumberFrom"
            label="From Invoice Number"
            prefix="RC"
            inputmode="numeric"
            density="compact" hide-details
            style="max-width: 220px"
            data-testid="invoice-list-by-invoice-no-from"
            @focus="selectInput"
            @click="selectInput"
            @keydown="allowDigits"
            @blur="normalizeFilters"
            @keyup.enter="applyFilters" />
          <v-text-field v-model="filters.txNumberTo"
            label="To Invoice Number"
            prefix="RC"
            inputmode="numeric"
            density="compact" hide-details
            style="max-width: 220px"
            data-testid="invoice-list-by-invoice-no-to"
            @focus="selectInput"
            @click="selectInput"
            @keydown="allowDigits"
            @blur="normalizeFilters"
            @keyup.enter="applyFilters" />
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="invoice-list-by-invoice-no-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="invoice-list-by-invoice-no-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="invoice-list-by-invoice-no-export" @click="exportReport">
            Export
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <DataGridPanel
      :key="gridKey"
      :view-id="`sales-report-${report.id}`"
      :columns="detailColumns"
      :items="rows"
      :loading="loading"
      v-model:search="search"
      hide-search
      item-key="sortOrder"
      :default-sort-key="'sortOrder'"
      exclude-total-rows-from-count
      :empty-text="'No invoice records.'"
      data-testid="invoice-list-by-invoice-no-grid"
      @refresh="load()"
    >
      <template #cell-date="{ value }">
        <span style="white-space: nowrap">{{ value }}</span>
      </template>
      <template #cell-particulars="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ value }}</strong>
        <span v-else-if="hasLinkableSkus(item)">
          <template v-for="(segment, index) in particularSegments(value, item.skus)" :key="index">
            <v-btn v-if="segment.sku"
              variant="text" color="primary" density="compact"
              class="px-0 text-none text-decoration-underline"
              :data-testid="`invoice-list-by-invoice-no-sku-${segment.sku}-${item.sortOrder}`"
              @click.stop="openSku(segment.sku)">{{ segment.sku }}</v-btn>
            <template v-else>{{ segment.text }}</template>
          </template>
        </span>
        <span v-else>{{ value }}</span>
      </template>
      <template #cell-salesAmount="{ item, value }">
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
      <template #cell-grossSales="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-depositToSales="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-paymentReceived="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
