<script setup lang="ts">
import { computed, ref } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import SkuInfoDialog from './SkuInfoDialog.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface SkuRow {
  sku: string
  departmentName?: string | null
  className?: string | null
  categoryName?: string | null
  supplierName?: string | null
  brandDescription?: string | null
  model?: string | null
  materialDescription?: string | null
  color?: string | null
  size?: string | null
  bridge?: number | null
  temple?: number | null
  sphere?: number | null
  cylinder?: number | null
  diameter?: number | null
  baseCurve?: number | null
}

const columns = computed<GridColumn[]>(() => [
  { key: 'sku', title: 'SKU', sortable: true },
  { key: 'departmentName', title: 'Department Name', sortable: true },
  { key: 'className', title: 'Class Name', sortable: true },
  { key: 'categoryName', title: 'Category Name', sortable: true },
  { key: 'supplierName', title: 'Supplier Name', sortable: true },
  { key: 'brandDescription', title: 'Brand Description', sortable: true },
  { key: 'model', title: 'Model', sortable: true },
  { key: 'materialDescription', title: 'Material Description', sortable: true },
  { key: 'color', title: 'Color', sortable: true },
  { key: 'size', title: 'Size', sortable: true },
  { key: 'bridge', title: 'Bridge', sortable: true },
  { key: 'temple', title: 'Temple', sortable: true },
  { key: 'sphere', title: 'Sphere', sortable: true },
  { key: 'cylinder', title: 'Cylinder', sortable: true },
  { key: 'diameter', title: 'Diameter', sortable: true },
  { key: 'baseCurve', title: 'Base Curve', sortable: true },
])

const items = ref<SkuRow[]>([])
const total = ref(0)
const search = ref('')
const loading = ref(true)
const error = ref<string | null>(null)
const pagination = ref({
  page: 1, pageSize: 50,
  sortKey: 'sku' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const dialogOpen = ref(false)
const selected = ref<SkuRow | null>(null)

function handleError(caught: unknown): void {
  error.value = caught instanceof AppError ? caught.userMessage : 'The request failed. Please try again.'
}

async function load(): Promise<void> {
  loading.value = true
  error.value = null
  try {
    const result = await unwrap(await api.client.GET('/api/v1/admin/skus', {
      params: {
        query: {
          search: search.value.trim() || undefined,
          page: pagination.value.page,
          pageSize: pagination.value.pageSize,
          sortBy: pagination.value.sortKey ?? undefined,
          sortDirection: pagination.value.sortDirection,
        },
      },
    }))
    items.value = result.items as SkuRow[]
    total.value = Number(result.totalCount ?? 0)
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

function onGridFetch(params: {
  page: number; pageSize: number; sortKey: string | null; sortDirection: 'asc' | 'desc'
}): void {
  pagination.value = {
    page: params.page, pageSize: params.pageSize,
    sortKey: params.sortKey, sortDirection: params.sortDirection,
  }
  void load()
}

function openEdit(row: SkuRow): void {
  error.value = null
  selected.value = row
  dialogOpen.value = true
}
</script>

<template>
  <div data-testid="sku-info-page">
    <AppChatBubble v-if="error" :message="error" tone="error" test-id="sku-info-error" @dismiss="error = null" />

    <DataGridPanel
      view-id="sku-info"
      :columns="columns"
      :items="items"
      :total="total"
      v-model:search="search"
      :loading="loading"
      :item-key="'sku'"
      link-key="sku"
      row-test-id-prefix="sku-info-row-"
      empty-text="No SKUs."
      search-label="Search SKUs"
      data-testid="sku-info-grid"
      @fetch="onGridFetch"
      @open="openEdit($event as unknown as SkuRow)"
    />

    <SkuInfoDialog v-model="dialogOpen" :sku="selected?.sku ?? null" />
  </div>
</template>
