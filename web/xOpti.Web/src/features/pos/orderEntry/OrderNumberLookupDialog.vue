<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { useDialogDrag } from '@/composables/useDialogDrag'

interface OrderOption {
  txNumber: string
  customerName: string | null
  statusLabel: string
  totalAmount: number
  dateOfEntry?: string
}

const props = defineProps<{ modelValue: boolean }>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  confirm: [orderNumber: string]
}>()

const drag = useDialogDrag()
const orderNumber = ref('')
const error = ref<string | null>(null)
const orders = ref<OrderOption[]>([])
const listFilter = ref('')
const loading = ref(false)
const listLoaded = ref(false)

const visibleOrders = computed(() => {
  const needle = listFilter.value.trim().toLowerCase()
  if (!needle) return orders.value
  return orders.value.filter((row) =>
    row.txNumber.toLowerCase().includes(needle)
    || (row.customerName ?? '').toLowerCase().includes(needle),
  )
})

watch(() => props.modelValue, (open) => {
  if (!open) return
  orderNumber.value = ''
  error.value = null
  listFilter.value = ''
  drag.reset()
  void loadOrders()
})

async function loadOrders(): Promise<void> {
  loading.value = true
  try {
    const page = await unwrap(await api.client.GET('/api/v1/sales/orders', {
      params: { query: { pageSize: 50 } },
    }))
    orders.value = ((page as { items?: OrderOption[] }).items ?? []).filter(
      (row) => row.txNumber.startsWith('SA'),
    )
    listLoaded.value = true
  } catch {
    orders.value = []
    listLoaded.value = true
  } finally {
    loading.value = false
  }
}

function close(): void {
  emit('update:modelValue', false)
}

function submit(): void {
  const value = orderNumber.value.trim().replace(/^SA/i, '')
  if (!value) {
    error.value = 'Enter an order number or choose one from the list.'
    return
  }
  emit('confirm', value.toUpperCase())
  close()
}

function selectOrder(txNumber: string): void {
  orderNumber.value = txNumber.replace(/^SA/i, '')
  submit()
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="640"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="order-lookup-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center" @mousedown="drag.onDragStart">
        <span>Order Number Lookup</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="order-lookup-close-icon" @mousedown.stop @click.stop="close" />
      </v-card-title>
      <v-card-text>
        <p class="text-body-1 mb-2">Which Order Number to Lookup?</p>
        <div class="d-flex align-center ga-2 mb-3">
          <v-text-field
            v-model="orderNumber"
            label="Order Number"
            density="compact"
            hide-details
            autofocus
            data-testid="order-lookup-number"
            @keyup.enter.prevent="submit"
          />
          <v-btn color="primary" variant="tonal" data-testid="order-lookup-ok"
            @click="submit">OK</v-btn>
          <v-btn data-testid="order-lookup-cancel" @click="close">Cancel</v-btn>
        </div>
        <v-alert v-if="error" type="error" variant="tonal" density="compact" class="mb-3">
          {{ error }}
        </v-alert>

        <v-divider class="mb-3" />
        <div class="d-flex align-center ga-2 mb-2">
          <span class="text-subtitle-2">Recent orders</span>
          <v-spacer />
          <v-text-field v-model="listFilter" label="Filter by order or customer"
            density="compact" hide-details style="max-width: 260px"
            data-testid="order-lookup-filter" />
        </div>
        <v-table density="compact" height="260" fixed-header
          :loading="loading" data-testid="order-lookup-list">
          <thead>
            <tr>
              <th>Order Number</th>
              <th>Customer</th>
              <th>Status</th>
              <th class="text-right">Amount</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="row in visibleOrders" :key="row.txNumber" class="cursor-pointer"
              :data-testid="`order-lookup-option-${row.txNumber}`"
              @click="selectOrder(row.txNumber)">
              <td>{{ row.txNumber }}</td>
              <td>{{ row.customerName ?? '' }}</td>
              <td>{{ row.statusLabel }}</td>
              <td class="text-right">{{ Number(row.totalAmount || 0).toFixed(2) }}</td>
            </tr>
            <tr v-if="listLoaded && visibleOrders.length === 0">
              <td colspan="4" class="text-medium-emphasis">No recent orders to browse.</td>
            </tr>
          </tbody>
        </v-table>
      </v-card-text>
    </v-card>
  </v-dialog>
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
