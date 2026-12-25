<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface PlannerOrder {
  orderNumber: string
  orderedOn: string
  deliverOn?: string | null
  particular?: string | null
  orderAmount: number | string
  status?: string | null
  statusText: string
  staff?: string | null
  customerName?: string | null
  homePhone?: string | null
}

const columns = computed<GridColumn[]>(() => [
  { key: 'orderNumber', title: 'Order Number', sortable: true },
  { key: 'orderedOn', title: 'Ordered On', sortable: true },
  { key: 'deliverOn', title: 'Deliver On', sortable: true },
  { key: 'particular', title: 'Particular', sortable: true },
  { key: 'orderAmount', title: 'Order Amount', sortable: true },
  { key: 'statusText', title: 'Status', sortable: true },
  { key: 'staff', title: 'Staff', sortable: true },
  { key: 'customerName', title: 'Customer Name', sortable: true },
  { key: 'homePhone', title: 'Home Phone', sortable: true },
])

function isoDate(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

function endOfMonth(iso: string): string {
  const [year, month] = iso.split('-').map(Number)
  return isoDate(new Date(year, month, 0))
}

function toIsoDate(value: unknown): string | null {
  if (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value)) return value
  if (value instanceof Date && !Number.isNaN(value.getTime())) return isoDate(value)
  if (typeof value === 'string') {
    const parsed = new Date(value)
    if (!Number.isNaN(parsed.getTime())) return isoDate(parsed)
  }
  return null
}

function selectFrom(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) range.from = iso
  fromMenu.value = false
}

function selectTo(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) range.to = iso
  toMenu.value = false
}

const RANGE_STORAGE_KEY = 'xopti.order-planner.range'

function defaultRange() {
  const today = new Date()
  return {
    from: `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, '0')}-01`,
    to: isoDate(new Date(today.getFullYear(), today.getMonth() + 1, 0)),
  }
}

function readRange() {
  try {
    const raw = localStorage.getItem(RANGE_STORAGE_KEY)
    if (raw) {
      const stored = JSON.parse(raw) as { from?: unknown; to?: unknown }
      if (typeof stored.from === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(stored.from)
        && typeof stored.to === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(stored.to)
        && stored.to >= stored.from) {
        return { from: stored.from, to: stored.to }
      }
    }
  } catch {
    // Fall back to the current month when the stored value is unusable.
  }
  return defaultRange()
}

const range = reactive(readRange())

const options = reactive({
  outstanding: true,
  voided: false,
  completed: false,
})

const orders = ref<PlannerOrder[]>([])
const total = ref(0)
const loading = ref(false)
const error = ref<string | null>(null)
const selectedDay = ref<string | null>(null)
const search = ref('')
const fromMenu = ref(false)
const toMenu = ref(false)

const selectedStatuses = computed(() => {
  const values: string[] = []
  if (options.outstanding) values.push('0', '1')
  if (options.voided) values.push('2')
  if (options.completed) values.push('3')
  return values
})

const gridKey = computed(() =>
  `${range.from}|${range.to}|${selectedStatuses.value.join(',')}|${selectedDay.value ?? ''}`)

function handleError(caught: unknown): void {
  error.value = caught instanceof AppError ? caught.userMessage : 'The request failed. Please try again.'
}

async function load(): Promise<void> {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(range.from)
    || !/^\d{4}-\d{2}-\d{2}$/.test(range.to)) return
  loading.value = true
  error.value = null
  try {
    const result = await unwrap(await api.client.GET('/api/v1/sales/orders/planner', {
      params: { query: { from: range.from, to: range.to, statuses: selectedStatuses.value.join(',') } },
    }))
    orders.value = result as PlannerOrder[]
    total.value = orders.value.length
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

watch(() => [range.from, range.to] as const, ([from, to]) => {
  try {
    localStorage.setItem(RANGE_STORAGE_KEY, JSON.stringify({ from, to }))
  } catch {
    // Selection still applies for this session when storage is blocked.
  }
})

watch(() => range.from, (from) => {
  if (/^\d{4}-\d{2}-\d{2}$/.test(from)) range.to = endOfMonth(from)
})

watch(() => [range.from, range.to, selectedStatuses.value.join(',')] as const, () => {
  selectedDay.value = null
  void load()
}, { immediate: true })

const calendarMonth = computed(() => range.from.slice(0, 7))
const calendarTitle = computed(() => {
  const [year, month] = calendarMonth.value.split('-').map(Number)
  return new Date(year, month - 1, 1).toLocaleDateString(undefined, { month: 'long', year: 'numeric' })
})

const calendarDays = computed(() => {
  const [year, month] = calendarMonth.value.split('-').map(Number)
  const first = new Date(year, month - 1, 1)
  const last = new Date(year, month, 0)
  const days: Array<{ key: string; day: number | null; count: number }> = []
  for (let i = 0; i < first.getDay(); i += 1) days.push({ key: `pad-${i}`, day: null, count: 0 })
  for (let day = 1; day <= last.getDate(); day += 1) {
    const key = `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`
    days.push({
      key,
      day,
      count: orders.value.filter((order) => displayDate(order.orderedOn) === key).length,
    })
  }
  return days
})

const visibleOrders = computed(() => selectedDay.value
  ? orders.value.filter((order) => displayDate(order.orderedOn) === selectedDay.value)
  : orders.value)

function selectDay(key: string | null): void {
  selectedDay.value = selectedDay.value === key ? null : key
}

function displayDate(value: unknown): string {
  return typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : ''
}

function displayMoney(value: unknown): string {
  const amount = Number(value ?? 0)
  return Number.isFinite(amount) ? amount.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 }) : ''
}

function orderPreviewUrl(orderNumber: string): string {
  return `/api/v1/special-reports/order/preview?orderNumber=${encodeURIComponent(orderNumber)}`
}

onMounted(() => {
  if (selectedStatuses.value.length === 0) options.outstanding = true
})
</script>

<template>
  <div data-testid="order-planner-page">
    <AppChatBubble v-if="error" :message="error" tone="error" test-id="order-planner-error" @dismiss="error = null" />

    <v-card variant="outlined" class="mb-4">
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-menu v-model="fromMenu" :close-on-content-click="false">
            <template #activator="{ props: activatorProps }">
              <v-text-field v-bind="activatorProps" v-model="range.from" label="From" density="compact"
                hide-details data-testid="order-planner-from" />
            </template>
            <v-date-picker data-testid="order-planner-from-picker" :model-value="range.from" @update:model-value="selectFrom" />
          </v-menu>
          <v-menu v-model="toMenu" :close-on-content-click="false">
            <template #activator="{ props: activatorProps }">
              <v-text-field v-bind="activatorProps" v-model="range.to" label="To" density="compact"
                hide-details data-testid="order-planner-to" />
            </template>
            <v-date-picker data-testid="order-planner-to-picker" :model-value="range.to" @update:model-value="selectTo" />
          </v-menu>
          <v-spacer />
          <v-checkbox v-model="options.outstanding" label="Outstanding Order" density="compact" hide-details
            data-testid="order-planner-outstanding" />
          <v-checkbox v-model="options.completed" label="Completed Order" density="compact" hide-details
            data-testid="order-planner-completed" />
          <v-checkbox v-model="options.voided" label="Voided Order" density="compact" hide-details
            data-testid="order-planner-voided" />
        </div>
      </v-card-text>
    </v-card>

    <v-card variant="outlined" class="mb-4" data-testid="order-planner-calendar">
      <v-card-title class="text-subtitle-1">{{ calendarTitle }}</v-card-title>
      <v-card-text>
        <div class="planner-calendar">
          <div v-for="label in ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat']" :key="label"
            class="planner-calendar-label">{{ label }}</div>
          <button
            v-for="cell in calendarDays"
            :key="cell.key"
            type="button"
            class="planner-calendar-day"
            :class="{ 'planner-calendar-day--selected': selectedDay === cell.key, 'planner-calendar-day--blank': cell.day === null }"
            :disabled="cell.day === null"
            :data-testid="cell.day ? `order-planner-day-${cell.key}` : undefined"
            @click="cell.day && selectDay(cell.key)"
          >
            <span v-if="cell.day" class="planner-calendar-day-number">{{ cell.day }}</span>
            <span v-if="cell.count" class="planner-calendar-day-count">{{ cell.count }}</span>
          </button>
        </div>
      </v-card-text>
    </v-card>

    <DataGridPanel
      :key="gridKey"
      view-id="order-planner"
      :columns="columns"
      :items="visibleOrders"
      v-model:search="search"
      :loading="loading"
      hide-search
      :item-key="'orderNumber'"
      link-key="orderNumber"
      row-test-id-prefix="order-planner-row-"
      empty-text="No orders."
      data-testid="order-planner-grid"
    >
      <template #cell-orderNumber="{ value }">
        <a :href="orderPreviewUrl(String(value))" target="_blank" rel="noopener"
          :data-testid="`order-planner-link-${value}`">{{ value }}</a>
      </template>
      <template #cell-orderedOn="{ value }">{{ displayDate(value) }}</template>
      <template #cell-deliverOn="{ value }">{{ displayDate(value) }}</template>
      <template #cell-orderAmount="{ value }">{{ displayMoney(value) }}</template>
    </DataGridPanel>
  </div>
</template>

<style scoped>
.planner-calendar {
  display: grid;
  grid-template-columns: repeat(7, minmax(0, 1fr));
  gap: 4px;
}

.planner-calendar-label {
  font-weight: 600;
  text-align: center;
  padding: 4px 0;
}

.planner-calendar-day {
  position: relative;
  min-height: 64px;
  border: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  border-radius: 4px;
  background: transparent;
  color: inherit;
  padding: 6px;
  cursor: pointer;
}

.planner-calendar-day--blank {
  cursor: default;
}

.planner-calendar-day--selected {
  background: rgba(var(--v-theme-primary), 0.16);
  border-color: rgb(var(--v-theme-primary));
}

.planner-calendar-day-number {
  position: absolute;
  top: 6px;
  left: 6px;
  font-weight: 600;
}

.planner-calendar-day-count {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 1.5rem;
  font-weight: 700;
  color: rgb(var(--v-theme-primary));
}
</style>
