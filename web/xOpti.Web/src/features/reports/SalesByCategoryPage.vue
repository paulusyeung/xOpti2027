<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import {
  DEFAULT_INVENTORY_REPORT,
  inventoryReportById,
  type InventoryReportDefinition,
} from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface CategoryRow {
  rowKind: string
  sortOrder: string
  goodsAndServices: string
  quantity: number
  sales: number
  cost: number
  margin: number
  grossMarginPercent: number
}

interface CategoryResponse {
  rows: CategoryRow[]
  totalQuantity: number
  totalSales: number
  totalCost: number
  totalMargin: number
}

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  inventoryReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_INVENTORY_REPORT)

const rows = ref<CategoryRow[]>([])
const search = ref('')
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)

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
    const result = await api.request('/api/v1/admin/inventory-reports/sales-by-category')
    if (!result.ok) {
      await handleResponseError(result, 'The sales by category report could not be loaded.')
      return
    }
    rows.value = (await result.json() as CategoryResponse).rows
  } catch {
    errorMessage.value = 'The sales by category report could not be loaded.'
  } finally {
    loading.value = false
  }
}

async function exportReport(): Promise<void> {
  exporting.value = true
  errorMessage.value = null
  try {
    const result = await api.request('/api/v1/admin/inventory-reports/sales-by-category/export')
    if (!result.ok) {
      await handleResponseError(result, 'The sales by category report could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Sales by Category.xlsx'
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
  return amount.toLocaleString('en-CA', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}

onMounted(() => {
  void load()
})
</script>

<template>
  <div data-testid="sales-category-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="sales-category-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="sales-category-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="sales-category-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-spacer />
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="sales-category-export" @click="exportReport">
            Export
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <DataGridPanel
      :view-id="`inventory-report-${report.id}`"
      :columns="report.columns"
      :items="rows"
      :loading="loading"
      v-model:search="search"
      hide-search
      item-key="sortOrder"
      :default-sort-key="'sortOrder'"
      :empty-text="'No sales by category records.'"
      data-testid="sales-category-grid"
      @refresh="load()"
    >
      <template #cell-goodsAndServices="{ item, value }">
        <strong v-if="item.rowKind === 'monthHeader' || item.rowKind === 'monthly' || item.rowKind === 'total'">
          {{ value }}
        </strong>
        <span v-else>{{ value }}</span>
      </template>
      <template #cell-quantity="{ value }">{{ quantity(value) }}</template>
      <template #cell-sales="{ value }">{{ money(value) }}</template>
      <template #cell-cost="{ value }">{{ money(value) }}</template>
      <template #cell-margin="{ value }">{{ money(value) }}</template>
      <template #cell-grossMarginPercent="{ value }">{{ percent(value) }}</template>
    </DataGridPanel>
  </div>
</template>
