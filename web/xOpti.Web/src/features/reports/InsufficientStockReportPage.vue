<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import {
  DEFAULT_INVENTORY_REPORT,
  inventoryReportById,
  type InventoryReportDefinition,
} from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface InsufficientStockRow {
  sku: string
  departmentCode: string | null
  departmentName: string | null
  classCode: string | null
  className: string | null
  categoryCode: string | null
  categoryName: string | null
  brandCode: string | null
  model: string | null
  supplierCode: string | null
  supplierName: string | null
  color: string | null
  size: string | null
  materialCode: string | null
  materialDescription: string | null
  diameter: number | null
  sphere: number | null
  cylinder: number | null
  baseCurve: number | null
  qtyOnHand: number
  qtySaleOrder: number
  insufficient: number
}

interface InsufficientStockResponse {
  items: InsufficientStockRow[]
  totalCount: number
}

interface ReportOption { code: string; name: string; parent?: string | null }

interface OptionsResponse {
  departments: ReportOption[]
  classes: ReportOption[]
  categories: ReportOption[]
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  inventoryReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_INVENTORY_REPORT)

interface InventoryReportFilters {
  department: string | null
  class: string | null
  category: string | null
}

function filtersStorageKey(): string {
  return `xopti.report.inventory.${report.value.id}.filters`
}

function readFilters(): InventoryReportFilters {
  try {
    const raw = localStorage.getItem(filtersStorageKey())
    if (raw) {
      const stored = JSON.parse(raw) as Record<string, unknown>
      const pick = (value: unknown) =>
        typeof value === 'string' && value.length > 0 ? value : null
      const filters = {
        department: pick(stored.department),
        class: pick(stored.class),
        category: pick(stored.category),
      }
      if (filters.department || filters.class || filters.category) return filters
    }
  } catch {
    // Fall back to unfiltered when the stored value is unusable.
  }
  return { department: null, class: null, category: null }
}

const filters = reactive(readFilters())
const options = ref<OptionsResponse>({ departments: [], classes: [], categories: [] })
const search = ref('')
const items = ref<InsufficientStockRow[]>([])
const total = ref(0)
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: report.value.defaultSortKey as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})
const skuDialogOpen = ref(false)
const selectedSku = ref<string | null>(null)

const classOptions = computed(() =>
  options.value.classes.filter((item) =>
    !filters.department || item.parent === filters.department))

const categoryOptions = computed(() =>
  options.value.categories.filter((item) => {
    const [department, className] = (item.parent ?? '').split('/')
    return (!filters.department || department === filters.department)
      && (!filters.class || className === filters.class)
  }))

function resetFilterState(): void {
  filters.department = null
  filters.class = null
  filters.category = null
}

function queryParameters(includePaging: boolean): URLSearchParams {
  const query = new URLSearchParams()
  if (filters.department) query.set('department', filters.department)
  if (filters.class) query.set('class', filters.class)
  if (filters.category) query.set('category', filters.category)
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

function handleResponseError(response: Response): void {
  errorMessage.value = response.status === 403
    ? 'You do not have permission to run inventory reports.'
    : 'The insufficient stock listing could not be loaded.'
}

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const query = queryParameters(true)
    const response = await api.request(
      `/api/v1/admin/inventory-reports/insufficient-stock?${query.toString()}`)
    if (!response.ok) {
      handleResponseError(response)
      return
    }

    const body = await response.json() as InsufficientStockResponse
    items.value = body.items
    total.value = body.totalCount
  } catch {
    errorMessage.value = 'The insufficient stock listing could not be loaded.'
  } finally {
    loading.value = false
  }
}

async function loadOptions(): Promise<void> {
  try {
    const response = await api.request(
      '/api/v1/admin/inventory-reports/insufficient-stock/options')
    if (!response.ok) {
      handleResponseError(response)
      return
    }

    options.value = await response.json() as OptionsResponse
    pruneFilters()
  } catch {
    errorMessage.value = 'The report selection lists could not be loaded.'
  }
}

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
  gridKey.value += 1
}

function resetFilters(): void {
  resetFilterState()
  applyFilters()
}

function openSku(item: Record<string, unknown>): void {
  const sku = String(item.sku ?? '')
  if (!sku) return
  selectedSku.value = sku
  skuDialogOpen.value = true
}

async function exportReport(): Promise<void> {
  exporting.value = true
  errorMessage.value = null
  try {
    const query = queryParameters(false)
    const response = await api.request(
      `/api/v1/admin/inventory-reports/insufficient-stock/export?${query.toString()}`)
    if (!response.ok) {
      handleResponseError(response)
      return
    }

    const blob = await response.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = exportFileName(response) ?? `${report.value.title}.xlsx`
    link.click()
    URL.revokeObjectURL(url)
    notice.value = `Export generated for ${report.value.title}.`
  } catch {
    errorMessage.value = 'The export failed. Please try again.'
  } finally {
    exporting.value = false
  }
}

function exportFileName(response: Response): string | null {
  const disposition = response.headers.get('content-disposition')
  if (!disposition) return null
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
  if (encoded?.[1]) return decodeURIComponent(encoded[1])
  return /filename="?([^";]+)"?/i.exec(disposition)?.[1] ?? null
}

function numberOrBlank(value: unknown, decimals: number): string {
  const amount = Number(value ?? 0)
  return !Number.isFinite(amount) || amount === 0 ? '' : amount.toFixed(decimals)
}

function bracket(value: unknown): string {
  const amount = Number(value ?? 0)
  if (!Number.isFinite(amount) || amount === 0) return ''
  return amount < 0 ? `(${Math.abs(amount)})` : String(amount)
}

watch(() => report.value.id, () => {
  resetFilterState()
  items.value = []
  total.value = 0
  errorMessage.value = null
  notice.value = null
  pagination.value = {
    page: 1,
    pageSize: pagination.value.pageSize,
    sortKey: report.value.defaultSortKey,
    sortDirection: 'asc',
  }
  gridKey.value += 1
  void loadOptions()
})

function pruneFilters(): void {
  const classCodes = new Set(classOptions.value.map((item) => item.code))
  if (filters.class && !classCodes.has(filters.class)) filters.class = null
  const categoryCodes = new Set(categoryOptions.value.map((item) => item.code))
  if (filters.category && !categoryCodes.has(filters.category)) filters.category = null
}

watch(() => filters.department, pruneFilters)

watch(() => filters.class, pruneFilters)

// Remember the selection filters for the next visit to this report.
watch(filters, () => {
  try {
    localStorage.setItem(filtersStorageKey(), JSON.stringify({
      department: filters.department,
      class: filters.class,
      category: filters.category,
    }))
  } catch {
    // A blocked or full localStorage must not break the report.
  }
}, { deep: true })

onMounted(() => {
  void loadOptions()
})
</script>

<template>
  <div data-testid="inventory-report-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="inventory-report-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="inventory-report-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="inventory-report-filters">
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
            style="min-width: 220px"
            data-testid="inventory-report-department"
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
            style="min-width: 220px"
            data-testid="inventory-report-class"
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
            style="min-width: 220px"
            data-testid="inventory-report-category"
          />
          <v-spacer />
          <v-btn
            color="primary"
            prepend-icon="mdi-play"
            data-testid="inventory-report-run"
            @click="applyFilters"
          >
            Run report
          </v-btn>
          <v-btn
            variant="text"
            prepend-icon="mdi-restore"
            data-testid="inventory-report-reset"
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
      v-model:search="search"
      :total="total"
      :loading="loading"
      hide-search
      item-key="sku"
      link-key="sku"
      :default-sort-key="report.defaultSortKey"
      empty-text="No insufficient stock records."
      data-testid="inventory-report-grid"
      @refresh="load()"
      @fetch="onGridFetch"
      @open="openSku($event)"
    >
      <template #toolbar-actions>
        <v-btn
          variant="outlined"
          size="small"
          prepend-icon="mdi-file-excel-outline"
          :loading="exporting"
          data-testid="inventory-report-export"
          @click="exportReport"
        >
          Export
        </v-btn>
      </template>
      <template #cell-diameter="{ value }">{{ numberOrBlank(value, 2) }}</template>
      <template #cell-sphere="{ value }">{{ numberOrBlank(value, 2) }}</template>
      <template #cell-cylinder="{ value }">{{ numberOrBlank(value, 2) }}</template>
      <template #cell-baseCurve="{ value }">{{ numberOrBlank(value, 1) }}</template>
      <template #cell-insufficient="{ value }">{{ bracket(value) }}</template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
