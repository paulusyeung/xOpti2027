<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api } from '@/api/client'

// Items from eOptical6DAO/frmSpecialReports.frm, Form_Load (lines 200-209).
// The legacy combo is sorted, so the xOpti list is sorted too.
const REPORTS = [
  { title: 'Bar Code Tag', to: '/admin/catalogue' },
  { title: 'Claims Receipt', to: '/admin/claims' },
  { title: 'Invoice', to: '/admin/wholesale/invoices' },
  { title: 'Order', to: '/admin/optical' },
  { title: 'Prescription - By Customer', to: '/admin/prescriptions' },
  { title: 'Prescription - By Order/Invoice Number', to: '/admin/prescriptions' },
  { title: 'Stock Adjustment', to: '/admin/stock-ops' },
  { title: 'Stock Received', to: '/admin/purchasing' },
  { title: 'Stock Rejected', to: '/admin/stock-ops' },
  { title: 'Stock Take Report', to: '/admin/stock-take' },
].sort((left, right) => left.title.localeCompare(right.title))

const router = useRouter()
const selected = ref<string>(REPORTS[0]!.title)
const txDialogOpen = ref(false)
const fromNumber = ref('1')
const toNumber = ref('99999999')
const printing = ref(false)
const error = ref<string | null>(null)
const claimDialogOpen = ref(false)
const orderInvoiceNumber = ref('')
const claimPrinting = ref(false)
const claimError = ref<string | null>(null)
const invoiceDialogOpen = ref(false)
const invoiceNumber = ref('')
const invoicePrinting = ref(false)
const invoiceError = ref<string | null>(null)
const orderDialogOpen = ref(false)
const orderNumber = ref('')
const orderPrinting = ref(false)
const orderError = ref<string | null>(null)
interface PrescriptionCustomer {
  id: number
  fullName: string | null
  homePhone: string | null
  bizPhone: string | null
}
const rxDialogOpen = ref(false)
const rxPhone = ref('')
const rxFullName = ref('')
const rxResults = ref<PrescriptionCustomer[]>([])
const rxSelected = ref<number | null>(null)
const rxSearching = ref(false)
const rxPrinting = ref(false)
const rxError = ref<string | null>(null)
const rxTxDialogOpen = ref(false)
const rxTxNumber = ref('')
const rxTxPrinting = ref(false)
const rxTxError = ref<string | null>(null)
const saDialogOpen = ref(false)
const saNumber = ref('')
const saPrinting = ref(false)
const saError = ref<string | null>(null)
const srDialogOpen = ref(false)
const srNumber = ref('')
const srPrinting = ref(false)
const srError = ref<string | null>(null)
const rjDialogOpen = ref(false)
const rjNumber = ref('')
const rjPrinting = ref(false)
const rjError = ref<string | null>(null)

const selectedReport = computed(() => REPORTS.find((report) => report.title === selected.value))

function reset(): void {
  selected.value = REPORTS[0]!.title
}

function resetRange(): void {
  fromNumber.value = '1'
  toNumber.value = '99999999'
}

function open(): void {
  if (selected.value === 'Bar Code Tag') {
    error.value = null
    txDialogOpen.value = true
    return
  }
  if (selected.value === 'Claims Receipt') {
    claimError.value = null
    claimDialogOpen.value = true
    return
  }
  if (selected.value === 'Invoice') {
    invoiceError.value = null
    invoiceDialogOpen.value = true
    return
  }
  if (selected.value === 'Order') {
    orderError.value = null
    orderDialogOpen.value = true
    return
  }
  if (selected.value === 'Prescription - By Customer') {
    rxError.value = null
    rxResults.value = []
    rxSelected.value = null
    rxDialogOpen.value = true
    return
  }
  if (selected.value === 'Prescription - By Order/Invoice Number') {
    rxTxError.value = null
    rxTxDialogOpen.value = true
    return
  }
  if (selected.value === 'Stock Adjustment') {
    saError.value = null
    saDialogOpen.value = true
    return
  }
  if (selected.value === 'Stock Received') {
    srError.value = null
    srDialogOpen.value = true
    return
  }
  if (selected.value === 'Stock Rejected') {
    rjError.value = null
    rjDialogOpen.value = true
    return
  }
  if (selectedReport.value) {
    void router.push(selectedReport.value.to)
  }
}

/** Open the inline preview so the PDF viewer's Save button uses the report name. */
function openPdfPreview(url: string): void {
  const preview = window.open(url, '_blank')
  if (preview) {
    preview.opener = null
    preview.focus()
    return
  }
  // A pop-up blocker can reject a window opened after the await.
  const link = document.createElement('a')
  link.href = url
  link.target = '_blank'
  link.rel = 'noopener'
  link.click()
}

async function problemMessage(response: Response, fallback: string): Promise<string> {
  try {
    const problem = await response.json() as { detail?: string; title?: string }
    return problem.detail || problem.title || fallback
  } catch {
    return fallback
  }
}

async function printBarCodeTags(): Promise<void> {
  const from = fromNumber.value.trim()
  const to = toNumber.value.trim()
  if (!from || !to || printing.value) return
  printing.value = true
  error.value = null
  const fallback = 'The bar code tag report could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/bar-code-tag/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        fromNumber: from,
        toNumber: to,
        duplicate: false,
        reason: 'bar code tag print',
      }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    // The POST validates the range and keeps the spinner up until the report
    // is rendered; the GET preview serves it inline with a readable filename.
    await response.blob()
    const params = new URLSearchParams({ fromNumber: from, toNumber: to })
    openPdfPreview(`/api/v1/special-reports/bar-code-tag/preview?${params}`)
    txDialogOpen.value = false
  } catch (caught) {
    error.value = caught instanceof Error ? caught.message : fallback
  } finally {
    printing.value = false
  }
}

async function printClaimReceipt(): Promise<void> {
  const orderInvoice = orderInvoiceNumber.value.trim()
  if (!orderInvoice || claimPrinting.value) return
  claimPrinting.value = true
  claimError.value = null
  const fallback = 'The claims receipt could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/claim-receipt/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ orderInvoiceNumber: orderInvoice, reason: 'claim receipt print' }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    await response.blob()
    const params = new URLSearchParams({ orderInvoiceNumber: orderInvoice })
    openPdfPreview(`/api/v1/special-reports/claim-receipt/preview?${params}`)
    claimDialogOpen.value = false
  } catch (caught) {
    claimError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    claimPrinting.value = false
  }
}

async function printInvoice(): Promise<void> {
  const invoice = invoiceNumber.value.trim()
  if (!invoice || invoicePrinting.value) return
  invoicePrinting.value = true
  invoiceError.value = null
  const fallback = 'The invoice could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/invoice/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ invoiceNumber: invoice, reason: 'invoice print' }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    await response.blob()
    const params = new URLSearchParams({ invoiceNumber: invoice })
    openPdfPreview(`/api/v1/special-reports/invoice/preview?${params}`)
    invoiceDialogOpen.value = false
  } catch (caught) {
    invoiceError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    invoicePrinting.value = false
  }
}

async function printOrder(): Promise<void> {
  const order = orderNumber.value.trim()
  if (!order || orderPrinting.value) return
  orderPrinting.value = true
  orderError.value = null
  const fallback = 'The order could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/order/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ orderNumber: order, reason: 'order print' }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    await response.blob()
    const params = new URLSearchParams({ orderNumber: order })
    openPdfPreview(`/api/v1/special-reports/order/preview?${params}`)
    orderDialogOpen.value = false
  } catch (caught) {
    orderError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    orderPrinting.value = false
  }
}

async function searchRxCustomers(by: 'phone' | 'name'): Promise<void> {
  rxError.value = null
  const params = new URLSearchParams()
  if (by === 'phone' && rxPhone.value.trim()) params.set('phone', rxPhone.value.trim())
  if (by === 'name' && rxFullName.value.trim()) params.set('fullName', rxFullName.value.trim())
  if ([...params].length === 0) return
  rxSearching.value = true
  try {
    const response = await api.request(`/api/v1/special-reports/prescription/customers?${params}`)
    if (!response.ok) throw new Error('The customer search failed.')
    rxResults.value = await response.json() as PrescriptionCustomer[]
    rxSelected.value = null
  } catch (caught) {
    rxError.value = caught instanceof Error ? caught.message : 'The customer search failed.'
  } finally {
    rxSearching.value = false
  }
}

async function printPrescription(): Promise<void> {
  if (rxSelected.value === null) return
  rxPrinting.value = true
  rxError.value = null
  const fallback = 'The prescription could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/prescription/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ customerId: rxSelected.value, reason: 'prescription print' }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    await response.blob()
    const params = new URLSearchParams({ customerId: String(rxSelected.value) })
    openPdfPreview(`/api/v1/special-reports/prescription/preview?${params}`)
    rxDialogOpen.value = false
  } catch (caught) {
    rxError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    rxPrinting.value = false
  }
}

async function printPrescriptionByTx(): Promise<void> {
  const reference = rxTxNumber.value.trim()
  if (!reference || rxTxPrinting.value) return
  rxTxPrinting.value = true
  rxTxError.value = null
  const fallback = 'The prescription could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/prescription-by-tx/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ referenceNumber: reference, reason: 'prescription print' }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    await response.blob()
    const params = new URLSearchParams({ referenceNumber: reference })
    openPdfPreview(`/api/v1/special-reports/prescription-by-tx/preview?${params}`)
    rxTxDialogOpen.value = false
  } catch (caught) {
    rxTxError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    rxTxPrinting.value = false
  }
}

async function printStockAdjustment(): Promise<void> {
  const transaction = saNumber.value.trim()
  if (!transaction || saPrinting.value) return
  saPrinting.value = true
  saError.value = null
  const fallback = 'The stock adjustment could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/stock-adjustment/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ transactionNumber: transaction, reason: 'stock adjustment print' }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    await response.blob()
    const params = new URLSearchParams({ txNumber: transaction })
    openPdfPreview(`/api/v1/special-reports/stock-adjustment/preview?${params}`)
    saDialogOpen.value = false
  } catch (caught) {
    saError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    saPrinting.value = false
  }
}

async function printStockReceived(): Promise<void> {
  const transaction = srNumber.value.trim()
  if (!transaction || srPrinting.value) return
  srPrinting.value = true
  srError.value = null
  const fallback = 'The stock received journal could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/stock-received/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ transactionNumber: transaction, reason: 'stock received print' }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    await response.blob()
    const params = new URLSearchParams({ txNumber: transaction })
    openPdfPreview(`/api/v1/special-reports/stock-received/preview?${params}`)
    srDialogOpen.value = false
  } catch (caught) {
    srError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    srPrinting.value = false
  }
}

async function printStockRejected(): Promise<void> {
  const transaction = rjNumber.value.trim()
  if (!transaction || rjPrinting.value) return
  rjPrinting.value = true
  rjError.value = null
  const fallback = 'The stock rejected journal could not be generated.'
  try {
    const response = await api.request('/api/v1/special-reports/stock-rejected/print', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ transactionNumber: transaction, reason: 'stock rejected print' }),
    })
    if (!response.ok) throw new Error(await problemMessage(response, fallback))
    await response.blob()
    const params = new URLSearchParams({ txNumber: transaction })
    openPdfPreview(`/api/v1/special-reports/stock-rejected/preview?${params}`)
    rjDialogOpen.value = false
  } catch (caught) {
    rjError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    rjPrinting.value = false
  }
}

function exit(): void {
  void router.push('/')
}
</script>

<template>
  <v-card rounded="xl" elevation="0" class="panel-card pa-6" data-testid="special-reports-page">
    <v-card-title class="text-subtitle-1 px-0 pt-0">Report Selection</v-card-title>
    <v-card-text class="px-0">
      <v-select
        v-model="selected"
        :items="REPORTS.map((report) => report.title)"
        label="Report Name"
        variant="outlined"
        density="comfortable"
        data-testid="special-report-select"
      />
      <p class="text-caption text-medium-emphasis mt-3 mb-0">
        These are the legacy Special Reports selections. The corresponding xOpti screen opens
        when you choose OK; Crystal report layouts are not bundled in this release.
      </p>
    </v-card-text>
    <v-card-actions class="px-0 pb-0">
      <v-btn color="primary" data-testid="special-report-ok" @click="open">OK</v-btn>
      <v-btn variant="text" data-testid="special-report-reset" @click="reset">Reset</v-btn>
      <v-btn variant="text" data-testid="special-report-exit" @click="exit">Exit</v-btn>
    </v-card-actions>

    <v-dialog v-model="txDialogOpen" max-width="480">
      <v-card rounded="xl" data-testid="barcode-print-dialog">
        <v-card-title>Bar Code Tag</v-card-title>
        <v-card-text>
          <v-row dense>
            <v-col cols="12" sm="2">
              <v-text-field label="Prefix" model-value="SR" disabled hide-details />
            </v-col>
            <v-col cols="12" sm="4">
              <v-text-field
                v-model="fromNumber"
                label="From"
                data-testid="barcode-from-number"
                hide-details
                @keyup.enter.prevent="printBarCodeTags()"
              />
            </v-col>
            <v-col cols="12" sm="2">
              <v-text-field label="Prefix" model-value="SR" disabled hide-details />
            </v-col>
            <v-col cols="12" sm="4">
              <v-text-field
                v-model="toNumber"
                label="To"
                data-testid="barcode-to-number"
                hide-details
                @keyup.enter.prevent="printBarCodeTags()"
              />
            </v-col>
          </v-row>
          <p class="text-caption text-medium-emphasis mt-3 mb-0">
            Enter numbers between 1 and 99999999. The prefix is fixed at SR, as in the legacy report.
          </p>
          <v-alert v-if="error" type="error" variant="tonal" class="mt-3">{{ error }}</v-alert>
          <div
            v-if="printing"
            class="d-flex align-center justify-center py-4"
            data-testid="barcode-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-btn variant="text" data-testid="barcode-print-reset" @click="resetRange">Reset</v-btn>
          <v-spacer />
          <v-btn variant="text" data-testid="barcode-print-cancel" @click="txDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="printing"
            data-testid="barcode-print-submit"
            @click="printBarCodeTags"
          >
            Print
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="claimDialogOpen" max-width="480">
      <v-card rounded="xl" data-testid="claim-receipt-dialog">
        <v-card-title>Order/Invoice Number</v-card-title>
        <v-card-text>
          <v-text-field
            v-model="orderInvoiceNumber"
            label="Order/Invoice No."
            data-testid="claim-order-invoice-number"
            hide-details
            @keyup.enter.prevent="printClaimReceipt()"
          />
          <p class="text-caption text-medium-emphasis mt-3 mb-0">
            Enter the RC order/invoice number printed on the claim, for example RC00023372.
          </p>
          <v-alert v-if="claimError" type="error" variant="tonal" class="mt-3">{{ claimError }}</v-alert>
          <div
            v-if="claimPrinting"
            class="d-flex align-center justify-center py-4"
            data-testid="claim-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-btn variant="text" data-testid="claim-print-reset" @click="orderInvoiceNumber = ''">Reset</v-btn>
          <v-spacer />
          <v-btn variant="text" data-testid="claim-print-cancel" @click="claimDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="claimPrinting"
            data-testid="claim-print-submit"
            @click="printClaimReceipt"
          >
            Print
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="invoiceDialogOpen" max-width="480">
      <v-card rounded="xl" data-testid="invoice-print-dialog">
        <v-card-title>Invoice Number</v-card-title>
        <v-card-text>
          <v-text-field
            v-model="invoiceNumber"
            label="Enter Invoice No."
            data-testid="invoice-number"
            hide-details
            @keyup.enter.prevent="printInvoice()"
          />
          <p class="text-caption text-medium-emphasis mt-3 mb-0">
            Enter the RC invoice number, for example RC00038263.
          </p>
          <v-alert v-if="invoiceError" type="error" variant="tonal" class="mt-3">{{ invoiceError }}</v-alert>
          <div
            v-if="invoicePrinting"
            class="d-flex align-center justify-center py-4"
            data-testid="invoice-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-btn variant="text" data-testid="invoice-print-reset" @click="invoiceNumber = ''">Reset</v-btn>
          <v-spacer />
          <v-btn variant="text" data-testid="invoice-print-cancel" @click="invoiceDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="invoicePrinting"
            data-testid="invoice-print-submit"
            @click="printInvoice"
          >
            Print
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="orderDialogOpen" max-width="480">
      <v-card rounded="xl" data-testid="order-print-dialog">
        <v-card-title>Order Number</v-card-title>
        <v-card-text>
          <v-text-field
            v-model="orderNumber"
            label="Enter Order No."
            data-testid="order-number"
            hide-details
            @keyup.enter.prevent="printOrder()"
          />
          <p class="text-caption text-medium-emphasis mt-3 mb-0">
            Enter the SA order number, for example SA370151B.
          </p>
          <v-alert v-if="orderError" type="error" variant="tonal" class="mt-3">{{ orderError }}</v-alert>
          <div
            v-if="orderPrinting"
            class="d-flex align-center justify-center py-4"
            data-testid="order-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-btn variant="text" data-testid="order-print-reset" @click="orderNumber = ''">Reset</v-btn>
          <v-spacer />
          <v-btn variant="text" data-testid="order-print-cancel" @click="orderDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="orderPrinting"
            data-testid="order-print-submit"
            @click="printOrder"
          >
            Print
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="rxDialogOpen" max-width="760">
      <v-card rounded="xl" data-testid="rx-customer-dialog">
        <v-card-title>Rx Customer</v-card-title>
        <v-card-text>
          <div class="text-subtitle-2 mb-2">Lookup Selection</div>
          <v-row dense align="center">
            <v-col cols="4">
              <v-text-field
                v-model="rxPhone"
                label="Phone Number"
                data-testid="rx-phone"
                hide-details
                @keyup.enter="searchRxCustomers('phone')"
              />
            </v-col>
            <v-col cols="2">
              <v-btn
                variant="text"
                :loading="rxSearching"
                data-testid="rx-find-phone"
                @click="searchRxCustomers('phone')"
              >Find</v-btn>
            </v-col>
            <v-col cols="4">
              <v-text-field
                v-model="rxFullName"
                label="Full Name"
                data-testid="rx-full-name"
                hide-details
                @keyup.enter="searchRxCustomers('name')"
              />
            </v-col>
            <v-col cols="2">
              <v-btn
                variant="text"
                :loading="rxSearching"
                data-testid="rx-find-name"
                @click="searchRxCustomers('name')"
              >Find</v-btn>
            </v-col>
          </v-row>

          <v-table class="mt-3" density="compact" data-testid="rx-results">
            <thead>
              <tr><th></th><th>Name</th><th>Home Phone</th><th>Business Phone</th></tr>
            </thead>
            <tbody>
              <tr
                v-for="customer in rxResults"
                :key="customer.id"
                :data-testid="`rx-customer-${customer.id}`"
                @click="rxSelected = customer.id"
              >
                <td>
                  <v-radio
                    :model-value="rxSelected === customer.id"
                    value="true"
                    hide-details
                    @update:model-value="rxSelected = customer.id"
                  />
                </td>
                <td>{{ customer.fullName }}</td>
                <td>{{ customer.homePhone }}</td>
                <td>{{ customer.bizPhone }}</td>
              </tr>
              <tr v-if="rxResults.length === 0">
                <td colspan="4" class="text-caption text-medium-emphasis">No customers found.</td>
              </tr>
            </tbody>
          </v-table>

          <v-alert v-if="rxError" type="error" variant="tonal" class="mt-3">{{ rxError }}</v-alert>
          <div
            v-if="rxPrinting"
            class="d-flex align-center justify-center py-4"
            data-testid="rx-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" data-testid="rx-cancel" @click="rxDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :disabled="rxSelected === null"
            :loading="rxPrinting"
            data-testid="rx-print"
            @click="printPrescription"
          >Print</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="rxTxDialogOpen" max-width="480">
      <v-card rounded="xl" data-testid="rx-tx-dialog">
        <v-card-title>Reference Number</v-card-title>
        <v-card-text>
          <v-text-field
            v-model="rxTxNumber"
            label="Enter Reference No."
            data-testid="rx-tx-number"
            hide-details
            @keyup.enter.prevent="printPrescriptionByTx()"
          />
          <p class="text-caption text-medium-emphasis mt-3 mb-0">
            Enter an order or invoice number, for example SA18075 or RC00023934.
          </p>
          <v-alert v-if="rxTxError" type="error" variant="tonal" class="mt-3">{{ rxTxError }}</v-alert>
          <div
            v-if="rxTxPrinting"
            class="d-flex align-center justify-center py-4"
            data-testid="rx-tx-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" data-testid="rx-tx-cancel" @click="rxTxDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="rxTxPrinting"
            data-testid="rx-tx-print"
            @click="printPrescriptionByTx"
          >Print</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="saDialogOpen" max-width="480">
      <v-card rounded="xl" data-testid="stock-adjustment-dialog">
        <v-card-title>Stock Adjustment Reference Number</v-card-title>
        <v-card-text>
          <v-text-field
            v-model="saNumber"
            label="Enter Stock Adjustment No."
            data-testid="stock-adjustment-number"
            hide-details
            @keyup.enter.prevent="printStockAdjustment()"
          />
          <p class="text-caption text-medium-emphasis mt-3 mb-0">
            Enter the number with or without the SJ prefix, for example 3163 (printed as SJ00003163).
          </p>
          <v-alert v-if="saError" type="error" variant="tonal" class="mt-3">{{ saError }}</v-alert>
          <div
            v-if="saPrinting"
            class="d-flex align-center justify-center py-4"
            data-testid="stock-adjustment-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" data-testid="stock-adjustment-cancel" @click="saDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="saPrinting"
            data-testid="stock-adjustment-print"
            @click="printStockAdjustment"
          >Print</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="srDialogOpen" max-width="480">
      <v-card rounded="xl" data-testid="stock-received-dialog">
        <v-card-title>Stock Received Reference Number</v-card-title>
        <v-card-text>
          <v-text-field
            v-model="srNumber"
            label="Enter Stock Received No."
            data-testid="stock-received-number"
            hide-details
            @keyup.enter.prevent="printStockReceived()"
          />
          <p class="text-caption text-medium-emphasis mt-3 mb-0">
            Enter the number with or without the SR prefix, for example 114996 (printed as SR00114996).
          </p>
          <v-alert v-if="srError" type="error" variant="tonal" class="mt-3">{{ srError }}</v-alert>
          <div
            v-if="srPrinting"
            class="d-flex align-center justify-center py-4"
            data-testid="stock-received-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" data-testid="stock-received-cancel" @click="srDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="srPrinting"
            data-testid="stock-received-print"
            @click="printStockReceived"
          >Print</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="rjDialogOpen" max-width="480">
      <v-card rounded="xl" data-testid="stock-rejected-dialog">
        <v-card-title>Stock Rejected Reference Number</v-card-title>
        <v-card-text>
          <v-text-field
            v-model="rjNumber"
            label="Enter Stock Rejected No."
            data-testid="stock-rejected-number"
            hide-details
            @keyup.enter.prevent="printStockRejected()"
          />
          <p class="text-caption text-medium-emphasis mt-3 mb-0">
            Enter the number with or without the RJ prefix, for example 1549 (printed as RJ00001549).
          </p>
          <v-alert v-if="rjError" type="error" variant="tonal" class="mt-3">{{ rjError }}</v-alert>
          <div
            v-if="rjPrinting"
            class="d-flex align-center justify-center py-4"
            data-testid="stock-rejected-printing"
          >
            <v-progress-circular indeterminate color="primary" size="28" />
            <span class="text-caption ml-3">Preparing PDF…</span>
          </div>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" data-testid="stock-rejected-cancel" @click="rjDialogOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :loading="rjPrinting"
            data-testid="stock-rejected-print"
            @click="printStockRejected"
          >Print</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>
  </v-card>
</template>
