<script setup lang="ts">
import { computed, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'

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

interface SkuPrices {
  retailPrice?: number | string | null
  leastSellingPrice?: number | string | null
  retailMarkdownAmount?: number | string | null
}

interface Option {
  value: string
  title: string
  parent?: string | null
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
const tab = ref('general')
const selected = ref<SkuRow | null>(null)

function blankForm() {
  return {
    sku: '', name: '', departmentCode: '', classCode: '', categoryCode: '',
    supplierCode: '', brandCode: '', materialCode: '', model: '', color: '', size: '',
    bridge: 0, temple: 0, sphere: 0, cylinder: 0, diameter: 0, baseCurve: 0,
    remarks: '', reorderLevel: 0, reorderQty: 0, qtyOnHand: 0,
    retailPrice: 0, retailMarkdownAmount: 0, leastSellingPrice: 0,
    lotTracked: false, retailPriceFlag: false, wholesalePriceFlag: false,
  }
}

const form = reactive(blankForm())

const departments = ref<Option[]>([])
const classes = ref<Option[]>([])
const categories = ref<Option[]>([])
const suppliers = ref<Option[]>([])
const brands = ref<Option[]>([])
const materials = ref<Option[]>([])
const optionsLoading = ref(false)

let dragCard: HTMLElement | null = null
let dragStartX = 0
let dragStartY = 0
let dragOffsetX = 0
let dragOffsetY = 0

function onDragMove(event: MouseEvent): void {
  dragOffsetX = event.clientX - dragStartX
  dragOffsetY = event.clientY - dragStartY
  if (dragCard) dragCard.style.transform = `translate(${dragOffsetX}px, ${dragOffsetY}px)`
}

function onDragEnd(): void {
  document.removeEventListener('mousemove', onDragMove)
  document.removeEventListener('mouseup', onDragEnd)
}

function onDragStart(event: MouseEvent): void {
  if ((event.target as HTMLElement).closest('button')) return
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="sku-info-dialog"]')
  if (!dragCard) return
  dragStartX = event.clientX - dragOffsetX
  dragStartY = event.clientY - dragOffsetY
  document.addEventListener('mousemove', onDragMove)
  document.addEventListener('mouseup', onDragEnd)
}

onBeforeUnmount(onDragEnd)

watch(dialogOpen, (open) => {
  if (!open) return
  dragOffsetX = 0
  dragOffsetY = 0
  if (dragCard) dragCard.style.transform = ''
})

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

async function loadOptions(): Promise<void> {
  if (optionsLoading.value || departments.value.length) return
  optionsLoading.value = true
  try {
    const read = async (kind: 'Department' | 'Class' | 'Category' | 'Brand' | 'Material') => {
      const result = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
        params: { path: { kind }, query: { pageSize: 200 } },
      }))
      return result.items.map((item) => ({ value: item.key, title: item.name, parent: item.parent })) as Option[]
    }
    const [departmentRows, classRows, categoryRows, brandRows, materialRows, supplierPage] = await Promise.all([
      read('Department'), read('Class'), read('Category'), read('Brand'), read('Material'),
      unwrap(await api.client.GET('/api/v1/admin/suppliers', { params: { query: { pageSize: 200 } } })),
    ])
    departments.value = departmentRows
    classes.value = classRows
    categories.value = categoryRows
    brands.value = brandRows
    materials.value = materialRows
    suppliers.value = supplierPage.items.map((item) => ({
      value: item.supplierCode, title: item.name ?? item.supplierCode,
    }))
  } catch {
    // Keep coding fields editable if lookups are unavailable.
  } finally {
    optionsLoading.value = false
  }
}

const classOptions = computed(() => classes.value.filter((item) => item.parent === form.departmentCode))
const categoryOptions = computed(() =>
  categories.value.filter((item) => item.parent === `${form.departmentCode}/${codePart(form.classCode)}`))

function applyDetail(detail: Record<string, unknown>, prices: SkuPrices): void {
  Object.assign(form, blankForm(), {
    sku: String(detail.sku ?? ''),
    name: (detail.name as string | null) ?? '',
    departmentCode: (detail.departmentCode as string | null) ?? '',
    classCode: [detail.departmentCode, detail.classCode].filter(Boolean).join('/'),
    categoryCode: [detail.departmentCode, detail.classCode, detail.categoryCode].filter(Boolean).join('/'),
    supplierCode: (detail.supplierCode as string | null) ?? '',
    brandCode: (detail.brandCode as string | null) ?? '',
    materialCode: (detail.materialCode as string | null) ?? '',
    model: (detail.model as string | null) ?? '',
    color: (detail.color as string | null) ?? '',
    size: (detail.size as string | null) ?? '',
    bridge: Number(detail.bridge ?? 0),
    temple: Number(detail.temple ?? 0),
    sphere: Number(detail.sphere ?? 0),
    cylinder: Number(detail.cylinder ?? 0),
    diameter: Number(detail.diameter ?? 0),
    baseCurve: Number(detail.baseCurve ?? 0),
    remarks: (detail.remarks as string | null) ?? '',
    reorderLevel: Number(detail.reorderLevel ?? 0),
    reorderQty: Number(detail.reorderQty ?? 0),
    qtyOnHand: Number(detail.qtyOnHand ?? 0),
    retailPrice: Number(prices.retailPrice ?? 0),
    retailMarkdownAmount: Number(prices.retailMarkdownAmount ?? 0),
    leastSellingPrice: Number(prices.leastSellingPrice ?? 0),
    lotTracked: Boolean(detail.lotTracked),
    retailPriceFlag: Boolean(detail.retailPriceFlag),
    wholesalePriceFlag: Boolean(detail.wholesalePriceFlag),
  })
}

async function openEdit(row: SkuRow): Promise<void> {
  error.value = null
  tab.value = 'general'
  loading.value = true
  try {
    const [detail, prices] = await Promise.all([
      unwrap(await api.client.GET('/api/v1/admin/skus/{sku}', {
        params: { path: { sku: row.sku } },
      })),
      unwrap(await api.client.GET('/api/v1/admin/skus/{sku}/prices', {
        params: { path: { sku: row.sku } },
      })),
    ])
    selected.value = row
    applyDetail(detail as Record<string, unknown>, prices as SkuPrices)
    await loadOptions()
    dialogOpen.value = true
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

function codePart(value: string): string {
  return value.includes('/') ? value.split('/').at(-1) ?? '' : value
}

</script>

<template>
  <div data-testid="sku-info-page">
    <v-alert v-if="error" type="error" variant="tonal" class="mb-4" data-testid="sku-info-error">
      {{ error }}
    </v-alert>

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

    <v-dialog v-model="dialogOpen" max-width="min(100%, 1100px)" scrollable>
      <v-card rounded="xl" elevation="6" data-testid="sku-info-dialog">
        <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
          <v-icon icon="mdi-package-variant-closed" />
          <span>{{ selected ? `SKU ${selected.sku}` : 'SKU' }}</span>
          <v-spacer />
          <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
            data-testid="sku-info-close" @click="dialogOpen = false" />
        </v-card-title>

        <v-card-text>
          <v-alert v-if="error" type="error" variant="tonal" class="mb-4">{{ error }}</v-alert>

          <v-tabs v-model="tab" density="compact" color="primary">
            <v-tab value="general" data-testid="sku-info-tab-general">General</v-tab>
            <v-tab value="summary" data-testid="sku-info-tab-summary">Summary</v-tab>
          </v-tabs>

          <v-window v-model="tab" class="mt-4">
            <v-window-item value="general">
              <v-row dense>
                <v-col cols="12" md="4">
                  <v-text-field readonly v-model="form.sku" label="SKU" disabled data-testid="sku-info-sku" />
                  <v-select readonly v-model="form.departmentCode" :items="departments" item-title="title" item-value="value"
                    label="Department" :loading="optionsLoading" data-testid="sku-info-department" />
                  <v-select readonly v-model="form.classCode" :items="classOptions" item-title="title" item-value="value"
                    label="Class" :loading="optionsLoading" data-testid="sku-info-class" />
                  <v-select readonly v-model="form.categoryCode" :items="categoryOptions" item-title="title" item-value="value"
                    label="Category" :loading="optionsLoading" data-testid="sku-info-category" />
                  <v-select readonly v-model="form.supplierCode" :items="suppliers" item-title="title" item-value="value"
                    label="Supplier" :loading="optionsLoading" data-testid="sku-info-supplier" />
                </v-col>
                <v-col cols="12" md="4">
                  <v-select readonly v-model="form.brandCode" :items="brands" item-title="title" item-value="value"
                    label="Brand" :loading="optionsLoading" data-testid="sku-info-brand" />
                  <v-text-field readonly v-model="form.model" label="Model" data-testid="sku-info-model" />
                  <v-select readonly v-model="form.materialCode" :items="materials" item-title="title" item-value="value"
                    label="Material" :loading="optionsLoading" data-testid="sku-info-material" />
                  <v-text-field readonly v-model="form.color" label="Color" />
                  <v-text-field readonly v-model="form.size" label="Size" />
                </v-col>
                <v-col cols="12" md="4">
                  <v-text-field readonly v-model.number="form.bridge" label="Bridge" type="number" />
                  <v-text-field readonly v-model.number="form.temple" label="Temple" type="number" />
                  <v-text-field readonly v-model.number="form.sphere" label="Sphere" type="number" step="0.01" />
                  <v-text-field readonly v-model.number="form.cylinder" label="Cylinder" type="number" step="0.01" />
                  <v-text-field readonly v-model.number="form.diameter" label="Diameter" type="number" step="0.01" />
                  <v-text-field readonly v-model.number="form.baseCurve" label="Base Curve" type="number" step="0.01" />
                  <v-textarea readonly v-model="form.remarks" label="Remarks" rows="3" data-testid="sku-info-remarks" />
                </v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="summary">
              <v-row dense>
                <v-col cols="12" md="3">
                  <v-text-field readonly v-model.number="form.retailPrice" label="Retail Price" type="number" step="0.01" />
                  <v-text-field readonly v-model.number="form.retailMarkdownAmount" label="Markdown ($)" type="number" step="0.01" />
                  <v-text-field readonly v-model.number="form.leastSellingPrice" label="Least Selling Price" type="number" step="0.01" />
                  <v-text-field readonly v-model.number="form.reorderLevel" label="Reorder Level" type="number" />
                  <v-text-field readonly v-model.number="form.reorderQty" label="Reorder Qty" type="number" />
                </v-col>
                <v-col cols="12" md="3">
                  <v-text-field readonly :model-value="String(form.qtyOnHand)" label="Onhand" />
                  <v-text-field readonly label="Need by Sales Order" />
                  <v-text-field readonly label="To be Received" />
                  <v-text-field readonly label="Reserved" />
                </v-col>
                <v-col cols="12" md="3">
                  <v-text-field readonly label="Last Issued" />
                  <v-text-field readonly label="Last Received" />
                </v-col>
                <v-col cols="12" md="3">
                  <v-text-field readonly label="Average Cost" />
                  <v-text-field readonly label="Least Selling Price" />
                </v-col>
              </v-row>
            </v-window-item>
          </v-window>
        </v-card-text>

        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" data-testid="sku-info-cancel" @click="dialogOpen = false">Close</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

  </div>
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
