<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import {
  DEFAULT_INVENTORY_REPORT,
  inventoryReportById,
  type InventoryReportDefinition,
} from './inventoryReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface ClassColumn { code: string; name: string }

interface SummaryRow {
  rowCode: string
  rowName: string
  measure: string
  values: Record<string, number>
  total: number
}

interface SummaryTab {
  key: string
  title: string
  columns: ClassColumn[]
  rows: SummaryRow[]
}

interface SummaryResponse { tabs: SummaryTab[]; includeLsp: boolean }

const route = useRoute()

const report = computed<InventoryReportDefinition>(() =>
  inventoryReportById(String(route.meta.reportId ?? route.path.split('/').at(-1)))
    ?? DEFAULT_INVENTORY_REPORT)

const FILTERS_KEY = 'xopti.report.inventory.inventory-special-on-hand.filters'

function readIncludeLocal(): boolean {
  try {
    const raw = localStorage.getItem(FILTERS_KEY)
    return raw ? JSON.parse(raw).includeLocal !== false : true
  } catch {
    return true
  }
}

function readIncludeLsp(): boolean {
  try {
    const raw = localStorage.getItem(FILTERS_KEY)
    return raw ? JSON.parse(raw).includeLsp === true : false
  } catch {
    return false
  }
}

const filters = reactive({ includeLocal: readIncludeLocal(), includeLsp: readIncludeLsp() })
const tabs = ref<SummaryTab[]>([])
const search = ref('')
const loading = ref(false)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const gridKeys = ref<Record<string, number>>({})
const activeTab = ref('all')

function queryParameters(): string {
  const query = new URLSearchParams()
  if (!filters.includeLocal) query.set('includeLocal', 'false')
  if (filters.includeLsp) query.set('includeLsp', 'true')
  return query.toString()
}

function columnsFor(tab: SummaryTab): GridColumn[] {
  return [
    {
      key: 'rowName',
      title: tab.key === 'brands' ? 'Brand' : 'Total',
    },
    { key: 'measure', title: 'Measure' },
    ...tab.columns.map((column) => ({ key: column.code, title: column.name, align: 'end' as const })),
    { key: 'total', title: 'Total', align: 'end' },
  ]
}

function itemsFor(tab: SummaryTab) {
  return tab.rows.map((row, index) => ({
    rowId: `${tab.key}-${index}-${row.rowCode}`,
    rowName: row.rowName,
    measure: row.measure,
    ...row.values,
    total: row.total,
  }))
}

function gridKeyFor(tab: SummaryTab): string {
  return `${report.value.id}-${tab.key}-${gridKeys.value[tab.key] ?? 0}-${tab.columns.map((c) => c.code).join(',')}`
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
      `/api/v1/admin/inventory-reports/special-on-hand?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The inventory on hand summary could not be loaded.')
      return
    }
    const body = await result.json() as SummaryResponse
    tabs.value = body.tabs
    if (!body.tabs.some((tab) => tab.key === activeTab.value)) {
      activeTab.value = body.tabs[0]?.key ?? ''
    }
  } catch {
    errorMessage.value = 'The inventory on hand summary could not be loaded.'
  } finally {
    loading.value = false
  }
}

function applyFilters(): void {
  notice.value = null
  gridKeys.value = Object.fromEntries(tabs.value.map((tab) => [tab.key, (gridKeys.value[tab.key] ?? 0) + 1]))
}

function resetFilters(): void {
  filters.includeLocal = true
  filters.includeLsp = false
  applyFilters()
}

async function exportReport(): Promise<void> {
  exporting.value = true
  errorMessage.value = null
  try {
    const result = await api.request(
      `/api/v1/admin/inventory-reports/special-on-hand/export?${queryParameters()}`)
    if (!result.ok) {
      await handleResponseError(result, 'The inventory on hand summary could not be loaded.')
      return
    }

    const blob = await result.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'Inventory Special On Hand Analysis.xlsx'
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

function format(value: unknown, measure: string): string {
  return measure.includes('Quantity') ? quantity(value) : money(value)
}

watch(filters, () => {
  try {
    localStorage.setItem(FILTERS_KEY, JSON.stringify({ includeLocal: filters.includeLocal, includeLsp: filters.includeLsp }))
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
  <div data-testid="special-on-hand-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="special-on-hand-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="special-on-hand-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="special-on-hand-filters">
      <v-card-item>
        <v-card-title>{{ report.title }}</v-card-title>
        <v-card-subtitle>{{ report.subtitle }}</v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-checkbox v-model="filters.includeLocal"
            label="Including LOCAL Category"
            density="compact" hide-details data-testid="special-on-hand-include-local" />
          <v-checkbox v-model="filters.includeLsp"
            label="Including LSP Cost"
            density="compact" hide-details data-testid="special-on-hand-include-lsp" />
          <v-spacer />
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="special-on-hand-run"
            @click="applyFilters">Run report</v-btn>
          <v-btn variant="text" prepend-icon="mdi-restore" data-testid="special-on-hand-reset"
            @click="resetFilters">Reset</v-btn>
          <v-btn variant="outlined" prepend-icon="mdi-file-excel-outline"
            :loading="exporting" data-testid="special-on-hand-export" @click="exportReport">
            Export
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <v-tabs v-model="activeTab" density="compact" color="primary" class="mb-2">
      <v-tab v-for="tab in tabs" :key="tab.key" :value="tab.key"
        :data-testid="`special-on-hand-tab-${tab.key}`">{{ tab.title }}</v-tab>
    </v-tabs>

    <v-window v-model="activeTab">
      <v-window-item v-for="tab in tabs" :key="tab.key" :value="tab.key">
        <DataGridPanel
          :key="gridKeyFor(tab)"
          :view-id="`inventory-report-${report.id}-${tab.key}`"
          :columns="columnsFor(tab)"
          :items="itemsFor(tab)"
          :loading="loading"
          v-model:search="search"
          hide-search
          item-key="rowId"
          :default-sort-key="'rowName'"
          :empty-text="`No ${tab.title.toLowerCase()} records.`"
          :data-testid="`special-on-hand-grid-${tab.key}`"
          @refresh="load()"
        >
          <template v-for="column in columnsFor(tab)" #[`cell-${column.key}`]="{ item, value }">
            <span v-if="column.key === 'rowName' || column.key === 'measure'">{{ value }}</span>
            <span v-else>{{ format(value, String(item.measure ?? '')) }}</span>
          </template>
        </DataGridPanel>
      </v-window-item>
    </v-window>
  </div>
</template>
