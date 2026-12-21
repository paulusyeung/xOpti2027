<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { api } from '@/api/client'
import { appErrorFromResponse, AppError } from '@/api/problems'
import { useDialogDrag } from '@/composables/useDialogDrag'
import { normalizeDocumentNumber } from '@/utils/documentNumber'

interface ReceivingSku {
  sku: string
  name: string | null
  departmentName: string | null
  className: string | null
  categoryName: string | null
  supplierCode: string | null
  supplierName: string | null
  brandCode: string | null
  brandDescription: string | null
  materialCode: string | null
  materialDescription: string | null
  model: string | null
  color: string | null
  size: string | null
  sphere: number | null
  cylinder: number | null
  baseCurve: number | null
  bridge: number | null
  temple: number | null
  qtyOnHand: number
  averageCost: number
  retailPrice: number
  leastSellingPrice: number
  lotTracked: boolean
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
  unitCost: number
  markdownAmount: number
  markdownPercent: number
  lsp: number
  lookupError: string | null
}

interface StockReceiptLine {
  rowNo: number
  sku: string
  lotNo: string
  qty: number
  unitCost: number
  markDownAmount: number
  markDownPercent: number
  unitLsp: number
  taxCode: string
  gstAmount: number
  pstAmount: number
  amount: number
}

interface StockReceipt {
  txNumber: string
  controlNumber: string
  status: string
  statusText: string
  receivedOn: string
  staffCode: string | null
  supplierCode: string | null
  purchaseOrderNumber: string | null
  invoiceNumber: string | null
  particulars: string | null
  freight: number
  totalQuantity: number
  netPurchase: number
  totalTax: number
  grossPurchase: number
  lines: StockReceiptLine[]
}

const today = (() => {
  const value = new Date()
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
})()

const form = reactive({
  receivedOn: today,
  staffName: '',
  supplierName: '',
  branchCode: '',
  purchaseOrderNumber: '',
  invoiceNumber: '',
  particulars: '',
  freight: 0,
  taxAmount: 0,
})

function emptyLine(): Line {
  return {
    sku: '', category: '', brand: '', model: '', material: '',
    color: '', size: '', sphere: null, cylinder: null, baseCurve: null,
    bridge: null, temple: null,
    qty: 1, unitCost: 0, markdownAmount: 0, markdownPercent: 0, lsp: 0,
    lookupError: null,
  }
}

const lines = ref<Line[]>([emptyLine()])
const saving = ref(false)
const posting = ref(false)
const printing = ref(false)
const forbidden = ref(false)
const error = ref<string | null>(null)
const fieldErrors = ref<Record<string, string[]>>({})
const document = ref<StockReceipt | null>(null)
const lspWizardOpen = ref(false)
const lspWizardMode = ref<'qty' | 'cost' | 'unitCost' | 'netCost'>('qty')

type MarkdownMode = 'amount' | 'percent'
const MARKDOWN_STORAGE_KEY = 'xopti.stock-received.markdown-mode'
function loadMarkdownMode(): MarkdownMode {
  try {
    return localStorage.getItem(MARKDOWN_STORAGE_KEY) === 'percent' ? 'percent' : 'amount'
  } catch {
    return 'amount'
  }
}
const markdownMode = ref<MarkdownMode>(loadMarkdownMode())
const markdownChoice = ref<MarkdownMode>(markdownMode.value)
const markdownDialogOpen = ref(false)
const findOpen = ref(false)
const findQuery = ref('')
const findResults = ref<SkuSummary[]>([])
const findLoading = ref(false)
const findError = ref<string | null>(null)
const receivedOnMenu = ref(false)
const findDocumentOpen = ref(false)
const findDocumentNumber = ref('')
const findDocumentError = ref<string | null>(null)
const finding = ref(false)
let savedSnapshot: string | null = null

interface RecentReceipt {
  txNumber: string
  status: string
  statusText: string
  dateOfEntry: string
  totalCost: number
  supplierCode: string | null
  supplierName: string | null
}

const recentReceipts = ref<RecentReceipt[]>([])
const selectedRecent = ref<string | null>(null)
const findDocumentDrag = useDialogDrag()
const lspWizardDrag = useDialogDrag()
const markdownDrag = useDialogDrag()
const findSkuDrag = useDialogDrag()

const recentReceiptItems = computed(() => recentReceipts.value.map((row) => ({
  ...row,
  label: `${row.txNumber} · ${row.statusText} · ${row.dateOfEntry}`
    + (row.supplierName ? ` · ${row.supplierName}` : ''),
})))

async function loadRecentReceipts(): Promise<void> {
  try {
    recentReceipts.value = await getJson<RecentReceipt[]>(
      '/api/v1/purchasing/receipts/recent?limit=5')
  } catch {
    recentReceipts.value = []
  }
}

function onRecentSelected(value: string | null): void {
  if (!value) return
  findDocumentNumber.value = value
  // Picking a recent transaction carries out the lookup immediately.
  void findDocument()
}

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

// Toolbar state follows the legacy document status: a posted receipt
// cannot be saved or posted again, while a draft can do everything.
const isPosted = computed(() =>
  document.value !== null && document.value.status !== '0')
const statusLabel = computed(() => document.value?.statusText ?? 'Draft')
const canSave = computed(() => !isPosted.value && !saving.value)
const canPost = computed(() =>
  document.value !== null && !isPosted.value && !posting.value && !saving.value)
const canPrint = computed(() => document.value !== null && !printing.value)

const round4 = (value: number): number => Math.round(value * 10000) / 10000
const round2 = (value: number): number => Math.round(value * 100) / 100

// Legacy grid: columns 0-12 scroll horizontally while the six
// measure columns (Qty … LSP) stay pinned to the right edge. The
// widths here must match the <colgroup> widths below so the sticky
// offsets line up.
const FROZEN_COLUMNS = [
  { key: 'qty', width: 60 },
  { key: 'unitCost', width: 100 },
  { key: 'markdownAmount', width: 100 },
  { key: 'markdownPercent', width: 100 },
  { key: 'totalCost', width: 100 },
  { key: 'lsp', width: 100 },
  { key: 'actions', width: 36 },
] as const

const GRID_COLUMN_WIDTHS = [
  70, 130, 120, 120, 130, 110, 90, 80, 80, 80, 80, 80, 90, // 0-12
  60, 100, 100, 100, 100, 100, 36, // 13-19
] as const

// The Markdown dialog decides which of the two markdown entry columns is
// visible: the amount column (index 15) or the percent column (index 16).
const frozenColumns = computed(() => FROZEN_COLUMNS.filter((column) =>
  column.key !== 'markdownAmount' && column.key !== 'markdownPercent'
    ? true
    : column.key === (markdownMode.value === 'amount' ? 'markdownAmount' : 'markdownPercent')))

const gridColumnWidths = computed(() => GRID_COLUMN_WIDTHS.filter((_, index) =>
  markdownMode.value === 'amount' ? index !== 16 : index !== 15))

function frozenStyle(index: number): Record<string, string> {
  const width = frozenColumns.value[index].width
  const right = frozenColumns.value.slice(index + 1)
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

function lineTotal(line: Line): number {
  return round4(Math.max(0, Number(line.qty) || 0)
    * ((Number(line.unitCost) || 0) - (Number(line.markdownAmount) || 0)))
}

const enteredLines = computed(() => lines.value.filter((line) => line.sku.trim()))

const totalQty = computed(() =>
  enteredLines.value.reduce((sum, line) => sum + (Number(line.qty) || 0), 0))

const netPurchase = computed(() =>
  round4(enteredLines.value.reduce((sum, line) => sum + lineTotal(line), 0)))

const totalTax = computed(() => round4(Number(form.taxAmount) || 0))

const grossPurchase = computed(() =>
  round4(netPurchase.value + totalTax.value + (Number(form.freight) || 0)))

function todayIso(value: Date): string {
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
}

function toIsoDate(value: unknown): string | null {
  if (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value)) return value
  if (value instanceof Date && !Number.isNaN(value.getTime())) return todayIso(value)
  return null
}

function selectReceivedOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) form.receivedOn = iso
  receivedOnMenu.value = false
}

function errorFor(field: string): string | null {
  return (fieldErrors.value[field] ?? [])[0] ?? null
}

const fieldErrorMessages = computed(() =>
  [...new Set(Object.values(fieldErrors.value).flat())])

function lineError(index: number, field: string): string | null {
  return errorFor(`Lines[${index}].${field}`) ?? errorFor(field)
}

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

function syncMarkdownFromAmount(line: Line): void {
  line.markdownAmount = round4(Math.min(
    Math.max(Number(line.markdownAmount) || 0, 0), Number(line.unitCost) || 0))
  line.markdownPercent = line.unitCost
    ? round2((line.markdownAmount / line.unitCost) * 100) : 0
}

function syncMarkdownFromPercent(line: Line): void {
  line.markdownPercent = round2(Math.min(
    Math.max(Number(line.markdownPercent) || 0, 0), 100))
  line.markdownAmount = round4((Number(line.unitCost) || 0) * line.markdownPercent / 100)
}

function syncMarkdownFromUnitCost(line: Line): void {
  if (Number(line.markdownPercent) > 0) syncMarkdownFromPercent(line)
  else syncMarkdownFromAmount(line)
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

async function lookupSku(line: Line, fillPricing = true): Promise<void> {
  const sku = line.sku.trim()
  line.lookupError = null
  if (!sku) return
  try {
    const response = await api.request(
      `/api/v1/purchasing/skus/${encodeURIComponent(sku)}`,
      { headers: { Accept: 'application/json' } })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    const detail = await response.json() as ReceivingSku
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
      line.unitCost = Number(detail.averageCost) || 0
      line.lsp = Number(detail.leastSellingPrice) || 0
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

function applyLspWizard(): void {
  const freight = Number(form.freight) || 0
  for (const line of enteredLines.value) {
    const qty = Number(line.qty) || 0
    const total = lineTotal(line)
    if (lspWizardMode.value === 'qty' && totalQty.value > 0) {
      line.lsp = round4((Number(line.lsp) || 0) + freight / totalQty.value)
    } else if (lspWizardMode.value === 'cost' && netPurchase.value > 0 && qty > 0) {
      line.lsp = round4((Number(line.lsp) || 0)
        + (total * freight) / (netPurchase.value * qty))
    } else if (lspWizardMode.value === 'unitCost') {
      line.lsp = round4(Number(line.unitCost) || 0)
    } else if (lspWizardMode.value === 'netCost') {
      line.lsp = qty > 0 ? round4(total / qty) : 0
    }
  }
  lspWizardOpen.value = false
}

function openFindSku(): void {
  findSkuDrag.reset()
  findOpen.value = true
  findError.value = null
  if (findQuery.value.trim()) void searchSkus()
}

function openLspWizard(): void {
  lspWizardDrag.reset()
  lspWizardOpen.value = true
}

function openMarkdownDialog(): void {
  markdownDrag.reset()
  markdownChoice.value = markdownMode.value
  markdownDialogOpen.value = true
}

function applyMarkdownMode(): void {
  markdownMode.value = markdownChoice.value
  try {
    localStorage.setItem(MARKDOWN_STORAGE_KEY, markdownMode.value)
  } catch {
    // A blocked or full localStorage must not break column switching.
  }
  markdownDialogOpen.value = false
}

async function searchSkus(): Promise<void> {
  findLoading.value = true
  findError.value = null
  try {
    const query = new URLSearchParams({ search: findQuery.value.trim(), pageSize: '20' })
    const response = await api.request(
      `/api/v1/purchasing/skus?${query}`, { headers: { Accept: 'application/json' } })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    findResults.value = await response.json() as SkuSummary[]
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

function takeSnapshot(): void {
  savedSnapshot = JSON.stringify({
    form: { ...form },
    lines: lines.value.map((line) => ({ ...line })),
    document: document.value,
  })
}

function newDocument(): void {
  form.receivedOn = today
  form.staffName = ''
  form.supplierName = ''
  form.branchCode = defaultBranchCode.value || branchOptions.value[0]?.code || ''
  form.purchaseOrderNumber = ''
  form.invoiceNumber = ''
  form.particulars = ''
  form.freight = 0
  form.taxAmount = 0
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
    document: StockReceipt | null
  }
  Object.assign(form, snapshot.form)
  lines.value = snapshot.lines.map((line) => ({ ...emptyLine(), ...line }))
  document.value = snapshot.document
  error.value = null
  fieldErrors.value = {}
}

function normalizeReceiptNumber(value: string): string {
  return normalizeDocumentNumber(value, 'SR')
}

const normalizedFindNumber = computed(() => normalizeReceiptNumber(findDocumentNumber.value))

function openFindDocument(): void {
  findDocumentDrag.reset()
  findDocumentOpen.value = true
  findDocumentError.value = null
  findDocumentNumber.value = document.value?.txNumber ?? ''
  void loadRecentReceipts()
}

async function applyDocument(doc: StockReceipt): Promise<void> {
  document.value = doc
  form.receivedOn = doc.receivedOn
  form.staffName = staffOptions.value.find((option) => option.code === doc.staffCode)?.fullName
    ?? doc.staffCode ?? ''
  form.supplierName = supplierOptions.value.find((option) => option.code === doc.supplierCode)?.name
    ?? doc.supplierCode ?? ''
  form.purchaseOrderNumber = doc.purchaseOrderNumber ?? ''
  form.invoiceNumber = doc.invoiceNumber ?? ''
  form.particulars = doc.particulars ?? ''
  form.freight = Number(doc.freight) || 0
  lines.value = doc.lines.map((line) => ({
    ...emptyLine(),
    sku: line.sku,
    qty: line.qty,
    unitCost: line.unitCost,
    markdownAmount: line.markDownAmount,
    markdownPercent: line.markDownPercent,
    lsp: line.unitLsp,
  }))
  if (lines.value.length === 0) lines.value = [emptyLine()]
  error.value = null
  fieldErrors.value = {}
  takeSnapshot()
  // Refill the description columns without overwriting the saved prices.
  await Promise.all(lines.value.map((line) => lookupSku(line, false)))
}

async function findDocument(): Promise<void> {
  finding.value = true
  findDocumentError.value = null
  try {
    const response = await api.request(
      `/api/v1/purchasing/receipts/${encodeURIComponent(normalizedFindNumber.value)}`,
      { headers: { Accept: 'application/json' } })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    await applyDocument(await response.json() as StockReceipt)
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
    if (Number(line.markdownAmount) > Number(line.unitCost)) {
      errors[`Lines[${index}].MarkDownAmount`] = ['Markdown cannot exceed the unit cost.']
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

function receiptBody(): Record<string, unknown> {
  return {
    supplierCode: selectedSupplierCode.value,
    staffCode: selectedStaffCode.value || null,
    purchaseOrderNumber: form.purchaseOrderNumber.trim() || null,
    invoiceNumber: form.invoiceNumber.trim() || null,
    particulars: form.particulars.trim() || null,
    freight: Number(form.freight) || 0,
    receivedOn: form.receivedOn || null,
    lines: enteredLines.value.map((line) => ({
      sku: line.sku.trim(),
      lotNo: '',
      qty: Number(line.qty) || 0,
      unitCost: Number(line.unitCost) || 0,
      markDownAmount: Number(line.markdownAmount) || 0,
      markDownPercent: Number(line.markdownPercent) || 0,
      unitLsp: Number(line.lsp) || 0,
      taxCode: 'N',
      gstAmount: 0,
      pstAmount: 0,
    })),
    taxAmount: Number(form.taxAmount) || 0,
  }
}

async function save(): Promise<StockReceipt | null> {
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
        ? `/api/v1/purchasing/receipts/drafts/${encodeURIComponent(existing)}`
        : '/api/v1/purchasing/receipts/drafts',
      {
        method: existing ? 'PUT' : 'POST',
        headers: {
          'content-type': 'application/json',
          'Idempotency-Key': crypto.randomUUID(),
        },
        body: JSON.stringify(receiptBody()),
      })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    document.value = await response.json() as StockReceipt
    takeSnapshot()
    return document.value
  } catch (caught) {
    handleDocumentError(caught, 'The stock received document could not be saved.')
    return null
  } finally {
    saving.value = false
  }
}

async function postReceipt(): Promise<void> {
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
      `/api/v1/purchasing/receipts/${encodeURIComponent(doc.txNumber)}/post`,
      {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ branchCode: form.branchCode.trim() }),
      })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    document.value = await response.json() as StockReceipt
    takeSnapshot()
  } catch (caught) {
    handleDocumentError(caught, 'The receipt could not be posted.')
  } finally {
    posting.value = false
  }
}

async function printPosted(): Promise<void> {
  const current = document.value
  if (!current) return
  printing.value = true
  error.value = null
  try {
    const response = await api.request('/api/v1/special-reports/stock-received/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        transactionNumber: current.txNumber,
        reason: 'stock received print',
      }),
    })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    window.open(
      `/api/v1/special-reports/stock-received/preview?txNumber=${encodeURIComponent(current.txNumber)}`,
      '_blank')
  } catch (caught) {
    error.value = caught instanceof AppError ? caught.userMessage : 'The report could not be generated.'
  } finally {
    printing.value = false
  }
}

function formatPeriodValue(value: number | null): string {
  return value === null || value === undefined ? '' : String(value)
}

onMounted(() => {
  void loadOptions()
})
</script>

<template>
  <div class="stock-received-page" data-testid="stock-received-page">
    <div class="d-flex align-center flex-wrap ga-2 mb-4">
      <h1 class="text-h5">Stock Received</h1>
      <v-chip :color="isPosted ? 'success' : 'info'" variant="tonal" data-testid="stock-received-status">
        {{ document ? `${document.txNumber} · ${statusLabel}` : 'New document' }}
      </v-chip>
      <v-spacer />
      <v-btn prepend-icon="mdi-magnify" variant="text" data-testid="stock-received-find"
        @click="openFindDocument">
        Find
      </v-btn>
      <v-btn prepend-icon="mdi-plus" variant="text" data-testid="stock-received-new" @click="newDocument">
        New
      </v-btn>
      <v-btn prepend-icon="mdi-undo" variant="text" data-testid="stock-received-undo" @click="undo">
        Undo
      </v-btn>
      <v-btn color="primary" prepend-icon="mdi-content-save" data-testid="stock-received-save"
        :disabled="!canSave" :loading="saving" @click="save">
        Save
      </v-btn>
      <v-btn prepend-icon="mdi-printer" variant="tonal" data-testid="stock-received-print"
        :disabled="!canPrint" :loading="printing" @click="printPosted">
        Print
      </v-btn>
      <v-btn color="success" prepend-icon="mdi-check-decagram" data-testid="stock-received-post"
        :disabled="!canPost" :loading="posting" @click="postReceipt">
        Post
      </v-btn>
    </div>

    <v-alert v-if="forbidden" type="error" variant="tonal" class="mb-4" data-testid="stock-received-forbidden">
      You do not have permission to receive stock.
    </v-alert>
    <v-alert v-else-if="error" type="error" variant="tonal" class="mb-4" data-testid="stock-received-error">
      <div>{{ error }}</div>
      <ul v-if="fieldErrorMessages.length" class="mt-1">
        <li v-for="message in fieldErrorMessages" :key="message">{{ message }}</li>
      </ul>
    </v-alert>
    <v-alert v-if="document" :type="isPosted ? 'success' : 'info'" variant="tonal" class="mb-4"
      data-testid="stock-received-saved">
      {{ document.txNumber }} · {{ statusLabel }} · Qty {{ document.totalQuantity }} ·
      Cost {{ money(document.netPurchase) }} · Tax {{ money(document.totalTax) }}
    </v-alert>

    <v-card variant="outlined" class="mb-4" data-testid="stock-received-header">
      <v-card-title>Header</v-card-title>
      <v-card-text>
        <v-row dense>
          <v-col cols="12" md="3">
            <v-menu v-model="receivedOnMenu" :close-on-content-click="false">
              <template #activator="{ props: activatorProps }">
                <v-text-field v-bind="activatorProps" v-model="form.receivedOn"
                  label="Received on (yyyy-MM-dd)" density="compact"
                  data-testid="stock-received-date" :error-messages="errorFor('ReceivedOn')" />
              </template>
              <v-date-picker data-testid="stock-received-date-picker"
                :model-value="form.receivedOn"
                @update:model-value="selectReceivedOn" />
            </v-menu>
          </v-col>
          <v-col cols="12" md="3">
            <v-combobox v-model="form.staffName" :items="staffNames" label="Received by"
              density="compact" clearable data-testid="stock-received-staff"
              :error-messages="errorFor('StaffCode')" />
          </v-col>
          <v-col cols="12" md="3">
            <v-combobox v-model="form.supplierName" :items="supplierNames" label="Supplier"
              density="compact" clearable data-testid="stock-received-supplier"
              :error-messages="errorFor('SupplierCode')" />
          </v-col>
          <v-col cols="12" md="3">
            <v-select v-model="form.branchCode" :items="branchOptions" item-title="name"
              item-value="code" label="Branch" density="compact"
              persistent-hint hint="Branch receiving the stock"
              data-testid="stock-received-branch" :error-messages="errorFor('BranchCode')" />
          </v-col>
          <v-col cols="12" md="3">
            <v-text-field v-model="form.purchaseOrderNumber" label="Purchase order number" density="compact"
              maxlength="10" data-testid="stock-received-po" :error-messages="errorFor('PurchaseOrderNumber')" />
          </v-col>
          <v-col cols="12" md="3">
            <v-text-field v-model="form.invoiceNumber" label="Invoice number" density="compact"
              maxlength="10" data-testid="stock-received-invoice" :error-messages="errorFor('InvoiceNumber')" />
          </v-col>
          <v-col cols="12" md="6">
            <v-text-field v-model="form.particulars" label="Particular" density="compact"
              data-testid="stock-received-particular" :error-messages="errorFor('Particulars')" />
          </v-col>
        </v-row>
      </v-card-text>
    </v-card>

    <v-card variant="outlined" class="mb-4" data-testid="stock-received-details">
      <v-card-title class="d-flex align-center flex-wrap ga-2">
        Details
        <v-spacer />
        <v-btn prepend-icon="mdi-magnify" variant="text" data-testid="stock-received-find-sku"
          @click="openFindSku">
          Find SKU
        </v-btn>
        <v-btn prepend-icon="mdi-trending-down" variant="text"
          data-testid="stock-received-markdown" @click="openMarkdownDialog">
          Markdown
        </v-btn>
        <v-btn prepend-icon="mdi-format-list-numbered" variant="text"
          data-testid="stock-received-lsp-wizard" @click="openLspWizard">
          LSP Wizard
        </v-btn>
        <v-btn prepend-icon="mdi-plus" variant="text" data-testid="stock-received-add-line" @click="addLine">
          Add line
        </v-btn>
      </v-card-title>
      <v-card-text>
        <div class="stock-received-grid">
          <table class="stock-grid" data-testid="stock-received-lines">
            <colgroup>
              <col v-for="(width, column) in gridColumnWidths" :key="column"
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
                  data-testid="stock-grid-header-qty">Qty</th>
                <th class="frozen input-cell" :style="frozenStyle(1)">Unit Cost</th>
                <th v-if="markdownMode === 'amount'" class="frozen input-cell"
                  :style="frozenStyle(2)">Markdown $</th>
                <th v-if="markdownMode === 'percent'" class="frozen input-cell"
                  :style="frozenStyle(2)">Markdown %</th>
                <th class="frozen" :style="frozenStyle(3)">Total Cost</th>
                <th class="frozen input-cell" :style="frozenStyle(4)"
                  data-testid="stock-grid-header-lsp">LSP</th>
                <th class="frozen" :style="frozenStyle(5)" />
              </tr>
            </thead>
            <tbody>
              <template v-for="(line, index) in lines" :key="index">
                <tr>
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
                  <td>{{ formatPeriodValue(line.bridge) }}</td>
                  <td>{{ formatPeriodValue(line.temple) }}</td>
                  <td>{{ formatPeriodValue(line.sphere) }}</td>
                  <td>{{ formatPeriodValue(line.cylinder) }}</td>
                  <td>{{ formatPeriodValue(line.baseCurve) }}</td>
                  <td class="frozen frozen-left-edge input-cell" :style="frozenStyle(0)">
                    <v-text-field v-model.number="line.qty" type="number" min="1" density="compact"
                      hide-details :data-testid="`line-qty-${index}`"
                      :error-messages="lineError(index, 'Quantity') ? [lineError(index, 'Quantity')!] : []" />
                  </td>
                  <td class="frozen input-cell" :style="frozenStyle(1)">
                    <v-text-field v-model.number="line.unitCost" type="number" step="0.0001" min="0"
                      density="compact" hide-details :data-testid="`line-unit-cost-${index}`"
                      @update:model-value="syncMarkdownFromUnitCost(line)" />
                  </td>
                  <td v-if="markdownMode === 'amount'" class="frozen input-cell"
                    :style="frozenStyle(2)">
                    <v-text-field v-model.number="line.markdownAmount" type="number" step="0.0001"
                      min="0" density="compact" hide-details :data-testid="`line-markdown-amount-${index}`"
                      @update:model-value="syncMarkdownFromAmount(line)" />
                  </td>
                  <td v-if="markdownMode === 'percent'" class="frozen input-cell"
                    :style="frozenStyle(2)">
                    <v-text-field v-model.number="line.markdownPercent" type="number" step="0.01"
                      min="0" max="100" density="compact" hide-details
                      :data-testid="`line-markdown-percent-${index}`"
                      @update:model-value="syncMarkdownFromPercent(line)" />
                  </td>
                  <td class="frozen" :style="frozenStyle(3)">{{ money(lineTotal(line)) }}</td>
                  <td class="frozen input-cell" :style="frozenStyle(4)">
                    <v-text-field v-model.number="line.lsp" type="number" step="0.0001" min="0"
                      density="compact" hide-details :data-testid="`line-lsp-${index}`" />
                  </td>
                  <td class="frozen" :style="frozenStyle(5)">
                    <v-tooltip text="Remove line">
                      <template #activator="{ props: tooltipProps }">
                        <v-btn v-bind="tooltipProps" icon="mdi-close" size="small" variant="text"
                          color="error" :data-testid="`line-remove-${index}`"
                          @click="removeLine(index)" />
                      </template>
                    </v-tooltip>
                  </td>
                </tr>
              </template>
            </tbody>
          </table>
        </div>
      </v-card-text>
    </v-card>

    <v-card variant="outlined" data-testid="stock-received-totals">
      <v-card-title>Total</v-card-title>
      <v-card-text>
        <v-row dense>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="String(totalQty)" label="Qty" readonly density="compact"
              data-testid="stock-received-total-qty" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="money(netPurchase)" label="Net purchase" readonly
              density="compact" data-testid="stock-received-net-purchase" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field v-model.number="form.taxAmount" type="number" step="0.0001" min="0"
              label="Total tax" density="compact" data-testid="stock-received-total-tax" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field v-model.number="form.freight" type="number" step="0.0001" min="0"
              label="Freight" density="compact" data-testid="stock-received-freight" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="money(grossPurchase)" label="Gross purchase" readonly
              density="compact" data-testid="stock-received-gross-purchase" />
          </v-col>
        </v-row>
      </v-card-text>
    </v-card>

    <v-dialog v-model="findDocumentOpen" max-width="460">
      <v-card class="draggable-dialog" data-testid="stock-received-find-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="findDocumentDrag.onDragStart">
          Find Stock Received
        </v-card-title>
        <v-card-text>
          <v-alert v-if="findDocumentError" type="error" variant="tonal" class="mb-4"
            data-testid="stock-received-find-error">
            {{ findDocumentError }}
          </v-alert>
          <v-text-field v-model="findDocumentNumber" label="Transaction number" density="compact"
            placeholder="1234 or SR00001234" data-testid="stock-received-find-number"
            @keyup.enter="findDocument" />
          <v-select v-model="selectedRecent" :items="recentReceiptItems" item-title="label"
            item-value="txNumber" label="Recent transactions" density="compact" clearable
            class="mt-3" data-testid="stock-received-find-recent"
            @update:model-value="onRecentSelected" />
          <div class="text-caption text-medium-emphasis">
            Will look up {{ normalizedFindNumber }}
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-received-find-cancel" @click="findDocumentOpen = false">Cancel</v-btn>
          <v-btn color="primary" data-testid="stock-received-find-ok" :loading="finding"
            @click="findDocument">
            Find
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="lspWizardOpen" max-width="420">
      <v-card class="draggable-dialog" data-testid="stock-received-lsp-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="lspWizardDrag.onDragStart">
          LSP Wizard
        </v-card-title>
        <v-card-text>
          <v-radio-group v-model="lspWizardMode">
            <v-radio label="By Qty" value="qty" />
            <v-radio label="By Cost" value="cost" />
            <v-radio label="Equals Unit Cost" value="unitCost" />
            <v-radio label="Equals Net Cost" value="netCost" />
          </v-radio-group>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-received-lsp-cancel" @click="lspWizardOpen = false">Cancel</v-btn>
          <v-btn color="primary" data-testid="stock-received-lsp-ok" @click="applyLspWizard">OK</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="markdownDialogOpen" max-width="420">
      <v-card class="draggable-dialog" data-testid="stock-received-markdown-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="markdownDrag.onDragStart">
          Markdown
        </v-card-title>
        <v-card-text>
          <v-radio-group v-model="markdownChoice">
            <v-radio label="By Markdown $" value="amount"
              data-testid="stock-received-markdown-amount" />
            <v-radio label="By Markdown %" value="percent"
              data-testid="stock-received-markdown-percent" />
          </v-radio-group>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-received-markdown-cancel"
            @click="markdownDialogOpen = false">Cancel</v-btn>
          <v-btn color="primary" data-testid="stock-received-markdown-ok"
            @click="applyMarkdownMode">OK</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="findOpen" max-width="720">
      <v-card class="draggable-dialog" data-testid="stock-received-find-sku-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="findSkuDrag.onDragStart">
          Find SKU
        </v-card-title>
        <v-card-text>
          <v-alert v-if="findError" type="error" variant="tonal" class="mb-4">{{ findError }}</v-alert>
          <div class="d-flex ga-2 mb-4">
            <v-text-field v-model="findQuery" label="SKU, model, brand or description"
              density="compact" hide-details data-testid="stock-received-find-input"
              @keyup.enter="searchSkus" />
            <v-btn color="primary" prepend-icon="mdi-magnify" data-testid="stock-received-find-search"
              :loading="findLoading" @click="searchSkus">Search</v-btn>
          </div>
          <v-list v-if="findResults.length" density="compact">
            <v-list-item v-for="(row, index) in findResults" :key="row.sku"
              :data-testid="`stock-received-find-result-${index}`" @click="chooseSku(row)">
              <v-list-item-title>{{ row.sku }} · {{ row.name ?? row.brandDescription ?? '' }}</v-list-item-title>
              <v-list-item-subtitle>{{ row.categoryName ?? '' }}</v-list-item-subtitle>
            </v-list-item>
          </v-list>
          <div v-else class="text-body-2 text-medium-emphasis">No matching SKUs.</div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="stock-received-find-close" @click="findOpen = false">Close</v-btn>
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

.stock-received-grid {
  overflow-x: auto;
}

.stock-grid {
  table-layout: fixed;
  width: 1890px;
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

/* Input columns keep a tighter 4px gutter on each side. */
.stock-grid th.input-cell,
.stock-grid td.input-cell {
  padding-left: 4px;
  padding-right: 4px;
}

.stock-grid .input-cell :deep(.v-field__input) {
  padding-left: 4px;
  padding-right: 4px;
}

.stock-grid thead th {
  background: rgb(var(--v-theme-surface));
  font-weight: 600;
}

/* Column 0 stays at the left edge, columns 13-18 stay at the right
   edge; columns 1-12 are the horizontally scrolling region. */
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

/* Numeric fields are typed, not stepped: hide the browser number spinners. */
.stock-received-page :deep(input[type='number'])::-webkit-outer-spin-button,
.stock-received-page :deep(input[type='number'])::-webkit-inner-spin-button {
  -webkit-appearance: none;
  margin: 0;
}

.stock-received-page :deep(input[type='number']) {
  -moz-appearance: textfield;
  appearance: textfield;
}
</style>
