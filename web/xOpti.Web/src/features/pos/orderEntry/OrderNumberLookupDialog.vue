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
  secondDate?: string | null
}

type OrderSortKey = 'txNumber' | 'orderedOn' | 'customerName' | 'statusLabel' | 'totalAmount'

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
const orderSort = ref<{ key: OrderSortKey; direction: 'asc' | 'desc' }>({
  key: 'orderedOn',
  direction: 'desc',
})

const visibleOrders = computed(() => {
  const needle = listFilter.value.trim().toLowerCase()
  const filtered = !needle ? orders.value : orders.value.filter((row) =>
    row.txNumber.toLowerCase().includes(needle)
    || (row.customerName ?? '').toLowerCase().includes(needle),
  )
  const factor = orderSort.value.direction === 'asc' ? 1 : -1
  return [...filtered].sort((a, b) => {
    const left = sortValue(a, orderSort.value.key)
    const right = sortValue(b, orderSort.value.key)
    if (typeof left === 'number' && typeof right === 'number') return (left - right) * factor
    return String(left).localeCompare(String(right), undefined, { numeric: true, sensitivity: 'base' }) * factor
  })
})

watch(() => props.modelValue, (open) => {
  if (!open) return
  orderNumber.value = ''
  error.value = null
  listFilter.value = ''
  orderSort.value = { key: 'orderedOn', direction: 'desc' }
  drag.reset()
  void loadOrders()
})

async function loadOrders(): Promise<void> {
  loading.value = true
  try {
    const recent = await unwrap(await api.client.GET('/api/v1/sales/orders/recent', {
      params: { query: { limit: 50 } },
    }))
    orders.value = (recent as OrderOption[]).filter((row) => row.txNumber.startsWith('SA'))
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

function orderedOn(row: OrderOption): string {
  return (row.secondDate ?? row.dateOfEntry)?.slice(0, 10) ?? ''
}

function sortValue(row: OrderOption, key: OrderSortKey): string | number {
  switch (key) {
    case 'txNumber': return row.txNumber
    case 'orderedOn': return orderedOn(row)
    case 'customerName': return row.customerName ?? ''
    case 'statusLabel': return row.statusLabel ?? ''
    case 'totalAmount': return Number(row.totalAmount || 0)
  }
}

function setOrderSort(key: OrderSortKey): void {
  orderSort.value = orderSort.value.key === key
    ? { key, direction: orderSort.value.direction === 'asc' ? 'desc' : 'asc' }
    : { key, direction: 'asc' }
}

function sortIndicator(key: OrderSortKey): string {
  if (orderSort.value.key !== key) return ''
  return orderSort.value.direction === 'asc' ? '▲' : '▼'
}

function ariaSort(key: OrderSortKey): 'ascending' | 'descending' | 'none' {
  return orderSort.value.key !== key
    ? 'none'
    : orderSort.value.direction === 'asc' ? 'ascending' : 'descending'
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="760"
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
          <v-btn class="order-lookup-action" color="primary" variant="tonal" data-testid="order-lookup-ok"
            @click="submit">OK</v-btn>
          <v-btn class="order-lookup-action" data-testid="order-lookup-cancel" @click="close">Cancel</v-btn>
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
        <div v-if="loading" class="d-flex justify-center align-center" style="height: 260px"
          role="status" aria-label="Loading recent orders" data-testid="order-lookup-loading">
          <v-progress-circular indeterminate color="primary" size="32" />
        </div>
        <v-table v-else density="compact" height="260" fixed-header data-testid="order-lookup-list">
          <thead>
            <tr>
              <th :aria-sort="ariaSort('txNumber')">
                <button class="sortable-header" type="button" data-testid="order-lookup-sort-tx-number"
                  @click="setOrderSort('txNumber')">
                  Order Number <span aria-hidden="true">{{ sortIndicator('txNumber') }}</span>
                </button>
              </th>
              <th :aria-sort="ariaSort('orderedOn')">
                <button class="sortable-header" type="button" data-testid="order-lookup-sort-ordered-on"
                  @click="setOrderSort('orderedOn')">
                  Ordered On <span aria-hidden="true">{{ sortIndicator('orderedOn') }}</span>
                </button>
              </th>
              <th :aria-sort="ariaSort('customerName')">
                <button class="sortable-header" type="button" data-testid="order-lookup-sort-customer"
                  @click="setOrderSort('customerName')">
                  Customer <span aria-hidden="true">{{ sortIndicator('customerName') }}</span>
                </button>
              </th>
              <th :aria-sort="ariaSort('statusLabel')">
                <button class="sortable-header" type="button" data-testid="order-lookup-sort-status"
                  @click="setOrderSort('statusLabel')">
                  Status <span aria-hidden="true">{{ sortIndicator('statusLabel') }}</span>
                </button>
              </th>
              <th class="text-right" :aria-sort="ariaSort('totalAmount')">
                <button class="sortable-header" type="button" data-testid="order-lookup-sort-amount"
                  @click="setOrderSort('totalAmount')">
                  Amount <span aria-hidden="true">{{ sortIndicator('totalAmount') }}</span>
                </button>
              </th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="row in visibleOrders" :key="row.txNumber" class="cursor-pointer"
              :data-testid="`order-lookup-option-${row.txNumber}`"
              @click="selectOrder(row.txNumber)">
              <td>{{ row.txNumber }}</td>
              <td>{{ orderedOn(row) }}</td>
              <td>{{ row.customerName ?? '' }}</td>
              <td>{{ row.statusLabel }}</td>
              <td class="text-right">{{ Number(row.totalAmount || 0).toFixed(2) }}</td>
            </tr>
            <tr v-if="listLoaded && visibleOrders.length === 0">
              <td colspan="5" class="text-medium-emphasis">No recent orders to browse.</td>
            </tr>
          </tbody>
        </v-table>
      </v-card-text>
    </v-card>
  </v-dialog>
</template>

<style scoped>
.order-lookup-action {
  width: 88px;
  min-width: 88px;
}

.sortable-header {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 0;
  border: 0;
  color: inherit;
  background: transparent;
  font: inherit;
  cursor: pointer;
}

.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
