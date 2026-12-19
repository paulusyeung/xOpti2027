<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { api } from '@/api/client'
import { appErrorFromResponse, AppError } from '@/api/problems'
import { useDialogDrag } from '@/composables/useDialogDrag'

interface RejectingSku {
  sku: string
  name: string | null
  categoryName: string | null
  supplierCode: string | null
  supplierName: string | null
  brandDescription: string | null
  materialDescription: string | null
  model: string | null
  color: string | null
  size: string | null
  sphere: number | null
  cylinder: number | null
  baseCurve: number | null
  bridge: number | null
  temple: number | null
  averageCost: number
  leastSellingPrice: number
}

interface SkuSummary {
  sku: string
  name: string | null
  brandDescription: string | null
  categoryName: string | null
}

interface Line {
  sku: string
  category: string
  brand: string
  model: string
  material: string
  color: string
  size: string
  sphere: number | null
  cylinder: number | null
  baseCurve: number | null
  bridge: number | null
  temple: number | null
  qty: number
  unitAmount: number
  lookupError: string | null
}

interface RejectDocumentLine {
  rowNo: number
  sku: string
  qty: number
  unitAmount: number
  amount: number
}

interface RejectDocument {
  txNumber: string
  controlNumber: string
  status: string
  statusText: string
  rejectedOn: string
  staffCode: string | null
  supplierCode: string | null
  originalInvoiceNumber: string | null
  particulars: string | null
  totalQty: number
  totalAmount: number
  lines: RejectDocumentLine[]
}

interface RecentReject {
  txNumber: string
  status: string
  statusText: string
  dateOfEntry: string
  totalAmount: number
  supplierCode: string | null
  supplierName: string | null
}

const today = (() => {
  const value = new Date()
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
})()

const form = reactive({
  rejectedOn: today,
  staffName: '',
  supplierName: '',
  branchCode: '',
  originalInvoiceNumber: '',
  particulars: '',
})

function emptyLine(): Line {
  return {
    sku: '', category: '', brand: '', model: '', material: '', color: '', size: '',
    sphere: null, cylinder: null, baseCurve: null, bridge: null, temple: null,
    qty: 1, unitAmount: 0, lookupError: null,
  }
}

const lines = ref<Line[]>([emptyLine()])
const saving = ref(false)
const posting = ref(false)
const printing = ref(false)
const forbidden = ref(false)
const error = ref<string | null>(null)
const fieldErrors = ref<Record<string, string[]>>({})
const document = ref<RejectDocument | null>(null)
const rejectedOnMenu = ref(false)
const findOpen = ref(false)
const findQuery = ref('')
const findResults = ref<SkuSummary[]>([])
const findLoading = ref(false)
const findError = ref<string | null>(null)
const findDocumentOpen = ref(false)
const findDocumentNumber = ref('')
const findDocumentError = ref<string | null>(null)
const finding = ref(false)
const recentRejects = ref<RecentReject[]>([])
const selectedRecent = ref<string | null>(null)
let savedSnapshot: string | null = null

const findDocumentDrag = useDialogDrag()
const findSkuDrag = useDialogDrag()

interface StaffOption { code: string; fullName: string }
interface SupplierOption { code: string; name: string }
interface BranchOption { code: string; name: string }

const staffOptions = ref<StaffOption[]>([])
const supplierOptions = ref<SupplierOption[]>([])
const branchOptions = ref<BranchOption[]>([])
const defaultBranchCode = ref('')

const staffNames = computed(() => staffOptions.value.map((option) => option.fullName))
const supplierNames = computed(() => supplierOptions.value.map((option) => option.name))
const selectedStaffCode = computed(() =>
  staffOptions.value.find((option) => option.fullName === form.staffName)?.code ?? '')
const selectedSupplierCode = computed(() =>
  supplierOptions.value.find((option) => option.name === form.supplierName)?.code ?? '')

const isPosted = computed(() =>
  document.value !== null && document.value.status !== '0')
const statusLabel = computed(() => document.value?.statusText ?? 'Draft')
const canSave = computed(() => !isPosted.value && !saving.value)
const canPost = computed(() =>
  document.value !== null && !isPosted.value && !posting.value && !saving.value)
const canPrint = computed(() => document.value !== null && !printing.value)

const recentRejectItems = computed(() => recentRejects.value.map((row) => ({
  ...row,
  label: `${row.txNumber} · ${row.statusText} · ${row.dateOfEntry}`
    + (row.supplierName ? ` · ${row.supplierName}` : ''),
})))

const round4 = (value: number): number => Math.round(value * 10000) / 10000

const FROZEN_COLUMNS = [
  { key: 'qty', width: 80 },
  { key: 'unitAmount', width: 110 },
  { key: 'amount', width: 110 },
  { key: 'actions', width: 48 },
] as const

const GRID_COLUMN_WIDTHS = [
  70, 130, 120, 120, 130, 110, 90, 80, 80, 80, 80, 80, 90, // 0-12
  80, 110, 110, 48, // 13-16
] as const

function frozenStyle(index: number): Record<string, string> {
  const width = FROZEN_COLUMNS[index].width
  const right = FROZEN_COLUMNS.slice(index + 1)
    .reduce((sum, column) => sum + column.width, 0)
  return { right: `${right}px`, width: `${width}px`, minWidth: `${width}px` }
}

function money(value: number): string {
  const amount = Number(value) || 0
  const text = Math.abs(amount).toLocaleString('en-CA', {
    minimumFractionDigits: 2, maximumFractionDigits: 2,
  })
  return amount < 0 ? `($${text})` : `$${text}`
}

function lineAmount(line: Line): number {
  return round4((Number(line.qty) || 0) * (Number(line.unitAmount) || 0))
}

const enteredLines = computed(() => lines.value.filter((line) => line.sku.trim()))
const totalQty = computed(() =>
  enteredLines.value.reduce((sum, line) => sum + (Number(line.qty) || 0), 0))
const totalAmount = computed(() =>
  round4(enteredLines.value.reduce((sum, line) => sum + lineAmount(line), 0)))

function todayIso(value: Date): string {
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
}

function toIsoDate(value: unknown): string | null {
  if (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value)) return value
  if (value instanceof Date && !Number.isNaN(value.getTime())) return todayIso(value)
  return null
}

function selectRejectedOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) form.rejectedOn = iso
  rejectedOnMenu.value = false
}

function errorFor(field: string): string | null {
  return (fieldErrors.value[field] ?? [])[0] ?? null
}

const fieldErrorMessages = computed(() =>
  [...new Set(Object.values(fieldErrors.value).flat())])

const skuInputs = new Map<number, { focus: () => void }>()

function setSkuInput(element: unknown, index: number): void {
  if (element && typeof (element as { focus?: unknown }).focus === 'function') {
    skuInputs.set(index, element as { focus: () => void })
  } else {
    skuInputs.delete(index)
  }
}

function appendLine(): Line {
  const line = emptyLine()
  lines.value.push(line)
  return line
}

async function addLine(): Promise<void> {
  const index = lines.value.length
  appendLine()
  await nextTick()
  skuInputs.get(index)?.focus()
}

function removeLine(index: number): void {
  lines.value.splice(index, 1)
  if (lines.value.length === 0) lines.value.push(emptyLine())
}

async function getJson<T>(path: string): Promise<T> {
  const response = await api.request(path, { headers: { Accept: 'application/json' } })
  if (!response.ok) throw await appErrorFromResponse(response, null)
  return await response.json() as T
}

async function loadOptions(): Promise<void> {
  const [staff, suppliers, branches] = await Promise.allSettled([
    getJson<StaffOption[]>('/api/v1/purchasing/staff'),
    getJson<SupplierOption[]>('/api/v1/purchasing/suppliers'),
    getJson<{ defaultBranchCode: string | null; branches: Array<{ code: string; name: string }> }>(
      '/api/v1/purchasing/branches'),
  ])
  if (staff.status === 'fulfilled') staffOptions.value = staff.value
  if (suppliers.status === 'fulfilled') supplierOptions.value = suppliers.value
  if (branches.status === 'fulfilled') {
    branchOptions.value = branches.value.branches
    defaultBranchCode.value = branches.value.defaultBranchCode
      ?? branches.value.branches[0]?.code ?? ''
    form.branchCode = defaultBranchCode.value
  }
}

async function loadRecentRejects(): Promise<void> {
  try {
    recentRejects.value = await getJson<RecentReject[]>(
      '/api/v1/purchasing/rejections/recent?limit=5')
  } catch {
    recentRejects.value = []
  }
}

async function lookupSku(line: Line, fillPricing = true): Promise<void> {
  const sku = line.sku.trim()
  line.lookupError = null
  if (!sku) return
  try {
    const detail = await getJson<RejectingSku>(
      `/api/v1/purchasing/skus/${encodeURIComponent(sku)}`)
    line.sku = detail.sku
    line.category = detail.categoryName ?? ''
    line.brand = detail.brandDescription ?? ''
    line.model = detail.model ?? ''
    line.material = detail.materialDescription ?? ''
    line.color = detail.color ?? ''
    line.size = detail.size ?? ''
    line.sphere = detail.sphere
    line.cylinder = detail.cylinder
    line.baseCurve = detail.baseCurve
    line.bridge = detail.bridge
    line.temple = detail.temple
    if (fillPricing) {
      line.qty = Number(line.qty) > 0 ? Number(line.qty) : 1
      line.unitAmount = Number(detail.averageCost) || 0
    }
    if (!form.supplierName.trim() && detail.supplierCode) {
      const match = supplierOptions.value.find((option) => option.code === detail.supplierCode)
      if (match) form.supplierName = match.name
    }
  } catch (caught) {
    line.lookupError = caught instanceof AppError
      ? caught.userMessage : 'The SKU lookup failed.'
  }
}

function openFindSku(): void {
  findSkuDrag.reset()
  findOpen.value = true
  findError.value = null
  if (findQuery.value.trim()) void searchSkus()
}

async function searchSkus(): Promise<void> {
  findLoading.value = true
  findError.value = null
  try {
    const query = new URLSearchParams({ search: findQuery.value.trim(), pageSize: '20' })
    findResults.value = await getJson<SkuSummary[]>(`/api/v1/purchasing/skus?${query}`)
  } catch (caught) {
    findError.value = caught instanceof AppError ? caught.userMessage : 'The SKU search failed.'
  } finally {
    findLoading.value = false
  }
}

function chooseSku(summary: SkuSummary): void {
  const empty = lines.value.find((line) => !line.sku.trim())
  const line = empty ?? appendLine()
  line.sku = summary.sku
  void lookupSku(line)
  findOpen.value = false
}

function normalizeRejectNumber(value: string): string {
  const trimmed = value.trim().toUpperCase()
  const digits = trimmed.replace(/\D/g, '')
  if (!digits) return trimmed.startsWith('RJ') ? trimmed : `RJ${trimmed}`
  return `RJ${digits.padStart(8, '0')}`
}

const normalizedFindNumber = computed(() => normalizeRejectNumber(findDocumentNumber.value))

function openFindDocument(): void {
  findDocumentDrag.reset()
  findDocumentOpen.value = true
  findDocumentError.value = null
  findDocumentNumber.value = document.value?.txNumber ?? ''
  void loadRecentRejects()
}

function onRecentSelected(value: string | null): void {
  if (!value) return
  findDocumentNumber.value = value
  void findDocument()
}

function takeSnapshot(): void {
  savedSnapshot = JSON.stringify({
    form: { ...form },
    lines: lines.value.map((line) => ({ ...line })),
    document: document.value,
  })
}

function newDocument(): void {
  form.rejectedOn = today
  form.staffName = ''
  form.supplierName = ''
  form.branchCode = defaultBranchCode.value || branchOptions.value[0]?.code || ''
  form.originalInvoiceNumber = ''
  form.particulars = ''
  lines.value = [emptyLine()]
  document.value = null
  savedSnapshot = null
  error.value = null
  fieldErrors.value = {}
  forbidden.value = false
}

function undo(): void {
  if (!savedSnapshot) {
    newDocument()
    return
  }
  const snapshot = JSON.parse(savedSnapshot) as {
    form: typeof form
    lines: Line[]
    document: RejectDocument | null
  }
  Object.assign(form, snapshot.form)
  lines.value = snapshot.lines.map((line) => ({ ...emptyLine(), ...line }))
  document.value = snapshot.document
  error.value = null
  fieldErrors.value = {}
}

async function applyDocument(doc: RejectDocument): Promise<void> {
  document.value = doc
  form.rejectedOn = doc.rejectedOn
  form.staffName = staffOptions.value.find((option) => option.code === doc.staffCode)?.fullName
    ?? doc.staffCode ?? ''
  form.supplierName = supplierOptions.value.find((option) => option.code === doc.supplierCode)?.name
    ?? doc.supplierCode ?? ''
  form.originalInvoiceNumber = doc.originalInvoiceNumber ?? ''
  form.particulars = doc.particulars ?? ''
  lines.value = doc.lines.map((line) => ({
    ...emptyLine(),
    sku: line.sku,
    qty: line.qty,
    unitAmount: line.unitAmount,
  }))
  if (lines.value.length === 0) lines.value = [emptyLine()]
  error.value = null
  fieldErrors.value = {}
  takeSnapshot()
  await Promise.all(lines.value.map((line) => lookupSku(line, false)))
}

async function findDocument(): Promise<void> {
  finding.value = true
  findDocumentError.value = null
  try {
    const doc = await getJson<RejectDocument>(
      `/api/v1/purchasing/rejections/${encodeURIComponent(normalizedFindNumber.value)}`)
    await applyDocument(doc)
    findDocumentOpen.value = false
  } catch (caught) {
    findDocumentError.value = caught instanceof AppError
      ? (Object.values(caught.fieldErrors)[0]?.[0] ?? caught.userMessage)
      : 'The document could not be loaded.'
  } finally {
    finding.value = false
  }
}

function validate(): boolean {
  const errors: Record<string, string[]> = {}
  if (!form.supplierName.trim()) errors.SupplierCode = ['Supplier is required.']
  else if (!selectedSupplierCode.value) errors.SupplierCode = ['Select a supplier from the list.']
  if (form.staffName.trim() && !selectedStaffCode.value) {
    errors.StaffCode = ['Select a staff member from the list.']
  }
  if (enteredLines.value.length === 0) errors.Lines = ['Add at least one line.']
  lines.value.forEach((line, index) => {
    if (!line.sku.trim()) return
    if (!(Number(line.qty) > 0)) {
      errors[`Lines[${index}].Quantity`] = ['Quantity must be greater than zero.']
    }
    if (!(Number(line.unitAmount) >= 0)) {
      errors[`Lines[${index}].UnitAmount`] = ['Unit amount cannot be negative.']
    }
  })
  fieldErrors.value = errors
  return Object.keys(errors).length === 0
}

function handleDocumentError(caught: unknown, fallback: string): void {
  if (caught instanceof AppError) {
    forbidden.value = caught.kind === 'authorization' || caught.kind === 'unauthenticated'
    if (caught.kind === 'validation') {
      fieldErrors.value = caught.fieldErrors as Record<string, string[]>
      error.value = Object.values(fieldErrors.value)[0]?.[0] ?? caught.userMessage
    } else {
      error.value = caught.userMessage
    }
  } else {
    error.value = fallback
  }
}

function rejectBody(): Record<string, unknown> {
  return {
    supplierCode: selectedSupplierCode.value,
    staffCode: selectedStaffCode.value || null,
    originalInvoiceNumber: form.originalInvoiceNumber.trim() || null,
    particulars: form.particulars.trim() || null,
    rejectedOn: form.rejectedOn || null,
    lines: enteredLines.value.map((line) => ({
      sku: line.sku.trim(),
      qty: Number(line.qty) || 0,
      unitAmount: Number(line.unitAmount) || 0,
    })),
  }
}

async function save(): Promise<RejectDocument | null> {
  error.value = null
  forbidden.value = false
  if (isPosted.value) return document.value
  if (!validate()) {
    error.value = 'Correct the highlighted entries before saving.'
    return null
  }
  saving.value = true
  try {
    const existing = document.value?.txNumber
    const response = await api.request(
      existing
        ? `/api/v1/purchasing/rejections/drafts/${encodeURIComponent(existing)}`
        : '/api/v1/purchasing/rejections/drafts',
      {
        method: existing ? 'PUT' : 'POST',
        headers: {
          'content-type': 'application/json',
          'Idempotency-Key': crypto.randomUUID(),
        },
        body: JSON.stringify(rejectBody()),
      })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    document.value = await response.json() as RejectDocument
    takeSnapshot()
    return document.value
  } catch (caught) {
    handleDocumentError(caught, 'The stock rejected document could not be saved.')
    return null
  } finally {
    saving.value = false
  }
}

async function postDocument(): Promise<void> {
  error.value = null
  forbidden.value = false
  const doc = document.value
  if (!doc || isPosted.value) return
  if (!form.branchCode.trim()) {
    error.value = 'Select a branch before posting.'
    return
  }
  posting.value = true
  try {
    const response = await api.request(
      `/api/v1/purchasing/rejections/${encodeURIComponent(doc.txNumber)}/post`,
      {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ branchCode: form.branchCode.trim() }),
      })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    document.value = await response.json() as RejectDocument
    takeSnapshot()
  } catch (caught) {
    handleDocumentError(caught, 'The rejection could not be posted.')
  } finally {
    posting.value = false
  }
}

async function printDocument(): Promise<void> {
  const current = document.value
  if (!current) return
  printing.value = true
  error.value = null
  try {
    const response = await api.request('/api/v1/special-reports/stock-rejected/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        transactionNumber: current.txNumber,
        reason: 'stock rejected print',
      }),
    })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    window.open(
      `/api/v1/special-reports/stock-rejected/preview?txNumber=${encodeURIComponent(current.txNumber)}`,
      '_blank')
  } catch (caught) {
    error.value = caught instanceof AppError ? caught.userMessage : 'The report could not be generated.'
  } finally {
    printing.value = false
  }
}

function displayValue(value: number | null): string {
  return value === null || value === undefined ? '' : String(value)
}

onMounted(() => {
  void loadOptions()
})
</script>

<template>
  <div class="stock-rejected-page" data-testid="stock-rejected-page">
    <div class="d-flex align-center flex-wrap ga-2 mb-4">
      <h1 class="text-h5">Stock Rejected</h1>
      <v-chip :color="isPosted ? 'success' : 'info'" variant="tonal" data-testid="stock-rejected-status">
        {{ document ? `${document.txNumber} · ${statusLabel}` : 'New document' }}
      </v-chip>
      <v-spacer />
      <v-btn prepend-icon="mdi-magnify" variant="text" data-testid="stock-rejected-find"
        @click="openFindDocument">
        Find
      </v-btn>
      <v-btn prepend-icon="mdi-plus" variant="text" data-testid="stock-rejected-new" @click="newDocument">
        New
      </v-btn>
      <v-btn prepend-icon="mdi-undo" variant="text" data-testid="stock-rejected-undo" @click="undo">
        Undo
      </v-btn>
      <v-btn color="primary" prepend-icon="mdi-content-save" data-testid="stock-rejected-save"
        :disabled="!canSave" :loading="saving" @click="save">
        Save
      </v-btn>
      <v-btn prepend-icon="mdi-printer" variant="tonal" data-testid="stock-rejected-print"
        :disabled="!canPrint" :loading="printing" @click="printDocument">
        Print
      </v-btn>
      <v-btn color="success" prepend-icon="mdi-check-decagram" data-testid="stock-rejected-post"
        :disabled="!canPost" :loading="posting" @click="postDocument">
        Post
      </v-btn>
    </div>

    <v-alert v-if="forbidden" type="error" variant="tonal" class="mb-4" data-testid="stock-rejected-forbidden">
      You do not have permission to reject stock.
    </v-alert>
    <v-alert v-else-if="error" type="error" variant="tonal" class="mb-4" data-testid="stock-rejected-error">
      <div>{{ error }}</div>
      <ul v-if="fieldErrorMessages.length" class="mt-1">
        <li v-for="message in fieldErrorMessages" :key="message">{{ message }}</li>
      </ul>
    </v-alert>
    <v-alert v-if="document" :type="isPosted ? 'success' : 'info'" variant="tonal" class="mb-4"
      data-testid="stock-rejected-saved">
      {{ document.txNumber }} · {{ statusLabel }} · Qty {{ document.totalQty }} ·
      Amount {{ money(document.totalAmount) }}
    </v-alert>

    <v-card variant="outlined" class="mb-4" data-testid="stock-rejected-header">
      <v-card-title>Header</v-card-title>
      <v-card-text>
        <v-row dense>
          <v-col cols="12" md="3">
            <v-menu v-model="rejectedOnMenu" :close-on-content-click="false">
              <template #activator="{ props: activatorProps }">
                <v-text-field v-bind="activatorProps" v-model="form.rejectedOn"
                  label="Rejected on (yyyy-MM-dd)" density="compact"
                  data-testid="stock-rejected-date" :error-messages="errorFor('RejectedOn')" />
              </template>
              <v-date-picker data-testid="stock-rejected-date-picker"
                :model-value="form.rejectedOn"
                @update:model-value="selectRejectedOn" />
            </v-menu>
          </v-col>
          <v-col cols="12" md="3">
            <v-combobox v-model="form.staffName" :items="staffNames" label="Rejected by"
              density="compact" clearable data-testid="stock-rejected-staff"
              :error-messages="errorFor('StaffCode')" />
          </v-col>
          <v-col cols="12" md="4">
            <v-combobox v-model="form.supplierName" :items="supplierNames" label="Supplier"
              density="compact" clearable data-testid="stock-rejected-supplier"
              :error-messages="errorFor('SupplierCode')" />
          </v-col>
          <v-col cols="12" md="2">
            <v-select v-model="form.branchCode" :items="branchOptions" item-title="name"
              item-value="code" label="Branch" density="compact"
              persistent-hint hint="Branch rejecting the stock"
              data-testid="stock-rejected-branch" :error-messages="errorFor('BranchCode')" />
          </v-col>
          <v-col cols="12" md="4">
            <v-text-field v-model="form.originalInvoiceNumber" label="Original invoice number"
              density="compact" maxlength="10" data-testid="stock-rejected-original-invoice"
              :error-messages="errorFor('OriginalInvoiceNumber')" />
          </v-col>
          <v-col cols="12" md="8">
            <v-text-field v-model="form.particulars" label="Particular" density="compact"
              data-testid="stock-rejected-particular" :error-messages="errorFor('Particulars')" />
          </v-col>
        </v-row>
      </v-card-text>
    </v-card>

    <v-card variant="outlined" class="mb-4" data-testid="stock-rejected-details">
      <v-card-title class="d-flex align-center flex-wrap ga-2">
        Details
        <v-spacer />
        <v-btn prepend-icon="mdi-magnify" variant="text" data-testid="stock-rejected-find-sku"
          @click="openFindSku">
          Find SKU
        </v-btn>
        <v-btn prepend-icon="mdi-plus" variant="text" data-testid="stock-rejected-add-line" @click="addLine">
          Add line
        </v-btn>
      </v-card-title>
      <v-card-text>
        <div class="stock-rejected-grid">
          <table class="stock-grid" data-testid="stock-rejected-lines">
            <colgroup>
              <col v-for="(width, column) in GRID_COLUMN_WIDTHS" :key="column"
                :style="{ width: `${width}px` }" />
            </colgroup>
            <thead>
              <tr>
                <th class="sticky-left" style="width: 70px">Line No.</th>
                <th>SKU</th>
                <th>Category</th>
                <th>Brand</th>
                <th>Model/Style</th>
                <th>Material</th>
                <th>Color</th>
                <th>Size</th>
                <th>Bridge</th>
                <th>Temple</th>
                <th>Sphere</th>
                <th>Cylinder</th>
                <th>Base Curve</th>
                <th class="frozen frozen-left-edge input-cell" :style="frozenStyle(0)"
                  data-testid="rejected-grid-header-qty">Qty</th>
                <th class="frozen input-cell" :style="frozenStyle(1)">Unit Amount</th>
                <th class="frozen" :style="frozenStyle(2)">Amount</th>
                <th class="frozen" :style="frozenStyle(3)" />
              </tr>
            </thead>
            <tbody>
              <tr v-for="(line, index) in lines" :key="index">
                <td class="sticky-left" style="width: 70px">{{ index + 1 }}</td>
                <td>
                  <v-text-field v-model="line.sku" density="compact" hide-details
                    :ref="(element) => setSkuInput(element, index)"
                    :data-testid="`line-sku-${index}`"
                    :error-messages="line.lookupError ? [line.lookupError] : []"
                    @blur="lookupSku(line)" @keyup.enter="lookupSku(line)" />
                </td>
                <td class="cell-text" :title="line.category">{{ line.category }}</td>
                <td class="cell-text" :title="line.brand">{{ line.brand }}</td>
                <td class="cell-text" :title="line.model">{{ line.model }}</td>
                <td class="cell-text" :title="line.material">{{ line.material }}</td>
                <td class="cell-text" :title="line.color">{{ line.color }}</td>
                <td class="cell-text" :title="line.size">{{ line.size }}</td>
                <td>{{ displayValue(line.bridge) }}</td>
                <td>{{ displayValue(line.temple) }}</td>
                <td>{{ displayValue(line.sphere) }}</td>
                <td>{{ displayValue(line.cylinder) }}</td>
                <td>{{ displayValue(line.baseCurve) }}</td>
                <td class="frozen frozen-left-edge input-cell" :style="frozenStyle(0)">
                  <v-text-field v-model.number="line.qty" type="number" min="1" density="compact"
                    hide-details :data-testid="`line-qty-${index}`"
                    :error-messages="errorFor(`Lines[${index}].Quantity`) ? [errorFor(`Lines[${index}].Quantity`)!] : []" />
                </td>
                <td class="frozen input-cell" :style="frozenStyle(1)">
                  <v-text-field v-model.number="line.unitAmount" type="number" step="0.0001" min="0"
                    density="compact" hide-details :data-testid="`line-unit-amount-${index}`" />
                </td>
                <td class="frozen" :style="frozenStyle(2)">{{ money(lineAmount(line)) }}</td>
                <td class="frozen" :style="frozenStyle(3)">
                  <v-tooltip text="Remove line">
                    <template #activator="{ props: tooltipProps }">
                      <v-btn v-bind="tooltipProps" icon="mdi-close" size="small" variant="text"
                        color="error" :data-testid="`line-remove-${index}`"
                        @click="removeLine(index)" />
                    </template>
                  </v-tooltip>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </v-card-text>
    </v-card>

    <v-card variant="outlined" data-testid="stock-rejected-totals">
      <v-card-title>Total</v-card-title>
      <v-card-text>
        <v-row dense>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="String(totalQty)" label="Qty" readonly density="compact"
              data-testid="stock-rejected-total-qty" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="money(totalAmount)" label="Amount" readonly density="compact"
              data-testid="stock-rejected-total-amount" />
          </v-col>
        </v-row>
      </v-card-text>
    </v-card>

    <v-dialog v-model="findDocumentOpen" max-width="460">
      <v-card class="draggable-dialog" data-testid="stock-rejected-find-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="findDocumentDrag.onDragStart">
          Find Stock Rejected
        </v-card-title>
        <v-card-text>
          <v-alert v-if="findDocumentError" type="error" variant="tonal" class="mb-4"
            data-testid="stock-rejected-find-error">
            {{ findDocumentError }}
          </v-alert>
          <v-text-field v-model="findDocumentNumber" label="Transaction number" density="compact"
            placeholder="1234 or RJ00001234" data-testid="stock-rejected-find-number"
            @keyup.enter="findDocument" />
          <v-select v-model="selectedRecent" :items="recentRejectItems" item-title="label"
            item-value="txNumber" label="Recent transactions" density="compact" clearable
            class="mt-3" data-testid="stock-rejected-find-recent"
            @update:model-value="onRecentSelected" />
          <div class="text-caption text-medium-emphasis">
            Will look up {{ normalizedFindNumber }}
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-rejected-find-cancel" @click="findDocumentOpen = false">Cancel</v-btn>
          <v-btn color="primary" data-testid="stock-rejected-find-ok" :loading="finding"
            @click="findDocument">
            Find
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="findOpen" max-width="720">
      <v-card class="draggable-dialog" data-testid="stock-rejected-find-sku-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="findSkuDrag.onDragStart">
          Find SKU
        </v-card-title>
        <v-card-text>
          <v-alert v-if="findError" type="error" variant="tonal" class="mb-4">{{ findError }}</v-alert>
          <div class="d-flex ga-2 mb-4">
            <v-text-field v-model="findQuery" label="SKU, model, brand or description"
              density="compact" hide-details data-testid="stock-rejected-find-input"
              @keyup.enter="searchSkus" />
            <v-btn color="primary" prepend-icon="mdi-magnify" data-testid="stock-rejected-find-search"
              :loading="findLoading" @click="searchSkus">Search</v-btn>
          </div>
          <v-list v-if="findResults.length" density="compact">
            <v-list-item v-for="(row, index) in findResults" :key="row.sku"
              :data-testid="`stock-rejected-find-result-${index}`" @click="chooseSku(row)">
              <v-list-item-title>{{ row.sku }} · {{ row.name ?? row.brandDescription ?? '' }}</v-list-item-title>
              <v-list-item-subtitle>{{ row.categoryName ?? '' }}</v-list-item-subtitle>
            </v-list-item>
          </v-list>
          <div v-else class="text-body-2 text-medium-emphasis">No matching SKUs.</div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-rejected-find-close" @click="findOpen = false">Close</v-btn>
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

.stock-rejected-grid {
  overflow-x: auto;
}

.stock-grid {
  table-layout: fixed;
  width: 1608px;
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

.stock-grid td.cell-text {
  overflow: hidden;
  text-overflow: ellipsis;
}

.stock-grid thead th {
  background: rgb(var(--v-theme-surface));
  font-weight: 600;
}

.stock-grid .sticky-left {
  position: sticky;
  left: 0;
  z-index: 2;
  background: rgb(var(--v-theme-surface));
  box-shadow: inset -1px 0 0 rgba(var(--v-border-color), var(--v-border-opacity));
}

.stock-grid .frozen {
  position: sticky;
  z-index: 2;
  background: rgb(var(--v-theme-surface));
}

.stock-grid .frozen-left-edge {
  box-shadow: inset 1px 0 0 rgba(var(--v-border-color), var(--v-border-opacity));
}

.stock-grid thead .sticky-left,
.stock-grid thead .frozen {
  z-index: 3;
}

.stock-grid :deep(.v-input) {
  min-width: 0;
}

.stock-grid :deep(.v-field),
.stock-grid :deep(.v-field__input) {
  font-size: inherit;
}

.stock-grid th.input-cell,
.stock-grid td.input-cell {
  padding-left: 4px;
  padding-right: 4px;
}

.stock-grid .input-cell :deep(.v-field__input) {
  padding-left: 4px;
  padding-right: 4px;
}

.stock-rejected-page :deep(input[type='number'])::-webkit-outer-spin-button,
.stock-rejected-page :deep(input[type='number'])::-webkit-inner-spin-button {
  -webkit-appearance: none;
  margin: 0;
}

.stock-rejected-page :deep(input[type='number']) {
  -moz-appearance: textfield;
  appearance: textfield;
}
</style>
