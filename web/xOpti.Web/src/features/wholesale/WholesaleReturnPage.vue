<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { api } from '@/api/client'
import { appErrorFromResponse, AppError } from '@/api/problems'
import { useDialogDrag } from '@/composables/useDialogDrag'
import { normalizeDocumentNumber } from '@/utils/documentNumber'

interface WholesaleSku {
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
  unitCost: number
  markdownAmount: number
  markdownPercent: number
  lsp: number
  lookupError: string | null
}

interface ReturnLine {
  rowNo: number
  sku: string
  description: string | null
  quantity: number
  unitAmount: number
  discountAmount: number
  amount: number
  taxA: number
  taxB: number
  taxCode: string | null
}

interface Tender { method: string; amount: number; reference: string | null }

interface WholesaleReturn {
  txNumber: string
  customerId: number
  customerName: string | null
  staffCode: string | null
  status: string
  dateOfEntry: string
  termsCode: string | null
  dueDate: string | null
  purchaseOrderNumber: string | null
  totalSale: number
  taxA: number
  taxB: number
  totalAmount: number
  paid: number
  lines: ReturnLine[]
  tenders: Tender[]
  refNumber: string | null
  particulars: string | null
  freight: number
  supplierCode: string | null
  supplierName: string | null
}

interface RecentReturn {
  txNumber: string
  status: string
  customerName: string | null
  dateOfEntry: string
}

interface StaffOption { code: string; fullName: string }
interface SupplierOption { code: string; name: string }
interface PaymentOption { code: string; name: string }

const today = (() => {
  const value = new Date()
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
})()

const form = reactive({
  returnedOn: today,
  staffName: '',
  buyerName: '',
  refNumber: '',
  particulars: '',
  freight: 0,
  tenderMethod: 'C',
})

function emptyLine(): Line {
  return {
    sku: '', category: '', brand: '', model: '', material: '', color: '', size: '',
    sphere: null, cylinder: null, baseCurve: null, bridge: null, temple: null,
    qty: 1, unitCost: 0, markdownAmount: 0, markdownPercent: 0, lsp: 0,
    lookupError: null,
  }
}

const lines = ref<Line[]>([emptyLine()])
const saving = ref(false)
const posting = ref(false)
const printing = ref(false)

type MarkdownMode = 'amount' | 'percent'
const MARKDOWN_STORAGE_KEY = 'xopti.wholesale-return.markdown-mode'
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
const forbidden = ref(false)
const error = ref<string | null>(null)
const fieldErrors = ref<Record<string, string[]>>({})
const document = ref<WholesaleReturn | null>(null)
const returnedOnMenu = ref(false)
const findOpen = ref(false)
const findQuery = ref('')
const findResults = ref<SkuSummary[]>([])
const findLoading = ref(false)
const findError = ref<string | null>(null)
const findDocumentOpen = ref(false)
const findDocumentNumber = ref('')
const findDocumentError = ref<string | null>(null)
const finding = ref(false)
const recentReturns = ref<RecentReturn[]>([])
const selectedRecent = ref<string | null>(null)
let savedSnapshot: string | null = null

const findDocumentDrag = useDialogDrag()
const markdownDrag = useDialogDrag()
const findSkuDrag = useDialogDrag()

const staffOptions = ref<StaffOption[]>([])
const supplierOptions = ref<SupplierOption[]>([])
const paymentOptions = ref<PaymentOption[]>([])
const taxRates = ref({ gstRate: 0, pstRate: 0 })

const staffNames = computed(() => staffOptions.value.map((option) => option.fullName))
const supplierNames = computed(() => supplierOptions.value.map((option) => option.name))
const selectedStaffCode = computed(() =>
  staffOptions.value.find((option) => option.fullName === form.staffName)?.code ?? '')
const selectedSupplierCode = computed(() =>
  supplierOptions.value.find((option) => option.name === form.buyerName)?.code ?? '')

const isPosted = computed(() =>
  document.value !== null && document.value.status !== '0' && document.value.status !== 'draft')
const statusLabel = computed(() => document.value
  ? (isPosted.value ? 'Posted' : 'Draft') : 'Draft')
const canSave = computed(() => !isPosted.value && !saving.value)
const canPost = computed(() =>
  document.value !== null && !isPosted.value && !posting.value && !saving.value)
const canPrint = computed(() => document.value !== null && !printing.value)

const recentReturnItems = computed(() => recentReturns.value.map((row) => ({
  ...row,
  label: `${row.txNumber} · ${row.status === 'posted' ? 'Posted' : 'Draft'} · ${row.dateOfEntry}`
    + (row.customerName ? ` · ${row.customerName}` : ''),
})))

const round4 = (value: number): number => Math.round(value * 10000) / 10000
const round2 = (value: number): number => Math.round(value * 100) / 100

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
const netReturn = computed(() =>
  round4(enteredLines.value.reduce((sum, line) => sum + lineTotal(line), 0)))
const estimatedTax = computed(() => round4(enteredLines.value.reduce((sum, line) => {
  const amount = lineTotal(line)
  return sum + amount * (taxRates.value.gstRate + taxRates.value.pstRate) / 100
}, 0)))
const totalTax = computed(() => document.value
  ? round4(document.value.taxA + document.value.taxB)
  : estimatedTax.value)
const grossReturn = computed(() =>
  round4(netReturn.value + totalTax.value + (Number(form.freight) || 0)))

function todayIso(value: Date): string {
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
}

function toIsoDate(value: unknown): string | null {
  if (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value)) return value
  if (value instanceof Date && !Number.isNaN(value.getTime())) return todayIso(value)
  return null
}

function selectReturnedOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) form.returnedOn = iso
  returnedOnMenu.value = false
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

async function getJson<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await api.request(path, {
    ...init, headers: { Accept: 'application/json', ...(init?.headers ?? {}) },
  })
  if (!response.ok) throw await appErrorFromResponse(response, null)
  return await response.json() as T
}

async function loadOptions(): Promise<void> {
  const [staff, suppliers, payments, rates] = await Promise.allSettled([
    getJson<StaffOption[]>('/api/v1/purchasing/staff'),
    getJson<SupplierOption[]>('/api/v1/purchasing/suppliers'),
    getJson<Array<{ code: string; nameShort: string }>>('/api/v1/sales/payment-methods'),
    getJson<{ gstRate: number; pstRate: number }>('/api/v1/wholesale/tax-rates'),
  ])
  if (staff.status === 'fulfilled') staffOptions.value = staff.value
  if (suppliers.status === 'fulfilled') supplierOptions.value = suppliers.value
  if (payments.status === 'fulfilled') {
    paymentOptions.value = payments.value.map((row) => ({
      code: row.code, name: row.nameShort || row.code,
    }))
    if (paymentOptions.value.length
      && !paymentOptions.value.some((row) => row.code === form.tenderMethod)) {
      form.tenderMethod = paymentOptions.value[0].code
    }
  }
  if (rates.status === 'fulfilled') taxRates.value = rates.value
}

async function lookupSku(line: Line, fillPricing = true): Promise<void> {
  const sku = line.sku.trim()
  line.lookupError = null
  if (!sku) return
  try {
    const detail = await getJson<WholesaleSku>(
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
      line.unitCost = Number(detail.averageCost) || 0
      line.lsp = Number(detail.leastSellingPrice) || 0
    }
  } catch (caught) {
    line.lookupError = caught instanceof AppError
      ? caught.userMessage : 'The SKU lookup failed.'
  }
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

function normalizeReturnNumber(value: string): string {
  return normalizeDocumentNumber(value, 'WR')
}

const normalizedFindNumber = computed(() => normalizeReturnNumber(findDocumentNumber.value))

function openFindDocument(): void {
  findDocumentDrag.reset()
  findDocumentOpen.value = true
  findDocumentError.value = null
  findDocumentNumber.value = document.value?.txNumber ?? ''
  void loadRecentReturns()
}

async function loadRecentReturns(): Promise<void> {
  try {
    recentReturns.value = await getJson<RecentReturn[]>(
      '/api/v1/wholesale/returns/recent?limit=5')
  } catch {
    recentReturns.value = []
  }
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
  form.returnedOn = today
  form.staffName = ''
  form.buyerName = ''
  form.refNumber = ''
  form.particulars = ''
  form.freight = 0
  form.tenderMethod = paymentOptions.value[0]?.code ?? 'C'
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
    document: WholesaleReturn | null
  }
  Object.assign(form, snapshot.form)
  lines.value = snapshot.lines.map((line) => ({ ...emptyLine(), ...line }))
  document.value = snapshot.document
  error.value = null
  fieldErrors.value = {}
}

async function applyDocument(doc: WholesaleReturn): Promise<void> {
  document.value = doc
  form.returnedOn = doc.dateOfEntry.slice(0, 10)
  form.staffName = staffOptions.value.find((option) =>
    option.code === doc.staffCode)?.fullName ?? doc.staffCode ?? ''
  form.buyerName = supplierOptions.value.find((option) =>
    option.code === doc.supplierCode)?.name
    ?? doc.supplierName ?? doc.customerName ?? ''
  form.refNumber = doc.refNumber ?? ''
  form.particulars = doc.particulars ?? ''
  // Freight is stored with the legacy sign (negative on a return) but is
  // entered and displayed as a positive charge.
  form.freight = Math.abs(Number(doc.freight) || 0)
  form.tenderMethod = doc.tenders[0]?.method ?? paymentOptions.value[0]?.code ?? 'C'
  lines.value = doc.lines.map((line) => ({
    ...emptyLine(),
    sku: line.sku,
    qty: line.quantity,
    unitCost: Number(line.unitAmount),
    markdownAmount: line.quantity ? round4(Number(line.discountAmount) / line.quantity) : 0,
    markdownPercent: line.quantity && Number(line.unitAmount)
      ? round2(Number(line.discountAmount) / line.quantity / Number(line.unitAmount) * 100)
      : 0,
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
    const doc = await getJson<WholesaleReturn>(
      `/api/v1/wholesale/returns/${encodeURIComponent(normalizedFindNumber.value)}`)
    await applyDocument(doc)
    findDocumentOpen.value = false
  } catch (caught) {
    findDocumentError.value = caught instanceof AppError
      ? (Object.values(caught.fieldErrors)[0]?.[0] ?? caught.userMessage)
      : 'The return could not be loaded.'
  } finally {
    finding.value = false
  }
}

function validate(): boolean {
  const errors: Record<string, string[]> = {}
  if (!form.buyerName.trim()) errors.SupplierCode = ['Buyer is required.']
  else if (!selectedSupplierCode.value) errors.SupplierCode = ['Select a buyer from the list.']
  if (!form.staffName.trim()) errors.StaffCode = ['Handled by is required.']
  else if (!selectedStaffCode.value) errors.StaffCode = ['Select a staff member from the list.']
  if (!form.returnedOn) errors.ReturnedOn = ['Returned on is required.']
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

function returnBody(): Record<string, unknown> {
  return {
    originalInvoiceNumber: form.refNumber.trim() || '',
    customerId: 0,
    supplierCode: selectedSupplierCode.value,
    staffCode: selectedStaffCode.value,
    lines: enteredLines.value.map((line, index) => ({
      originalRowNo: index + 1,
      quantity: Number(line.qty) || 0,
      restock: true,
      dispositionReason: null,
      sku: line.sku.trim(),
      unitAmount: Number(line.unitCost) || 0,
      markDownAmount: round4((Number(line.qty) || 0) * (Number(line.markdownAmount) || 0)),
      markDownPercent: Number(line.markdownPercent) || 0,
      unitLsp: Number(line.lsp) || 0,
    })),
    tenders: [{
      method: form.tenderMethod,
      amount: 0,
      reference: null,
    }],
    reason: 'wholesale return save',
    returnedOn: form.returnedOn || null,
    manualEntry: true,
    refNumber: form.refNumber.trim() || null,
    particulars: form.particulars.trim() || null,
    freight: Number(form.freight) || 0,
  }
}

async function save(): Promise<WholesaleReturn | null> {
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
    const body = returnBody()
    const response = await api.request(
      existing
        ? `/api/v1/wholesale/returns/${encodeURIComponent(existing)}`
        : '/api/v1/wholesale/returns',
      {
        method: existing ? 'PUT' : 'POST',
        headers: {
          'content-type': 'application/json',
          'Idempotency-Key': crypto.randomUUID(),
        },
        body: JSON.stringify(body),
      })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    document.value = await response.json() as WholesaleReturn
    takeSnapshot()
    return document.value
  } catch (caught) {
    handleDocumentError(caught, 'The wholesale return could not be saved.')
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
  posting.value = true
  try {
    const response = await api.request(
      `/api/v1/wholesale/returns/${encodeURIComponent(doc.txNumber)}/post`,
      {
        method: 'POST',
        headers: {
          'content-type': 'application/json',
          'Idempotency-Key': crypto.randomUUID(),
        },
        body: JSON.stringify({
          tenders: [{
            method: form.tenderMethod,
            amount: round4(Math.abs(doc.totalAmount)),
            reference: null,
          }],
          reason: 'wholesale return post',
        }),
      })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    document.value = await response.json() as WholesaleReturn
    takeSnapshot()
  } catch (caught) {
    handleDocumentError(caught, 'The wholesale return could not be posted.')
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
    const response = await api.request(
      `/api/v1/wholesale/returns/${encodeURIComponent(current.txNumber)}/prints`,
      {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({
          reprint: false,
          terminalCode: '01',
          reason: 'wholesale return print',
        }),
      })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    // The preview endpoint serves the PDF inline with the readable
    // file name, so the browser tab lets the user review and download it.
    window.open(
      `/api/v1/wholesale/returns/${encodeURIComponent(current.txNumber)}/preview`,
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
  <div class="wholesale-return-page" data-testid="wholesale-return-page">
    <div class="d-flex align-center flex-wrap ga-2 mb-4">
      <h1 class="text-h5">Wholesale Return</h1>
      <v-chip :color="isPosted ? 'success' : 'info'" variant="tonal" data-testid="return-status-chip">
        {{ document ? `${document.txNumber} · ${statusLabel}` : 'New document' }}
      </v-chip>
      <v-spacer />
      <v-btn prepend-icon="mdi-magnify" variant="text" data-testid="return-find"
        @click="openFindDocument">Find</v-btn>
      <v-btn prepend-icon="mdi-plus" variant="text" data-testid="return-new"
        @click="newDocument">New</v-btn>
      <v-btn prepend-icon="mdi-undo" variant="text" data-testid="return-undo"
        @click="undo">Undo</v-btn>
      <v-btn color="primary" prepend-icon="mdi-content-save" data-testid="return-save"
        :disabled="!canSave" :loading="saving" @click="save">Save</v-btn>
      <v-btn prepend-icon="mdi-printer" variant="tonal" data-testid="return-print"
        :disabled="!canPrint" :loading="printing" @click="printDocument">Print</v-btn>
      <v-btn color="success" prepend-icon="mdi-check-decagram" data-testid="return-post"
        :disabled="!canPost" :loading="posting" @click="postDocument">Post</v-btn>
    </div>

    <v-alert v-if="forbidden" type="error" variant="tonal" class="mb-4" data-testid="return-forbidden">
      You do not have permission to post wholesale returns.
    </v-alert>
    <v-alert v-else-if="error" type="error" variant="tonal" class="mb-4" data-testid="return-error">
      <div>{{ error }}</div>
      <ul v-if="fieldErrorMessages.length" class="mt-1">
        <li v-for="message in fieldErrorMessages" :key="message">{{ message }}</li>
      </ul>
    </v-alert>
    <v-alert v-if="document" :type="isPosted ? 'success' : 'info'" variant="tonal" class="mb-4"
      data-testid="return-notice">
      {{ document.txNumber }} · {{ statusLabel }} ·
      Qty {{ document.lines.reduce((sum, line) => sum + Math.abs(Number(line.quantity) || 0), 0) }} ·
      Total {{ money(document.totalAmount) }}
    </v-alert>

    <v-card variant="outlined" class="mb-4" data-testid="return-header">
      <v-card-title>Header</v-card-title>
      <v-card-text>
        <v-row dense>
          <v-col cols="12" md="3">
            <v-menu v-model="returnedOnMenu" :close-on-content-click="false">
              <template #activator="{ props: activatorProps }">
                <v-text-field v-bind="activatorProps" v-model="form.returnedOn"
                  label="Returned on (yyyy-MM-dd)" density="compact" :disabled="isPosted"
                  data-testid="return-date" :error-messages="errorFor('ReturnedOn')" />
              </template>
              <v-date-picker data-testid="return-date-picker" :model-value="form.returnedOn"
                @update:model-value="selectReturnedOn" />
            </v-menu>
          </v-col>
          <v-col cols="12" md="3">
            <v-combobox v-model="form.staffName" :items="staffNames" label="Handled by"
              density="compact" clearable data-testid="return-staff"
              :error-messages="errorFor('StaffCode')" />
          </v-col>
          <v-col cols="12" md="3">
            <v-text-field :model-value="document?.txNumber ?? 'Assigned on save'"
              label="Return Number" density="compact" readonly data-testid="return-number" />
          </v-col>
          <v-col cols="12" md="3">
            <v-combobox v-model="form.buyerName" :items="supplierNames" label="Buyer Name"
              density="compact" clearable data-testid="return-customer"
              :error-messages="errorFor('SupplierCode')" />
          </v-col>
          <v-col cols="12" md="3">
            <v-text-field v-model="form.refNumber" label="Ref. Invoice No." density="compact"
              maxlength="10" data-testid="return-ref" :error-messages="errorFor('RefNumber')" />
          </v-col>
          <v-col cols="12" md="9">
            <v-text-field v-model="form.particulars" label="Particular" density="compact"
              data-testid="return-particular" :error-messages="errorFor('Particulars')" />
          </v-col>
        </v-row>
      </v-card-text>
    </v-card>

    <v-card variant="outlined" class="mb-4" data-testid="return-details">
      <v-card-title class="d-flex align-center flex-wrap ga-2">
        Details
        <v-spacer />
        <v-btn prepend-icon="mdi-magnify" variant="text" data-testid="return-find-sku"
          @click="openFindSku">Find SKU</v-btn>
        <v-btn prepend-icon="mdi-trending-down" variant="text" data-testid="return-markdown"
          @click="openMarkdownDialog">Markdown</v-btn>
        <v-btn prepend-icon="mdi-plus" variant="text" data-testid="return-add-line"
          @click="addLine">Add line</v-btn>
      </v-card-title>
      <v-card-text>
        <div class="wholesale-return-grid">
          <table class="stock-grid" data-testid="return-lines">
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
                  data-testid="return-grid-header-qty">Qty</th>
                <th class="frozen input-cell" :style="frozenStyle(1)">Unit Cost</th>
                <th v-if="markdownMode === 'amount'" class="frozen input-cell"
                  :style="frozenStyle(2)">Markdown $</th>
                <th v-if="markdownMode === 'percent'" class="frozen input-cell"
                  :style="frozenStyle(2)">Markdown %</th>
                <th class="frozen" :style="frozenStyle(3)">Total Cost</th>
                <th class="frozen input-cell" :style="frozenStyle(4)">LSP</th>
                <th class="frozen" :style="frozenStyle(5)" />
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
                    hide-details :data-testid="`line-qty-${index}`" />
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
            </tbody>
          </table>
        </div>
      </v-card-text>
    </v-card>

    <v-card variant="outlined" class="mb-4" data-testid="return-totals">
      <v-card-title>Total</v-card-title>
      <v-card-text>
        <v-row dense>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="String(totalQty)" label="Total Qty" readonly
              density="compact" data-testid="return-total-qty" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="money(netReturn)" label="Net Return" readonly
              density="compact" data-testid="return-net-return" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="money(totalTax)" label="Total Tax" readonly
              density="compact" data-testid="return-total-tax" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field v-model.number="form.freight" type="number" step="0.0001" min="0"
              label="Freight" density="compact" data-testid="return-freight" />
          </v-col>
          <v-col cols="12" sm="6" md>
            <v-text-field :model-value="money(grossReturn)" label="Gross Return" readonly
              density="compact" data-testid="return-gross-return" />
          </v-col>
        </v-row>
        <v-row dense class="mt-2">
          <v-col cols="12" md="3">
            <v-select v-model="form.tenderMethod" :items="paymentOptions" item-title="name"
              item-value="code" label="Payment method" density="compact"
              data-testid="return-tender-method" />
          </v-col>
        </v-row>
      </v-card-text>
    </v-card>

    <v-dialog v-model="findDocumentOpen" max-width="460">
      <v-card class="draggable-dialog" data-testid="return-find-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="findDocumentDrag.onDragStart">
          Find Wholesale Return
        </v-card-title>
        <v-card-text>
          <v-alert v-if="findDocumentError" type="error" variant="tonal" class="mb-4"
            data-testid="return-find-error">{{ findDocumentError }}</v-alert>
          <v-text-field v-model="findDocumentNumber" label="Return number" density="compact"
            placeholder="1234 or WR00001234" data-testid="return-find-number"
            @keyup.enter="findDocument" />
          <v-select v-model="selectedRecent" :items="recentReturnItems" item-title="label"
            item-value="txNumber" label="Recent returns" density="compact" clearable
            class="mt-3" data-testid="return-find-recent"
            @update:model-value="onRecentSelected" />
          <div class="text-caption text-medium-emphasis">Will look up {{ normalizedFindNumber }}</div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="return-find-cancel" @click="findDocumentOpen = false">Cancel</v-btn>
          <v-btn color="primary" data-testid="return-find-ok" :loading="finding"
            @click="findDocument">Find</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="markdownDialogOpen" max-width="420">
      <v-card class="draggable-dialog" data-testid="return-markdown-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="markdownDrag.onDragStart">
          Markdown
        </v-card-title>
        <v-card-text>
          <v-radio-group v-model="markdownChoice">
            <v-radio label="By Markdown $" value="amount"
              data-testid="return-markdown-amount" />
            <v-radio label="By Markdown %" value="percent"
              data-testid="return-markdown-percent" />
          </v-radio-group>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="return-markdown-cancel"
            @click="markdownDialogOpen = false">Cancel</v-btn>
          <v-btn color="primary" data-testid="return-markdown-ok"
            @click="applyMarkdownMode">OK</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="findOpen" max-width="720">
      <v-card class="draggable-dialog" data-testid="return-find-sku-dialog">
        <v-card-title class="dialog-drag-handle" @mousedown="findSkuDrag.onDragStart">
          Find SKU
        </v-card-title>
        <v-card-text>
          <v-alert v-if="findError" type="error" variant="tonal" class="mb-4">{{ findError }}</v-alert>
          <div class="d-flex ga-2 mb-4">
            <v-text-field v-model="findQuery" label="SKU, model, brand or description"
              density="compact" hide-details data-testid="return-find-input"
              @keyup.enter="searchSkus" />
            <v-btn color="primary" prepend-icon="mdi-magnify" data-testid="return-find-search"
              :loading="findLoading" @click="searchSkus">Search</v-btn>
          </div>
          <v-list v-if="findResults.length" density="compact">
            <v-list-item v-for="(row, index) in findResults" :key="row.sku"
              :data-testid="`return-find-result-${index}`" @click="chooseSku(row)">
              <v-list-item-title>{{ row.sku }} · {{ row.name ?? row.brandDescription ?? '' }}</v-list-item-title>
              <v-list-item-subtitle>{{ row.categoryName ?? '' }}</v-list-item-subtitle>
            </v-list-item>
          </v-list>
          <div v-else class="text-body-2 text-medium-emphasis">No matching SKUs.</div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="return-find-close" @click="findOpen = false">Close</v-btn>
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

.wholesale-return-grid {
  overflow-x: auto;
}

.stock-grid {
  table-layout: fixed;
  width: 1856px;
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

.wholesale-return-page :deep(input[type='number'])::-webkit-outer-spin-button,
.wholesale-return-page :deep(input[type='number'])::-webkit-inner-spin-button {
  -webkit-appearance: none;
  margin: 0;
}

.wholesale-return-page :deep(input[type='number']) {
  -moz-appearance: textfield;
  appearance: textfield;
}
</style>
