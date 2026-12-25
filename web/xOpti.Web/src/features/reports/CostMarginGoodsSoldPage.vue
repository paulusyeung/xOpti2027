<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import {
  COST_MARGIN_GOODS_SOLD_REPORT,
  costMarginGoodsSoldReportById,
} from './salesReports'
import type { InventoryReportDefinition } from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface CostMarginRow {
  sku: string
  departmentName: string | null
  className: string | null
  categoryName: string | null
  brandCode: string | null
  model: string | null
  supplierName: string | null
  color: string | null
  size: string | null
  materialDescription: string | null
  diameter: number | null
  sphere: number | null
  cylinder: number | null
  baseCurve: number | null
  quantity: number
  salesAmount: number
  totalCost: number
  grossMargin: number
  percentInTotalSales: number
}

interface CostMarginResponse { items: CostMarginRow[]; totalCount: number }
interface ReportOption { code: string; name: string; parent?: string | null }

interface CostMarginFilters {
  department: string | null
  class: string | null
  category: string | null
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  costMarginGoodsSoldReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? COST_MARGIN_GOODS_SOLD_REPORT)

const DEFAULT_DEPARTMENT = 'GL'
const DEFAULT_CLASS = 'FM'
const DEFAULT_CATEGORY = '12'

function filtersStorageKey(): string {
  return `xopti.report.sales.${report.value.id}.filters`
}

function readFilters(): CostMarginFilters {
  const defaults: CostMarginFilters = {
    department: DEFAULT_DEPARTMENT,
    class: DEFAULT_CLASS,
    category: DEFAULT_CATEGORY,
  }
  try {
    const raw = localStorage.getItem(filtersStorageKey())
    if (!raw) return defaults
    const stored = JSON.parse(raw) as Record<string, unknown>
    const code = (value: unknown) =>
      typeof value === 'string' && value.length > 0 ? value : null
    return {
      department: code(stored.department),
      class: code(stored.class),
      category: code(stored.category),
    }
  } catch {
    return defaults
  }
}

const filters = reactive(readFilters())
const options = ref({ departments: [] as ReportOption[], classes: [] as ReportOption[], categories: [] as ReportOption[] })
const search = ref('')
const items = ref<CostMarginRow[]>([])
const total = ref(0)
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const skuDialogOpen = ref(false)
const selectedSku = ref<string | null>(null)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: report.value.defaultSortKey as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const gridItems = computed(() =>
  items.value.map((row, index) => ({
    ...row,
    rowId: `${row.sku}-${pagination.value.page}-${index}`,
  })))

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

async function handleResponseError(response: Response, fallback: string): Promise<void> {
  if (response.status === 403) {
    errorMessage.value = 'You do not have permission to run cost and margin reports.'
    return
  }
  const problem = await appErrorFromResponse(response, null)
  errorMessage.value = problem.fieldErrors.Selection?.[0]
    ?? (problem.kind === 'validation' || problem.kind === 'domain-rule'
      ? problem.userMessage
      : fallback)
}

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const response = await api.request(
      `/api/v1/admin/inventory-reports/cost-margin?${queryParameters(true).toString()}`)
    if (!response.ok) {
      await handleResponseError(response, 'The cost and margin report could not be loaded.')
      return
    }

    const body = await response.json() as CostMarginResponse
    items.value = body.items
    total.value = body.totalCount
  } catch {
    errorMessage.value = 'The cost and margin report could not be loaded.'
  } finally {
    loading.value = false
  }
}

async function loadOptions(): Promise<void> {
  try {
    const response = await api.request(
      '/api/v1/admin/inventory-reports/cost-margin/options')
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
  filters.department = DEFAULT_DEPARTMENT
  filters.class = DEFAULT_CLASS
  filters.category = DEFAULT_CATEGORY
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
    const response = await api.request(
      `/api/v1/admin/inventory-reports/cost-margin/export?${queryParameters(false).toString()}`)
    if (!response.ok) {
      await handleResponseError(response, 'The cost and margin report could not be loaded.')
      return
    }

    const blob = await response.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Cost and Margin of Goods Sold.xlsx'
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
  return !Number.isFinite(amount) || amount === 0 ? '' : amount.toFixed(2)
}

function measure(value: unknown, decimals = 2): string {
  const amount = Number(value ?? 0)
  return !Number.isFinite(amount) || amount === 0 ? '' : amount.toFixed(decimals)
}

function percent(value: unknown): string {
  const amount = Number(value ?? 0)
  return !Number.isFinite(amount) || amount === 0 ? '' : amount.toFixed(2)
}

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

watch(() => filters.department, pruneFilters)
watch(() => filters.class, pruneFilters)

onMounted(() => {
  void loadOptions()
})
</script>

<template>
  <div data-testid="cost-margin-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="cost-margin-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="cost-margin-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="cost-margin-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-autocomplete v-model="filters.department" :items="options.departments"
            item-title="name" item-value="code" label="Department" clearable
            density="compact" hide-details style="min-width: 200px"
            data-testid="cost-margin-department" />
          <v-autocomplete v-model="filters.class" :items="classOptions"
            item-title="name" item-value="code" label="Class" clearable
            density="compact" hide-details style="min-width: 200px"
            data-testid="cost-margin-class" />
          <v-autocomplete v-model="filters.category" :items="categoryOptions"
            item-title="name" item-value="code" label="Category" clearable
            density="compact" hide-details style="min-width: 200px"
            data-testid="cost-margin-category" />
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="cost-margin-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="cost-margin-reset"
            @click="resetFilters">Reset</v-btn>
        </div>
      </v-card-text>
    </v-card>

    <DataGridPanel
      :key="`${report.id}-${gridKey}`"
      :view-id="`sales-report-${report.id}`"
      :columns="report.columns"
      :items="gridItems"
      :total="total"
      :loading="loading"
      v-model:search="search"
      hide-search
      item-key="rowId"
      link-key="sku"
      :default-sort-key="report.defaultSortKey"
      empty-text="No cost and margin records."
      data-testid="cost-margin-grid"
      @refresh="load()"
      @fetch="onGridFetch"
      @open="openSku($event)"
    >
      <template #toolbar-actions>
        <v-btn variant="outlined" size="small" prepend-icon="mdi-file-excel-outline"
          :loading="exporting" data-testid="cost-margin-export" @click="exportReport">
          Export
        </v-btn>
      </template>
      <template #cell-salesAmount="{ value }">{{ money(value) }}</template>
      <template #cell-totalCost="{ value }">{{ money(value) }}</template>
      <template #cell-grossMargin="{ value }">{{ money(value) }}</template>
      <template #cell-percentInTotalSales="{ value }">{{ percent(value) }}</template>
      <template #cell-diameter="{ value }">{{ measure(value) }}</template>
      <template #cell-sphere="{ value }">{{ measure(value) }}</template>
      <template #cell-cylinder="{ value }">{{ measure(value) }}</template>
      <template #cell-baseCurve="{ value }">{{ measure(value, 1) }}</template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
