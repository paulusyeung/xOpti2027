<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

const props = withDefaults(defineProps<{
  dialogOnly?: boolean
  createOnMount?: boolean
}>(), {
  dialogOnly: false,
  createOnMount: false,
})
const emit = defineEmits<{ close: [] }>()

interface InventoryRow {
  sku: string
  name?: string | null
  departmentCode: string
  classCode: string
  categoryCode: string
  supplierCode: string
  brandCode: string
  model?: string | null
  materialCode?: string | null
  color?: string | null
  size?: string | null
  bridge?: number
  temple?: number
  sphere?: number
  cylinder?: number
  diameter?: number
  baseCurve?: number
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

type InventoryMode = 'standard' | 'frame' | 'lens' | 'contactLens' | 'services' | 'else'

const columns = computed<GridColumn[]>(() => [
  { key: 'sku', title: 'SKU', sortable: true },
  { key: 'departmentCode', title: 'Department Code', sortable: true },
  { key: 'classCode', title: 'Class Code', sortable: true },
  { key: 'categoryCode', title: 'Category Code', sortable: true },
  { key: 'supplierCode', title: 'Supplier Code', sortable: true },
  ...(gridMode.value === 'services' ? [] : [
    { key: 'brandCode', title: 'Brand Code', sortable: true },
    { key: 'model', title: gridMode.value === 'lens' || gridMode.value === 'contactLens' ? 'Lens Style' : 'Model', sortable: true },
    { key: 'materialCode', title: 'Material', sortable: true },
    { key: 'color', title: 'Color', sortable: true },
    ...(gridMode.value === 'standard' ? [
      { key: 'size', title: 'Size', sortable: true },
      { key: 'bridge', title: 'Bridge', sortable: true },
      { key: 'temple', title: 'Temple', sortable: true },
      { key: 'sphere', title: 'Sphere', sortable: true },
      { key: 'cylinder', title: 'Cylinder', sortable: true },
      { key: 'diameter', title: 'Diameter', sortable: true },
    ] : gridMode.value === 'frame' ? [
      { key: 'size', title: 'Eye Size', sortable: true },
      { key: 'bridge', title: 'Bridge', sortable: true },
      { key: 'temple', title: 'Temple', sortable: true },
    ] : gridMode.value === 'lens' || gridMode.value === 'contactLens' ? [
      { key: 'sphere', title: 'Sphere', sortable: true },
      { key: 'cylinder', title: 'Cylinder', sortable: true },
      ...(gridMode.value === 'contactLens' ? [{ key: 'baseCurve', title: 'Base Curve', sortable: true }] : []),
      { key: 'diameter', title: 'Diameter', sortable: true },
    ] : [{ key: 'size', title: 'Size', sortable: true }]),
    ...(gridMode.value === 'standard' ? [{ key: 'baseCurve', title: 'Base Curve', sortable: true }] : []),
  ]),
])

const items = ref<InventoryRow[]>([])
const total = ref(0)
const search = ref('')
const loading = ref(true)
const saving = ref(false)
const error = ref<string | null>(null)
const notice = ref<string | null>(null)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: 'sku' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const dialogOpen = ref(false)
watch(dialogOpen, (open, wasOpen) => {
  if (!open && wasOpen && props.dialogOnly) emit('close')
})
const retireOpen = ref(false)
const retireReason = ref('')
const selected = ref<InventoryRow | null>(null)
const creating = ref(false)
const filterDepartment = ref('')
const filterClass = ref('')
const filterCategory = ref('')
const filterSupplier = ref('')
const filterBrand = ref('')
const filterModel = ref('')

function blankForm() {
  return {
    sku: '', name: '', departmentCode: '', classCode: '', categoryCode: '',
    supplierCode: '', brandCode: '', materialCode: '', model: '', color: '', size: '',
    bridge: 0, temple: 0, sphere: 0, cylinder: 0, diameter: 0, baseCurve: 0,
    remarks: '', reorderLevel: 0, reorderQty: 0,
    lotTracked: false, retailPriceFlag: false, wholesalePriceFlag: false,
    retailPrice: 0, leastSellingPrice: 0, retailMarkdownAmount: 0,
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
const filterClasses = computed(() => classes.value.filter((item) => item.parent === filterDepartment.value))
const filterCategories = computed(() => categories.value.filter((item) =>
  item.parent === `${filterDepartment.value}/${filterClass.value}`))

const classMode = (title: string | undefined): InventoryMode => {
  switch (title?.trim().toLowerCase()) {
    case 'frame': return 'frame'
    case 'lens': return 'lens'
    case 'contact lens':
    case 'contact lenses': return 'contactLens'
    case 'service':
    case 'services': return 'services'
    case undefined:
    case '': return 'standard'
    default: return 'else'
  }
}

const selectedClassTitle = computed(() => {
  const found = classes.value.find((item) =>
    item.parent === form.departmentCode && item.value === form.classCode)
  return found?.title.trim().toLowerCase() ?? ''
})

const mode = computed<InventoryMode>(() => classMode(selectedClassTitle.value))
const gridMode = computed<InventoryMode>(() => {
  const found = filterClasses.value.find((item) => item.value === filterClass.value)
  return classMode(found?.title)
})

const modeFields = computed(() => ({
  brand: mode.value !== 'services',
  material: mode.value !== 'services',
  model: mode.value !== 'services',
  color: mode.value !== 'services',
  size: mode.value === 'frame' || mode.value === 'else' || mode.value === 'standard',
  bridge: mode.value === 'frame' || mode.value === 'standard',
  temple: mode.value === 'frame' || mode.value === 'standard',
  sphere: mode.value === 'lens' || mode.value === 'contactLens' || mode.value === 'standard',
  cylinder: mode.value === 'lens' || mode.value === 'contactLens' || mode.value === 'standard',
  diameter: mode.value === 'lens' || mode.value === 'contactLens' || mode.value === 'standard',
  baseCurve: mode.value === 'contactLens' || mode.value === 'standard',
}))

const classOptions = computed(() =>
  classes.value.filter((item) => item.parent === form.departmentCode))
const categoryOptions = computed(() =>
  categories.value.filter((item) => item.parent === `${form.departmentCode}/${form.classCode}`))

watch(() => form.departmentCode, (next, previous) => {
  if (dialogOpen.value && previous && next !== previous) {
    form.classCode = ''
    form.categoryCode = ''
  }
})
watch(() => form.classCode, (next, previous) => {
  if (dialogOpen.value && previous && next !== previous) form.categoryCode = ''
})

watch(filterDepartment, (next, previous) => {
  if (previous && next !== previous) {
    filterClass.value = ''
    filterCategory.value = ''
  }
})
watch(filterClass, (next, previous) => {
  if (previous && next !== previous) filterCategory.value = ''
})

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
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="inventory-coding-dialog"]')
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
          departmentCode: filterDepartment.value || undefined,
          classCode: filterClass.value || undefined,
          categoryCode: filterCategory.value || undefined,
          supplierCode: filterSupplier.value || undefined,
          brandCode: filterBrand.value || undefined,
          model: filterModel.value.trim() || undefined,
        },
      },
    }))
    items.value = result.items as InventoryRow[]
    total.value = Number(result.totalCount ?? 0)
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

const filtersVersion = ref(0)
function applyFilters(): void {
  pagination.value.page = 1
  filtersVersion.value += 1
}

function onGridFetch(params: {
  page: number
  pageSize: number
  sortKey: string | null
  sortDirection: 'asc' | 'desc'
}): void {
  pagination.value = {
    page: params.page,
    pageSize: params.pageSize,
    sortKey: params.sortKey,
    sortDirection: params.sortDirection,
  }
  void load()
}

let optionsPromise: Promise<void> | null = null
function loadOptions(): Promise<void> {
  if (departments.value.length) return Promise.resolve()
  if (optionsPromise) return optionsPromise
  optionsLoading.value = true
  optionsPromise = (async () => {
    try {
      const read = async (kind: 'Department' | 'Class' | 'Category' | 'Brand' | 'Material') => {
        const result = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
          params: { path: { kind }, query: { pageSize: 200 } },
        }))
        return result.items.map((item) => ({
          value: kind === 'Class' || kind === 'Category'
            ? item.key.split('/').at(-1) ?? item.key
            : item.key,
          title: item.name, parent: item.parent,
        })) as Option[]
      }
      const [departmentRows, classRows, categoryRows, brandRows, materialRows, supplierPage] = await Promise.all([
        read('Department'), read('Class'), read('Category'), read('Brand'), read('Material'),
        unwrap(await api.client.GET('/api/v1/admin/suppliers', {
          params: { query: { pageSize: 200 } },
        })),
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
      optionsPromise = null
    }
  })()
  return optionsPromise
}
onMounted(() => {
  void loadOptions()
  if (props.createOnMount) void openCreate()
})

function applyDetail(row: InventoryRow, prices: SkuPrices, detail: Record<string, unknown>): void {
  Object.assign(form, blankForm(), {
    sku: row.sku,
    name: (detail.name as string | null) ?? '',
    departmentCode: row.departmentCode,
    classCode: row.classCode,
    categoryCode: row.categoryCode,
    supplierCode: row.supplierCode,
    brandCode: row.brandCode,
    materialCode: row.materialCode ?? '',
    model: row.model ?? '',
    color: row.color ?? '',
    size: row.size ?? '',
    bridge: row.bridge ?? 0,
    temple: row.temple ?? 0,
    sphere: row.sphere ?? 0,
    cylinder: row.cylinder ?? 0,
    diameter: row.diameter ?? 0,
    baseCurve: row.baseCurve ?? 0,
    remarks: (detail.remarks as string | null) ?? '',
    reorderLevel: Number(detail.reorderLevel ?? 0),
    reorderQty: Number(detail.reorderQty ?? 0),
    lotTracked: Boolean(detail.lotTracked),
    retailPriceFlag: Boolean(detail.retailPriceFlag),
    wholesalePriceFlag: Boolean(detail.wholesalePriceFlag),
    retailPrice: Number(prices.retailPrice ?? 0),
    leastSellingPrice: Number(prices.leastSellingPrice ?? 0),
    retailMarkdownAmount: Number(prices.retailMarkdownAmount ?? 0),
  })
}

async function openEdit(row: InventoryRow): Promise<void> {
  error.value = null
  notice.value = null
  loading.value = true
  try {
    await loadOptions()
    const [detail, prices] = await Promise.all([
      unwrap(await api.client.GET('/api/v1/admin/skus/{sku}', {
        params: { path: { sku: row.sku } },
      })),
      unwrap(await api.client.GET('/api/v1/admin/skus/{sku}/prices', {
        params: { path: { sku: row.sku } },
      })),
    ])
    selected.value = row
    creating.value = false
    applyDetail(row, prices as SkuPrices, detail as Record<string, unknown>)
    dialogOpen.value = true
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

async function openCreate(): Promise<void> {
  error.value = null
  notice.value = null
  selected.value = null
  creating.value = true
  Object.assign(form, blankForm())
  await loadOptions()
  dialogOpen.value = true
}

async function generateSku(): Promise<void> {
  error.value = null
  try {
    const result = await unwrap(await api.client.POST('/api/v1/admin/skus/generate'))
    form.sku = result.sku
  } catch (caught) {
    handleError(caught)
  }
}

function inventoryPayload() {
  return {
    name: form.name,
    departmentCode: form.departmentCode,
    classCode: form.classCode,
    categoryCode: form.categoryCode,
    supplierCode: form.supplierCode,
    brandCode: form.brandCode,
    materialCode: form.materialCode || null,
    lotTracked: form.lotTracked,
    retailPriceFlag: form.retailPriceFlag,
    wholesalePriceFlag: form.wholesalePriceFlag,
    model: form.model || null,
    color: form.color || null,
    size: form.size || null,
    bridge: Number(form.bridge || 0),
    temple: Number(form.temple || 0),
    sphere: Number(form.sphere || 0),
    cylinder: Number(form.cylinder || 0),
    diameter: Number(form.diameter || 0),
    baseCurve: Number(form.baseCurve || 0),
    remarks: form.remarks || null,
    reorderLevel: Number(form.reorderLevel || 0),
    reorderQty: Number(form.reorderQty || 0),
    reason: 'inventory coding edit',
  }
}

async function save(): Promise<void> {
  if (!creating.value && !selected.value) return
  let sku = creating.value ? form.sku.trim() : selected.value!.sku
  if (creating.value && !sku && !window.confirm(
    'No SKU. Would you like xOpti to generate one for you?',
  )) return

  saving.value = true
  error.value = null
  notice.value = null
  try {
    if (creating.value && !sku) {
      const generated = await unwrap(await api.client.POST('/api/v1/admin/skus/generate'))
      sku = generated.sku
      form.sku = sku
    }
    const body = {
      ...inventoryPayload(),
      name: form.name.trim() || form.model.trim() || sku,
    }
    if (creating.value) {
      await unwrap(await api.client.POST('/api/v1/admin/skus', {
        body: { ...body, sku },
      }))
    } else {
      await unwrap(await api.client.PUT('/api/v1/admin/skus/{sku}', {
        params: { path: { sku } },
        body,
      }))
    }
    await unwrap(await api.client.PUT('/api/v1/admin/skus/{sku}/prices', {
      params: { path: { sku } },
      body: {
        retailPrice: Number(form.retailPrice || 0),
        leastSellingPrice: Number(form.leastSellingPrice || 0),
        retailMarkdownAmount: Number(form.retailMarkdownAmount || 0),
        retailMarkdownPercent: 0,
        suggestedRetailPrice: 0,
        gradeA: 0, gradeB: 0, gradeC: 0,
        reason: creating.value ? 'inventory coding create' : 'inventory coding edit',
      },
    }))
    notice.value = `SKU ${sku} ${creating.value ? 'created' : 'saved'}.`
    dialogOpen.value = false
    if (!props.dialogOnly) await load()
  } catch (caught) {
    handleError(caught)
  } finally {
    saving.value = false
  }
}

function askRetire(): void {
  retireReason.value = 'Retired via inventory coding'
  retireOpen.value = true
}

async function retire(): Promise<void> {
  if (!selected.value) return
  saving.value = true
  error.value = null
  notice.value = null
  try {
    await unwrap(await api.client.POST('/api/v1/admin/skus/{sku}/retire', {
      params: { path: { sku: selected.value.sku } },
      body: { reason: retireReason.value, confirmOnHand: false },
    }))
    notice.value = `SKU ${selected.value.sku} retired.`
    retireOpen.value = false
    dialogOpen.value = false
    if (!props.dialogOnly) await load()
  } catch (caught) {
    handleError(caught)
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <div data-testid="inventory-coding-page">
    <AppChatBubble v-if="!props.dialogOnly && error" :message="error" tone="error" test-id="inventory-coding-error" @dismiss="error = null" />
    <AppChatBubble v-if="!props.dialogOnly && notice" :message="notice" tone="success" test-id="inventory-coding-notice" @dismiss="notice = null" />

    <DataGridPanel
      v-if="!props.dialogOnly"
      view-id="inventory-coding"
      :columns="columns"
      :items="items"
      :total="total"
      v-model:search="search"
      :loading="loading"
      :page-reset-key="filtersVersion"
      hide-search
      :item-key="'sku'"
      link-key="sku"
      row-test-id-prefix="inventory-coding-row-"
      empty-text="No inventory items."
      search-label="Search inventory"
      data-testid="inventory-coding-grid"
      @fetch="onGridFetch"
      @open="openEdit($event as unknown as InventoryRow)"
    >
      <template #filters>
        <v-select v-model="filterDepartment" :items="departments" item-title="title" item-value="value"
          label="Department" clearable density="compact" hide-details data-testid="inventory-filter-department" />
        <v-select v-model="filterClass" :items="filterClasses" item-title="title" item-value="value"
          label="Class" clearable density="compact" hide-details data-testid="inventory-filter-class" />
        <v-select v-model="filterCategory" :items="filterCategories" item-title="title" item-value="value"
          label="Category" clearable density="compact" hide-details data-testid="inventory-filter-category" />
        <v-select v-model="filterSupplier" :items="suppliers" item-title="title" item-value="value"
          label="Supplier" clearable density="compact" hide-details data-testid="inventory-filter-supplier" />
        <v-select v-model="filterBrand" :items="brands" item-title="title" item-value="value"
          label="Brand" clearable density="compact" hide-details data-testid="inventory-filter-brand" />
        <v-text-field v-model="filterModel" label="Model/Style" density="compact" clearable hide-details
          data-testid="inventory-filter-model" @keyup.enter="applyFilters" />
      </template>
      <template #filter-actions>
        <v-btn color="primary" prepend-icon="mdi-magnify" data-testid="inventory-filter-search"
          @click="applyFilters">Search</v-btn>
      </template>
      <template #toolbar-actions>
        <v-btn color="primary" prepend-icon="mdi-plus" data-testid="inventory-create-open"
          @click="openCreate">NEW INVENTORY</v-btn>
      </template>
    </DataGridPanel>

    <v-dialog v-model="dialogOpen" max-width="min(100%, 860px)" scrollable>
      <v-card rounded="xl" elevation="6" data-testid="inventory-coding-dialog">
        <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
          <v-icon icon="mdi-package-variant-closed" />
          <span>{{ creating ? 'New Inventory' : selected ? `SKU ${selected.sku}` : 'Inventory' }}</span>
          <v-spacer />
          <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
            data-testid="inventory-coding-close" @click="dialogOpen = false" />
        </v-card-title>

        <v-card-text>
          <v-alert v-if="error" type="error" variant="tonal" class="mb-4">{{ error }}</v-alert>

          <v-row dense>
            <v-col cols="12" md="4">
              <v-select v-model="form.departmentCode" :items="departments" item-title="title" item-value="value"
                label="Department" :loading="optionsLoading" data-testid="inventory-coding-department" />
              <v-select v-model="form.classCode" :items="classOptions" item-title="title" item-value="value"
                label="Class" :loading="optionsLoading" data-testid="inventory-coding-class" />
              <v-select v-model="form.categoryCode" :items="categoryOptions" item-title="title" item-value="value"
                label="Category" :loading="optionsLoading" data-testid="inventory-coding-category" />
              <v-select v-model="form.supplierCode" :items="suppliers" item-title="title" item-value="value"
                label="Supplier" :loading="optionsLoading" data-testid="inventory-coding-supplier" />
              <v-select v-model="form.brandCode" :items="brands" item-title="title" item-value="value"
                label="Brand" :loading="optionsLoading" :disabled="!modeFields.brand" data-testid="inventory-coding-brand" />
              <v-text-field v-model="form.model" :label="mode === 'lens' || mode === 'contactLens' ? 'Lens Style' : 'Model'"
                :disabled="!modeFields.model" data-testid="inventory-coding-model" />
              <v-select v-model="form.materialCode" :items="materials" item-title="title" item-value="value"
                label="Material" :loading="optionsLoading" :disabled="!modeFields.material"
                data-testid="inventory-coding-material" />
            </v-col>

            <v-col cols="12" md="4">
              <v-text-field v-model="form.color" label="Color" :disabled="!modeFields.color"
                data-testid="inventory-coding-color" />
              <v-text-field v-model="form.size" :label="mode === 'frame' ? 'Eye Size' : 'Size'"
                :disabled="!modeFields.size" data-testid="inventory-coding-size" />
              <v-text-field v-model.number="form.bridge" label="Bridge" type="number" :disabled="!modeFields.bridge"
                data-testid="inventory-coding-bridge" />
              <v-text-field v-model.number="form.temple" label="Temple" type="number" :disabled="!modeFields.temple"
                data-testid="inventory-coding-temple" />
              <v-text-field v-model.number="form.sphere" label="Sphere" type="number" step="0.01"
                :disabled="!modeFields.sphere" data-testid="inventory-coding-sphere" />
              <v-text-field v-model.number="form.cylinder" label="Cylinder" type="number" step="0.01"
                :disabled="!modeFields.cylinder" data-testid="inventory-coding-cylinder" />
              <v-text-field v-model.number="form.diameter" label="Diameter" type="number" step="0.01"
                :disabled="!modeFields.diameter" data-testid="inventory-coding-diameter" />
              <v-text-field v-model.number="form.baseCurve" label="Base Curve" type="number" step="0.01"
                :disabled="!modeFields.baseCurve" data-testid="inventory-coding-base-curve" />
            </v-col>

            <v-col cols="12" md="4">
              <v-text-field v-model="form.sku" label="SKU" maxlength="13" :disabled="!creating"
                data-testid="inventory-coding-sku">
                <template v-if="creating" #append-inner>
                  <v-tooltip location="top" text="Generate SKU">
                    <template #activator="{ props: tooltipProps }">
                      <v-btn v-bind="tooltipProps" icon="mdi-barcode-scan" variant="text" density="compact"
                        aria-label="Generate SKU" data-testid="inventory-coding-generate-sku"
                        :loading="saving" @click.stop="generateSku" />
                    </template>
                  </v-tooltip>
                </template>
              </v-text-field>
              <v-textarea v-model="form.remarks" label="Remarks" class="inventory-remarks" data-testid="inventory-coding-remarks" />
              <v-text-field v-model.number="form.retailPrice" label="Retail Price" type="number" step="0.01" />
              <v-text-field v-model.number="form.retailMarkdownAmount" label="Markdown ($)" type="number" step="0.01" />
              <v-text-field v-model.number="form.leastSellingPrice" label="Least Selling Price" type="number" step="0.01" />
              <v-text-field v-model.number="form.reorderLevel" label="Reorder Level" type="number" />
              <v-text-field v-model.number="form.reorderQty" label="Reorder Qty" type="number" />
            </v-col>
          </v-row>
        </v-card-text>

        <v-card-actions>
          <v-btn v-if="!creating" color="error" variant="text" class="mr-auto" prepend-icon="mdi-delete-outline"
            data-testid="inventory-coding-retire" @click="askRetire">Retire</v-btn>
          <v-spacer />
          <v-btn variant="text" data-testid="inventory-coding-cancel" @click="dialogOpen = false">Close</v-btn>
          <v-btn color="primary" :loading="saving" data-testid="inventory-coding-save" @click="save">
            {{ creating ? 'Create' : 'Save' }}
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="retireOpen" max-width="min(100%, 460px)">
      <v-card rounded="xl" elevation="6" data-testid="inventory-coding-retire-dialog">
        <v-card-title>Retire SKU {{ selected?.sku }}</v-card-title>
        <v-card-text>
          Retirement hides the SKU from selection. Existing transactions remain intact.
          <v-text-field v-model="retireReason" label="Reason" class="mt-3" data-testid="inventory-coding-retire-reason" />
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" @click="retireOpen = false">Cancel</v-btn>
          <v-btn color="error" :loading="saving" data-testid="inventory-coding-retire-confirm" @click="retire">Retire</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>
  </div>
</template>

<style scoped>
[data-testid="inventory-coding-dialog"] :deep(input[type="number"]) {
  appearance: textfield;
  -moz-appearance: textfield;
}

[data-testid="inventory-coding-dialog"] :deep(input[type="number"]::-webkit-inner-spin-button),
[data-testid="inventory-coding-dialog"] :deep(input[type="number"]::-webkit-outer-spin-button) {
  -webkit-appearance: none;
  margin: 0;
}

.inventory-remarks :deep(.v-field) {
  height: 134px;
}

.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
