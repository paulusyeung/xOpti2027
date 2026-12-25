<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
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

interface SlowRow {
  sku: string
  lastIssued: string | null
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
  qtyOnHand: number
  unitCost: number
  totalCost: number
}

interface SlowResponse { items: SlowRow[]; totalCount: number }

interface SlowFilters { days: number }

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  inventoryReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_INVENTORY_REPORT)

const DEFAULT_DAYS = 30

function filtersStorageKey(): string {
  return `xopti.report.inventory.${report.value.id}.filters`
}

function normalizeDays(value: unknown): number {
  const number = typeof value === 'number' ? value : Number(value)
  return Number.isFinite(number) ? Math.trunc(number) : DEFAULT_DAYS
}

function readFilters(): SlowFilters {
  try {
    const raw = localStorage.getItem(filtersStorageKey())
    if (!raw) return { days: DEFAULT_DAYS }
    const stored = JSON.parse(raw) as Record<string, unknown>
    return { days: normalizeDays(stored.days) }
  } catch {
    return { days: DEFAULT_DAYS }
  }
}

const filters = reactive<SlowFilters>(readFilters())
const search = ref('')
const items = ref<SlowRow[]>([])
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

function queryParameters(includePaging: boolean): URLSearchParams {
  const query = new URLSearchParams()
  query.set('days', String(normalizeDays(filters.days)))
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
      `/api/v1/admin/inventory-reports/slow-movement?${queryParameters(true).toString()}`)
    if (!response.ok) {
      await handleResponseError(response, 'The slow movement inventory listing could not be loaded.')
      return
    }

    const body = await response.json() as SlowResponse
    items.value = body.items
    total.value = body.totalCount
  } catch {
    errorMessage.value = 'The slow movement inventory listing could not be loaded.'
  } finally {
    loading.value = false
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
  filters.days = DEFAULT_DAYS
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
      `/api/v1/admin/inventory-reports/slow-movement/export?${queryParameters(false).toString()}`)
    if (!response.ok) {
      await handleResponseError(response, 'The slow movement inventory listing could not be loaded.')
      return
    }

    const blob = await response.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Slow Movement Inventory Listing.xlsx'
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
    localStorage.setItem(filtersStorageKey(), JSON.stringify({ days: filters.days }))
  } catch {
    // A blocked or full localStorage must not break the report.
  }
}, { deep: true })
</script>

<template>
  <div data-testid="slow-movement-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="slow-movement-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="slow-movement-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="slow-movement-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-text-field v-model.number="filters.days"
            label="Enter required period of days"
            type="number" step="1"
            density="compact" hide-details style="max-width: 240px"
            data-testid="slow-movement-days" />
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="slow-movement-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="slow-movement-reset"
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
      empty-text="No slow movement inventory records."
      data-testid="slow-movement-grid"
      @refresh="load()"
      @fetch="onGridFetch"
      @open="openSku($event)"
    >
      <template #toolbar-actions>
        <v-btn variant="outlined" size="small" prepend-icon="mdi-file-excel-outline"
          :loading="exporting" data-testid="slow-movement-export" @click="exportReport">
          Export
        </v-btn>
      </template>
      <template #cell-lastIssued="{ value }">{{ value ?? '' }}</template>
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
