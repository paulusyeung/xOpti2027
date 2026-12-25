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

interface ShortRow {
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
  lastReceived: string | null
  qtyOnHand: number
  unitCost: number
  totalCost: number
}

interface ShortResponse { items: ShortRow[]; totalCount: number }
interface ReportOption { code: string; name: string; parent?: string | null }

interface LspFilters {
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

function toIsoDate(value: unknown): string | null {
  if (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value)) return value
  if (value instanceof Date && !Number.isNaN(value.getTime())) return todayIso(value)
  return null
}

function readFilters(): LspFilters {
  const empty: LspFilters = {
    department: null, class: null, category: null,
    excludeZero: false, useReceivedDate: false, lastReceivedBefore: null,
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
const options = ref({ departments: [] as ReportOption[], classes: [] as ReportOption[], categories: [] as ReportOption[] })
const search = ref('')
const items = ref<ShortRow[]>([])
const total = ref(0)
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKey = ref(0)
const receivedDateMenu = ref(false)
const skuDialogOpen = ref(false)
const selectedSku = ref<string | null>(null)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: report.value.defaultSortKey as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const classOptions = computed(() =>
  options.value.classes.filter((item) =>
    !filters.department || item.parent === filters.department))

const categoryOptions = computed(() =>
  options.value.categories.filter((item) => {
    const [department, className] = (item.parent ?? '').split('/')
    return (!filters.department || department === filters.department)
      && (!filters.class || className === filters.class)
  }))

function selectReceivedDate(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) filters.lastReceivedBefore = iso
  receivedDateMenu.value = false
}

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
      `/api/v1/admin/inventory-reports/short?${queryParameters(true).toString()}`)
    if (!response.ok) {
      await handleResponseError(response, 'The inventory listing could not be loaded.')
      return
    }

    const body = await response.json() as ShortResponse
    items.value = body.items
    total.value = body.totalCount
  } catch {
    errorMessage.value = 'The inventory listing could not be loaded.'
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

async function exportReport(): Promise<void> {
  exporting.value = true
  errorMessage.value = null
  try {
    const response = await api.request(
      `/api/v1/admin/inventory-reports/short/export?${queryParameters(false).toString()}`)
    if (!response.ok) {
      await handleResponseError(response, 'The inventory listing could not be loaded.')
      return
    }

    const blob = await response.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Inventory Listing (Short).xlsx'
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
</script>

<template>
  <div data-testid="inventory-short-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="inventory-short-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="inventory-short-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="inventory-short-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-autocomplete v-model="filters.department" :items="options.departments"
            item-title="name" item-value="code" label="Department" clearable
            density="compact" hide-details style="min-width: 200px"
            data-testid="inventory-short-department" />
          <v-autocomplete v-model="filters.class" :items="classOptions"
            item-title="name" item-value="code" label="Class" clearable
            density="compact" hide-details style="min-width: 200px"
            data-testid="inventory-short-class" />
          <v-autocomplete v-model="filters.category" :items="categoryOptions"
            item-title="name" item-value="code" label="Category" clearable
            density="compact" hide-details style="min-width: 200px"
            data-testid="inventory-short-category" />
          <v-checkbox v-model="filters.excludeZero" label="Excluding items with zero balance"
            density="compact" hide-details data-testid="inventory-short-exclude-zero" />
        </div>
        <div class="d-flex align-center flex-wrap ga-4 mt-3">
          <v-checkbox v-model="filters.useReceivedDate" label="Select Last Received Date <="
            density="compact" hide-details data-testid="inventory-short-use-received-date" />
          <v-menu v-model="receivedDateMenu" :close-on-content-click="false">
            <template #activator="{ props: activatorProps }">
              <v-text-field v-bind="activatorProps" v-model="filters.lastReceivedBefore"
                label="Last Received Date (yyyy-MM-dd)" density="compact" hide-details
                :disabled="!filters.useReceivedDate" style="max-width: 220px"
                data-testid="inventory-short-received-date" />
            </template>
            <v-date-picker data-testid="inventory-short-received-date-picker"
              :model-value="filters.lastReceivedBefore" @update:model-value="selectReceivedDate" />
          </v-menu>
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="inventory-short-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="inventory-short-reset"
            @click="resetFilters">Reset</v-btn>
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
      hide-search
      item-key="sku"
      link-key="sku"
      :default-sort-key="report.defaultSortKey"
      empty-text="No inventory listing records."
      data-testid="inventory-short-grid"
      @refresh="load()"
      @fetch="onGridFetch"
      @open="openSku($event)"
    >
      <template #toolbar-actions>
        <v-btn variant="outlined" size="small" prepend-icon="mdi-file-excel-outline"
          :loading="exporting" data-testid="inventory-short-export" @click="exportReport">
          Export
        </v-btn>
      </template>
      <template #cell-unitCost="{ value }">{{ money(value) }}</template>
      <template #cell-totalCost="{ value }">{{ money(value) }}</template>
      <template #cell-diameter="{ value }">{{ measure(value) }}</template>
      <template #cell-sphere="{ value }">{{ measure(value) }}</template>
      <template #cell-cylinder="{ value }">{{ measure(value) }}</template>
      <template #cell-baseCurve="{ value }">{{ measure(value, 1) }}</template>
    </DataGridPanel>

    <SkuInfoDialog v-model="skuDialogOpen" :sku="selectedSku" />
  </div>
</template>
