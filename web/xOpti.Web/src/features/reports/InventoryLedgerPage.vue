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

interface LedgerRow {
  sku: string
  departmentName: string | null
  className: string | null
  categoryName: string | null
  supplierName: string | null
  brandDescription: string | null
  model: string | null
  color: string | null
  size: string | null
  materialDescription: string | null
  description: string | null
  qtyOnHand: number
  averageCost: number
  currentValue: number
  reorderLevel: number
  reorderQty: number
  saleOrderQty: number
  holdQty: number
  lastIssued: string | null
  lastReceived: string | null
}

interface LedgerLine {
  date: string
  type: string
  txNumber: string
  reference: string | null
  quantity: number
  netCost: number
  amount: number
  onHandQuantity: number
  onHandAverageCost: number
  onHandAmount: number
}

interface LedgerLinesResponse { sku: string; lines: LedgerLine[] }

interface LedgerResponse { items: LedgerRow[]; totalCount: number }

interface ReportOption { code: string; name: string; parent?: string | null }

interface LedgerFilters {
  department: string | null
  class: string | null
  category: string | null
  excludeZero: boolean
  useReceivedDate: boolean
  lastReceivedBefore: string | null
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  inventoryReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_INVENTORY_REPORT)

function filtersStorageKey(): string {
  return `xopti.report.inventory.${report.value.id}.filters`
}

function todayIso(date = new Date()): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

function readFilters(): LedgerFilters {
  const empty: LedgerFilters = {
    department: null,
    class: null,
    category: null,
    excludeZero: false,
    useReceivedDate: false,
    lastReceivedBefore: null,
  }
  try {
    const raw = localStorage.getItem(filtersStorageKey())
    if (!raw) return empty
    const stored = JSON.parse(raw) as Record<string, unknown>
    const code = (value: unknown) =>
      typeof value === 'string' && value.length > 0 ? value : null
    const date = code(stored.lastReceivedBefore)
    return {
      department: code(stored.department),
      class: code(stored.class),
      category: code(stored.category),
      excludeZero: stored.excludeZero === true,
      useReceivedDate: stored.useReceivedDate === true && date !== null,
      lastReceivedBefore: date,
    }
  } catch {
    return empty
  }
}

const filters = reactive(readFilters())
const search = ref('')
const options = ref({ departments: [] as ReportOption[], classes: [] as ReportOption[], categories: [] as ReportOption[] })
const items = ref<LedgerRow[]>([])
const total = ref(0)
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const expanded = ref<string[]>([])
const childLines = reactive<Record<string, LedgerLine[]>>({})
const loadingChildren = reactive<Record<string, boolean>>({})
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: report.value.defaultSortKey as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})
const skuDialogOpen = ref(false)
const selectedSku = ref<string | null>(null)
const receivedDateMenu = ref(false)

function toIsoDate(value: unknown): string | null {
  if (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value)) return value
  if (value instanceof Date && !Number.isNaN(value.getTime())) return todayIso(value)
  return null
}

function selectReceivedDate(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) filters.lastReceivedBefore = iso
  receivedDateMenu.value = false
}

const classOptions = computed(() =>
  options.value.classes.filter((item) =>
    !filters.department || item.parent === filters.department))

const categoryOptions = computed(() =>
  options.value.categories.filter((item) => {
    const [department, className] = (item.parent ?? '').split('/')
    return (!filters.department || department === filters.department)
      && (!filters.class || className === filters.class)
  }))

function pruneFilters(): void {
  const classCodes = new Set(classOptions.value.map((item) => item.code))
  if (filters.class && !classCodes.has(filters.class)) filters.class = null
  const categoryCodes = new Set(categoryOptions.value.map((item) => item.code))
  if (filters.category && !categoryCodes.has(filters.category)) filters.category = null
  if (filters.useReceivedDate && !filters.lastReceivedBefore) {
    filters.lastReceivedBefore = todayIso()
  }
}

function queryParameters(includePaging: boolean): URLSearchParams {
  const query = new URLSearchParams()
  if (filters.department) query.set('department', filters.department)
  if (filters.class) query.set('class', filters.class)
  if (filters.category) query.set('category', filters.category)
  if (filters.excludeZero) query.set('excludeZero', 'true')
  if (filters.useReceivedDate && filters.lastReceivedBefore) {
    query.set('lastReceivedBefore', filters.lastReceivedBefore)
  }
  if (includePaging) {
    query.set('page', String(pagination.value.page))
    query.set('pageSize', String(pagination.value.pageSize))
  }
  if (pagination.value.sortKey) {
    query.set('sortBy', pagination.value.sortKey)
    query.set('sortDirection', pagination.value.sortDirection)
  }
  return query
}

async function handleResponseError(response: Response, fallback: string): Promise<void> {
  if (response.status === 403) {
    errorMessage.value = 'You do not have permission to run inventory reports.'
    return
  }
  const problem = await appErrorFromResponse(response, null)
  const fieldMessage = problem.fieldErrors.Selection?.[0]
  errorMessage.value = fieldMessage
    ?? (problem.kind === 'validation' || problem.kind === 'domain-rule'
      ? problem.userMessage
      : fallback)
}

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const response = await api.request(
      `/api/v1/admin/inventory-reports/ledger?${queryParameters(true).toString()}`)
    if (!response.ok) {
      await handleResponseError(response, 'The inventory ledger could not be loaded.')
      return
    }

    const body = await response.json() as LedgerResponse
    items.value = body.items
    total.value = body.totalCount
  } catch {
    errorMessage.value = 'The inventory ledger could not be loaded.'
  } finally {
    loading.value = false
  }
}

async function loadOptions(): Promise<void> {
  try {
    const response = await api.request(
      '/api/v1/admin/inventory-reports/insufficient-stock/options')
    if (!response.ok) {
      await handleResponseError(response, 'The report selection lists could not be loaded.')
      return
    }

    options.value = await response.json() as typeof options.value
    pruneFilters()
  } catch {
    errorMessage.value = 'The report selection lists could not be loaded.'
  }
}

async function loadLines(sku: string): Promise<void> {
  if (childLines[sku] || loadingChildren[sku]) return
  loadingChildren[sku] = true
  try {
    const response = await api.request(
      `/api/v1/admin/inventory-reports/ledger/${encodeURIComponent(sku)}/lines`)
    if (!response.ok) return
    const body = await response.json() as LedgerLinesResponse
    childLines[sku] = body.lines
  } catch {
    childLines[sku] = []
  } finally {
    loadingChildren[sku] = false
  }
}

watch(expanded, (keys) => {
  for (const key of keys) void loadLines(key)
})

function onGridFetch(params: {
  page: number
  pageSize: number
  sortKey: string | null
  sortDirection: 'asc' | 'desc'
}): void {
  pagination.value = { ...params }
  void load()
}

function applyFilters(): void {
  pagination.value = {
    page: 1,
    pageSize: pagination.value.pageSize,
    sortKey: report.value.defaultSortKey,
    sortDirection: 'asc',
  }
  notice.value = null
  expanded.value = []
  gridKey.value += 1
}

function resetFilters(): void {
  filters.department = null
  filters.class = null
  filters.category = null
  filters.excludeZero = false
  filters.useReceivedDate = false
  filters.lastReceivedBefore = null
  applyFilters()
}

function openSku(item: Record<string, unknown>): void {
  const sku = String(item.sku ?? '')
  if (!sku) return
  selectedSku.value = sku
  skuDialogOpen.value = true
}

/** Mirror the Order/Invoice PDF experience: preview inline in a new tab. */
function openPdfPreview(url: string): void {
  const preview = window.open(url, '_blank')
  if (preview) {
    preview.opener = null
    preview.focus()
    return
  }
  // A pop-up blocker can reject a window opened after the await.
  const link = document.createElement('a')
  link.href = url
  link.target = '_blank'
  link.rel = 'noopener'
  link.click()
}

async function exportReport(): Promise<void> {
  exporting.value = true
  errorMessage.value = null
  try {
    const url = `/api/v1/admin/inventory-reports/ledger/preview?${queryParameters(false).toString()}`
    // Fetch once so validation errors are shown on this page, then hand the
    // same URL to the browser so the PDF viewer's Save uses the report name.
    const response = await api.request(url)
    if (!response.ok) {
      await handleResponseError(response, 'The inventory ledger could not be loaded.')
      return
    }

    await response.blob()
    openPdfPreview(url)
    notice.value = `Opened ${report.value.title} in a new tab.`
  } catch {
    errorMessage.value = 'The export failed. Please try again.'
  } finally {
    exporting.value = false
  }
}

function money(value: unknown): string {
  const amount = Number(value ?? 0)
  return !Number.isFinite(amount) || amount === 0 ? '' : amount.toFixed(2)
}

watch(filters, () => {
  try {
    localStorage.setItem(filtersStorageKey(), JSON.stringify({
      department: filters.department,
      class: filters.class,
      category: filters.category,
      excludeZero: filters.excludeZero,
      useReceivedDate: filters.useReceivedDate,
      lastReceivedBefore: filters.lastReceivedBefore,
    }))
  } catch {
    // A blocked or full localStorage must not break the report.
  }
}, { deep: true })

watch(() => filters.useReceivedDate, (enabled) => {
  if (enabled && !filters.lastReceivedBefore) filters.lastReceivedBefore = todayIso()
})

watch(() => filters.department, pruneFilters)
watch(() => filters.class, pruneFilters)

onMounted(() => {
  void loadOptions()
})
async function exportExcelReport(): Promise<void> {
  exporting.value = true
  errorMessage.value = null
  try {
    const response = await api.request(
      `/api/v1/admin/inventory-reports/ledger/export-excel?${queryParameters(false).toString()}`)
    if (!response.ok) {
      await handleResponseError(response, 'The inventory ledger could not be loaded.')
      return
    }

    const blob = await response.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Inventory Ledger.xlsx'
    link.click()
    URL.revokeObjectURL(url)
    notice.value = `Excel export generated for ${report.value.title}.`
  } catch {
    errorMessage.value = 'The export failed. Please try again.'
  } finally {
    exporting.value = false
  }
}
</script>

<template>
  <div data-testid="inventory-ledger-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="inventory-ledger-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="inventory-ledger-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="inventory-ledger-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-autocomplete
            v-model="filters.department"
            :items="options.departments"
            item-title="name"
            item-value="code"
            label="Department"
            clearable
            density="compact"
            hide-details
            style="min-width: 200px"
            data-testid="inventory-ledger-department"
          />
          <v-autocomplete
            v-model="filters.class"
            :items="classOptions"
            item-title="name"
            item-value="code"
            label="Class"
            clearable
            density="compact"
            hide-details
            style="min-width: 200px"
            data-testid="inventory-ledger-class"
          />
          <v-autocomplete
            v-model="filters.category"
            :items="categoryOptions"
            item-title="name"
            item-value="code"
            label="Category"
            clearable
            density="compact"
            hide-details
            style="min-width: 200px"
            data-testid="inventory-ledger-category"
          />
          <v-checkbox
            v-model="filters.excludeZero"
            label="Excluding items with zero balance"
            density="compact"
            hide-details
            data-testid="inventory-ledger-exclude-zero"
          />
        </div>
        <div class="d-flex align-center flex-wrap ga-4 mt-3">
          <v-checkbox
            v-model="filters.useReceivedDate"
            label="Select Last Received Date <="
            density="compact"
            hide-details
            data-testid="inventory-ledger-use-received-date"
          />
          <v-menu v-model="receivedDateMenu" :close-on-content-click="false">
            <template #activator="{ props: activatorProps }">
              <v-text-field v-bind="activatorProps"
                v-model="filters.lastReceivedBefore"
                label="Last Received Date (yyyy-MM-dd)"
                density="compact"
                hide-details
                :disabled="!filters.useReceivedDate"
                style="max-width: 220px"
                data-testid="inventory-ledger-received-date"
              />
            </template>
            <v-date-picker data-testid="inventory-ledger-received-date-picker"
              :model-value="filters.lastReceivedBefore"
              @update:model-value="selectReceivedDate" />
          </v-menu>
          <v-spacer />
          <v-btn
            color="primary"
            prepend-icon="mdi-play"
            data-testid="inventory-ledger-run"
            @click="applyFilters"
          >
            Run report
          </v-btn>
          <v-btn
            variant="text"
            prepend-icon="mdi-restore"
            data-testid="inventory-ledger-reset"
            @click="resetFilters"
          >
            Reset
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <DataGridPanel
      :key="`${report.id}-${gridKey}`"
      :view-id="`inventory-report-${report.id}`"
      :columns="report.columns"
      :items="items"
      :total="total"
      :loading="loading"
      v-model:search="search"
      v-model:expanded="expanded"
      expandable
      hide-search
      item-key="sku"
      link-key="sku"
      :default-sort-key="report.defaultSortKey"
      empty-text="No inventory ledger records."
      data-testid="inventory-ledger-grid"
      @refresh="load()"
      @fetch="onGridFetch"
      @open="openSku($event)"
    >
      <template #toolbar-actions>
        <v-btn
          variant="outlined"
          size="small"
          prepend-icon="mdi-file-pdf-box"
          :loading="exporting"
          data-testid="inventory-ledger-export"
          @click="exportReport"
        >
          Export PDF
        </v-btn>
        <v-btn
          variant="outlined"
          size="small"
          prepend-icon="mdi-file-excel-outline"
          :loading="exporting"
          data-testid="inventory-ledger-export-excel"
          @click="exportExcelReport"
        >
          Export to Excel
        </v-btn>
      </template>
      <template #cell-averageCost="{ value }">{{ money(value) }}</template>
      <template #cell-currentValue="{ value }">{{ money(value) }}</template>
      <template #expanded-row="{ item }">
        <tr>
          <td :colspan="report.columns.length + 3" class="pa-4">
            <div class="text-subtitle-2 mb-2">
              Transaction Details / On Hand Details — {{ String(item.sku) }}
            </div>
            <v-progress-linear v-if="loadingChildren[String(item.sku)]" indeterminate />
            <v-table v-else density="compact" data-testid="inventory-ledger-lines">
              <thead>
                <tr>
                  <th>Date</th><th>Type</th><th>TransNumber</th><th>Reference</th>
                  <th class="text-right">Qty</th><th class="text-right">Net Cost</th>
                  <th class="text-right">Amount</th><th class="text-right">On Hand</th>
                  <th class="text-right">Avg Cost</th><th class="text-right">On Hand Amount</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="(line, index) in childLines[String(item.sku)] ?? []" :key="index">
                  <td>{{ line.date || '—' }}</td>
                  <td>{{ line.type }}</td>
                  <td>{{ line.txNumber || '—' }}</td>
                  <td>{{ line.reference || '—' }}</td>
                  <td class="text-right">{{ line.quantity }}</td>
                  <td class="text-right">{{ money(line.netCost) }}</td>
                  <td class="text-right">{{ money(line.amount) }}</td>
                  <td class="text-right">{{ line.onHandQuantity }}</td>
                  <td class="text-right">{{ money(line.onHandAverageCost) }}</td>
                  <td class="text-right">{{ money(line.onHandAmount) }}</td>
                </tr>
                <tr v-if="(childLines[String(item.sku)] ?? []).length === 0">
                  <td colspan="10" class="text-medium-emphasis">No movements.</td>
                </tr>
              </tbody>
            </v-table>
          </td>
        </tr>
      </template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
