<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import { openPdfPreview } from '@/features/admin/printPrompts'
import CustomerCodingDialog, { type CustomerSavedEvent } from '@/features/customers/CustomerCodingDialog.vue'
import { useSessionStore } from '@/stores/session'
import OrderNumberLookupDialog from './orderEntry/OrderNumberLookupDialog.vue'
import CustomerLookupDialog from './orderEntry/CustomerLookupDialog.vue'
import SkuLookupDialog from './orderEntry/SkuLookupDialog.vue'
import PriceWizardDialog from './orderEntry/PriceWizardDialog.vue'
import FrameDialog from './orderEntry/FrameDialog.vue'
import LensDialog from './orderEntry/LensDialog.vue'
import ContactLensDialog from './orderEntry/ContactLensDialog.vue'
import RemarksDialog from './orderEntry/RemarksDialog.vue'
import { emptyContact, emptyFrame, emptyLens, toIsoDate, todayIso } from './orderEntry/detailsDefaults'
import {
  TAX_CODES,
  applyPriceWizard,
  calcLineTotals,
  calcTenderTotal,
  calcTenderTotals,
  lineAmount,
  normalizeTaxCode,
  round2,
} from './orderEntry/orderCalculations'
import type {
  CatalogueSku,
  ContactDetails,
  CustomerRecord,
  EyePrescription,
  FrameDetails,
  LensDetails,
  OrderLine,
  OrderMode,
  OrderTotals,
  TenderLine,
} from './orderEntry/types'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface SalesDocumentLine {
  rowNo: number
  sku: string
  qty: number
  unitAmount: number
  discountAmount: number
  amount: number
  taxCode: string | null
}

interface SalesDocumentPayment {
  paymentLineNo: number
  type: string
  amountTender: number
  appliedAmount: number
  reference: string | null
  exchangeRate?: number
}

interface SalesDocument {
  txNumber: string
  controlNumber: string
  kind: string
  status: string | null
  statusLabel: string
  customerId: number
  customerName: string | null
  refNumber: string | null
  dateOfEntry?: string
  secondDate?: string | null
  particulars?: string | null
  mail?: boolean
  msd?: boolean
  redo?: boolean
  warranty?: boolean
  totalSale: number
  taxA: number
  taxB: number
  grossSale: number
  totalAmount: number
  totalQty: number
  paid: number
  balance: number
  lines: SalesDocumentLine[]
  payments?: SalesDocumentPayment[]
}

interface StaffOption { code: string; name: string }
interface PaymentMethodOption { code: string; nameShort: string; nameLong: string; exchangeRate?: number }

const router = useRouter()
const session = useSessionStore()

const mode = ref<OrderMode>('idle')
const lastMode = ref<OrderMode>('idle')
const orderNumber = ref('')
const orderNumberError = ref<string | null>(null)
const orderNumberChecking = ref(false)
const nextOrderNumberLoading = ref(false)
const editingTxNumber = ref<string | null>(null)
const orderStatus = ref<string | null>(null)
const rates = reactive({ a: 5, b: 7 })
let orderNumberCheckId = 0
let checkedAvailableOrderNumber: string | null = null

watch(orderNumber, () => {
  orderNumberError.value = null
  checkedAvailableOrderNumber = null
  orderNumberCheckId++
})

const salesPerson = ref<string | null>('')
const staffOptions = ref<StaffOption[]>([])
const staffNames = computed(() => staffOptions.value.map((option) => option.name))
const customer = ref<CustomerRecord | null>(null)
const orderedOn = ref(todayIso())
const deliverOn = ref(todayIso())
const orderedOnMenu = ref(false)
const deliverOnMenu = ref(false)

function selectOrderedOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) orderedOn.value = iso
  orderedOnMenu.value = false
}

function selectDeliverOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) deliverOn.value = iso
  deliverOnMenu.value = false
}
const particular = ref('')
const originalOrderNumber = ref('')

function applyCustomerWithRemarks(chosen: CustomerRecord): void {
  customer.value = chosen
  particular.value = chosen.remarks ?? ''
}

function onNewCustomerSaved(event: CustomerSavedEvent): void {
  if (event.action !== 'create') return
  customer.value = {
    id: event.id,
    fullName: event.fullName ?? '',
    vipCode: event.vipCode,
    homePhone: event.homePhone,
    bizPhone: event.bizPhone,
    homeAddress: event.homeAddress,
    remarks: event.remarks,
  }
}
const service = reactive({ mail: false, msd: false, redo: false, warranty: false })

const lines = ref<OrderLine[]>([])
const tenders = ref<TenderLine[]>([])
const paymentMethods = ref<PaymentMethodOption[]>([])
const sortedPaymentMethods = computed(() => [...paymentMethods.value].sort((left, right) =>
  left.nameLong.localeCompare(right.nameLong, undefined, { sensitivity: 'base' })
    || left.code.localeCompare(right.code, undefined, { sensitivity: 'base' })))
const originalDeposit = ref(0)

const frameDetails = ref<FrameDetails | null>(null)
const lensDetails = ref<LensDetails | null>(null)
const contactDetails = ref<ContactDetails | null>(null)

const orderLookupOpen = ref(false)
const customerLookupOpen = ref(false)
const newCustomerOpen = ref(false)
const skuLookupOpen = ref(false)
const priceWizardOpen = ref(false)
const frameOpen = ref(false)
const lensOpen = ref(false)
const contactOpen = ref(false)
const remarksOpen = ref(false)
const voidOpen = ref(false)
const voidReason = ref('void sale order')
const billPrintOpen = ref(false)
const unsavedOpen = ref(false)
const pendingAction = ref<(() => void) | null>(null)
const pendingLeaveTo = ref<string | null>(null)

const selectedLineIndexes = ref<number[]>([])
const skuOptions = ref<CatalogueSku[]>([])
const skuLoading = ref(false)
const skuLookupError = ref<string | null>(null)
const resolvedSkuByLine = new WeakMap<OrderLine, string>()
const skuSuggestionNavigation = new WeakSet<OrderLine>()
let skuSearchTimer: number | undefined

const taxDescriptions: Record<string, string> = {
  N: 'No tax', B: 'GST + PST', G: 'GST only', P: 'PST only',
  g: 'GST included', p: 'PST on GST',
}
const editableColumns = ['sku', 'tax', 'qty', 'unitPrice', 'markdown'] as const
type EditableColumn = typeof editableColumns[number]

const busy = ref(false)
const forbidden = ref(false)
const error = ref<string | null>(null)
const markdownSaveError = ref<string | null>(null)
const displayError = computed(() => markdownSaveError.value ?? error.value)
const notice = ref<string | null>(null)
const noticeOpen = ref(false)
const keyboardHintOpen = ref(true)

watch(notice, (message) => {
  if (message) noticeOpen.value = true
})

const selectedLineIndex = ref<number | null>(null)
const taxCodeItems: string[] = [...TAX_CODES]

function setMode(next: OrderMode): void {
  if (next !== 'idle') keyboardHintOpen.value = false
  lastMode.value = mode.value
  mode.value = next
}

function dismissError(): void {
  error.value = null
  markdownSaveError.value = null
}

function handleError(caught: unknown): void {
  if (caught instanceof AppError) {
    forbidden.value = caught.kind === 'authorization' || caught.kind === 'unauthenticated'
    error.value = caught.userMessage
  } else {
    error.value = 'The request failed.'
  }
}

const staffCode = computed(() => {
  const value = (salesPerson.value ?? '').trim()
  return staffOptions.value.find((entry) => entry.name === value)?.code ?? ''
})

const lineTotals = computed(() => calcLineTotals(lines.value, rates.a, rates.b))

const totals = computed<OrderTotals>(() => {
  const tender = calcTenderTotals(
    tenders.value,
    lineTotals.value.gross,
    originalDeposit.value,
    mode.value,
  )
  return {
    sale: lineTotals.value.sale,
    tax: lineTotals.value.tax,
    gross: lineTotals.value.gross,
    deposit: tender.deposit,
    balance: tender.balance,
    lastChange: tender.lastChange,
  }
})

const buttons = computed<Record<string, boolean>>(() => {
  switch (mode.value) {
    case 'add':
    case 'change':
    case 'void':
      return { add: false, lookup: false, change: false, save: true, void: false, bill: false, undo: true, print: false }
    case 'save':
    case 'lookup': {
      const status = orderStatus.value
      const closed = status === '2' || status === '3'
      return {
        add: false, lookup: false, change: !closed, save: false,
        void: status !== '2', bill: !closed, undo: true, print: true,
      }
    }
    case 'bill':
      return { add: false, lookup: false, change: false, save: false, void: false, bill: false, undo: true, print: true }
    case 'print':
      return { add: false, lookup: false, change: false, save: false, void: false, bill: false, undo: true, print: false }
    default:
      return { add: true, lookup: true, change: false, save: false, void: false, bill: false, undo: false, print: false }
  }
})

/** Mirrors the grid's AfterColUpdate: Amount and Local Currency follow their inputs. */
watch(lines, (rows) => {
  for (const line of rows) {
    const amount = lineAmount(Number(line.qty) || 0, Number(line.unitPrice) || 0, Number(line.markdown) || 0)
    if (line.amount !== amount) line.amount = amount
  }
}, { deep: true })

watch(tenders, (rows) => {
  for (const row of rows) {
    const local = round2(Number(row.tender || 0) * Number(row.exchange || 0))
    if (row.localCurrency !== local) row.localCurrency = local
  }
}, { deep: true })

const canEditHeader = computed(() => mode.value === 'add' || mode.value === 'change' || mode.value === 'bill')
const canEditDetails = computed(() => mode.value === 'add' || mode.value === 'change' || mode.value === 'bill' || mode.value === 'void')
const canEditTender = computed(() => mode.value === 'add' || mode.value === 'bill')
const validation = computed(() => ({
  orderNumber: mode.value !== 'add' || /^\d{1,8}$/.test(orderNumber.value.trim())
    ? null : 'Enter an order number using 1 to 8 digits.',
  salesPerson: mode.value !== 'add' || staffCode.value !== '' ? null : 'Select a sales person.',
  customer: !customer.value ? 'Select a customer.' : null,
  lines: lines.value.map((line) => ({
    sku: !line.sku.trim() ? 'Enter a SKU.' : null,
    qty: line.qty <= 0 ? 'Qty must be greater than zero.' : null,
    markdown: line.markdown < 0 || line.markdown > line.unitPrice
      ? 'Markdown must be between 0 and unit price.' : null,
  })),
  tender: mode.value === 'bill' && totals.value.balance > 0
    ? `Collect ${totals.value.balance.toFixed(2)} more before printing.` : null,
}))

function skuErrors(index: number): string[] {
  const errors: string[] = []
  const requiredError = validation.value.lines[index]?.sku
  if (requiredError) errors.push(requiredError)
  if (skuLookupError.value) errors.push(skuLookupError.value)
  return errors
}

const canSave = computed(() =>
  validation.value.orderNumber === null
  && (mode.value !== 'add' || orderNumberError.value === null)
  && (mode.value !== 'add' || validation.value.salesPerson === null)
  && customer.value !== null
  && lines.value.length > 0
  && lines.value.every((_, index) => {
    const row = validation.value.lines[index]!
    return !row.sku && !row.qty
  }),
)

/**
 * Snapshot only user-editable order fields. Catalogue enrichment (supplier,
 * brand, model, OH, etc.) and optical details loaded asynchronously after a
 * lookup must not look like unsaved edits.
 */
function snapshot(): string {
  return JSON.stringify({
    orderNumber: orderNumber.value, customer: customer.value?.id ?? null,
    orderedOn: orderedOn.value, deliverOn: deliverOn.value,
    particular: particular.value, originalOrderNumber: originalOrderNumber.value,
    service: { ...service },
    lines: lines.value.map((line) => ({
      sku: line.sku, qty: Number(line.qty), unitPrice: Number(line.unitPrice),
      markdown: Number(line.markdown), tax: line.tax,
    })),
    tenders: tenders.value.map((row) => ({
      type: row.type, cardNumber: row.cardNumber, tender: Number(row.tender),
      exchange: Number(row.exchange), approvalNumber: row.approvalNumber,
    })),
  })
}

const savedSnapshot = ref(snapshot())
const opticalEdited = ref(false)
const isDirty = computed(() => opticalEdited.value || snapshot() !== savedSnapshot.value)
const modeLabel = computed(() => ({
  idle: 'Idle', add: 'Add order', lookup: 'Lookup', change: 'Change order',
  void: 'Void order', bill: 'Bill order', save: 'Save', print: 'Print',
}[mode.value]))

const showTenderExchange = computed(() =>
  tenders.value.some((row) => !row.type.toLowerCase().includes('cash')))

function isCashTender(row: TenderLine): boolean {
  return row.type.toLowerCase().includes('cash')
}

function captureSnapshot(): void {
  savedSnapshot.value = snapshot()
  opticalEdited.value = false
}

function applyOpticalDetails<T>(current: T | null, next: T): T {
  if (JSON.stringify(current) !== JSON.stringify(next)) opticalEdited.value = true
  return next
}

function guardDirty(action: () => void): void {
  if (!isDirty.value) {
    action()
    return
  }
  pendingAction.value = action
  pendingLeaveTo.value = null
  unsavedOpen.value = true
}

function discardChanges(): void {
  unsavedOpen.value = false
  const action = pendingAction.value
  const leaveTo = pendingLeaveTo.value
  pendingAction.value = null
  pendingLeaveTo.value = null
  if (action) {
    action()
    return
  }
  if (leaveTo) {
    approvedLeaveTo = leaveTo
    void router.push(leaveTo).finally(() => {
      if (approvedLeaveTo === leaveTo) approvedLeaveTo = null
    })
  }
}

function cancelDiscard(): void {
  unsavedOpen.value = false
  pendingAction.value = null
  pendingLeaveTo.value = null
}

let removeRouteGuard: (() => void) | null = null
let approvedLeaveTo: string | null = null

function toggleLineSelection(index: number): void {
  selectedLineIndexes.value = selectedLineIndexes.value.includes(index)
    ? selectedLineIndexes.value.filter((value) => value !== index)
    : [...selectedLineIndexes.value, index]
}

function skuTitle(item: CatalogueSku): string {
  return `${item.sku} — ${item.model ?? item.name ?? ''} (OH ${item.qtyOnHand ?? 0})`
}

function skuItemsFor(line: OrderLine): CatalogueSku[] {
  if (!line.sku.trim()) return skuOptions.value
  const current: CatalogueSku = {
    sku: line.sku, name: line.model || null, model: line.model,
    qtyOnHand: line.oh, retailPrice: line.unitPrice, taxCode: line.tax,
  }
  return [current, ...skuOptions.value.filter((item) => item.sku !== line.sku)]
}

function onSkuSearch(index: number, term: string): void {
  skuLookupError.value = null
  window.clearTimeout(skuSearchTimer)
  const needle = term.trim()
  skuOptions.value = []
  if (!needle) {
    return
  }
  skuSearchTimer = window.setTimeout(async () => {
    skuLoading.value = true
    try {
      const page = await unwrap(await api.client.GET('/api/v1/admin/skus', {
        params: { query: { search: needle, pageSize: 20 } },
      }))
      skuOptions.value = Array.isArray(page) ? page : (page as { items?: CatalogueSku[] }).items ?? []
    } catch {
      skuOptions.value = await unwrap(await api.client.GET('/api/v1/sales/items', {
        params: { query: { search: needle, limit: 20 } },
      })) as unknown as CatalogueSku[]
    } finally {
      skuLoading.value = false
      void index
    }
  }, 200)
}

function selectSkuCell(index: number, value: string | null): void {
  const line = lines.value[index]
  if (!line) return
  line.sku = value ?? ''
  skuSuggestionNavigation.delete(line)
  const match = skuOptions.value.find((item) =>
    item.sku.toUpperCase() === (value ?? '').toUpperCase())
  if (match) {
    applySku(match, index)
    skuLookupError.value = null
    return
  }
  if (line.sku.trim()) void fillLineFromSku(index)
}

function onGridKeydown(event: KeyboardEvent, row: number, column: EditableColumn): void {
  const line = lines.value[row]
  if (column === 'sku' && line) {
    if (event.key === 'Enter' || (event.key === 'Tab' && !event.shiftKey)) {
      if (event.key === 'Enter' && skuSuggestionNavigation.has(line)) {
        skuSuggestionNavigation.delete(line)
        return
      }
      const inputSku = (event.target as HTMLInputElement | null)?.value.trim() || line.sku.trim()
      if (!inputSku) return
      event.preventDefault()
      window.clearTimeout(skuSearchTimer)
      void commitExactSku(row, inputSku)
      return
    }
    if ((event.key === 'ArrowDown' || event.key === 'ArrowUp') && skuOptions.value.length > 0) {
      skuSuggestionNavigation.add(line)
      return
    }
  }

  const colIndex = editableColumns.indexOf(column)
  let nextRow = row
  let nextCol = colIndex
  if (event.key === 'ArrowRight') nextCol += 1
  else if (event.key === 'ArrowLeft') nextCol -= 1
  else if (event.key === 'ArrowDown') nextRow += 1
  else if (event.key === 'ArrowUp') nextRow -= 1
  else return
  if (nextRow < 0 || nextRow >= lines.value.length || nextCol < 0 || nextCol >= editableColumns.length) return
  event.preventDefault()
  const targetCol = editableColumns[nextCol]!
  const testId = targetCol === 'qty' ? `pos-line-${nextRow}-qty`
    : targetCol === 'unitPrice' ? `pos-line-${nextRow}-price`
      : targetCol === 'markdown' ? `pos-line-${nextRow}-discount`
        : `order-line-${nextRow}-${targetCol}`
  const input = document.querySelector<HTMLInputElement>(`[data-testid="${testId}"] input`)
    ?? document.querySelector<HTMLInputElement>(`[data-testid="${testId}"]`)
  input?.focus()
}

async function commitExactSku(index: number, inputSku: string): Promise<void> {
  if (!await fillLineFromSku(index, inputSku)) {
    if (inputSku.trim()) {
      onSkuSearch(index, inputSku)
      skuLookupError.value = `No exact SKU match for ${inputSku.trim()}. Choose a suggestion or check the code.`
    }
    return
  }
  await nextTick()
  document.querySelector<HTMLInputElement>(`[data-testid="pos-line-${index}-qty"] input`)?.focus()
}

onBeforeUnmount(() => {
  window.clearTimeout(skuSearchTimer)
  removeRouteGuard?.()
})

function newLine(sku = ''): OrderLine {
  return {
    sku, supplier: '', brand: '', model: '', oh: 0, material: '', color: '', size: '',
    sphere: null, cylinder: null, baseCurve: null, tax: 'B',
    qty: 1, unitPrice: 0, markdown: 0, amount: 0,
  }
}

function newTender(): TenderLine {
  return {
    type: sortedPaymentMethods.value[0]?.nameLong ?? 'Cash',
    cardNumber: '', tender: 0, exchange: 1, localCurrency: 0, approvalNumber: '',
  }
}

function recalcLine(index: number): void {
  const line = lines.value[index]
  if (!line) return
  line.amount = lineAmount(Number(line.qty) || 0, Number(line.unitPrice) || 0, Number(line.markdown) || 0)
}

function recalcTender(index: number): void {
  const row = tenders.value[index]
  if (!row) return
  row.localCurrency = round2(Number(row.tender || 0) * Number(row.exchange || 0))
}

function addLine(): void {
  lines.value.push(newLine())
}

function removeLine(index: number): void {
  lines.value.splice(index, 1)
  selectedLineIndexes.value = selectedLineIndexes.value
    .filter((value) => value !== index)
    .map((value) => (value > index ? value - 1 : value))
  if (selectedLineIndex.value === index) selectedLineIndex.value = null
}

function addTender(): void {
  tenders.value.push(newTender())
}

function removeTender(index: number): void {
  tenders.value.splice(index, 1)
}

function selectTenderType(index: number): void {
  const row = tenders.value[index]
  if (!row) return
  const method = paymentMethods.value.find((entry) => entry.nameLong === row.type)
  row.exchange = method?.exchangeRate ?? 1
  recalcTender(index)
}

function applySku(sku: CatalogueSku, index?: number): void {
  const line = index !== undefined ? lines.value[index] : newLine()
  if (!line) return
  line.sku = sku.sku
  line.supplier = sku.supplierName ?? sku.supplierCode ?? ''
  line.brand = sku.brandDescription ?? sku.brandCode ?? ''
  line.model = sku.model ?? ''
  line.oh = Number(sku.qtyOnHand ?? 0)
  line.material = sku.materialDescription ?? sku.materialCode ?? ''
  line.color = sku.color ?? ''
  line.size = sku.size ?? ''
  line.sphere = sku.sphere ?? null
  line.cylinder = sku.cylinder ?? null
  line.baseCurve = sku.baseCurve ?? null
  line.tax = normalizeTaxCode(sku.taxCode)
  line.qty = 1
  line.unitPrice = Number(sku.retailPrice ?? 0)
  line.markdown = Number(sku.retailMarkdownAmount ?? 0)
  line.amount = lineAmount(line.qty, line.unitPrice, line.markdown)
  resolvedSkuByLine.set(line, line.sku)
  skuSuggestionNavigation.delete(line)
  skuLookupError.value = null
  if (index === undefined) lines.value.push(line)
}

/** Fills the descriptive columns from the catalogue without altering posted amounts. */
async function enrichLineFromSku(index: number): Promise<void> {
  const line = lines.value[index]
  const sku = line?.sku.trim()
  if (!sku) return
  try {
    const page = await unwrap(await api.client.GET('/api/v1/admin/skus', {
      params: { query: { search: sku, pageSize: 10 } },
    }))
    const rows = Array.isArray(page) ? page : (page as { items?: CatalogueSku[] }).items ?? []
    const exact = rows.find((row) => row.sku.toUpperCase() === sku.toUpperCase())
    if (!exact) return
    line!.supplier = exact.supplierName ?? exact.supplierCode ?? ''
    line!.brand = exact.brandDescription ?? exact.brandCode ?? ''
    line!.model = exact.model ?? ''
    line!.oh = Number(exact.qtyOnHand ?? 0)
    line!.material = exact.materialDescription ?? exact.materialCode ?? ''
    line!.color = exact.color ?? ''
    line!.size = exact.size ?? ''
    line!.sphere = exact.sphere ?? null
    line!.cylinder = exact.cylinder ?? null
    line!.baseCurve = exact.baseCurve ?? null
  } catch {
    // Descriptive enrichment is optional for POS-only users.
  }
}

async function fillLineFromSku(index: number, inputSku?: string): Promise<boolean> {
  const line = lines.value[index]
  const sku = inputSku?.trim() || line?.sku.trim()
  if (!line || !sku) return false
  if (resolvedSkuByLine.get(line)?.toUpperCase() === sku.toUpperCase()) return true
  skuLookupError.value = null
  try {
    const page = await unwrap(await api.client.GET('/api/v1/admin/skus', {
      params: { query: { search: sku, pageSize: 10 } },
    }))
    const rows = Array.isArray(page) ? page : (page as { items?: CatalogueSku[] }).items ?? []
    const exact = rows.find((row) => row.sku.toUpperCase() === sku.toUpperCase())
    if (exact) {
      applySku(exact, index)
      return true
    }
  } catch {
    // Fall back to the lean POS item lookup when catalogue access is not granted.
  }
  try {
    const items = await unwrap(await api.client.GET('/api/v1/sales/items', {
      params: { query: { search: sku, limit: 20 } },
    })) as Array<{ sku: string; name: string | null; retailPrice: number | null; taxCode: string | null; qtyOnHand: number }>
    const exact = items.find((row) => row.sku.toUpperCase() === sku.toUpperCase())
    if (exact) {
      applySku({ ...exact, taxCode: exact.taxCode }, index)
      return true
    }
  } catch (caught) {
    handleError(caught)
    return false
  }
  skuLookupError.value = `No exact SKU match for ${sku}. Choose a suggestion or check the code.`
  return false
}

function resetForm(): void {
  orderNumber.value = ''
  orderNumberError.value = null
  checkedAvailableOrderNumber = null
  orderNumberCheckId++
  orderNumberChecking.value = false
  editingTxNumber.value = null
  orderStatus.value = null
  customer.value = null
  orderedOn.value = todayIso()
  deliverOn.value = todayIso()
  particular.value = ''
  originalOrderNumber.value = ''
  service.mail = false
  service.msd = false
  service.redo = false
  service.warranty = false
  lines.value = []
  tenders.value = []
  originalDeposit.value = 0
  frameDetails.value = null
  lensDetails.value = null
  contactDetails.value = null
  selectedLineIndex.value = null
  selectedLineIndexes.value = []
  skuOptions.value = []
  skuLookupError.value = null
  error.value = null
  markdownSaveError.value = null
  captureSnapshot()
}

function handleAdd(): void {
  setMode('add')
  resetForm()
  notice.value = 'Started a new sale order.'
  void nextTick(() => document.querySelector<HTMLElement>('[data-testid="lookup-customer"]')?.focus())
}

function handleUndo(): void {
  guardDirty(() => {
    setMode('idle')
    resetForm()
    notice.value = 'Edits discarded.'
  })
}

async function loadContext(): Promise<void> {
  const context = await unwrap(await api.client.GET('/api/v1/sales/order-entry/context'))
  rates.a = Number(context.taxARate)
  rates.b = Number(context.taxBRate)
}

async function loadOptions(): Promise<void> {
  try {
    const staff = await unwrap(await api.client.GET('/api/v1/sales/order-entry/staff'))
    staffOptions.value = staff.map((row) => ({
      code: row.code,
      name: row.name,
    }))
    if (session.identity) {
      const username = session.identity.username.toLocaleLowerCase()
      const displayName = session.identity.displayName?.toLocaleLowerCase()
      const loggedInStaff = staffOptions.value.find((row) =>
        row.code.toLocaleLowerCase() === username
        || (!!displayName && row.name.toLocaleLowerCase() === displayName))
      salesPerson.value = loggedInStaff?.name ?? ''
    } else {
      salesPerson.value = staffOptions.value.find((row) => row.code === '0001')?.name ?? ''
    }
  } catch {
    staffOptions.value = []
    if (session.identity) salesPerson.value = ''
  }
  try {
    paymentMethods.value = await unwrap(await api.client.GET('/api/v1/sales/payment-methods')) as PaymentMethodOption[]
  } catch {
    paymentMethods.value = []
  }
}

function applyDocument(document: SalesDocument): void {
  editingTxNumber.value = document.txNumber
  orderNumber.value = document.txNumber.replace(/^SA/i, '')
  orderStatus.value = document.status
  originalDeposit.value = Number(document.paid || 0)
  customer.value = {
    id: document.customerId,
    fullName: document.customerName ?? '',
  }
  orderedOn.value = (document.dateOfEntry ?? todayIso()).slice(0, 10)
  deliverOn.value = (document.secondDate ?? document.dateOfEntry ?? todayIso()).slice(0, 10)
  particular.value = document.particulars ?? ''
  originalOrderNumber.value = document.refNumber ?? ''
  service.mail = Boolean(document.mail)
  service.msd = Boolean(document.msd)
  service.redo = Boolean(document.redo)
  service.warranty = Boolean(document.warranty)
  lines.value = document.lines.map((line) => {
    const unitPrice = Number(line.unitAmount)
    const markdown = Number(line.discountAmount)
    const qty = Number(line.qty)
    return {
      ...newLine(line.sku),
      qty,
      unitPrice,
      markdown,
      tax: normalizeTaxCode(line.taxCode),
      amount: Number(line.amount || lineAmount(qty, unitPrice, markdown)),
    }
  })
  tenders.value = (document.payments ?? [])
    .filter((payment) => Number(payment.amountTender) > 0)
    .map((payment) => ({
      type: paymentMethods.value.find((method) =>
        method.code.slice(0, 1).toUpperCase() === payment.type.slice(0, 1).toUpperCase(),
      )?.nameLong ?? payment.type,
      cardNumber: '',
      tender: Number(payment.amountTender),
      exchange: Number(payment.exchangeRate || 1),
      localCurrency: Number(payment.appliedAmount || payment.amountTender),
      approvalNumber: payment.reference ?? '',
    }))
  selectedLineIndexes.value = []
  captureSnapshot()
  void Promise.all(lines.value.map((_, index) => enrichLineFromSku(index)))
  void loadOpticalDetails(document.txNumber)
}

async function loadOpticalDetails(txNumber: string): Promise<void> {
  try {
    const optical = await unwrap(await api.client.GET('/api/v1/sales/orders/{txNumber}/optical', {
      params: { path: { txNumber } },
    })) as {
      frames?: Array<Record<string, unknown>>
      lenses?: Array<Record<string, unknown>>
      contacts?: Array<Record<string, unknown>>
    }
    const frame = optical.frames?.[0]
    if (frame) {
      frameDetails.value = {
        ...emptyFrame(),
        supply: Boolean(frame.supply),
        enclosed: Boolean(frame.enclosed),
        follow: Boolean(frame.follow),
        lenses: Boolean(frame.lenses),
        color: String(frame.color ?? ''),
        eyeSize: String(frame.eyeSize ?? ''),
        bridge: Number(frame.bridge ?? 0),
        temple: Number(frame.temple ?? 0),
        r1: String(frame.r1 ?? ''), r2: String(frame.r2 ?? ''), r3: String(frame.r3 ?? ''),
        a: String(frame.a ?? ''), b: String(frame.b ?? ''),
        specialInstruction: String(frame.specialInstruction ?? ''),
      }
    }
    const lens = optical.lenses?.[0]
    if (lens) {
      const base = emptyLens()
      lensDetails.value = {
        ...base,
        issuedOn: String(lens.issuedOn ?? base.issuedOn).slice(0, 10),
        issuedByDoctorId: Number(lens.issuedByDoctorId ?? 0) || null,
        issuedByDoctor: String(lens.issuedByDoctor ?? ''),
        right: { ...base.right, ...(lens.right as Record<string, string> | undefined) },
        left: { ...base.left, ...(lens.left as Record<string, string> | undefined) },
        type: String(lens.type ?? ''), coating: String(lens.coating ?? ''),
        hardening: String(lens.hardening ?? ''), tint: String(lens.tint ?? ''),
        material: String(lens.material ?? ''), others: String(lens.others ?? ''),
        hardCoat: Boolean(lens.hardCoat), arCoat: Boolean(lens.arCoat), uv: Boolean(lens.uv),
      }
    }
    const contact = optical.contacts?.[0]
    if (contact) {
      const base = emptyContact()
      const contactEye = (value: unknown, initial: EyePrescription): EyePrescription => {
        const eye = (value ?? {}) as Record<string, unknown>
        return {
          ...initial,
          sphere: String(eye.sphere ?? ''),
          cylinder: String(eye.cylinder ?? ''),
          axis: String(eye.axis ?? ''),
          kReadingV: String(eye.kReadingV ?? ''),
          kReadingH: String(eye.kReadingH ?? ''),
          palp: String(eye.palp ?? ''),
          corn: String(eye.corn ?? ''),
          pupil: String(eye.pupil ?? ''),
        }
      }
      contactDetails.value = {
        ...base,
        issuedOn: String(contact.issuedOn ?? base.issuedOn).slice(0, 10),
        issuedByDoctorId: Number(contact.issuedByDoctorId ?? 0) || null,
        issuedByDoctor: String(contact.issuedByDoctor ?? ''),
        right: contactEye(contact.right, base.right),
        left: contactEye(contact.left, base.left),
        history: String(contact.history ?? ''), medical: String(contact.medical ?? ''),
        allergy: String(contact.allergy ?? ''), reason: String(contact.reason ?? ''),
        evaluation: String(contact.evaluation ?? ''), test: String(contact.test ?? ''),
        specialInstruction: String(contact.specialInstruction ?? ''),
      }
    }
  } catch {
    // Optical details are optional for legacy orders.
  }
}

async function confirmOrderLookup(number: string): Promise<void> {
  busy.value = true
  error.value = null
  notice.value = null
  noticeOpen.value = false
  try {
    const document = await unwrap(await api.client.GET('/api/v1/sales/documents/{txNumber}', {
      params: { path: { txNumber: `SA${number}` } },
    })) as SalesDocument
    applyDocument(document)
    setMode('lookup')
    notice.value = `Loaded ${document.txNumber} (${document.statusLabel}).`
  } catch (caught) {
    if (caught instanceof AppError && caught.kind === 'not-found') {
      error.value = 'Order Number not found.'
    } else handleError(caught)
  } finally {
    busy.value = false
  }
}

async function checkNewOrderNumber(): Promise<boolean> {
  if (mode.value !== 'add') return true

  const number = orderNumber.value.trim()
  if (!/^\d{1,8}$/.test(number)) {
    orderNumberError.value = 'Enter an order number using 1 to 8 digits.'
    return false
  }
  if (checkedAvailableOrderNumber === number) return true

  const checkId = ++orderNumberCheckId
  orderNumberChecking.value = true
  orderNumberError.value = null
  try {
    await unwrap(await api.client.GET('/api/v1/sales/documents/{txNumber}', {
      params: { path: { txNumber: `SA${number}` } },
    }))
    if (checkId !== orderNumberCheckId || number !== orderNumber.value.trim()) return false

    orderNumberError.value = 'Order Number is used.'
    await nextTick()
    document.querySelector<HTMLInputElement>('[data-testid="order-number"] input')?.focus()
    return false
  } catch (caught) {
    if (checkId !== orderNumberCheckId || number !== orderNumber.value.trim()) return false
    if (caught instanceof AppError && caught.kind === 'not-found') {
      checkedAvailableOrderNumber = number
      return true
    }
    handleError(caught)
    return false
  } finally {
    if (checkId === orderNumberCheckId) orderNumberChecking.value = false
  }
}

async function useNextOrderNumber(): Promise<void> {
  if (mode.value !== 'add' || nextOrderNumberLoading.value) return

  nextOrderNumberLoading.value = true
  orderNumberError.value = null
  try {
    const result = await unwrap(await api.client.POST('/api/v1/sales/orders/next-number', {}))
    orderNumber.value = result.orderNumber
    await nextTick()
    await checkNewOrderNumber()
  } catch (caught) {
    handleError(caught)
  } finally {
    nextOrderNumberLoading.value = false
  }
}

async function saveOrder(): Promise<void> {
  if (mode.value === 'add' && !(await checkNewOrderNumber())) return
  const invalidMarkdownIndex = validation.value.lines.findIndex((row) => row.markdown)
  if (invalidMarkdownIndex >= 0) {
    markdownSaveError.value =
      `Line ${invalidMarkdownIndex + 1}: ${validation.value.lines[invalidMarkdownIndex]!.markdown}`
    return
  }
  markdownSaveError.value = null
  if (!canSave.value || !customer.value) {
    error.value = 'Enter an available order number, select a sales person and customer, and add at least one valid line.'
    return
  }
  busy.value = true
  error.value = null
  notice.value = null
  noticeOpen.value = false
  const body = {
    customerId: customer.value.id,
    staffCode: staffCode.value,
    // Tender lines are written atomically with the order; do not also send their
    // aggregate here or the deposit would be posted twice.
    depositAmount: 0,
    reason: particular.value.trim().length >= 3 ? particular.value.trim() : 'pos order entry',
    fields: {
      orderedOn: orderedOn.value,
      deliverOn: deliverOn.value,
      particulars: particular.value,
      reference: originalOrderNumber.value,
      mail: service.mail,
      msd: service.msd,
      redo: service.redo,
      warranty: service.warranty,
      tenders: mode.value === 'add'
        ? tenders.value.filter((row) => row.localCurrency > 0).map((row) => ({
          method: paymentMethods.value.find((method) => method.nameLong === row.type)?.code
            ?? row.type.slice(0, 2).toUpperCase(),
          tenderAmount: Number(row.tender),
          exchangeRate: Number(row.exchange),
          localAmount: Number(row.localCurrency),
          reference: (row.approvalNumber || '').slice(0, 10) || null,
        }))
        : [],
    },
    lines: lines.value.map((line) => ({
      sku: line.sku,
      quantity: Number(line.qty),
      unitAmount: Number(line.unitPrice),
      taxCode: line.tax,
      discountAmount: Number(line.markdown),
    })),
  }
  const createBody = { ...body, orderNumber: orderNumber.value.trim() }
  try {
    const saved = editingTxNumber.value
      ? await unwrap(await api.client.PUT('/api/v1/sales/orders/{txNumber}', {
        params: { path: { txNumber: editingTxNumber.value } },
        body,
      }))
      : await unwrap(await api.client.POST('/api/v1/sales/orders', {
        headers: { 'Idempotency-Key': crypto.randomUUID() },
        body: createBody,
      }))
    const document = saved as SalesDocument
    editingTxNumber.value = document.txNumber
    orderNumber.value = document.txNumber.replace(/^SA/i, '')
    orderStatus.value = document.status
    await saveOpticalDetails(document.txNumber)
    setMode('lookup')
    captureSnapshot()
    notice.value = `${document.txNumber} saved; balance ${totals.value.balance.toFixed(2)}.`
  } catch (caught) {
    handleError(caught)
  } finally {
    busy.value = false
  }
}

async function saveOpticalDetails(txNumber: string): Promise<void> {
  if (!frameDetails.value && !lensDetails.value && !contactDetails.value) return
  try {
    const frame = frameDetails.value
    const response = await api.request(`/api/v1/sales/orders/${encodeURIComponent(txNumber)}/optical`, {
      method: 'PUT',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        frames: frame ? [{
          lineNumber: 1, supply: frame.supply, enclosed: frame.enclosed,
          follow: frame.follow, lenses: frame.lenses, mode: '',
          color: frame.color, eyeSize: frame.eyeSize,
          bridge: Number(frame.bridge), temple: Number(frame.temple),
          r1: frame.r1, r2: frame.r2, r3: frame.r3, a: frame.a, b: frame.b,
          specialInstruction: frame.specialInstruction,
        }] : [],
        lenses: lensDetails.value ? [opticalLensPayload(lensDetails.value)] : [],
        contacts: contactDetails.value ? [opticalContactPayload(contactDetails.value)] : [],
        reason: 'order optical details',
      }),
    })
    if (!response.ok) throw new Error('Optical details were rejected.')
  } catch {
    // Optical details are an optional enrichment of the order.
  }
}

const asNumber = (value: string): number | null =>
  value.trim() === '' ? null : Number(value)

function opticalEyePayload(eye: Record<string, string>): Record<string, number | null> {
  return {
    sphere: asNumber(eye.sphere),
    cylinder: asNumber(eye.cylinder),
    axis: asNumber(eye.axis),
    pd: asNumber(eye.pdDist),
    add: asNumber(eye.add),
    prism: asNumber(eye.prism),
    base: asNumber(eye.base),
    segHeight: asNumber(eye.segHeight),
    oc: asNumber(eye.oc),
    vd: asNumber(eye.vd),
  }
}

function opticalLensPayload(details: LensDetails): Record<string, unknown> {
  return {
    lineNumber: 1,
    prescriptionVersionId: null,
    issuedOn: details.issuedOn ? `${details.issuedOn}T00:00:00Z` : null,
    issuedByDoctorId: details.issuedByDoctorId ?? 0,
    right: { ...opticalEyePayload(details.right as unknown as Record<string, string>), pd: asNumber(details.right.pdNear) },
    left: { ...opticalEyePayload(details.left as unknown as Record<string, string>), pd: asNumber(details.left.pdNear) },
    rightStyle: details.right.style, leftStyle: details.left.style,
    type: details.type, hardening: details.hardening, material: details.material,
    coating: details.coating, tint: details.tint, others: details.others,
    hardCoat: details.hardCoat, arCoat: details.arCoat, uv: details.uv,
  }
}

function opticalContactPayload(details: ContactDetails): Record<string, unknown> {
  const eyePayload = (side: 'right' | 'left') => ({
    sphere: asNumber(details[side].sphere),
    cylinder: asNumber(details[side].cylinder),
    axis: asNumber(details[side].axis),
    kReadingV: asNumber(details[side].kReadingV),
    kReadingH: asNumber(details[side].kReadingH),
    palp: asNumber(details[side].palp),
    corn: asNumber(details[side].corn),
    pupil: asNumber(details[side].pupil),
  })
  return {
    lineNumber: 1,
    prescriptionVersionId: null,
    issuedOn: details.issuedOn ? `${details.issuedOn}T00:00:00Z` : null,
    issuedByDoctorId: details.issuedByDoctorId ?? 0,
    right: eyePayload('right'),
    left: eyePayload('left'),
    history: details.history, medical: details.medical, allergy: details.allergy,
    reason: details.reason, evaluation: details.evaluation, test: details.test,
    specialInstruction: details.specialInstruction,
  }
}

function handleVoid(): void {
  if (!editingTxNumber.value) {
    error.value = 'Look up an order before voiding it.'
    return
  }
  voidReason.value = 'void sale order'
  voidOpen.value = true
}

async function confirmVoid(): Promise<void> {
  if (!editingTxNumber.value) return
  busy.value = true
  error.value = null
  try {
    let refundNumber: string | null = null
    const completedOrder = orderStatus.value === '3'
    const confirmedOrder = orderStatus.value === '1'
    if (completedOrder || confirmedOrder) {
      const sourceNumber = completedOrder
        ? originalOrderNumber.value
        : editingTxNumber.value
      if (!sourceNumber) throw new Error('The order has no refundable source document.')
      const refundable = await unwrap(await api.client.GET(
        '/api/v1/sales/invoices/{txNumber}/refundable',
        { params: { path: { txNumber: sourceNumber } } },
      ))
      const lines = refundable.lines
        .filter((line) => Number(line.refundableQuantity) > 0)
        .map((line) => ({
          originalRowNo: line.rowNo,
          quantity: Number(line.refundableQuantity),
          restock: completedOrder,
        }))
      if (lines.length === 0) throw new Error('This invoice has no remaining refundable items.')
      const refund = await unwrap(await api.client.POST('/api/v1/sales/refunds', {
        headers: { 'Idempotency-Key': crypto.randomUUID() },
        body: {
          originalTxNumber: sourceNumber,
          staffCode: staffCode.value || '0001',
          lines,
          replacements: [],
          refundTenders: refundable.tenders
            .filter((tender) => Number(tender.refundableAmount) > 0)
            .map((tender) => ({
              method: tender.type,
              amount: Number(tender.refundableAmount),
              reference: tender.reference,
              originalPaymentLineNo: tender.paymentLineNo,
            })),
          saleTenders: [],
          sessionId: null,
          reason: voidReason.value.length >= 3 ? voidReason.value : 'void sale order',
        },
      }))
      refundNumber = refund.txNumber
    }
    if (!confirmedOrder) {
      await unwrap(await api.client.POST('/api/v1/sales/orders/{txNumber}/cancel', {
        params: { path: { txNumber: editingTxNumber.value } },
        body: { reason: voidReason.value.length >= 3 ? voidReason.value : 'void sale order' },
      }))
    }
    orderStatus.value = '2'
    setMode('void')
    captureSnapshot()
    voidOpen.value = false
    notice.value = refundNumber
      ? confirmedOrder
        ? `${editingTxNumber.value} voided; deposit refund ${refundNumber} posted.`
        : `${editingTxNumber.value} voided; refund ${refundNumber} posted.`
      : `${editingTxNumber.value} voided.`
  } catch (caught) {
    handleError(caught)
  } finally {
    busy.value = false
  }
}

function handleBill(): void {
  if (!editingTxNumber.value) {
    error.value = 'Look up a saved order before billing it.'
    return
  }
  setMode('bill')
  deliverOn.value = todayIso()
  tenders.value = []
  notice.value = 'Billing mode: enter tenders, then press Print to billed invoice.'
}

function handlePrint(): void {
  if (!editingTxNumber.value) {
    error.value = 'Save or look up an order before printing.'
    return
  }
  if (mode.value === 'bill' && validation.value.tender) {
    error.value = validation.value.tender
    return
  }
  if (mode.value === 'bill') {
    billPrintOpen.value = true
    return
  }
  void executePrint()
}

async function executePrint(shouldPrint = true): Promise<void> {
  billPrintOpen.value = false
  const txNumber = editingTxNumber.value
  if (!txNumber) return
  let printNumber = txNumber
  const billMode = mode.value === 'bill'
  busy.value = true
  error.value = null
  try {
    if (billMode) {
      const converted = await unwrap(await api.client.POST('/api/v1/sales/orders/{txNumber}/convert', {
        params: { path: { txNumber } },
        headers: { 'Idempotency-Key': crypto.randomUUID() },
        body: {
          tenders: tenders.value
            .filter((row) => row.localCurrency > 0)
            .map((row) => ({
              method: paymentMethods.value.find((method) => method.nameLong === row.type)?.code
                ?? row.type.slice(0, 2).toUpperCase(),
              amount: row.localCurrency,
              tenderAmount: Number(row.tender),
              exchangeRate: Number(row.exchange),
              reference: row.approvalNumber || null,
            })),
          sessionId: null,
          reason: 'bill sale order',
          deliverOn: deliverOn.value,
        },
      }))
      printNumber = (converted as SalesDocument).txNumber
      originalOrderNumber.value = printNumber
    }
    if (shouldPrint) {
      const reportPath = billMode
        ? '/api/v1/special-reports/invoice/print'
        : '/api/v1/special-reports/order/print'
      const printBody = billMode
        ? { invoiceNumber: printNumber, reason: 'order invoice print' }
        : { orderNumber: printNumber, reason: 'order print' }
      const response = await api.request(reportPath, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify(printBody),
      })
      if (!response.ok) throw new Error('The document report could not be generated.')
      await response.blob()
      const previewPath = billMode
        ? `/api/v1/special-reports/invoice/preview?invoiceNumber=${encodeURIComponent(printNumber)}`
        : `/api/v1/special-reports/order/preview?orderNumber=${encodeURIComponent(printNumber)}`
      openPdfPreview(previewPath)
    }
    if (billMode) {
      orderStatus.value = '3'
      originalOrderNumber.value = printNumber
    }
    setMode('lookup')
    captureSnapshot()
    notice.value = billMode
      ? shouldPrint ? `Billed and printed invoice ${printNumber}.` : `Billed as ${printNumber}.`
      : `Printed ${printNumber}.`
  } catch (caught) {
    handleError(caught)
  } finally {
    busy.value = false
  }
}

function handlePriceWizard(payload: { priceWanted: number; taxIncluded: boolean; allItems: boolean }): void {
  if (!payload.allItems && selectedLineIndexes.value.length === 0) {
    notice.value = 'Select at least one detail line before repricing selected items.'
    return
  }
  lines.value = applyPriceWizard(
    lines.value,
    payload.priceWanted,
    payload.taxIncluded,
    payload.allItems ? [] : selectedLineIndexes.value,
  )
  notice.value = `Repriced ${payload.allItems ? 'all lines' : `${selectedLineIndexes.value.length} selected line(s)`} to ${payload.priceWanted.toFixed(2)}.`
}

function handleApplyFrame(details: FrameDetails): void {
  const current = lines.value[selectedLineIndex.value ?? 0]
  frameDetails.value = applyOpticalDetails(frameDetails.value, {
    ...details,
    brand: current?.brand ?? details.brand,
    model: current?.model ?? details.model,
    color: current?.color || details.color,
    eyeSize: current?.size || details.eyeSize,
  })
  if (editingTxNumber.value) void saveOpticalDetails(editingTxNumber.value)
  notice.value = 'Frame details saved.'
}

async function handleApplyLens(details: LensDetails): Promise<void> {
  lensDetails.value = applyOpticalDetails(lensDetails.value, details)
  if (editingTxNumber.value) void saveOpticalDetails(editingTxNumber.value)
  if (await storeCustomerLensPrescription(details))
    notice.value = 'Lens details saved and customer lens prescription stored.'
  else if (customer.value)
    notice.value = 'Lens details saved, but the customer lens prescription could not be stored.'
  else
    notice.value = 'Lens details saved. Select a customer to store a reusable prescription.'
}

function handleApplyContact(details: ContactDetails): void {
  contactDetails.value = applyOpticalDetails(contactDetails.value, details)
  if (editingTxNumber.value) void saveOpticalDetails(editingTxNumber.value)
  notice.value = 'Contact lens details saved.'
}

function handleLensRetrieved(found: boolean): void {
  notice.value = found
    ? 'Customer lens prescription retrieved.'
    : 'No customer lens prescription record available.'
}

function handleContactRetrieved(found: boolean): void {
  notice.value = found
    ? 'Customer contact lens prescription retrieved.'
    : 'No customer contact lens prescription record available.'
}

async function storeCustomerLensPrescription(details: LensDetails): Promise<boolean> {
  const customerId = customer.value?.id
  if (!customerId) return false
  const numberOrZero = (value: string): number => {
    const parsed = Number(value)
    return value.trim() === '' || !Number.isFinite(parsed) ? 0 : parsed
  }
  const eyePayload = (side: 'right' | 'left') => ({
    sphere: numberOrZero(details[side].sphere),
    cylinder: numberOrZero(details[side].cylinder),
    axis: numberOrZero(details[side].axis),
    pdDist: numberOrZero(details[side].pdDist),
    pdNear: numberOrZero(details[side].pdNear),
    prism: numberOrZero(details[side].prism),
    add: numberOrZero(details[side].add),
    pupil: numberOrZero(details[side].pupil),
  })
  const right = eyePayload('right')
  const left = eyePayload('left')
  try {
    const response = await api.request(
      `/api/v1/customers/${customerId}/prescription-coding?reason=${encodeURIComponent('store lens prescription from order entry')}`,
      {
        method: 'PUT',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({
          issuedOn: details.issuedOn ? `${details.issuedOn}T00:00:00Z` : null,
          issuedByDr: details.issuedByDoctorId ?? 0,
          rightSphere: right.sphere,
          rightCylinder: right.cylinder,
          rightAxis: right.axis,
          rightPdDist: right.pdDist,
          rightPdNear: right.pdNear,
          rightPrism: right.prism,
          rightAdd: right.add,
          rightPupil: right.pupil,
          leftSphere: left.sphere,
          leftCylinder: left.cylinder,
          leftAxis: left.axis,
          leftPdDist: left.pdDist,
          leftPdNear: left.pdNear,
          leftPrism: left.prism,
          leftAdd: left.add,
          leftPupil: left.pupil,
        }),
      },
    )
    return response.ok
  } catch {
    return false
  }
}

async function handleStoreLensPrescription(details: LensDetails): Promise<void> {
  if (await storeCustomerLensPrescription(details))
    notice.value = 'Customer lens prescription stored.'
  else
    notice.value = customer.value
      ? 'Unable to store the customer lens prescription.'
      : 'Select a customer before storing a prescription.'
}

async function handleStoreContactPrescription(details: ContactDetails): Promise<void> {
  const customerId = customer.value?.id
  if (!customerId) {
    notice.value = 'Select a customer before storing a prescription.'
    return
  }
  const numberOrZero = (value: string): number => {
    const parsed = Number(value)
    return value.trim() === '' || !Number.isFinite(parsed) ? 0 : parsed
  }
  try {
    const response = await api.request(
      `/api/v1/customers/${customerId}/prescription-coding/contact?reason=${encodeURIComponent('store contact prescription from order entry')}`,
      {
        method: 'PUT',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({
          issuedOn: details.issuedOn ? `${details.issuedOn}T00:00:00Z` : null,
          issuedByDr: details.issuedByDoctorId ?? 0,
          rightPower: numberOrZero(details.right.sphere),
          rightCylinder: numberOrZero(details.right.cylinder),
          rightAxis: numberOrZero(details.right.axis),
          rightKReadingV: numberOrZero(details.right.kReadingV),
          rightKReadingH: numberOrZero(details.right.kReadingH),
          rightPalp: numberOrZero(details.right.palp),
          rightCorn: numberOrZero(details.right.corn),
          rightPupil: numberOrZero(details.right.pupil),
          leftPower: numberOrZero(details.left.sphere),
          leftCylinder: numberOrZero(details.left.cylinder),
          leftAxis: numberOrZero(details.left.axis),
          leftKReadingV: numberOrZero(details.left.kReadingV),
          leftKReadingH: numberOrZero(details.left.kReadingH),
          leftPalp: numberOrZero(details.left.palp),
          leftCorn: numberOrZero(details.left.corn),
          leftPupil: numberOrZero(details.left.pupil),
          history: details.history || null,
          medical: details.medical || null,
          allergy: details.allergy || null,
          reason: details.reason || null,
          evaluation: details.evaluation || null,
          test: details.test || null,
        }),
      },
    )
    notice.value = response.ok
      ? 'Customer contact lens prescription stored.'
      : 'Unable to store the customer contact lens prescription.'
  } catch {
    notice.value = 'Unable to store the customer contact lens prescription.'
  }
}

onMounted(async () => {
  removeRouteGuard = router.beforeEach((to) => {
    if (approvedLeaveTo === to.fullPath) {
      approvedLeaveTo = null
      return true
    }
    if (!isDirty.value || to.fullPath === router.currentRoute.value.fullPath) return true
    pendingLeaveTo.value = to.fullPath
    pendingAction.value = null
    unsavedOpen.value = true
    return false
  })
  try {
    await loadContext()
  } catch (caught) {
    handleError(caught)
  }
  await loadOptions()
})
</script>

<template>
  <div class="order-entry-page" data-testid="pos-order-page">
    <div class="d-flex align-center ga-3 mb-2">
      <v-chip v-if="mode !== 'idle' && mode !== 'lookup'" size="small" color="primary"
        variant="tonal" data-testid="order-mode">
        {{ modeLabel }}
      </v-chip>
      <v-spacer />
      <v-chip v-if="isDirty" size="small" color="warning" variant="tonal" data-testid="order-dirty">
        Unsaved changes
      </v-chip>
    </div>
    <div class="order-ribbon" role="toolbar" aria-label="Sale Order Entry">
      <v-btn :disabled="!buttons.add" prepend-icon="mdi-file-document-plus-outline"
        data-testid="order-add" @click="handleAdd">Add</v-btn>
      <v-btn :disabled="!buttons.lookup" prepend-icon="mdi-text-box-search-outline"
        data-testid="order-lookup" @click="orderLookupOpen = true">Lookup</v-btn>
      <v-btn :disabled="!buttons.change" prepend-icon="mdi-file-document-edit-outline"
        data-testid="order-change" @click="setMode('change')">Change</v-btn>
      <v-btn :disabled="!buttons.save || !canSave" prepend-icon="mdi-content-save"
        data-testid="pos-save" @click="saveOrder">Save</v-btn>
      <v-btn :disabled="!buttons.void" prepend-icon="mdi-file-document-remove-outline"
        data-testid="order-void" @click="handleVoid">Void</v-btn>
      <v-btn :disabled="!buttons.bill" prepend-icon="mdi-file-document-multiple"
        data-testid="order-bill" @click="handleBill">Bill</v-btn>
      <v-btn :disabled="!buttons.undo" prepend-icon="mdi-file-document-refresh-outline"
        data-testid="order-undo" @click="handleUndo">Undo</v-btn>
      <v-btn :disabled="!buttons.print" prepend-icon="mdi-printer"
        data-testid="order-print" @click="handlePrint">Print</v-btn>
    </div>

    <v-alert v-if="forbidden" type="error" variant="tonal" class="mt-3" data-testid="pos-forbidden">
      You do not have permission to take sale orders.
    </v-alert>
    <AppChatBubble v-else-if="displayError" :message="displayError ?? ''" tone="error"
      test-id="pos-error" @dismiss="dismissError" />
    <AppChatBubble v-if="noticeOpen && notice" :message="notice" tone="success"
      test-id="pos-notice" @dismiss="noticeOpen = false" />
    <AppChatBubble v-if="keyboardHintOpen && modeLabel === 'Idle' && !displayError && !(noticeOpen && notice)"
      message="Idle — Arrow keys move between detail cells." tone="info"
      test-id="pos-keyboard-hint" @dismiss="keyboardHintOpen = false" />

    <!-- Header -->
    <v-card variant="outlined" class="mt-3 pa-3">
      <v-row dense>
        <v-col cols="12" md="5">
          <div class="text-subtitle-2 mb-2">Order Header</div>
          <v-row dense align="center">
            <v-col cols="6">
              <div class="d-flex align-start ga-1">
                <v-text-field v-model="orderNumber" label="Order Number" density="compact"
                  class="flex-grow-1" :hide-details="!orderNumberError"
                  :error-messages="orderNumberError ? [orderNumberError] : []"
                  :disabled="mode !== 'add'" :loading="orderNumberChecking"
                  maxlength="8" inputmode="numeric"
                  data-testid="order-number" @blur="checkNewOrderNumber" />
                <v-tooltip text="Reserve the next system order number" location="top">
                  <template #activator="{ props }">
                    <v-btn v-bind="props" icon="mdi-numeric" size="small" variant="tonal"
                      aria-label="Reserve the next system order number"
                      data-testid="next-order-number" :disabled="mode !== 'add'"
                      :loading="nextOrderNumberLoading" @click="useNextOrderNumber" />
                  </template>
                </v-tooltip>
              </div>
            </v-col>
            <v-col cols="6">
              <v-combobox v-model="salesPerson" :items="staffNames" label="Sales Person"
                density="compact" clearable
                :hide-details="!validation.salesPerson"
                :error-messages="validation.salesPerson ? [validation.salesPerson] : []"
                :disabled="!canEditHeader" data-testid="sales-person" />
            </v-col>
          </v-row>
          <div class="d-flex align-center ga-1 mt-2">
            <v-text-field :model-value="customer?.fullName ?? ''" label="Customer Name"
              density="compact" :hide-details="!validation.customer"
              :error-messages="validation.customer ? [validation.customer] : []"
              readonly data-testid="customer-name" />
            <v-tooltip text="Lookup Customer" location="top">
              <template #activator="{ props: tooltipProps }">
                <v-btn v-bind="tooltipProps" icon="mdi-magnify" size="small" variant="tonal"
                  aria-label="Lookup Customer" data-testid="lookup-customer"
                  @click="customerLookupOpen = true" />
              </template>
            </v-tooltip>
            <v-tooltip text="New Customer" location="top">
              <template #activator="{ props: tooltipProps }">
                <v-btn v-bind="tooltipProps" icon="mdi-account-plus" size="small" variant="tonal"
                  aria-label="New Customer" data-testid="customer-new"
                  @click="newCustomerOpen = true" />
              </template>
            </v-tooltip>
          </div>
        </v-col>

        <v-col cols="12" md="4">
          <v-row dense>
            <v-col cols="6">
              <v-menu v-model="orderedOnMenu" :close-on-content-click="false">
                <template #activator="{ props: activatorProps }">
                  <v-text-field v-bind="activatorProps" v-model="orderedOn"
                    label="Ordered On (yyyy-MM-dd)" density="compact" hide-details
                    :disabled="!canEditHeader || mode === 'change'" data-testid="ordered-on" />
                </template>
                <v-date-picker data-testid="ordered-on-picker" :model-value="orderedOn"
                  @update:model-value="selectOrderedOn" />
              </v-menu>
            </v-col>
            <v-col cols="6">
              <v-menu v-model="deliverOnMenu" :close-on-content-click="false">
                <template #activator="{ props: activatorProps }">
                  <v-text-field v-bind="activatorProps" v-model="deliverOn"
                    label="Deliver On (yyyy-MM-dd)" density="compact" hide-details
                    :disabled="!canEditHeader" data-testid="deliver-on" />
                </template>
                <v-date-picker data-testid="deliver-on-picker" :model-value="deliverOn"
                  @update:model-value="selectDeliverOn" />
              </v-menu>
            </v-col>
            <v-col cols="12">
              <v-textarea v-model="particular" label="Particular" rows="2" density="compact"
                hide-details :disabled="!canEditHeader" data-testid="particular" />
            </v-col>
          </v-row>
        </v-col>

        <v-col cols="12" md="3">
          <v-card variant="outlined" class="pa-3 h-100">
            <div class="text-subtitle-2 mb-2">Service</div>
            <div class="d-flex flex-wrap ga-x-4">
              <v-checkbox v-model="service.mail" label="Mail" density="compact" hide-details
                :disabled="!canEditHeader" data-testid="service-mail" />
              <v-checkbox v-model="service.msd" label="Msd" density="compact" hide-details
                :disabled="!canEditHeader" data-testid="service-msd" />
              <v-checkbox v-model="service.redo" label="Redo" density="compact" hide-details
                :disabled="!canEditHeader" data-testid="service-redo" />
              <v-checkbox v-model="service.warranty" label="Warranty" density="compact" hide-details
                :disabled="!canEditHeader" data-testid="service-warranty" />
            </div>
            <v-text-field v-model="originalOrderNumber" label="Original Order Number"
              density="compact" hide-details class="mt-2" :disabled="!canEditHeader"
              data-testid="original-order-number" />
          </v-card>
        </v-col>
      </v-row>
    </v-card>

    <!-- Mini tools + Order details toolbar -->
    <div class="d-flex flex-wrap align-center ga-2 mt-3">
      <div class="d-flex align-center ga-4">
        <v-tooltip text="Price Wizard" location="top">
          <template #activator="{ props: tooltipProps }">
            <v-btn v-bind="tooltipProps" icon="mdi-lightbulb-on-outline" variant="outlined" density="compact"
              data-testid="mini-price-wizard" aria-label="Price Wizard"
              @click="priceWizardOpen = true" />
          </template>
        </v-tooltip>
        <v-tooltip text="Lookup SKU" location="top">
          <template #activator="{ props: tooltipProps }">
            <v-btn v-bind="tooltipProps" icon="mdi-barcode-scan" variant="outlined" density="compact"
              data-testid="mini-lookup-sku" aria-label="Lookup SKU"
              @click="skuLookupOpen = true" />
          </template>
        </v-tooltip>
      </div>
      <v-btn-group variant="outlined" density="compact" divided>
        <v-btn data-testid="details-frame" @click="frameOpen = true">Frame</v-btn>
        <v-btn data-testid="details-lens" @click="lensOpen = true">Lens</v-btn>
        <v-btn data-testid="details-contact" @click="contactOpen = true">Contact Lens</v-btn>
        <v-btn data-testid="details-remarks" :disabled="!customer"
          @click="remarksOpen = true">Remarks</v-btn>
      </v-btn-group>
      <v-spacer />
      <v-btn size="small" prepend-icon="mdi-plus" variant="tonal"
        :disabled="!canEditDetails" data-testid="order-add-line" @click="addLine">Add line</v-btn>
    </div>

    <!-- Details: columns 0-11 horizontally scrollable, columns 12-16 fixed -->
    <v-card variant="outlined" class="mt-2">
      <div class="order-details-scroll" data-testid="order-details">
        <div class="order-details-left" data-testid="order-details-scrollable">
          <table class="order-grid">
            <thead>
              <tr>
                <th style="width: 24px">#</th>
                <th style="width: 110px">SKU</th>
                <th style="width: 120px">Supplier</th>
                <th style="width: 110px">Brand</th>
                <th style="width: 150px">Model / Style</th>
                <th style="width: 36px">OH</th>
                <th style="width: 110px">Material</th>
                <th style="width: 80px">Color</th>
                <th style="width: 80px">Size</th>
                <th style="width: 80px">Sphere</th>
                <th style="width: 80px">Cylinder</th>
                <th style="width: 80px">Base Curve</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="(line, index) in lines" :key="index"
                :class="{ 'order-grid-row--selected': selectedLineIndex === index || selectedLineIndexes.includes(index) }"
                :data-testid="`order-line-${index}`" @click="selectedLineIndex = index">
                <td :data-testid="`order-line-${index}-line-no`">{{ index + 1 }}</td>
                <td>
                  <v-autocomplete v-model="line.sku" :items="skuItemsFor(line)" item-value="sku"
                    :item-title="skuTitle" density="compact" variant="plain"
                    :hide-details="skuErrors(index).length === 0"
                    :loading="skuLoading" :readonly="!canEditDetails"
                    placeholder="Scan or enter SKU" persistent-placeholder
                    :error-messages="skuErrors(index)"
                    :data-testid="`order-line-${index}-sku`"
                    @update:search="onSkuSearch(index, $event)"
                    @update:model-value="selectSkuCell(index, $event)"
                    @blur="fillLineFromSku(index)"
                    @keydown="onGridKeydown($event, index, 'sku')">
                    <template #selection="{ item }">
                      <span>{{ item.value }}</span>
                    </template>
                  </v-autocomplete>
                </td>
                <td class="text-truncate">{{ line.supplier }}</td>
                <td class="text-truncate">{{ line.brand }}</td>
                <td class="text-truncate">{{ line.model }}</td>
                <td class="text-right">{{ line.oh }}</td>
                <td>{{ line.material }}</td>
                <td>{{ line.color }}</td>
                <td>{{ line.size }}</td>
                <td>{{ line.sphere ?? '' }}</td>
                <td>{{ line.cylinder ?? '' }}</td>
                <td>{{ line.baseCurve ?? '' }}</td>
              </tr>
              <tr v-if="lines.length === 0">
                <td colspan="12" class="order-grid-empty">No detail lines. Add a line or look up a SKU.</td>
              </tr>
            </tbody>
          </table>
        </div>

        <div class="order-details-right" data-testid="order-details-fixed">
          <table class="order-grid">
            <thead>
              <tr>
                <th style="width: 36px" title="Select for Price Wizard" />
                <th style="width: 76px"
                  title="N: no tax · B: GST + PST · G: GST only · P: PST only · g: GST included · p: PST on GST">Tax</th>
                <th class="text-right" style="width: 48px">Qty</th>
                <th class="text-right" style="width: 80px">Unit Price</th>
                <th class="text-right" style="width: 80px">Markdown</th>
                <th class="text-right" style="width: 80px">Amount</th>
                <th style="width: 34px" />
              </tr>
            </thead>
            <tbody>
              <tr v-for="(line, index) in lines" :key="index"
                :class="{ 'order-grid-row--selected': selectedLineIndex === index || selectedLineIndexes.includes(index) }"
                :data-testid="`order-line-fixed-${index}`" @click="selectedLineIndex = index">
                <td>
                  <v-checkbox :model-value="selectedLineIndexes.includes(index)"
                    density="compact" hide-details class="xs-checkbox"
                    :aria-label="`Select line ${index + 1}`"
                    :data-testid="`order-line-${index}-select`"
                    @click.stop="toggleLineSelection(index)" />
                </td>
                <td :title="taxDescriptions[line.tax]">
                  <v-select v-model="line.tax" :items="taxCodeItems" density="compact" hide-details
                    variant="plain" :readonly="!canEditDetails" :data-testid="`order-line-${index}-tax`"
                    @keydown="onGridKeydown($event, index, 'tax')" />
                </td>
                <td class="text-right">
                  <v-text-field v-model.number="line.qty" type="number" density="compact"
                    :hide-details="!validation.lines[index]?.qty"
                    variant="plain" class="order-grid-numeric" :readonly="!canEditDetails"
                    :error-messages="validation.lines[index]?.qty ? [validation.lines[index]!.qty!] : []"
                    :data-testid="`pos-line-${index}-qty`" @change="recalcLine(index)"
                    @keydown="onGridKeydown($event, index, 'qty')" />
                </td>
                <td class="text-right">
                  <v-text-field v-model.number="line.unitPrice" type="number" density="compact"
                    hide-details variant="plain" class="order-grid-numeric" :readonly="!canEditDetails"
                    :data-testid="`pos-line-${index}-price`" @change="recalcLine(index)"
                    @keydown="onGridKeydown($event, index, 'unitPrice')" />
                </td>
                <td class="text-right">
                  <v-text-field v-model.number="line.markdown" type="number" density="compact"
                    hide-details
                    variant="plain" class="order-grid-numeric" :readonly="!canEditDetails"
                    :error="Boolean(validation.lines[index]?.markdown)"
                    :data-testid="`pos-line-${index}-discount`" @change="recalcLine(index)"
                    @update:model-value="markdownSaveError = null"
                    @keydown="onGridKeydown($event, index, 'markdown')" />
                </td>
                <td class="text-right" :data-testid="`pos-line-${index}-amount`">
                  {{ line.amount.toFixed(2) }}
                </td>
                <td>
                  <v-btn icon="mdi-close" size="x-small" variant="text"
                    :disabled="!canEditDetails" :data-testid="`pos-line-${index}-remove`"
                    @click.stop="removeLine(index)" />
                </td>
              </tr>
              <tr v-if="lines.length === 0">
                <td colspan="7" class="order-grid-empty">&nbsp;</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </v-card>

    <v-row dense class="mt-3">
      <v-col cols="12" md="9">
        <v-card variant="outlined">
          <v-card-title class="text-subtitle-2">Tender</v-card-title>
          <v-card-text class="pt-0">
            <div class="d-flex align-center justify-end ga-3 mb-2">
              <span v-if="validation.tender" class="text-caption text-error"
                data-testid="tender-validation">{{ validation.tender }}</span>
              <v-btn size="small" prepend-icon="mdi-plus" variant="tonal"
                :disabled="!canEditTender" data-testid="tender-add" @click="addTender">Add tender</v-btn>
            </div>
            <div class="order-tender-scroll" data-testid="order-tenders">
              <table class="order-grid">
                <thead>
                  <tr>
                    <th style="width: 24px">#</th>
                    <th style="width: 120px">Type</th>
                    <th style="width: 120px">Card Number</th>
                    <th style="width: 80px">Tender</th>
                    <th v-if="showTenderExchange" style="width: 80px">Exchange</th>
                    <th v-if="showTenderExchange" style="width: 80px">Local Currency</th>
                    <th style="width: 120px">Approval / Reference</th>
                    <th style="width: 34px" />
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="(row, index) in tenders" :key="index"
                    :data-testid="`tender-line-${index}`">
                    <td>{{ index + 1 }}</td>
                    <td>
                      <v-select v-model="row.type" :items="sortedPaymentMethods.map((method) => method.nameLong)"
                        density="compact" hide-details :disabled="!canEditTender" aria-label="Tender Type"
                        :data-testid="`tender-line-${index}-type`"
                        @update:model-value="selectTenderType(index)" />
                    </td>
                    <td>
                      <v-text-field v-model="row.cardNumber" type="password" autocomplete="off"
                        density="compact" hide-details variant="plain" :readonly="!canEditTender"
                        :disabled="isCashTender(row)"
                        :data-testid="`tender-line-${index}-card`" />
                    </td>
                    <td>
                      <v-text-field v-model.number="row.tender" type="number" density="compact"
                        class="tender-amount-no-spin"
                        hide-details variant="plain" :readonly="!canEditTender"
                        :data-testid="`tender-line-${index}-tender`" @change="recalcTender(index)" />
                    </td>
                    <td v-if="showTenderExchange">
                      <v-text-field v-model.number="row.exchange" type="number" density="compact"
                        hide-details variant="plain" :readonly="!canEditTender"
                        :data-testid="`tender-line-${index}-exchange`" @change="recalcTender(index)" />
                    </td>
                    <td v-if="showTenderExchange" class="text-right"
                      :data-testid="`tender-line-${index}-local`">
                      {{ row.localCurrency.toFixed(2) }}
                    </td>
                    <td>
                      <v-text-field v-model="row.approvalNumber" density="compact" hide-details
                        variant="plain" :readonly="!canEditTender"
                        :data-testid="`tender-line-${index}-approval`" />
                    </td>
                    <td>
                      <v-btn icon="mdi-close" size="x-small" variant="text"
                        :disabled="!canEditTender" :data-testid="`tender-remove-${index}`"
                        @click="removeTender(index)" />
                    </td>
                  </tr>
                  <tr v-if="tenders.length === 0">
                    <td :colspan="showTenderExchange ? 8 : 6"
                      class="order-grid-empty">No tender rows.</td>
                  </tr>
                </tbody>
              </table>
            </div>
          </v-card-text>
        </v-card>
      </v-col>

      <v-col cols="12" md="3">
        <v-card variant="outlined">
          <v-card-title class="text-subtitle-2">Total</v-card-title>
          <v-card-text class="pt-0">
            <div v-for="entry in [
              ['Sale', totals.sale, 'order-total-sale'],
              ['Tax', totals.tax, 'order-total-tax'],
              ['Gross Sale', totals.gross, 'order-total-gross'],
              ['Deposit', totals.deposit, 'order-total-deposit'],
              ['Balance', totals.balance, 'order-total-balance'],
            ]" :key="entry[2]" class="d-flex align-center justify-space-between mb-2">
              <span>{{ entry[0] }}</span>
              <span class="order-total-value" :data-testid="entry[2]">
                {{ (entry[1] as number).toFixed(2) }}
              </span>
            </div>
          </v-card-text>
        </v-card>
        <v-card variant="outlined" class="mt-2">
          <v-card-text class="d-flex align-center justify-space-between">
            <span class="text-subtitle-2">Last Change</span>
            <span class="order-total-value" data-testid="order-last-change">
              {{ totals.lastChange.toFixed(2) }}
            </span>
          </v-card-text>
        </v-card>
      </v-col>
    </v-row>

    <OrderNumberLookupDialog v-model="orderLookupOpen" @confirm="confirmOrderLookup" />
    <CustomerLookupDialog v-model="customerLookupOpen" @select="customer = $event"
      @select-with-remarks="applyCustomerWithRemarks" />
    <CustomerCodingDialog v-model="newCustomerOpen" @saved="onNewCustomerSaved" />
    <SkuLookupDialog v-model="skuLookupOpen" @select="applySku($event, selectedLineIndex ?? undefined)" />
    <PriceWizardDialog v-model="priceWizardOpen" @apply="handlePriceWizard" />
    <FrameDialog v-model="frameOpen" :initial="frameDetails" @apply="handleApplyFrame" />
    <LensDialog v-model="lensOpen" :initial="lensDetails" :customer-id="customer?.id ?? null"
      @apply="handleApplyLens" @retrieve="handleLensRetrieved"
      @store="handleStoreLensPrescription" />
    <ContactLensDialog v-model="contactOpen" :initial="contactDetails"
      :customer-id="customer?.id ?? null" @apply="handleApplyContact"
      @retrieve="handleContactRetrieved" @store="handleStoreContactPrescription" />
    <RemarksDialog v-model="remarksOpen" :customer-id="customer?.id ?? null"
      :customer-name="customer?.fullName ?? 'No customer selected'"
      @saved="notice = 'Customer remarks saved.'" />

    <v-dialog v-model="voidOpen" max-width="460">
      <v-card data-testid="order-void-dialog">
        <v-card-title>Void Order</v-card-title>
        <v-card-text>
          <p class="text-body-2 mb-2">
            Void {{ editingTxNumber }} for {{ customer?.fullName ?? 'this customer' }}
            (Gross Sale {{ totals.gross.toFixed(2) }})?
          </p>
          <p class="text-caption text-medium-emphasis mb-3">
            {{ orderStatus === '3'
              ? 'This fully refunds the linked invoice and restocks its remaining items before voiding the order.'
              : orderStatus === '1'
                ? 'This refunds the recorded order deposits and cancels the confirmed order.'
              : 'This cancels the open order.' }}
          </p>
          <v-text-field v-model="voidReason" label="Reason" density="compact" hide-details
            data-testid="order-void-reason" />
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="order-void-cancel" @click="voidOpen = false">Cancel</v-btn>
          <v-btn color="error" :loading="busy" data-testid="order-void-confirm"
            @click="confirmVoid">Void</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="billPrintOpen" max-width="460">
      <v-card data-testid="order-bill-print-confirm">
        <v-card-title>Confirm Billing &amp; Print</v-card-title>
        <v-card-text>
          <p class="text-body-2 mb-2">
            Convert {{ editingTxNumber }} into an invoice?
          </p>
          <div class="d-flex justify-space-between text-body-2">
            <span>Balance to collect</span><span>{{ totals.balance.toFixed(2) }}</span>
          </div>
          <div class="d-flex justify-space-between text-body-2">
            <span>Tender total</span><span>{{ calcTenderTotal(tenders).toFixed(2) }}</span>
          </div>
          <div class="d-flex justify-space-between text-body-2">
            <span>Last change</span><span>{{ totals.lastChange.toFixed(2) }}</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="order-bill-print-cancel"
            @click="billPrintOpen = false">Cancel</v-btn>
          <v-btn :loading="busy" data-testid="order-bill-save-only"
            @click="executePrint(false)">Save Invoice</v-btn>
          <v-btn color="primary" :loading="busy" data-testid="order-bill-print-confirm-ok"
            @click="executePrint">Confirm &amp; Print</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="unsavedOpen" max-width="420" persistent>
      <v-card data-testid="order-unsaved-dialog">
        <v-card-title>Unsaved Changes</v-card-title>
        <v-card-text>
          This order has unsaved edits. Discard them and continue?
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn data-testid="order-unsaved-keep" @click="cancelDiscard">Keep editing</v-btn>
          <v-btn color="error" data-testid="order-unsaved-discard"
            @click="discardChanges">Discard changes</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

  </div>
</template>

<style scoped>
.tender-amount-no-spin :deep(input[type="number"]) {
  appearance: textfield;
  -moz-appearance: textfield;
}

.tender-amount-no-spin :deep(input[type="number"]::-webkit-inner-spin-button),
.tender-amount-no-spin :deep(input[type="number"]::-webkit-outer-spin-button) {
  -webkit-appearance: none;
  margin: 0;
}

.order-ribbon {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  padding: 8px;
  border: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  border-radius: 8px;
  background: rgb(var(--v-theme-surface));
}

.order-details-scroll {
  display: flex;
  align-items: flex-start;
  overflow-y: auto;
  max-height: 280px;
}

.order-details-left {
  flex: 1 1 auto;
  min-width: 0;
  overflow-x: auto;
}

.order-details-right {
  flex: 0 0 auto;
  border-inline-start: 2px solid rgb(var(--v-theme-primary));
}

.order-tender-scroll {
  overflow-x: auto;
}

.order-grid {
  width: 100%;
  border-collapse: collapse;
  table-layout: fixed;
}

.order-details-right .order-grid {
  width: auto;
}

.order-grid th {
  text-align: left;
  font-size: 0.85rem;
  font-weight: 700;
  padding: 6px 8px;
  border-bottom: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  background: rgba(var(--v-theme-primary), 0.06);
  white-space: nowrap;
}

.order-grid td {
  height: 42px;
  padding: 2px 6px;
  border-bottom: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  font-size: 0.85rem;
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}

.order-grid :deep(.v-field),
.order-grid :deep(.v-field__input),
.order-grid :deep(.v-select__selection-text),
.order-grid :deep(input) {
  font-size: 0.85rem;
}

.order-grid-numeric :deep(input) {
  text-align: right;
}

.order-grid-numeric :deep(input[type='number']) {
  appearance: textfield;
  -moz-appearance: textfield;
}

.order-grid-numeric :deep(input[type='number']::-webkit-inner-spin-button),
.order-grid-numeric :deep(input[type='number']::-webkit-outer-spin-button) {
  -webkit-appearance: none;
  margin: 0;
}

.order-grid-row--selected td {
  background: rgba(var(--v-theme-primary), 0.08);
}

.order-grid-empty {
  text-align: center;
  color: rgb(var(--v-theme-secondary));
}

.order-total-value {
  display: inline-block;
  min-width: 84px;
  padding: 2px 8px;
  text-align: right;
  font-weight: 600;
  font-variant-numeric: tabular-nums;
  background: rgba(255, 235, 59, 0.3);
  border: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  border-radius: 3px;
}

.xs-checkbox {
  /* Shrinks the clickable ripple circle (default is ~40px, compact is ~28px) */
  --v-selection-control-size: 20px;
}

.xs-checkbox :deep(.v-icon) {
  /* Shrinks the actual square checkbox icon (default is 24px) */
  font-size: 16px;
}

.xs-checkbox :deep(.v-label) {
  /* Optional: scale down label text to match */
  font-size: 0.85rem;
  padding-inline-start: 4px;
}

</style>
