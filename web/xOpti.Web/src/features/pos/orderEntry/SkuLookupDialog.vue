<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { useDialogDrag } from '@/composables/useDialogDrag'
import InventoryCodingPage from '@/features/admin/InventoryCodingPage.vue'
import SkuInfoDialog from '@/features/admin/SkuInfoDialog.vue'
import type { CatalogueSku } from './types'

const props = defineProps<{ modelValue: boolean }>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  select: [sku: CatalogueSku]
}>()

const PAGE_SIZE_OPTIONS = [10, 25, 50, 100]
type Group = 'Frame' | 'Lens' | 'Contact Lens' | 'All Category'
interface SkuFilterOption {
  value: string
  title: string
}
const drag = useDialogDrag()
const group = ref<Group>('Frame')
const supplier = ref<string | null>(null)
const brand = ref<string | null>(null)
const criteria = ref(['', '', '', ''])
const results = ref<CatalogueSku[]>([])
const lookupRows = ref<CatalogueSku[]>([])
const busy = ref(false)
const error = ref<string | null>(null)
const pageSize = ref(50)
const page = ref(1)
const total = ref(0)
const fallbackMode = ref(false)
const supplierOptions = ref<SkuFilterOption[]>([])
const brandOptions = ref<SkuFilterOption[]>([])
const filterOptionsLoaded = ref(false)
const skuInfoOpen = ref(false)
const skuInfoSku = ref<string | null>(null)
const newInventoryOpen = ref(false)
const pageCount = computed(() => fallbackMode.value
  ? 1
  : Math.max(1, Math.ceil(total.value / pageSize.value)))

const criteriaLabels = computed(() => {
  switch (group.value) {
    case 'Frame': return ['Model', 'Eye Size', '', '']
    case 'Lens': return ['Len Style', 'Cylinder', 'Sphere', 'Base Curve']
    case 'Contact Lens': return ['Len Style', 'Cylinder', 'Sphere', 'Base Curve']
    default: return ['Model', '', '', '']
  }
})

watch(() => props.modelValue, (open) => {
  if (!open) return
  group.value = 'Frame'
  supplier.value = null
  brand.value = null
  criteria.value = ['', '', '', '']
  results.value = []
  lookupRows.value = []
  error.value = null
  pageSize.value = 50
  page.value = 1
  total.value = 0
  fallbackMode.value = false
  drag.reset()
  if (!filterOptionsLoaded.value) void fetchFilterOptions()
})

function close(): void {
  emit('update:modelValue', false)
}

function chooseSku(chosen: CatalogueSku): void {
  emit('select', chosen)
  close()
}

function showSkuInfo(sku: string): void {
  skuInfoSku.value = sku
  skuInfoOpen.value = true
}

function matchesCriteria(row: CatalogueSku): boolean {
  if (supplier.value && row.supplierCode !== supplier.value) return false
  if (brand.value && row.brandCode !== brand.value) return false
  const model = criteria.value[0]?.trim().toLowerCase() ?? ''
  if (model && !String(row.model ?? '').toLowerCase().includes(model)) return false
  const exact = (value: string | number | null | undefined, criterion: string): boolean =>
    !criterion.trim() || String(value ?? '').trim() === criterion.trim()
  switch (group.value) {
    case 'Frame':
      return exact(row.size, criteria.value[1] ?? '')
    case 'Lens':
    case 'Contact Lens':
      return exact(row.cylinder, criteria.value[1] ?? '')
        && exact(row.sphere, criteria.value[2] ?? '')
        && exact(row.baseCurve, criteria.value[3] ?? '')
    default:
      return true
  }
}

function modelFilter(): string | undefined {
  const model = criteria.value[0]?.trim()
  return model || undefined
}

function frameSizeFilter(): string | undefined {
  if (group.value !== 'Frame') return undefined
  const size = criteria.value[1]?.trim()
  return size || undefined
}

function sortOptions(options: SkuFilterOption[]): SkuFilterOption[] {
  return options.sort((left, right) =>
    left.title.localeCompare(right.title, undefined, { sensitivity: 'base' })
      || left.value.localeCompare(right.value, undefined, { sensitivity: 'base' }))
}

function optionsFromRows(): { suppliers: SkuFilterOption[]; brands: SkuFilterOption[] } {
  const suppliers = new Map<string, SkuFilterOption>()
  const brands = new Map<string, SkuFilterOption>()
  for (const row of lookupRows.value) {
    if (row.supplierCode) suppliers.set(row.supplierCode, {
      value: row.supplierCode,
      title: row.supplierName?.trim() || row.supplierCode,
    })
    if (row.brandCode) brands.set(row.brandCode, {
      value: row.brandCode,
      title: row.brandDescription?.trim() || row.brandCode,
    })
  }
  return {
    suppliers: sortOptions([...suppliers.values()]),
    brands: sortOptions([...brands.values()]),
  }
}

async function fetchFilterOptions(): Promise<void> {
  try {
    const options = await unwrap(await api.client.GET('/api/v1/sales/items/filter-options'))
    supplierOptions.value = sortOptions(options.suppliers.map((item) => ({
      value: item.code,
      title: item.name,
    })))
    brandOptions.value = sortOptions(options.brands.map((item) => ({
      value: item.code,
      title: item.name,
    })))
    filterOptionsLoaded.value = true
  } catch {
    const fallback = optionsFromRows()
    supplierOptions.value = fallback.suppliers
    brandOptions.value = fallback.brands
  }
}

async function fetchPage(targetPage: number): Promise<void> {
  busy.value = true
  error.value = null
  try {
    const response = await unwrap(await api.client.GET('/api/v1/admin/skus', {
      params: { query: {
        page: targetPage,
        pageSize: pageSize.value,
        ...(supplier.value ? { supplierCode: supplier.value } : {}),
        ...(brand.value ? { brandCode: brand.value } : {}),
        ...(modelFilter() ? { model: modelFilter() } : {}),
        ...(frameSizeFilter() ? { size: frameSizeFilter() } : {}),
      } },
    }))
    const rows = Array.isArray(response)
      ? response
      : (response as { items?: CatalogueSku[] }).items ?? []
    lookupRows.value = rows
    results.value = rows.filter(matchesCriteria)
    if (!supplierOptions.value.length || !brandOptions.value.length) {
      const fallback = optionsFromRows()
      if (!supplierOptions.value.length) supplierOptions.value = fallback.suppliers
      if (!brandOptions.value.length) brandOptions.value = fallback.brands
    }
    total.value = Number((response as { totalCount?: number }).totalCount ?? rows.length)
    fallbackMode.value = false
  } catch {
    // A POS-only user may not hold inventory:adjust; fall back to the lean sales lookup.
    try {
      const items = await unwrap(await api.client.GET('/api/v1/sales/items', {
        params: { query: {
          limit: pageSize.value,
          ...(supplier.value ? { supplierCode: supplier.value } : {}),
          ...(brand.value ? { brandCode: brand.value } : {}),
          ...(modelFilter() ? { model: modelFilter() } : {}),
          ...(frameSizeFilter() ? { size: frameSizeFilter() } : {}),
        } },
      })) as Array<{
        sku: string; name: string | null; retailPrice: number | null; taxCode: string | null;
        qtyOnHand: number; supplierCode?: string | null; supplierName?: string | null;
        brandCode?: string | null; brandDescription?: string | null;
        model?: string | null; size?: string | null;
      }>
      lookupRows.value = items.map((item) => ({
        sku: item.sku,
        name: item.name,
        model: item.model,
        size: item.size,
        qtyOnHand: item.qtyOnHand,
        retailPrice: item.retailPrice,
        taxCode: item.taxCode,
        supplierCode: item.supplierCode,
        supplierName: item.supplierName,
        brandCode: item.brandCode,
        brandDescription: item.brandDescription,
      }))
      results.value = lookupRows.value.filter(matchesCriteria)
      if (!supplierOptions.value.length || !brandOptions.value.length) {
        const fallback = optionsFromRows()
        if (!supplierOptions.value.length) supplierOptions.value = fallback.suppliers
        if (!brandOptions.value.length) brandOptions.value = fallback.brands
      }
      total.value = results.value.length
      page.value = 1
      fallbackMode.value = true
    } catch {
      error.value = 'The SKU lookup failed.'
      results.value = []
      lookupRows.value = []
      total.value = 0
    }
  } finally {
    busy.value = false
  }
}

function search(): void {
  page.value = 1
  void fetchPage(1)
}

function changePage(targetPage: number): void {
  page.value = targetPage
  void fetchPage(targetPage)
}

function changePageSize(size: number): void {
  pageSize.value = size
  page.value = 1
  void fetchPage(1)
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="1060"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="sku-lookup-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center" @mousedown="drag.onDragStart">
        <span>Lookup SKU</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="sku-lookup-close-icon" @mousedown.stop @click.stop="close" />
      </v-card-title>
      <v-card-text>
        <v-alert v-if="error" type="error" variant="tonal" density="compact" class="mb-3">
          {{ error }}
        </v-alert>
        <v-row dense class="mb-3">
          <v-col cols="12" md="3">
            <v-card variant="outlined" class="pa-3 h-100">
              <div class="text-caption text-medium-emphasis mb-2">Select Group</div>
              <v-radio-group v-model="group" density="compact" hide-details>
                <v-radio label="Frame" value="Frame" data-testid="sku-group-frame" />
                <v-radio label="Lens" value="Lens" data-testid="sku-group-lens" />
                <v-radio label="Contact Lens" value="Contact Lens" data-testid="sku-group-contact" />
                <v-radio label="All Category" value="All Category" data-testid="sku-group-all" />
              </v-radio-group>
            </v-card>
          </v-col>
          <v-col cols="12" md="9">
            <v-card variant="outlined" class="pa-3 h-100">
              <div class="text-caption text-medium-emphasis mb-2">Select Value</div>
              <v-row dense align="center">
                <v-col cols="12" sm="4">
                  <v-autocomplete v-model="supplier" label="Supplier" density="compact" hide-details
                    variant="outlined" clearable :items="supplierOptions"
                    item-title="title" item-value="value" data-testid="sku-supplier" />
                </v-col>
                <v-col cols="12" sm="4">
                  <v-autocomplete v-model="brand" label="Brand" density="compact" hide-details
                    variant="outlined" clearable :items="brandOptions"
                    item-title="title" item-value="value" data-testid="sku-brand" />
                </v-col>
                <v-col cols="12" sm="4" class="d-flex ga-2 justify-end">
                  <v-tooltip text="Find" location="top">
                    <template #activator="{ props: tooltipProps }">
                      <v-btn v-bind="tooltipProps" icon="mdi-magnify" color="primary" variant="tonal"
                        :loading="busy" aria-label="Find" data-testid="sku-lookup-find" @click="search" />
                    </template>
                  </v-tooltip>
                </v-col>
              </v-row>
              <v-row dense>
                <v-col v-for="(label, index) in criteriaLabels" :key="index" cols="12" sm="3">
                  <v-text-field
                    v-if="label"
                    v-model="criteria[index]"
                    :label="label"
                    density="compact"
                    hide-details
                    variant="outlined"
                    :data-testid="`sku-criteria-${index}`"
                    @keyup.enter.prevent="search"
                  />
                </v-col>
              </v-row>
            </v-card>
          </v-col>
        </v-row>

        <v-table class="sku-lookup-results" density="compact" height="280" fixed-header :loading="busy"
          data-testid="sku-lookup-results">
          <thead>
            <tr>
              <th>SKU</th>
              <th>Category</th>
              <th>Supplier</th>
              <th>Brand</th>
              <th>Material</th>
              <th>Model</th>
              <th>Color</th>
              <th>Size</th>
              <th>Cylinder</th>
              <th>Sphere</th>
              <th>Base Curve</th>
              <th class="text-right">Price</th>
              <th class="text-right">LSP</th>
              <th class="text-right">OnHand Qty</th>
              <th class="text-center">Action</th>
            </tr>
          </thead>
          <tbody>
            <tr
              v-for="row in results"
              :key="row.sku"
              :data-testid="`sku-lookup-row-${row.sku}`"
            >
              <td>{{ row.sku }}</td>
              <td>{{ row.categoryName ?? '' }}</td>
              <td>{{ row.supplierName ?? '' }}</td>
              <td>{{ row.brandDescription ?? '' }}</td>
              <td>{{ row.materialDescription ?? '' }}</td>
              <td>{{ row.model ?? '' }}</td>
              <td>{{ row.color ?? '' }}</td>
              <td>{{ row.size ?? '' }}</td>
              <td>{{ row.cylinder ?? '' }}</td>
              <td>{{ row.sphere ?? '' }}</td>
              <td>{{ row.baseCurve ?? '' }}</td>
              <td class="text-right">{{ row.retailPrice ?? '' }}</td>
              <td class="text-right">{{ row.leastSellingPrice ?? '' }}</td>
              <td class="text-right">{{ row.qtyOnHand ?? 0 }}</td>
              <td class="text-center text-no-wrap">
                <v-tooltip text="Select SKU">
                  <template #activator="{ props: tooltipProps }">
                    <v-btn v-bind="tooltipProps" icon="mdi-check-circle-outline" size="small" variant="text"
                      :data-testid="`sku-lookup-select-${row.sku}`" aria-label="Select SKU"
                      @click.stop="chooseSku(row)" />
                  </template>
                </v-tooltip>
                <v-tooltip text="SKU Info">
                  <template #activator="{ props: tooltipProps }">
                    <v-btn v-bind="tooltipProps" icon="mdi-help-circle-outline" size="small" variant="text"
                      :data-testid="`sku-lookup-info-${row.sku}`" aria-label="SKU Info"
                      @click.stop="showSkuInfo(row.sku)" />
                  </template>
                </v-tooltip>
              </td>
            </tr>
            <tr v-if="results.length === 0 && !busy">
              <td colspan="15" class="text-medium-emphasis">No matching SKUs.</td>
            </tr>
          </tbody>
        </v-table>
        <div class="d-flex flex-wrap align-center ga-3 mt-3" data-testid="sku-lookup-pagination">
          <v-select v-model="pageSize" :items="PAGE_SIZE_OPTIONS" density="compact"
            hide-details style="max-width: 100px" label="Rows"
            data-testid="sku-lookup-page-size" @update:model-value="changePageSize" />
          <v-pagination v-model="page" :length="pageCount"
            density="compact" size="small" data-testid="sku-lookup-pages"
            :disabled="busy || fallbackMode" @update:model-value="changePage" />
          <span class="text-caption text-medium-emphasis">
            {{ total ? (page - 1) * pageSize + 1 : 0 }}–{{ Math.min(page * pageSize, total) }}
            of {{ total }} SKU(s)
          </span>
        </div>
      </v-card-text>
      <v-card-actions>
        <v-spacer />
        <v-btn data-testid="sku-lookup-close" @click="close">Close</v-btn>
        <v-btn color="primary" prepend-icon="mdi-plus" data-testid="sku-lookup-new-inventory"
          @click="newInventoryOpen = true">NEW INVENTORY</v-btn>
      </v-card-actions>
    </v-card>
  </v-dialog>
  <SkuInfoDialog v-model="skuInfoOpen" :sku="skuInfoSku" />
  <InventoryCodingPage v-if="newInventoryOpen" dialog-only create-on-mount
    @close="newInventoryOpen = false" />
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}

.sku-lookup-results :deep(table) {
  min-width: 1500px;
  border-collapse: separate;
  border-spacing: 0;
}

.sku-lookup-results :deep(th:nth-child(n + 12)),
.sku-lookup-results :deep(td:nth-child(n + 12)) {
  position: sticky;
  z-index: 1;
  background: rgb(var(--v-theme-surface));
}

.sku-lookup-results :deep(th:nth-child(12)),
.sku-lookup-results :deep(td:nth-child(12)) {
  right: 296px;
  width: 90px;
  min-width: 90px;
}

.sku-lookup-results :deep(th:nth-child(13)),
.sku-lookup-results :deep(td:nth-child(13)) {
  right: 206px;
  width: 90px;
  min-width: 90px;
}

.sku-lookup-results :deep(th:nth-child(14)),
.sku-lookup-results :deep(td:nth-child(14)) {
  right: 96px;
  width: 110px;
  min-width: 110px;
}

.sku-lookup-results :deep(th:nth-child(15)),
.sku-lookup-results :deep(td:nth-child(15)) {
  right: 0;
  width: 96px;
  min-width: 96px;
}

.sku-lookup-results :deep(th:nth-child(n + 12)) {
  z-index: 2;
}
</style>
