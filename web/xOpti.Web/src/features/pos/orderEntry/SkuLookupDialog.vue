<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { useDialogDrag } from '@/composables/useDialogDrag'
import type { CatalogueSku } from './types'

const props = defineProps<{ modelValue: boolean }>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  select: [sku: CatalogueSku]
  add: []
}>()

type Group = 'Frame' | 'Lens' | 'Contact Lens' | 'All Category'
const drag = useDialogDrag()
const group = ref<Group>('Frame')
const supplier = ref('')
const brand = ref('')
const criteria = ref(['', '', '', ''])
const results = ref<CatalogueSku[]>([])
const selectedSku = ref<string | null>(null)
const busy = ref(false)
const error = ref<string | null>(null)
const cursors: Array<string | null> = [null]
const pageIndex = ref(0)
const nextCursor = ref<string | null>(null)
const fallbackMode = ref(false)

const criteriaLabels = computed(() => {
  switch (group.value) {
    case 'Frame': return ['Model', 'Eye Size', '', '']
    case 'Lens': return ['Len Style', 'Cylinder', 'Sphere', 'Base Curve']
    case 'Contact Lens': return ['Len Style', 'Cylinder', 'Sphere', 'Base Curve']
    default: return ['Model', 'Color', '', '']
  }
})

const groupCategory: Record<Group, string | null> = {
  Frame: 'Frame',
  Lens: 'Lens',
  'Contact Lens': 'Contact Lens',
  'All Category': null,
}

watch(() => props.modelValue, (open) => {
  if (!open) return
  group.value = 'Frame'
  supplier.value = ''
  brand.value = ''
  criteria.value = ['', '', '', '']
  results.value = []
  selectedSku.value = null
  error.value = null
  cursors.splice(0, cursors.length, null)
  pageIndex.value = 0
  nextCursor.value = null
  fallbackMode.value = false
  drag.reset()
})

function close(): void {
  emit('update:modelValue', false)
}

function copy(): void {
  const chosen = results.value.find((row) => row.sku === selectedSku.value)
  if (!chosen) return
  emit('select', chosen)
  close()
}

function add(): void {
  close()
  emit('add')
}

function matchesCriteria(row: CatalogueSku): boolean {
  const wantedCategory = groupCategory[group.value]
  if (wantedCategory && row.categoryName
    && row.categoryName.toLowerCase() !== wantedCategory.toLowerCase()) return false
  const supplierTerm = supplier.value.trim().toLowerCase()
  if (supplierTerm && !((row.supplierCode ?? '').toLowerCase().includes(supplierTerm)
    || (row.supplierName ?? '').toLowerCase().includes(supplierTerm))) return false
  const brandTerm = brand.value.trim().toLowerCase()
  if (brandTerm && !((row.brandCode ?? '').toLowerCase().includes(brandTerm)
    || (row.brandDescription ?? '').toLowerCase().includes(brandTerm))) return false
  const terms = criteria.value.map((value) => value.trim().toLowerCase()).filter(Boolean)
  const haystack = [
    row.model, row.color, row.size, row.cylinder, row.sphere, row.baseCurve,
  ].filter((value) => value !== null && value !== undefined).map(String).join(' ').toLowerCase()
  return terms.every((term) => haystack.includes(term))
}

function searchTerm(): string {
  const terms = [supplier.value.trim(), brand.value.trim(), ...criteria.value.map((v) => v.trim())]
    .filter(Boolean)
  return terms[0] ?? ''
}

async function fetchPage(cursor: string | null): Promise<void> {
  busy.value = true
  error.value = null
  try {
    const page = await unwrap(await api.client.GET('/api/v1/admin/skus', {
      params: { query: { pageSize: 50, ...(searchTerm() ? { search: searchTerm() } : {}), ...(cursor ? { cursor } : {}) } },
    }))
    const rows = Array.isArray(page) ? page : (page as { items?: CatalogueSku[] }).items ?? []
    results.value = rows.filter(matchesCriteria)
    nextCursor.value = (page as { nextCursor?: string | null }).nextCursor ?? null
    fallbackMode.value = false
    selectedSku.value = null
  } catch {
    // A POS-only user may not hold inventory:adjust; fall back to the lean sales lookup.
    try {
      const items = await unwrap(await api.client.GET('/api/v1/sales/items', {
        params: { query: { search: searchTerm() || undefined, limit: 50 } },
      })) as Array<{ sku: string; name: string | null; retailPrice: number | null; taxCode: string | null; qtyOnHand: number }>
      results.value = items.map((item) => ({
        sku: item.sku,
        name: item.name,
        qtyOnHand: item.qtyOnHand,
        retailPrice: item.retailPrice,
        taxCode: item.taxCode,
      })).filter(matchesCriteria)
      nextCursor.value = null
      fallbackMode.value = true
      selectedSku.value = null
    } catch {
      error.value = 'The SKU lookup failed.'
      results.value = []
      nextCursor.value = null
    }
  } finally {
    busy.value = false
  }
}

function search(): void {
  cursors.splice(0, cursors.length, null)
  pageIndex.value = 0
  void fetchPage(null)
}

function nextPage(): void {
  if (!nextCursor.value) return
  cursors[pageIndex.value + 1] = nextCursor.value
  pageIndex.value += 1
  void fetchPage(nextCursor.value)
}

function previousPage(): void {
  if (pageIndex.value === 0) return
  pageIndex.value -= 1
  void fetchPage(cursors[pageIndex.value] ?? null)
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
        <span>Lookup PLU</span>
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
                  <v-select v-model="supplier" label="Supplier" density="compact" hide-details
                    variant="outlined" :items="[...new Set(results.map((r) => r.supplierName).filter(Boolean))]"
                    data-testid="sku-supplier" />
                </v-col>
                <v-col cols="12" sm="4">
                  <v-select v-model="brand" label="Brand" density="compact" hide-details
                    variant="outlined" :items="[...new Set(results.map((r) => r.brandDescription).filter(Boolean))]"
                    data-testid="sku-brand" />
                </v-col>
                <v-col cols="12" sm="4" class="d-flex ga-2 justify-end">
                  <v-btn color="primary" :loading="busy" data-testid="sku-lookup-find" @click="search">Find</v-btn>
                  <v-btn variant="outlined" :disabled="selectedSku === null"
                    data-testid="sku-lookup-copy" @click="copy">Copy</v-btn>
                  <v-btn variant="outlined" data-testid="sku-lookup-add" @click="add">Add</v-btn>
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

        <v-table density="compact" height="280" fixed-header :loading="busy"
          data-testid="sku-lookup-results">
          <thead>
            <tr>
              <th style="width: 44px" />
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
            </tr>
          </thead>
          <tbody>
            <tr
              v-for="row in results"
              :key="row.sku"
              class="cursor-pointer"
              :data-testid="`sku-lookup-row-${row.sku}`"
              @click="selectedSku = row.sku"
              @dblclick="selectedSku = row.sku; copy()"
            >
              <td>
                <v-radio
                  :model-value="selectedSku === row.sku"
                  density="compact"
                  hide-details
                  :data-testid="`sku-lookup-select-${row.sku}`"
                  @click="selectedSku = row.sku"
                />
              </td>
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
            </tr>
            <tr v-if="results.length === 0 && !busy">
              <td colspan="15" class="text-medium-emphasis">No matching SKUs.</td>
            </tr>
          </tbody>
        </v-table>
        <div class="d-flex align-center justify-end ga-2 mt-2">
          <v-btn size="small" variant="text" :disabled="pageIndex === 0 || busy"
            data-testid="sku-lookup-prev" @click="previousPage">Previous</v-btn>
          <span class="text-caption">Page {{ pageIndex + 1 }}</span>
          <v-btn size="small" variant="text" :disabled="!nextCursor || busy"
            data-testid="sku-lookup-next" @click="nextPage">Next</v-btn>
        </div>
      </v-card-text>
      <v-card-actions>
        <v-spacer />
        <v-btn data-testid="sku-lookup-close" @click="close">Close</v-btn>
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
