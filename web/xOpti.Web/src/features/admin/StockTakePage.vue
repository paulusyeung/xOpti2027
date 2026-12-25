<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { api } from '@/api/client'
import { appErrorFromResponse, AppError } from '@/api/problems'
import { useDialogDrag } from '@/composables/useDialogDrag'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface Worksheet {
  id: number
  name: string
  status: number
  statusText: string
  dateOfCreation: string | null
  dateOfUpdate: string | null
  dateOfPurge: string | null
  rowCount: number
}

interface WorksheetRow {
  sku: string
  department: string
  classCode: string
  class: string
  category: string
  supplier: string
  brand: string
  model: string
  color: string
  size: string
  bridge: number | null
  temple: number | null
  sphere: number | null
  cylinder: number | null
  baseCurve: number | null
  diameter: number | null
  material: string
  retailPrice: number
  computerQty: number
  physicalQty: number | null
  diffQty: number | null
  averageCost: number
}

interface WorksheetPage {
  headerId: number
  name: string
  status: number
  statusText: string
  totalRows: number
  skip: number
  rows: WorksheetRow[]
}

interface ImportError {
  row: number
  sku: string
  qty: number
  status: number
  reason: string
}

interface ImportSelectResult {
  headerId: number
  totalLines: number
  accepted: number
  rejected: number
  errors: ImportError[]
}

interface ImportWriteResult {
  headerId: number
  appliedRows: number
  totalCounted: number
}

interface FilterOption { code: string; name: string }
type Mode = 'idle' | 'open' | 'edit' | 'import' | 'print'

const STATUS_LABELS: Record<number, string> = {
  0: 'Empty', 1: 'Edit', 2: 'Printed', 3: 'Updated', 4: 'Deleted',
}

const SUCCESS_REASON = 'stock take worksheet'

const mode = ref<Mode>('idle')
const worksheet = ref<Worksheet | null>(null)
const rows = ref<WorksheetRow[]>([])
const totalRows = ref(0)
const PAGE_SIZE_OPTIONS = [10, 25, 50, 100]
const WORKSHEET_PAGE_SIZE_KEY = 'xopti.stock-take.worksheet-page-size'
const OPEN_PAGE_SIZE_KEY = 'xopti.stock-take.open-page-size'

function loadPageSize(key: string, fallback: number): number {
  try {
    const value = Number(localStorage.getItem(key))
    return PAGE_SIZE_OPTIONS.includes(value) ? value : fallback
  } catch {
    return fallback
  }
}

function persistPageSize(key: string, value: number): void {
  try {
    localStorage.setItem(key, String(value))
  } catch {
    // A blocked or full localStorage must not break the page.
  }
}

const worksheetPage = ref(1)
const worksheetPageSize = ref(loadPageSize(WORKSHEET_PAGE_SIZE_KEY, 50))
watch(worksheetPageSize, (value) => persistPageSize(WORKSHEET_PAGE_SIZE_KEY, value))
const pageSize = computed(() => worksheetPageSize.value)
const skip = computed(() => (worksheetPage.value - 1) * worksheetPageSize.value)
const findBy = ref<'sku' | 'model'>('sku')
const findText = ref('')
const showDiffOnly = ref(false)
const activeSearch = ref<{ text: string; findBy: 'sku' | 'model' } | null>(null)
const busy = ref(false)
const forbidden = ref(false)
const error = ref<string | null>(null)
const notice = ref<string | null>(null)

const addOpen = ref(false)
const newName = ref('')
const addFilterOpen = ref(false)
const addDrag = useDialogDrag()
const filterFields = [
  { key: 'department', cascade: 'department', option: 'department', label: 'Department' },
  { key: 'class', cascade: 'class', option: 'class', label: 'Class' },
  { key: 'category', cascade: 'category', option: 'category', label: 'Category' },
  { key: 'supplier', cascade: 'supplier', option: 'supplier', label: 'Supplier' },
  { key: 'brand', cascade: 'brand', option: 'brand', label: 'Brand' },
] as const
const cascade = reactive({
  department: true, class: true,
  category: true, supplier: true, brand: true,
})
const addFilter = reactive({
  department: '', class: '', category: '', supplier: '', brand: '',
})
const options = reactive<Record<string, FilterOption[]>>({
  department: [], class: [], category: [], supplier: [], brand: [],
})

const openDialog = ref(false)
const openDrag = useDialogDrag()
const worksheets = ref<Worksheet[]>([])
const openTotal = ref(0)
const openPage = ref(1)
const openPageSize = ref(loadPageSize(OPEN_PAGE_SIZE_KEY, 25))
watch(openPageSize, (value) => persistPageSize(OPEN_PAGE_SIZE_KEY, value))
const openSearch = ref('')
const openSortBy = ref('name')
const openSortDirection = ref<'asc' | 'desc'>('asc')
const openLoadingList = ref(false)
const loadingRowId = ref<number | null>(null)

const OPEN_HEADERS = [
  { key: 'id', title: 'ID', minWidth: '70px', sortable: true },
  { key: 'name', title: 'Description', minWidth: '180px', sortable: true },
  { key: 'dateOfCreation', title: 'Created On', minWidth: '115px', sortable: true },
  { key: 'dateOfUpdate', title: 'Updated On', minWidth: '115px', sortable: true },
  { key: 'dateOfPurge', title: 'Deleted On', minWidth: '115px', sortable: true },
  { key: 'statusText', title: 'Status', minWidth: '90px', sortable: true },
  { key: 'rowCount', title: 'Rows', minWidth: '80px', sortable: true, align: 'end' as const },
]

const deleteDialog = ref(false)
const deleteDrag = useDialogDrag()
const updateDialog = ref(false)
const updateDrag = useDialogDrag()

const importErrors = ref<ImportError[]>([])
const importResult = ref<ImportSelectResult | null>(null)
const importWriteResult = ref<ImportWriteResult | null>(null)
const fileInput = ref<HTMLInputElement | null>(null)
const errorReportOpen = ref(false)
const errorReportDrag = useDialogDrag()

const printMenuOpen = ref(false)
const reportKind = ref<'workbook' | 'journal' | 'exceptional'>('workbook')

const isTerminal = computed(() => worksheet.value !== null
  && (worksheet.value.status === 3 || worksheet.value.status === 4))
const isEditable = computed(() => mode.value === 'edit' && !isTerminal.value)
const canAdd = computed(() => mode.value === 'idle')
const canOpen = computed(() => mode.value === 'idle' || worksheet.value !== null)
const canImport = computed(() => worksheet.value !== null && !isTerminal.value)
const canEdit = computed(() => worksheet.value !== null
  && !isTerminal.value && mode.value !== 'edit')
const canClose = computed(() => worksheet.value !== null && mode.value !== 'idle')
const canDelete = computed(() => worksheet.value !== null
  && !isTerminal.value && mode.value !== 'edit')
const canPrint = computed(() => worksheet.value !== null && mode.value !== 'idle')
const canUpdate = computed(() => worksheet.value !== null
  && !isTerminal.value && mode.value !== 'edit')

const FROZEN_COLUMNS = [
  { key: 'computerQty', width: 60 },
  { key: 'physicalQty', width: 100 },
  { key: 'diffQty', width: 100 },
] as const

const GRID_COLUMN_WIDTHS = [
  110, 100, 120, 160, 130, 140, 70, 60, 60, 60, 60, 60, 65, 65, 100, // 0-14
  60, 100, 100, // 15-17
] as const

function frozenStyle(index: number): Record<string, string> {
  const width = FROZEN_COLUMNS[index].width
  const right = FROZEN_COLUMNS.slice(index + 1)
    .reduce((sum, column) => sum + column.width, 0)
  return { right: `${right}px`, width: `${width}px`, minWidth: `${width}px` }
}

async function getJson<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await api.request(path, {
    ...init, headers: { Accept: 'application/json', ...(init?.headers ?? {}) },
  })
  if (!response.ok) throw await appErrorFromResponse(response, null)
  return await response.json() as T
}

async function postJson<T>(path: string, body: unknown, method = 'POST'): Promise<T> {
  return await getJson<T>(path, {
    method,
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  })
}

function handleError(caught: unknown, fallback: string): void {
  if (caught instanceof AppError) {
    forbidden.value = caught.kind === 'authorization' || caught.kind === 'unauthenticated'
    error.value = Object.values(caught.fieldErrors)[0]?.[0] ?? caught.userMessage
  } else {
    error.value = fallback
  }
}

function display(value: number | null | undefined): string {
  return value === null || value === undefined ? '' : String(value)
}

async function loadRows(): Promise<void> {
  const current = worksheet.value
  if (!current) return
  const params = new URLSearchParams({
    skip: String(skip.value), take: String(pageSize.value),
    diffOnly: String(showDiffOnly.value),
  })
  if (activeSearch.value) {
    params.set('search', activeSearch.value.text)
    params.set('findBy', activeSearch.value.findBy)
  }
  const page = await getJson<WorksheetPage>(
    `/api/v1/inventory/stock-takes/worksheets/${current.id}?${params}`)
  rows.value = page.rows
  totalRows.value = page.totalRows
  worksheet.value = { ...current, status: page.status, statusText: page.statusText }
}

async function refreshWorksheets(): Promise<void> {
  openLoadingList.value = true
  try {
    const params = new URLSearchParams({
      page: String(openPage.value),
      pageSize: String(openPageSize.value),
      sortBy: sortKeyFor(openSortBy.value),
      sortDirection: openSortDirection.value,
    })
    if (openSearch.value.trim()) params.set('search', openSearch.value.trim())
    const result = await getJson<{ items: Worksheet[]; total: number }>(
      `/api/v1/inventory/stock-takes/worksheets?${params}`)
    worksheets.value = result.items
    openTotal.value = result.total
  } catch (caught) {
    handleError(caught, 'The worksheet list could not be loaded.')
  } finally {
    openLoadingList.value = false
  }
}

function sortKeyFor(key: string): string {
  if (key === 'statusText') return 'status'
  if (key === 'rowCount') return 'rows'
  return key
}

function toggleOpenSort(key: string): void {
  if (openSortBy.value === key) {
    openSortDirection.value = openSortDirection.value === 'asc' ? 'desc' : 'asc'
  } else {
    openSortBy.value = key
    openSortDirection.value = 'asc'
  }
  openPage.value = 1
  void refreshWorksheets()
}

function filterQuery(kind: string): string {
  const params = new URLSearchParams()
  if (kind !== 'department' && addFilter.department) {
    params.set('department', addFilter.department)
  }
  if (kind === 'category' || kind === 'supplier' || kind === 'brand') {
    if (addFilter.class) params.set('class', addFilter.class)
  }
  if ((kind === 'supplier' || kind === 'brand') && addFilter.category) {
    params.set('category', addFilter.category)
  }
  if (kind === 'brand' && addFilter.supplier) {
    params.set('supplier', addFilter.supplier)
  }
  const query = params.toString()
  return query ? `?${query}` : ''
}

async function loadFilterOptions(): Promise<void> {
  const kinds = ['department', 'class', 'category', 'supplier', 'brand'] as const
  const results = await Promise.allSettled(kinds.map((kind) =>
    getJson<FilterOption[]>(
      `/api/v1/inventory/stock-takes/worksheets/filters/${kind}${filterQuery(kind)}`)))
  let firstError: unknown = null
  results.forEach((result, index) => {
    if (result.status === 'fulfilled') {
      options[kinds[index]] = result.value
    } else {
      options[kinds[index]] = []
      firstError ??= result.reason
    }
  })
  if (firstError !== null) {
    handleError(firstError, 'The filter options could not be loaded.')
  }
}

function handleFilterValue(key: keyof typeof addFilter, value: unknown): void {
  addFilter[key] = typeof value === 'string' ? value : ''
  if (key === 'brand') return
  onFilterChange(key)
}

function onFilterChange(level: 'department' | 'class' | 'category' | 'supplier'): void {
  if (level === 'department') {
    addFilter.class = ''
    addFilter.category = ''
    addFilter.supplier = ''
    addFilter.brand = ''
  } else if (level === 'class') {
    addFilter.category = ''
    addFilter.supplier = ''
    addFilter.brand = ''
  } else if (level === 'category') {
    addFilter.supplier = ''
    addFilter.brand = ''
  } else if (level === 'supplier') {
    addFilter.brand = ''
  }
  void loadFilterOptions()
}

// ---- toolbar ------------------------------------------------------------

function openAdd(): void {
  error.value = null
  notice.value = null
  newName.value = ''
  addDrag.reset()
  addOpen.value = true
}

function openAddSku(): void {
  error.value = null
  addDrag.reset()
  addFilterOpen.value = true
  void loadFilterOptions()
}

async function createWorksheet(name: string): Promise<void> {
  busy.value = true
  error.value = null
  try {
    const created = await postJson<Worksheet>('/api/v1/inventory/stock-takes/worksheets', {
      name: name.trim(), reason: SUCCESS_REASON,
    })
    addOpen.value = false
    worksheet.value = created
    mode.value = 'open'
    worksheetPage.value = 1
    activeSearch.value = null
    findText.value = ''
    await loadRows()
    notice.value = `Worksheet ${created.id} - ${created.name} created.`
  } catch (caught) {
    handleError(caught, 'The worksheet could not be added.')
  } finally {
    busy.value = false
  }
}

function openOpenDialog(): void {
  error.value = null
  notice.value = null
  openDrag.reset()
  openDialog.value = true
  void refreshWorksheets()
}

async function chooseWorksheet(item: Worksheet): Promise<void> {
  if (loadingRowId.value !== null) return
  loadingRowId.value = item.id
  error.value = null
  try {
    worksheet.value = item
    mode.value = 'open'
    worksheetPage.value = 1
    activeSearch.value = null
    findText.value = ''
    await loadRows()
    openDialog.value = false
    notice.value = `Worksheet: ${item.name} · ${STATUS_LABELS[item.status] ?? 'Empty'}`
  } catch (caught) {
    handleError(caught, 'The worksheet could not be loaded.')
  } finally {
    loadingRowId.value = null
  }
}

function openImport(): void {
  if (!worksheet.value) return
  error.value = null
  importResult.value = null
  importWriteResult.value = null
  importErrors.value = []
  mode.value = 'import'
  void getJson<ImportError[]>(
    `/api/v1/inventory/stock-takes/worksheets/${worksheet.value.id}/import/errors`)
    .then((errors) => { importErrors.value = errors })
    .catch(() => { importErrors.value = [] })
}

function onFileSelected(event: Event): void {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  if (file) void selectImportFile(file)
}

function readFileText(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve(String(reader.result ?? ''))
    reader.onerror = () => reject(reader.error)
    reader.readAsText(file)
  })
}

async function selectImportFile(file: File): Promise<void> {
  const current = worksheet.value
  if (!current) return
  busy.value = true
  error.value = null
  try {
    const content = await readFileText(file)
    importResult.value = await postJson<ImportSelectResult>(
      `/api/v1/inventory/stock-takes/worksheets/${current.id}/import/select`,
      { fileName: file.name, content, reason: SUCCESS_REASON })
    importErrors.value = importResult.value.errors
    importWriteResult.value = null
  } catch (caught) {
    handleError(caught, 'The import file could not be read.')
  } finally {
    busy.value = false
    if (fileInput.value) fileInput.value.value = ''
  }
}

async function writeImport(): Promise<void> {
  const current = worksheet.value
  if (!current) return
  busy.value = true
  error.value = null
  try {
    importWriteResult.value = await postJson<ImportWriteResult>(
      `/api/v1/inventory/stock-takes/worksheets/${current.id}/import/write`,
      { reason: SUCCESS_REASON })
    importErrors.value = []
    importResult.value = null
    worksheetPage.value = 1
    await loadRows()
    notice.value = `Applied ${importWriteResult.value.appliedRows} SKU(s), `
      + `${importWriteResult.value.totalCounted} unit(s) counted.`
  } catch (caught) {
    handleError(caught, 'The import counts could not be written.')
  } finally {
    busy.value = false
  }
}

async function startEdit(): Promise<void> {
  const current = worksheet.value
  if (!current) return
  busy.value = true
  error.value = null
  try {
    const updated = await postJson<Worksheet>(
      `/api/v1/inventory/stock-takes/worksheets/${current.id}/status`,
      { status: 1, reason: SUCCESS_REASON })
    worksheet.value = updated
    mode.value = 'edit'
    notice.value = `Editing worksheet ${updated.name}.`
  } catch (caught) {
    handleError(caught, 'The worksheet could not be opened for editing.')
  } finally {
    busy.value = false
  }
}

async function setCount(row: WorksheetRow, value: unknown): Promise<void> {
  const current = worksheet.value
  if (!current) return
  const qty = Number(value)
  if (!Number.isFinite(qty) || qty < 0) return
  try {
    const updated = await postJson<WorksheetRow>(
      `/api/v1/inventory/stock-takes/worksheets/${current.id}/counts`,
      { sku: row.sku, physicalQty: qty, reason: SUCCESS_REASON }, 'PATCH')
    Object.assign(row, updated)
    error.value = null
  } catch (caught) {
    handleError(caught, 'The count could not be saved.')
  }
}

function closeWorksheet(): void {
  worksheet.value = null
  rows.value = []
  totalRows.value = 0
  worksheetPage.value = 1
  activeSearch.value = null
  findText.value = ''
  importResult.value = null
  importWriteResult.value = null
  importErrors.value = []
  mode.value = 'idle'
  notice.value = 'Worksheet: Empty'
  error.value = null
}

function openDelete(): void {
  deleteDrag.reset()
  deleteDialog.value = true
}

async function confirmDelete(): Promise<void> {
  const current = worksheet.value
  if (!current) return
  busy.value = true
  error.value = null
  try {
    await postJson<Worksheet>(
      `/api/v1/inventory/stock-takes/worksheets/${current.id}/status`,
      { status: 4, reason: SUCCESS_REASON })
    deleteDialog.value = false
    closeWorksheet()
    notice.value = `Worksheet ${current.id} deleted.`
  } catch (caught) {
    handleError(caught, 'The worksheet could not be deleted.')
  } finally {
    busy.value = false
  }
}

function printReport(kind: 'workbook' | 'journal' | 'exceptional'): void {
  const current = worksheet.value
  if (!current) return
  printMenuOpen.value = false
  reportKind.value = kind
  window.open(
    `/api/v1/inventory/stock-takes/worksheets/${current.id}/preview?report=${kind}`,
    '_blank')
  if (!isTerminal.value) {
    void postJson<Worksheet>(
      `/api/v1/inventory/stock-takes/worksheets/${current.id}/status`,
      { status: 2, reason: SUCCESS_REASON })
      .then((updated) => {
        worksheet.value = updated
        notice.value = `${kind === 'workbook' ? 'Work Book' : kind === 'journal' ? 'Journal' : 'Exceptional'} `
          + `report opened · status ${updated.statusText}.`
      })
      .catch((caught) => handleError(caught, 'The report could not be generated.'))
  }
}

function openUpdate(): void {
  updateDrag.reset()
  updateDialog.value = true
}

async function confirmUpdate(): Promise<void> {
  const current = worksheet.value
  if (!current) return
  busy.value = true
  error.value = null
  try {
    const result = await postJson<{ txNumber: string; varianceRows: number; totalDifference: number }>(
      `/api/v1/inventory/stock-takes/worksheets/${current.id}/update`,
      { reason: SUCCESS_REASON })
    updateDialog.value = false
    closeWorksheet()
    notice.value = `Updated as ${result.txNumber} (${result.varianceRows} variance row(s)).`
  } catch (caught) {
    handleError(caught, 'The worksheet could not be updated.')
  } finally {
    busy.value = false
  }
}

function submitAdd(): void {
  if (!addOpen.value) return
  if (newName.value.trim()) void createWorksheet(newName.value)
  else error.value = 'Enter a name for the worksheet.'
}

async function cascadeAdd(): Promise<void> {
  const current = worksheet.value
  if (!current) return
  busy.value = true
  error.value = null
  try {
    const added = await postJson<{ added: number }>(
      `/api/v1/inventory/stock-takes/worksheets/${current.id}/skus`,
      {
        filter: {
          departmentCode: cascade.department ? addFilter.department || null : null,
          classCode: cascade.class ? addFilter.class || null : null,
          categoryCode: cascade.category ? addFilter.category || null : null,
          supplierCode: cascade.supplier ? addFilter.supplier || null : null,
          brandCode: cascade.brand ? addFilter.brand || null : null,
        },
        reason: SUCCESS_REASON,
      })
    addFilterOpen.value = false
    worksheetPage.value = 1
    activeSearch.value = null
    await loadRows()
    notice.value = `Added ${added.added} SKU(s) to the worksheet.`
  } catch (caught) {
    handleError(caught, 'The SKUs could not be added.')
  } finally {
    busy.value = false
  }
}

function lookupWizard(): void {
  if (!worksheet.value) return
  const text = findText.value.trim()
  activeSearch.value = text ? { text, findBy: findBy.value } : null
  worksheetPage.value = 1
  void loadRows().catch((caught) => handleError(caught, 'The lookup failed.'))
}

function loadWorksheetPage(): void {
  void loadRows().catch((caught) => handleError(caught, 'The worksheet could not be loaded.'))
}

onMounted(() => {
  void loadFilterOptions()
  void refreshWorksheets().catch(() => { worksheets.value = [] })
})
</script>

<template>
  <div class="stock-take-page" data-testid="stock-take-page">
    <div class="d-flex align-center flex-wrap ga-2 mb-4">
      <h1 class="text-h5">Stock Take</h1>
      <v-chip color="info" variant="tonal" data-testid="stock-take-status-chip">
        {{ worksheet ? `Worksheet: ${worksheet.name} · ${worksheet.statusText}` : 'Worksheet: Empty' }}
      </v-chip>
      <v-spacer />
    </div>

    <v-card variant="outlined" class="mb-4" data-testid="stock-take-toolbar">
      <v-card-text class="d-flex flex-wrap ga-2">
        <v-btn prepend-icon="mdi-file-plus-outline" variant="tonal" data-testid="stock-take-add"
          :disabled="!canAdd" @click="openAdd">Add</v-btn>
        <v-btn prepend-icon="mdi-folder-open-outline" variant="tonal" data-testid="stock-take-open"
          :disabled="!canOpen" @click="openOpenDialog">Open</v-btn>
        <v-btn prepend-icon="mdi-import" variant="tonal" data-testid="stock-take-import"
          :disabled="!canImport" @click="openImport">Import</v-btn>
        <v-btn prepend-icon="mdi-pencil-outline" variant="tonal" data-testid="stock-take-edit"
          :disabled="!canEdit" @click="startEdit">Edit</v-btn>
        <v-btn prepend-icon="mdi-close-box-outline" variant="tonal" data-testid="stock-take-close"
          :disabled="!canClose" @click="closeWorksheet">Close</v-btn>
        <v-btn prepend-icon="mdi-delete-outline" variant="tonal" color="error"
          data-testid="stock-take-delete" :disabled="!canDelete" @click="openDelete">Delete</v-btn>
        <v-menu v-model="printMenuOpen" location="bottom start">
          <template #activator="{ props: activatorProps }">
            <v-btn v-bind="activatorProps" prepend-icon="mdi-printer" variant="tonal"
              data-testid="stock-take-print" :disabled="!canPrint">Print</v-btn>
          </template>
          <v-list density="compact">
            <v-list-item data-testid="stock-take-print-workbook"
              @click="printReport('workbook')">
              <v-list-item-title>Work Book</v-list-item-title>
            </v-list-item>
            <v-list-item data-testid="stock-take-print-journal"
              @click="printReport('journal')">
              <v-list-item-title>Journal</v-list-item-title>
            </v-list-item>
            <v-list-item data-testid="stock-take-print-exceptional"
              @click="printReport('exceptional')">
              <v-list-item-title>Exceptional</v-list-item-title>
            </v-list-item>
          </v-list>
        </v-menu>
        <v-btn prepend-icon="mdi-database-arrow-up-outline" variant="tonal" color="success"
          data-testid="stock-take-update" :disabled="!canUpdate" @click="openUpdate">Update</v-btn>
      </v-card-text>
    </v-card>

    <v-alert v-if="forbidden" type="error" variant="tonal" class="mb-4" data-testid="stock-take-forbidden">
      You do not have permission to run stock takes.
    </v-alert>
    <AppChatBubble v-else-if="error" :message="error" tone="error" test-id="stock-take-error" @dismiss="error = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="info" test-id="stock-take-notice" @dismiss="notice = null" />

    <!-- Import panel (legacy pnlImportMenu) -->
    <v-card v-if="mode === 'import'" variant="outlined" class="mb-4" data-testid="stock-take-import-menu">
      <v-card-title>Import Data</v-card-title>
      <v-card-text>
        <div class="d-flex flex-wrap ga-2 align-center">
          <v-btn prepend-icon="mdi-file-document-outline" data-testid="stock-take-import-select"
            :loading="busy" @click="fileInput?.click()">Select File</v-btn>
          <input ref="fileInput" type="file" accept=".txt,.csv" class="d-none"
            data-testid="stock-take-import-file"
            @change="onFileSelected" />
          <v-btn prepend-icon="mdi-alert-circle-outline" variant="tonal"
            data-testid="stock-take-import-errors" @click="errorReportOpen = true">Print File</v-btn>
          <v-btn prepend-icon="mdi-content-save" color="primary"
            data-testid="stock-take-import-write" :disabled="!importResult || importResult.accepted === 0"
            :loading="busy" @click="writeImport">Write File</v-btn>
        </div>
        <div class="text-caption mt-2">
          Barcode scanner text files: one SKU per line followed by a comma; repeated SKUs are counted.
        </div>
        <v-alert v-if="importResult" type="info" variant="tonal" class="mt-3"
          data-testid="stock-take-import-result">
          {{ importResult.accepted }} accepted, {{ importResult.rejected }} rejected
          ({{ importResult.totalLines }} unique SKU(s)).
        </v-alert>
        <v-alert v-if="importWriteResult" type="success" variant="tonal" class="mt-3"
          data-testid="stock-take-import-write-result">
          Wrote {{ importWriteResult.appliedRows }} SKU(s),
          {{ importWriteResult.totalCounted }} unit(s) counted.
        </v-alert>
      </v-card-text>
    </v-card>

    <!-- Worksheet data (legacy fraWorksheetData + fraMiniTools) -->
    <v-card v-if="worksheet" variant="outlined" class="mb-4" data-testid="stock-take-worksheet">
      <v-card-text>
        <v-sheet variant="outlined" class="pa-3 mb-4" data-testid="stock-take-mini-tools">
          <div class="d-flex flex-wrap ga-6 align-center">
            <v-checkbox v-model="showDiffOnly" label="Show Diff Items Only" density="compact"
              hide-details data-testid="stock-take-diff-only"
              @update:model-value="() => { worksheetPage = 1; loadWorksheetPage() }" />
            <v-radio-group v-model="findBy" inline hide-details density="compact"
              class="find-by-group"
              :disabled="!isEditable">
              <v-radio label="Find SKU" value="sku" data-testid="stock-take-find-sku" />
              <v-radio label="Find Model" value="model" data-testid="stock-take-find-model" />
            </v-radio-group>
            <v-text-field v-model="findText" label="Search" density="compact" hide-details
              style="flex: 1 1 320px; max-width: 480px" data-testid="stock-take-find-text"
              :disabled="!isEditable" @keyup.enter="lookupWizard" />
            <v-btn prepend-icon="mdi-magnify" variant="tonal" data-testid="stock-take-lookup"
              :disabled="!isEditable" @click="lookupWizard">Lookup</v-btn>
            <v-btn prepend-icon="mdi-plus" variant="text"
              data-testid="stock-take-add-sku" :disabled="!isEditable"
              @click="openAddSku">Add New SKU</v-btn>
          </div>
        </v-sheet>

        <div class="stock-take-grid">
          <table class="stock-grid" data-testid="stock-take-lines">
            <colgroup>
              <col v-for="(width, index) in GRID_COLUMN_WIDTHS" :key="index"
                :style="{ width: `${width}px` }" />
            </colgroup>
            <thead>
              <tr>
                <th>Department</th>
                <th>Class</th>
                <th>Category</th>
                <th>Supplier</th>
                <th>Brand</th>
                <th>Model</th>
                <th>Color</th>
                <th>Size</th>
                <th>Bridge</th>
                <th>Temple</th>
                <th>Sphere</th>
                <th>Cylinder</th>
                <th>Base Curve</th>
                <th>Diameter</th>
                <th>SKU</th>
                <th class="frozen frozen-left-edge input-cell" :style="frozenStyle(0)">Computer Qty</th>
                <th class="frozen input-cell" :style="frozenStyle(1)">Stock Take Qty</th>
                <th class="frozen" :style="frozenStyle(2)">Difference</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in rows" :key="row.sku" :data-testid="`stock-take-row-${row.sku}`">
                <td class="cell-text">{{ row.department }}</td>
                <td class="cell-text">{{ row.class }}</td>
                <td class="cell-text">{{ row.category }}</td>
                <td class="cell-text">{{ row.supplier }}</td>
                <td class="cell-text">{{ row.brand }}</td>
                <td class="cell-text">{{ row.model }}</td>
                <td>{{ row.color }}</td>
                <td>{{ row.size }}</td>
                <td>{{ display(row.bridge) }}</td>
                <td>{{ display(row.temple) }}</td>
                <td>{{ display(row.sphere) }}</td>
                <td>{{ display(row.cylinder) }}</td>
                <td>{{ display(row.baseCurve) }}</td>
                <td>{{ display(row.diameter) }}</td>
                <td>{{ row.sku }}</td>
                <td class="frozen frozen-left-edge" :style="frozenStyle(0)">
                  {{ display(row.computerQty) }}
                </td>
                <td class="frozen qty-entry" :style="frozenStyle(1)">
                  <v-text-field v-model.number="row.physicalQty" type="number" min="0"
                    variant="outlined" density="compact" hide-details :readonly="!isEditable"
                    :data-testid="`stock-take-qty-${row.sku}`"
                    @update:model-value="setCount(row, $event)" />
                </td>
                <td class="frozen" :style="frozenStyle(2)">{{ display(row.diffQty) }}</td>
              </tr>
            </tbody>
          </table>
        </div>
        <div class="d-flex flex-wrap align-center ga-3 mt-3" data-testid="stock-take-pager">
          <v-select v-model="worksheetPageSize" :items="PAGE_SIZE_OPTIONS" density="compact"
            hide-details style="max-width: 100px" label="Rows"
            data-testid="stock-take-page-size"
            @update:model-value="() => { worksheetPage = 1; loadWorksheetPage() }" />
          <v-pagination v-model="worksheetPage"
            :length="Math.max(1, Math.ceil(totalRows / worksheetPageSize))"
            density="compact" size="small" data-testid="stock-take-pages"
            @update:model-value="loadWorksheetPage" />
          <span class="text-caption text-medium-emphasis">
            {{ totalRows ? skip + 1 : 0 }}–{{ Math.min(skip + worksheetPageSize, totalRows) }}
            of {{ totalRows }} SKU(s) · {{ mode }} · {{ worksheet.statusText }}
          </span>
        </div>
      </v-card-text>
    </v-card>

    <!-- Add New Worksheet -->
    <v-dialog v-model="addOpen" max-width="460">
      <v-card class="draggable-dialog" data-testid="stock-take-add-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="addDrag.onDragStart">
          Add New Worksheet
        </v-card-title>
        <v-card-text>
          <div class="mb-3">Enter a Name for it:</div>
          <v-text-field v-model="newName" label="Name" density="compact"
            data-testid="stock-take-add-name" @keyup.enter="submitAdd" />
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-take-add-cancel" @click="addOpen = false">Cancel</v-btn>
          <v-btn color="primary" data-testid="stock-take-add-ok"
            :loading="busy" @click="submitAdd">OK</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <!-- Add SKU into Worksheet (cascade) -->
    <v-dialog v-model="addFilterOpen" max-width="720">
      <v-card class="draggable-dialog" data-testid="stock-take-sku-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="addDrag.onDragStart">
          Add SKU into Worksheet
        </v-card-title>
        <v-card-text>
          <v-row dense v-for="field in filterFields" :key="field.key">
            <v-col cols="4" md="3">
              <v-checkbox v-model="cascade[field.cascade]" :label="field.label"
                density="compact" hide-details :data-testid="`stock-take-cascade-${field.key}`" />
            </v-col>
            <v-col cols="8" md="9">
              <v-select :model-value="addFilter[field.key]" :items="options[field.option]"
                item-title="name" item-value="code" density="compact" clearable hide-details
                :label="field.label" :data-testid="`stock-take-filter-${field.key}`"
                @update:model-value="handleFilterValue(field.key, $event)" />
            </v-col>
          </v-row>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-take-sku-cancel" @click="addFilterOpen = false">Cancel</v-btn>
          <v-btn color="primary" data-testid="stock-take-sku-ok"
            :loading="busy" @click="cascadeAdd">Add</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <!-- Open Worksheet -->
    <v-dialog v-model="openDialog" max-width="960">
      <v-card class="draggable-dialog" data-testid="stock-take-open-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="openDrag.onDragStart">
          Open Worksheet
        </v-card-title>
        <v-card-text>
          <div class="d-flex flex-wrap ga-2 align-center mb-3">
            <v-text-field v-model="openSearch" label="Search description or ID" density="compact"
              hide-details clearable style="max-width: 280px"
              data-testid="stock-take-open-search" @keyup.enter="() => { openPage = 1; void refreshWorksheets() }" />
            <v-btn color="primary" prepend-icon="mdi-magnify" data-testid="stock-take-open-search-button"
              @click="() => { openPage = 1; void refreshWorksheets() }">Search</v-btn>
            <v-spacer />
            <div class="text-caption text-medium-emphasis">{{ openTotal }} worksheet(s)</div>
          </div>
          <div class="open-worksheet-scroll">
            <v-data-table
              :headers="OPEN_HEADERS"
              :items="worksheets"
              :loading="openLoadingList"
              :sort-by="[{ key: openSortBy, order: openSortDirection }]"
              density="compact"
              hide-default-footer
              :items-per-page="-1"
              class="open-worksheet-table"
              data-testid="stock-take-open-list">
              <template #headers="{ columns }">
                <tr>
                  <th v-for="column in columns" :key="String(column.key)"
                    :style="{ minWidth: column.minWidth }"
                    :class="column.align === 'end' ? 'text-right' : undefined"
                    class="open-worksheet-header">
                    <button type="button" class="sort-header"
                      :data-testid="`stock-take-open-sort-${column.key}`"
                      @click="toggleOpenSort(String(column.key ?? 'name'))">
                      {{ column.title }}
                      <v-icon v-if="openSortBy === column.key" size="x-small">
                        {{ openSortDirection === 'asc' ? 'mdi-arrow-up' : 'mdi-arrow-down' }}
                      </v-icon>
                    </button>
                  </th>
                </tr>
              </template>
              <template #item="{ item }">
                <tr :data-testid="`stock-take-open-row-${item.id}`"
                  :class="{ 'open-worksheet-row-active': loadingRowId === item.id }"
                  style="cursor: pointer" @click="chooseWorksheet(item)">
                  <td :style="{ minWidth: '70px' }">{{ item.id }}</td>
                  <td :style="{ minWidth: '180px' }">
                    <span class="d-flex align-center ga-1">
                      <v-progress-circular v-if="loadingRowId === item.id" indeterminate
                        size="16" width="2" color="primary"
                        data-testid="stock-take-open-spinner" />
                      {{ item.name }}
                    </span>
                  </td>
                  <td :style="{ minWidth: '115px', whiteSpace: 'nowrap' }">
                    {{ item.dateOfCreation?.slice(0, 10) ?? '' }}
                  </td>
                  <td :style="{ minWidth: '115px', whiteSpace: 'nowrap' }">
                    {{ item.dateOfUpdate?.slice(0, 10) ?? '' }}
                  </td>
                  <td :style="{ minWidth: '115px', whiteSpace: 'nowrap' }">
                    {{ item.dateOfPurge?.slice(0, 10) ?? '' }}
                  </td>
                  <td :style="{ minWidth: '90px' }">
                    {{ STATUS_LABELS[item.status] ?? 'Empty' }}
                  </td>
                  <td class="text-right" :style="{ minWidth: '80px' }">{{ item.rowCount }}</td>
                </tr>
              </template>
              <template #no-data>
                <div class="pa-4 text-center text-medium-emphasis">No matching worksheets.</div>
              </template>
            </v-data-table>
          </div>
          <div class="d-flex flex-wrap align-center ga-3 mt-3" data-testid="stock-take-open-pagination">
            <v-select v-model="openPageSize" :items="PAGE_SIZE_OPTIONS" density="compact"
              hide-details style="max-width: 100px" label="Rows"
              data-testid="stock-take-open-page-size"
              @update:model-value="() => { openPage = 1; void refreshWorksheets() }" />
            <v-pagination v-model="openPage" :length="Math.max(1, Math.ceil(openTotal / openPageSize))"
              density="compact" size="small" data-testid="stock-take-open-pages"
              @update:model-value="refreshWorksheets" />
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-take-open-cancel" @click="openDialog = false">Cancel</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <!-- Import error report -->
    <v-dialog v-model="errorReportOpen" max-width="640">
      <v-card class="draggable-dialog" data-testid="stock-take-import-error-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="errorReportDrag.onDragStart">
          Import Errors
        </v-card-title>
        <v-card-text>
          <v-table density="compact" data-testid="stock-take-import-errors">
            <thead><tr><th>SKU</th><th>Qty</th><th>Status</th><th>Reason</th></tr></thead>
            <tbody>
              <tr v-for="err in importErrors" :key="err.sku">
                <td>{{ err.sku }}</td><td>{{ err.qty }}</td>
                <td>{{ err.status }}</td><td>{{ err.reason }}</td>
              </tr>
            </tbody>
          </v-table>
          <div v-if="!importErrors.length" class="text-body-2 mt-2">No bad imported data.</div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-take-import-error-close"
            @click="errorReportOpen = false">Close</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <!-- Delete confirmation -->
    <v-dialog v-model="deleteDialog" max-width="420">
      <v-card class="draggable-dialog" data-testid="stock-take-delete-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="deleteDrag.onDragStart">
          Delete Worksheet
        </v-card-title>
        <v-card-text>Are you really want to delete this Worksheet?</v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-take-delete-no" @click="deleteDialog = false">No</v-btn>
          <v-btn color="error" data-testid="stock-take-delete-yes"
            :loading="busy" @click="confirmDelete">Yes</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <!-- Update confirmation -->
    <v-dialog v-model="updateDialog" max-width="420">
      <v-card class="draggable-dialog" data-testid="stock-take-update-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="updateDrag.onDragStart">
          Update Worksheet
        </v-card-title>
        <v-card-text>Are you really want to Update this Worksheet?</v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-take-update-no" @click="updateDialog = false">No</v-btn>
          <v-btn color="primary" data-testid="stock-take-update-yes"
            :loading="busy" @click="confirmUpdate">Yes</v-btn>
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
.stock-take-grid {
  overflow-x: auto;
}
.stock-grid {
  table-layout: fixed;
  min-width: 1520px;
  border-collapse: separate;
  border-spacing: 0;
}
.stock-grid th,
.stock-grid td {
  padding: 4px 6px;
  white-space: nowrap;
  vertical-align: middle;
  text-align: left;
  border-bottom: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
}
.stock-grid .frozen {
  position: sticky;
  background: rgb(var(--v-theme-surface));
}
.stock-grid .frozen.frozen-left-edge {
  border-left: 2px solid rgb(var(--v-border-color));
}
.stock-grid .cell-text {
  overflow: hidden;
  text-overflow: ellipsis;
}
.stock-grid .qty-entry {
  padding: 2px 4px;
}
.stock-grid .qty-entry :deep(.v-field__outline) {
  --v-field-border-opacity: 0.8;
}
.stock-grid .qty-entry :deep(.v-field__input) {
  padding-top: 2px;
  padding-bottom: 2px;
}
.open-worksheet-scroll {
  max-height: 360px;
  overflow: auto;
}
.open-worksheet-table table {
  table-layout: fixed;
}
.open-worksheet-header {
  padding: 0 8px;
  white-space: nowrap;
  border-bottom: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
}
.sort-header {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  cursor: pointer;
  font-weight: 600;
  background: none;
  border: none;
  color: inherit;
  padding: 4px 0;
}
.open-worksheet-row-active {
  background: rgba(var(--v-theme-primary), 0.08);
}
.find-by-group {
  flex: 0 0 auto;
}
.find-by-group :deep(.v-selection-control-group) {
  column-gap: 24px;
}
</style>
