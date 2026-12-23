<script setup lang="ts">
import { ref, watch } from 'vue'
import { api } from '@/api/client'
import { useDialogDrag } from '@/composables/useDialogDrag'
import { openPdfPreview, problemMessage, type PrintPromptKind } from './printPrompts'

const props = defineProps<{
  modelValue: PrintPromptKind | null
}>()

const emit = defineEmits<{
  'update:modelValue': [value: PrintPromptKind | null]
}>()

const claimDrag = useDialogDrag()
const invoiceDrag = useDialogDrag()
const orderDrag = useDialogDrag()

watch(() => props.modelValue, (kind) => {
  if (kind === 'claim') claimDrag.reset()
  else if (kind === 'invoice') invoiceDrag.reset()
  else if (kind === 'order') orderDrag.reset()
})

function close(kind: PrintPromptKind, open: boolean): void {
  if (!open && props.modelValue === kind) {
    emit('update:modelValue', null)
  }
}

const claimOrderInvoiceNumber = ref('')
const claimPrinting = ref(false)
const claimError = ref<string | null>(null)

async function printClaimReceipt(): Promise<void> {
  const orderInvoice = claimOrderInvoiceNumber.value.trim()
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
    emit('update:modelValue', null)
  } catch (caught) {
    claimError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    claimPrinting.value = false
  }
}

const invoiceNumber = ref('')
const invoicePrinting = ref(false)
const invoiceError = ref<string | null>(null)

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
    emit('update:modelValue', null)
  } catch (caught) {
    invoiceError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    invoicePrinting.value = false
  }
}

const orderNumber = ref('')
const orderPrinting = ref(false)
const orderError = ref<string | null>(null)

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
    emit('update:modelValue', null)
  } catch (caught) {
    orderError.value = caught instanceof Error ? caught.message : fallback
  } finally {
    orderPrinting.value = false
  }
}
</script>

<template>
  <v-dialog
    :model-value="modelValue === 'claim'"
    max-width="480"
    @update:model-value="close('claim', $event)"
  >
    <v-card class="draggable-dialog" rounded="xl" data-testid="claim-receipt-dialog">
      <v-card-title class="dialog-drag-handle" @mousedown="claimDrag.onDragStart">
        Order/Invoice Number
      </v-card-title>
      <v-card-text>
        <v-text-field
          v-model="claimOrderInvoiceNumber"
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
        <v-btn variant="text" data-testid="claim-print-reset" @click="claimOrderInvoiceNumber = ''">Reset</v-btn>
        <v-spacer />
        <v-btn variant="text" data-testid="claim-print-cancel" @click="close('claim', false)">Cancel</v-btn>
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

  <v-dialog
    :model-value="modelValue === 'invoice'"
    max-width="480"
    @update:model-value="close('invoice', $event)"
  >
    <v-card class="draggable-dialog" rounded="xl" data-testid="invoice-print-dialog">
      <v-card-title class="dialog-drag-handle" @mousedown="invoiceDrag.onDragStart">
        Invoice Number
      </v-card-title>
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
        <v-btn variant="text" data-testid="invoice-print-cancel" @click="close('invoice', false)">Cancel</v-btn>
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

  <v-dialog
    :model-value="modelValue === 'order'"
    max-width="480"
    @update:model-value="close('order', $event)"
  >
    <v-card class="draggable-dialog" rounded="xl" data-testid="order-print-dialog">
      <v-card-title class="dialog-drag-handle" @mousedown="orderDrag.onDragStart">
        Order Number
      </v-card-title>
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
        <v-btn variant="text" data-testid="order-print-cancel" @click="close('order', false)">Cancel</v-btn>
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
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
