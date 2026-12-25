<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import {
  WHOLESALES_SUMMARY_BY_NO_REPORT,
  wholesalesSummaryByNoReportById,
} from './wholesaleReports'
import type { InventoryReportDefinition } from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface InvoiceRow {
  rowKind: string
  sortOrder: string
  date: string
  wholesalesNumber: string
  staffCode: string
  referenceNumber: string
  particulars: string
  skus: string[]
  salesAmount: number
  totalTax: number
  freight: number
  totalAmount: number
}

interface InvoiceResponse {
  txNumberFrom: string
  txNumberTo: string
  rows: InvoiceRow[]
  totalSalesAmount: number
  totalTax: number
  totalFreight: number
  totalAmount: number
  invoiceCount: number
  refundCount: number
  averageGrossSalesPerInvoice: number
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  wholesalesSummaryByNoReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? WHOLESALES_SUMMARY_BY_NO_REPORT)

const FILTERS_KEY = 'xopti.report.wholesale.wholesales-summary-by-no.filters'
// Numeric parts with a separately selectable prefix, like the legacy
// form's prefix boxes — except the legacy form fixed WC for From and
// WR for To. Here either bound may pick WC or WR, so the range can be
// narrowed to invoices only or credit returns only.
const DEFAULT_FROM = '00000790'
const DEFAULT_TO = '00000791'
const PREFIXES = ['WC', 'WR']

interface InvoiceFilters {
  txPrefixFrom: string
  txNumberFrom: string
  txPrefixTo: string
  txNumberTo: string
}

function storedPrefix(value: unknown, fallback: string): string {
  return typeof value === 'string' && PREFIXES.includes(value.trim().toUpperCase())
    ? value.trim().toUpperCase()
    : fallback
}

/** Extracts the digit part of a stored value (old values may carry "RC"). */
function storedDigits(value: unknown, fallback: string): string {
  if (typeof value !== 'string') return fallback
  let digits = value.trim().toUpperCase()
  if (digits.startsWith('WC') || digits.startsWith('WR')) digits = digits.slice(2)
  digits = digits.replace(/\D/g, '')
  // Legacy numbers are 1-8 digits; anything longer is a garbled value
  // (digits typed into a prefilled number) — fall back to the default.
  return digits.length >= 1 && digits.length <= 8 ? digits : fallback
}

function readFilters(): InvoiceFilters {
  try {
    const raw = localStorage.getItem(FILTERS_KEY)
    if (!raw) return { txPrefixFrom: 'WC', txNumberFrom: DEFAULT_FROM, txPrefixTo: 'WR', txNumberTo: DEFAULT_TO }
    const stored = JSON.parse(raw) as Record<string, unknown>
    return {
      txPrefixFrom: storedPrefix(stored.txPrefixFrom, 'WC'),
      txNumberFrom: storedDigits(stored.txNumberFrom, DEFAULT_FROM),
      txPrefixTo: storedPrefix(stored.txPrefixTo, 'WR'),
      txNumberTo: storedDigits(stored.txNumberTo, DEFAULT_TO),
    }
  } catch {
    return { txPrefixFrom: 'WC', txNumberFrom: DEFAULT_FROM, txPrefixTo: 'WR', txNumberTo: DEFAULT_TO }
  }
}

const filters = reactive<InvoiceFilters>(readFilters())
const rows = ref<InvoiceRow[]>([])
const search = ref('')
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const skuDialogOpen = ref(false)
const selectedSku = ref<string | null>(null)

const detailColumns = computed<GridColumn[]>(() => [...report.value.columns])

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
  filters.txPrefixFrom = storedPrefix(filters.txPrefixFrom, 'WC')
  filters.txPrefixTo = storedPrefix(filters.txPrefixTo, 'WR')
  filters.txNumberFrom = normalizeTxNumber(filters.txNumberFrom) || DEFAULT_FROM
  filters.txNumberTo = normalizeTxNumber(filters.txNumberTo) || DEFAULT_TO
  const from = `${filters.txPrefixFrom}${filters.txNumberFrom}`
  const to = `${filters.txPrefixTo}${filters.txNumberTo}`
  if (from > to) {
    const prefix = filters.txPrefixFrom
    filters.txPrefixFrom = filters.txPrefixTo
    filters.txPrefixTo = prefix
    const number = filters.txNumberFrom
    filters.txNumberFrom = filters.txNumberTo
    filters.txNumberTo = number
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
    txNumberFrom: `${filters.txPrefixFrom}${from}`,
    txNumberTo: `${filters.txPrefixTo}${to}`,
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
      `/api/v1/admin/inventory-reports/wholesales-summary-by-no?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The wholesales summary report could not be loaded.')
      return
    }
    const body = await result.json() as InvoiceResponse
    rows.value = body.rows
  } catch {
    errorMessage.value = 'The wholesales summary report could not be loaded.'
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
  filters.txPrefixFrom = 'WC'
  filters.txNumberFrom = DEFAULT_FROM
  filters.txPrefixTo = 'WR'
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
      `/api/v1/admin/inventory-reports/wholesales-summary-by-no/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The wholesales summary report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Wholesales Summary (By No.).xlsx'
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
      txPrefixFrom: filters.txPrefixFrom,
      txNumberFrom: filters.txNumberFrom,
      txPrefixTo: filters.txPrefixTo,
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
  <div data-testid="wholesales-summary-by-no-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="wholesales-summary-by-no-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="wholesales-summary-by-no-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="wholesales-summary-by-no-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <div class="d-flex align-center ga-2">
            <v-select v-model="filters.txPrefixFrom"
              :items="PREFIXES"
              aria-label="From prefix"
              density="compact" hide-details
              style="flex: 0 0 96px"
              data-testid="wholesales-summary-by-no-prefix-from" />
            <v-text-field v-model="filters.txNumberFrom"
              label="From Wholesales Number"
              inputmode="numeric"
              density="compact" hide-details
              style="flex: 0 0 210px"
              data-testid="wholesales-summary-by-no-from"
              @focus="selectInput"
              @click="selectInput"
              @keydown="allowDigits"
              @blur="normalizeFilters"
              @keyup.enter="applyFilters" />
          </div>
          <div class="d-flex align-center ga-2">
            <v-select v-model="filters.txPrefixTo"
              :items="PREFIXES"
              aria-label="To prefix"
              density="compact" hide-details
              style="flex: 0 0 96px"
              data-testid="wholesales-summary-by-no-prefix-to" />
            <v-text-field v-model="filters.txNumberTo"
              label="To Wholesales Number"
              inputmode="numeric"
              density="compact" hide-details
              style="flex: 0 0 210px"
              data-testid="wholesales-summary-by-no-to"
              @focus="selectInput"
              @click="selectInput"
              @keydown="allowDigits"
              @blur="normalizeFilters"
              @keyup.enter="applyFilters" />
          </div>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="wholesales-summary-by-no-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="wholesales-summary-by-no-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="wholesales-summary-by-no-export" @click="exportReport">
            Export
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <DataGridPanel
      :key="gridKey"
      :view-id="`wholesales-summary-by-no-${report.id}`"
      :columns="detailColumns"
      :items="rows"
      :loading="loading"
      v-model:search="search"
      hide-search
      item-key="sortOrder"
      :default-sort-key="'sortOrder'"
      exclude-total-rows-from-count
      :empty-text="'No wholesale records.'"
      data-testid="wholesales-summary-by-no-grid"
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
              :data-testid="`wholesales-summary-by-no-sku-${segment.sku}-${item.sortOrder}`"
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
      <template #cell-totalTax="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-freight="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-totalAmount="{ item, value }">
        <strong v-if="item.rowKind !== 'detail'">{{ money(value) }}</strong>
        <span v-else>{{ money(value) }}</span>
      </template>
      <template #cell-wholesalesNumber="{ value }">
        <span style="white-space: pre-line">{{ value }}</span>
      </template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
