<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'

interface CustomerRow {
  id: number
  vipCode?: string | null
  firstName?: string | null
  lastName?: string | null
  homePhone?: string | null
  bizPhone?: string | null
  cellular?: string | null
  homeAddress?: string | null
}

interface CustomerDetail {
  id: number
  vipCode?: string | null
  salutation?: string | null
  firstName?: string | null
  initial?: string | null
  lastName?: string | null
  fullName?: string | null
  birthday?: string | null
  jointDate?: string | null
  homeAddress?: string | null
  homeCityName?: string | null
  homeProvinceName?: string | null
  homeCountryName?: string | null
  homePostalCode?: string | null
  homeCountryPhoneCode?: string | null
  homeCityPhoneCode?: string | null
  homePhone?: string | null
  homeFax?: string | null
  cellular?: string | null
  email?: string | null
  bizCompanyName?: string | null
  bizJobTitle?: string | null
  bizAddress?: string | null
  bizCityName?: string | null
  bizProvinceName?: string | null
  bizCountryName?: string | null
  bizPostalCode?: string | null
  bizCountryPhoneCode?: string | null
  bizCityPhoneCode?: string | null
  bizPhone?: string | null
  bizFax?: string | null
  vipMarkDownPct?: number | null
  remarks?: string | null
}

interface CustomerMedical {
  insMaturityDate?: string | null
  careCardNo?: string | null
  careCardValidPeriod?: string | null
  careCardType?: string | null
}

interface PrescriptionHistory {
  medical?: CustomerMedical | null
  spectacle?: Array<Record<string, unknown>>
  contact?: Array<Record<string, unknown>>
}

interface Purchase {
  txNumber?: string | null
  txType?: string | null
  status?: string | null
  statusText?: string | null
  dateOfEntry?: string | null
  refNumber?: string | null
  salesPerson?: string | null
  particulars?: string | null
}

interface CustomerHistory {
  items?: Purchase[]
}

const columns = computed<GridColumn[]>(() => [
  { key: 'vipCode', title: 'VIP Code', sortable: true },
  { key: 'id', title: 'Customer No.', sortable: true },
  { key: 'firstName', title: 'First Name', sortable: true },
  { key: 'lastName', title: 'Last Name', sortable: true },
  { key: 'homePhone', title: 'Hme Phone', sortable: true },
  { key: 'bizPhone', title: 'Biz Phone', sortable: true },
  { key: 'cellular', title: 'Cellular', sortable: true },
  { key: 'homeAddress', title: 'Home Address', sortable: true },
])

const items = ref<CustomerRow[]>([])
const total = ref(0)
const search = ref('')
const loading = ref(true)
const error = ref<string | null>(null)
const pagination = ref({
  page: 1, pageSize: 50,
  sortKey: 'id' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const dialogOpen = ref(false)
const tab = ref('general')
const selected = ref<CustomerDetail | null>(null)
const history = ref<PrescriptionHistory | null>(null)
const purchases = ref<Purchase[]>([])

let dragCard: HTMLElement | null = null
let dragStartX = 0
let dragStartY = 0
let dragOffsetX = 0
let dragOffsetY = 0

function onDragMove(event: MouseEvent): void {
  dragOffsetX = event.clientX - dragStartX
  dragOffsetY = event.clientY - dragStartY
  if (dragCard) dragCard.style.transform = `translate(${dragOffsetX}px, ${dragOffsetY}px)`
}

function onDragEnd(): void {
  document.removeEventListener('mousemove', onDragMove)
  document.removeEventListener('mouseup', onDragEnd)
}

function onDragStart(event: MouseEvent): void {
  if ((event.target as HTMLElement).closest('button')) return
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="customer-info-dialog"]')
  if (!dragCard) return
  dragStartX = event.clientX - dragOffsetX
  dragStartY = event.clientY - dragOffsetY
  document.addEventListener('mousemove', onDragMove)
  document.addEventListener('mouseup', onDragEnd)
}

onBeforeUnmount(onDragEnd)

watch(dialogOpen, (open) => {
  if (!open) return
  dragOffsetX = 0
  dragOffsetY = 0
  if (dragCard) dragCard.style.transform = ''
})

function handleError(caught: unknown): void {
  error.value = caught instanceof AppError ? caught.userMessage : 'The request failed. Please try again.'
}

async function load(): Promise<void> {
  loading.value = true
  error.value = null
  try {
    const result = await unwrap(await api.client.GET('/api/v1/customers', {
      params: {
        query: {
          search: search.value.trim() || undefined,
          page: pagination.value.page,
          pageSize: pagination.value.pageSize,
          sortBy: pagination.value.sortKey ?? undefined,
          sortDirection: pagination.value.sortDirection,
        },
      },
    }))
    items.value = result.items as CustomerRow[]
    total.value = Number(result.totalCount ?? 0)
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

function onGridFetch(params: {
  page: number; pageSize: number; sortKey: string | null; sortDirection: 'asc' | 'desc'
}): void {
  pagination.value = {
    page: params.page, pageSize: params.pageSize,
    sortKey: params.sortKey, sortDirection: params.sortDirection,
  }
  void load()
}

async function openEdit(row: CustomerRow): Promise<void> {
  error.value = null
  tab.value = 'general'
  loading.value = true
  try {
    const [view, rx, orderHistory] = await Promise.all([
      unwrap(await api.client.GET('/api/v1/customers/{customerId}', {
        params: { path: { customerId: row.id } },
      })),
      unwrap(await api.client.GET('/api/v1/customers/{customerId}/prescriptions', {
        params: { path: { customerId: row.id } },
      })),
      unwrap(await api.client.GET('/api/v1/customers/{customerId}/history', {
        params: { path: { customerId: row.id } },
      })),
    ])
    selected.value = view.customer as CustomerDetail
    history.value = rx as PrescriptionHistory
    purchases.value = (orderHistory as CustomerHistory).items ?? []
    dialogOpen.value = true
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

function show(value: unknown): string {
  return value === null || value === undefined || value === '' ? '' : String(value)
}

function displayDate(value: unknown): string {
  return typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : ''
}

const orderSort = ref<{ key: keyof Purchase; direction: 'asc' | 'desc' }>({
  key: 'dateOfEntry', direction: 'asc',
})

function setOrderSort(key: keyof Purchase): void {
  if (orderSort.value.key === key) {
    orderSort.value = { key, direction: orderSort.value.direction === 'asc' ? 'desc' : 'asc' }
  } else {
    orderSort.value = { key, direction: 'asc' }
  }
}

const sortedPurchases = computed(() => {
  const { key, direction } = orderSort.value
  const factor = direction === 'asc' ? 1 : -1
  return [...purchases.value].sort((a, b) => {
    const left = String(a[key] ?? '')
    const right = String(b[key] ?? '')
    return left.localeCompare(right) * factor
  })
})

function orderNumberFor(order: Purchase): string | null {
  return order.txType === 'SA' && order.txNumber ? order.txNumber : null
}

function invoiceNumberFor(order: Purchase): string | null {
  if (order.txType === 'SA') return order.refNumber ?? null
  return order.txNumber ?? null
}

function previewUrl(kind: 'order' | 'invoice', number: string): string {
  const path = kind === 'order' ? 'orderNumber' : 'invoiceNumber'
  return `/api/v1/special-reports/${kind}/preview?${path}=${encodeURIComponent(number)}`
}

function prescriptionUrl(orderNumber: string): string {
  return `/api/v1/special-reports/prescription-by-tx/preview?referenceNumber=${encodeURIComponent(orderNumber)}`
}

function claimReceiptUrl(orderNumber: string): string {
  return `/api/v1/special-reports/claim-receipt/preview?orderInvoiceNumber=${encodeURIComponent(orderNumber)}`
}

const currentContact = computed<Record<string, unknown> | null>(() => {
  const list = history.value?.contact ?? []
  return list.find((version) => version.isCurrent) ?? list.at(-1) ?? null
})
const currentSpectacle = computed<Record<string, unknown> | null>(() => {
  const list = history.value?.spectacle ?? []
  return list.find((version) => version.isCurrent) ?? list.at(-1) ?? null
})

function eyeValue(version: Record<string, unknown> | null, side: 'right' | 'left', field: string): unknown {
  if (!version) return null
  if (version[`${side}${field}`] !== undefined) return version[`${side}${field}`]
  const eye = version[side] as Record<string, unknown> | undefined
  return eye?.[field.toLowerCase()] ?? eye?.[field] ?? null
}
</script>

<template>
  <div data-testid="customer-info-page">
    <v-alert v-if="error" type="error" variant="tonal" class="mb-4" data-testid="customer-info-error">
      {{ error }}
    </v-alert>

    <DataGridPanel
      view-id="customer-info"
      :columns="columns"
      :items="items"
      :total="total"
      v-model:search="search"
      :loading="loading"
      :item-key="'id'"
      link-key="id"
      row-test-id-prefix="customer-info-row-"
      empty-text="No customers."
      search-label="Search customers"
      data-testid="customer-info-grid"
      @fetch="onGridFetch"
      @open="openEdit($event as unknown as CustomerRow)"
    />

    <v-dialog v-model="dialogOpen" max-width="min(100%, 1100px)" scrollable>
      <v-card rounded="xl" elevation="6" data-testid="customer-info-dialog">
        <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
          <v-icon icon="mdi-account-group-outline" />
          <span>{{ selected ? `Customer ${selected.id}` : 'Customer' }}</span>
          <v-spacer />
          <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
            data-testid="customer-info-close" @click="dialogOpen = false" />
        </v-card-title>

        <v-card-text>
          <v-alert v-if="error" type="error" variant="tonal" class="mb-4">{{ error }}</v-alert>

          <v-tabs v-model="tab" density="compact" color="primary">
            <v-tab value="general" data-testid="customer-info-tab-general">General</v-tab>
            <v-tab value="personal" data-testid="customer-info-tab-personal">Personal</v-tab>
            <v-tab value="contact" data-testid="customer-info-tab-contact">Pres(Cont)</v-tab>
            <v-tab value="lens" data-testid="customer-info-tab-lens">Pres(Lens)</v-tab>
            <v-tab value="orders" data-testid="customer-info-tab-orders">Orders</v-tab>
          </v-tabs>

          <v-window v-model="tab" class="mt-4">
            <v-window-item value="general">
              <v-row dense>
                <v-col cols="12" md="3">
                  <div class="text-subtitle-2 mb-2">Home</div>
                  <v-text-field readonly :model-value="show(selected?.homeAddress)" label="Address" />
                  <v-text-field readonly :model-value="show(selected?.homeCityName)" label="City" />
                  <v-text-field readonly :model-value="show(selected?.homeProvinceName)" label="Province" />
                  <v-text-field readonly :model-value="show(selected?.homeCountryName)" label="Country" />
                  <v-text-field readonly :model-value="show(selected?.homePostalCode)" label="Postal Code" />
                  <v-text-field readonly :model-value="show(selected?.email)" label="Email" />
                </v-col>
                <v-col cols="12" md="3">
                  <div class="text-subtitle-2 mb-2">Home phone</div>
                  <v-row dense>
                    <v-col cols="6"><v-text-field readonly :model-value="show(selected?.homeCountryPhoneCode)" label="Country" /></v-col>
                    <v-col cols="6"><v-text-field readonly :model-value="show(selected?.homeCityPhoneCode)" label="City" /></v-col>
                  </v-row>
                  <v-text-field readonly :model-value="show(selected?.homePhone)" label="Voice" />
                  <v-text-field readonly :model-value="show(selected?.homeFax)" label="Fax" />
                  <v-text-field readonly :model-value="show(selected?.cellular)" label="Cellular" />
                </v-col>
                <v-col cols="12" md="3">
                  <div class="text-subtitle-2 mb-2">Work</div>
                  <v-text-field readonly :model-value="show(selected?.bizCompanyName)" label="Company" />
                  <v-text-field readonly :model-value="show(selected?.bizJobTitle)" label="Job Title" />
                  <v-text-field readonly :model-value="show(selected?.bizAddress)" label="Address" />
                  <v-text-field readonly :model-value="show(selected?.bizCityName)" label="City" />
                  <v-text-field readonly :model-value="show(selected?.bizProvinceName)" label="Province" />
                  <v-text-field readonly :model-value="show(selected?.bizCountryName)" label="Country" />
                  <v-text-field readonly :model-value="show(selected?.bizPostalCode)" label="Postal Code" />
                </v-col>
                <v-col cols="12" md="3">
                  <div class="text-subtitle-2 mb-2">Work phone</div>
                  <v-row dense>
                    <v-col cols="6"><v-text-field readonly :model-value="show(selected?.bizCountryPhoneCode)" label="Country" /></v-col>
                    <v-col cols="6"><v-text-field readonly :model-value="show(selected?.bizCityPhoneCode)" label="City" /></v-col>
                  </v-row>
                  <v-text-field readonly :model-value="show(selected?.bizPhone)" label="Voice" />
                  <v-text-field readonly :model-value="show(selected?.bizFax)" label="Fax" />
                </v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="personal">
              <v-row dense>
                <v-col cols="12" md="6">
                  <v-text-field readonly :model-value="show(selected?.salutation)" label="Salutation" />
                  <v-text-field readonly :model-value="displayDate(selected?.birthday)" label="Birthday" />
                  <v-text-field readonly :model-value="show(selected?.vipMarkDownPct)" label="VIP Discount (%)" />
                  <v-text-field readonly :model-value="displayDate(selected?.jointDate)" label="Joint Date" />
                  <v-textarea readonly :model-value="show(selected?.remarks)" label="Remarks" rows="3" />
                </v-col>
                <v-col cols="12" md="6">
                  <div class="text-subtitle-2 mb-2">Medical</div>
                  <v-text-field readonly :model-value="displayDate(history?.medical?.insMaturityDate)" label="Insurance Maturity Date" />
                  <v-text-field readonly :model-value="show(history?.medical?.careCardNo)" label="Care Card Number" />
                  <v-text-field readonly :model-value="show(history?.medical?.careCardValidPeriod)" label="Care Card Valid Period" />
                  <v-text-field readonly :model-value="show(history?.medical?.careCardType)" label="Care Card Type" />
                </v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="contact">
              <v-row dense>
                <v-col cols="12" md="4">
                  <v-text-field readonly :model-value="displayDate(currentContact?.issuedOn)" label="Issued on" />
                  <v-text-field readonly :model-value="show(currentContact?.prescriberName)" label="Issued by Dr." />
                </v-col>
              </v-row>
              <v-table density="compact" class="mt-2">
                <thead>
                  <tr><th></th><th>Sphere</th><th>Cylinder</th><th>Axis</th><th>K-reading</th>
                    <th>Palp</th><th>Corn</th><th>Pupil</th></tr>
                </thead>
                <tbody>
                  <tr v-for="side in ['right', 'left'] as const" :key="side">
                    <td class="font-weight-bold">{{ side === 'right' ? 'R' : 'L' }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Power')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Cylinder')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Axis')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'KReadingV')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Palp')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Corn')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Pupil')) }}</td>
                  </tr>
                </tbody>
              </v-table>
              <v-row dense class="mt-2">
                <v-col v-for="field in [
                  { key: 'history', label: 'History' },
                  { key: 'medical', label: 'Medical' },
                  { key: 'allergy', label: 'Allergy' },
                  { key: 'clinicalReason', label: 'Reason' },
                  { key: 'evaluation', label: 'Evaluation' },
                  { key: 'test', label: 'Test' },
                ] as const" :key="field.key" cols="12" md="4">
                  <v-text-field readonly :model-value="show(currentContact?.[field.key])" :label="field.label" />
                </v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="lens">
              <v-row dense>
                <v-col cols="12" md="4">
                  <v-text-field readonly :model-value="displayDate(currentSpectacle?.issuedOn)" label="Issued on" />
                  <v-text-field readonly :model-value="show(currentSpectacle?.prescriberName)" label="Issued by Dr." />
                </v-col>
              </v-row>
              <v-table density="compact" class="mt-2">
                <thead>
                  <tr><th></th><th>Sphere</th><th>Cylinder</th><th>Axis</th><th>PD Dist</th>
                    <th>PD Near</th><th>Prism</th><th>Add</th></tr>
                </thead>
                <tbody>
                  <tr v-for="side in ['right', 'left'] as const" :key="side">
                    <td class="font-weight-bold">{{ side === 'right' ? 'R' : 'L' }}</td>
                    <td>{{ show(eyeValue(currentSpectacle, side, 'Sphere')) }}</td>
                    <td>{{ show(eyeValue(currentSpectacle, side, 'Cylinder')) }}</td>
                    <td>{{ show(eyeValue(currentSpectacle, side, 'Axis')) }}</td>
                    <td>{{ show(eyeValue(currentSpectacle, side, 'Pd')) }}</td>
                    <td>{{ show(eyeValue(currentSpectacle, side, 'PdNear')) }}</td>
                    <td>{{ show(eyeValue(currentSpectacle, side, 'Prism')) }}</td>
                    <td>{{ show(eyeValue(currentSpectacle, side, 'Add')) }}</td>
                  </tr>
                </tbody>
              </v-table>
            </v-window-item>

            <v-window-item value="orders">
              <v-table density="compact" data-testid="customer-info-orders">
                <thead>
                  <tr>
                    <th class="sortable-header" @click="setOrderSort('txNumber')">
                      Order Number {{ orderSort.key === 'txNumber' ? (orderSort.direction === 'asc' ? '▲' : '▼') : '' }}
                    </th>
                    <th class="sortable-header" @click="setOrderSort('statusText')">
                      Status {{ orderSort.key === 'statusText' ? (orderSort.direction === 'asc' ? '▲' : '▼') : '' }}
                    </th>
                    <th class="sortable-header" @click="setOrderSort('dateOfEntry')">
                      Ordered On {{ orderSort.key === 'dateOfEntry' ? (orderSort.direction === 'asc' ? '▲' : '▼') : '' }}
                    </th>
                    <th class="sortable-header" @click="setOrderSort('refNumber')">
                      Invoice Number {{ orderSort.key === 'refNumber' ? (orderSort.direction === 'asc' ? '▲' : '▼') : '' }}
                    </th>
                    <th>Sales Person</th>
                    <th>Particular</th>
                    <th>Action</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="(order, index) in sortedPurchases" :key="index">
                    <td>
                      <a v-if="orderNumberFor(order)" :href="previewUrl('order', orderNumberFor(order)!)"
                        target="_blank" rel="noopener"
                        :data-testid="`customer-info-order-link-${order.txNumber}`">
                        {{ order.txNumber }}
                      </a>
                      <span v-else>{{ show(order.txNumber) }}</span>
                    </td>
                    <td>{{ show(order.statusText ?? order.status) }}</td>
                    <td>{{ displayDate(order.dateOfEntry) }}</td>
                    <td>
                      <a v-if="invoiceNumberFor(order)" :href="previewUrl('invoice', invoiceNumberFor(order)!)"
                        target="_blank" rel="noopener"
                        :data-testid="`customer-info-invoice-link-${invoiceNumberFor(order)}`">
                        {{ invoiceNumberFor(order) }}
                      </a>
                      <span v-else>{{ show(order.refNumber) }}</span>
                    </td>
                    <td>{{ show(order.salesPerson) }}</td>
                    <td>{{ show(order.particulars) }}</td>
                    <td>
                      <div class="d-flex ga-1">
                        <v-tooltip text="Prescription">
                          <template #activator="{ props: tip }">
                            <v-btn v-bind="tip" icon variant="text" size="small" color="primary"
                              :href="prescriptionUrl(show(order.txNumber))" target="_blank" rel="noopener"
                              :data-testid="`customer-info-prescription-${order.txNumber}`">
                              <v-icon icon="mdi-prescription" />
                            </v-btn>
                          </template>
                        </v-tooltip>
                        <v-tooltip text="Claim Receipt">
                          <template #activator="{ props: tip }">
                            <v-btn v-bind="tip" icon variant="text" size="small" color="primary"
                              :href="claimReceiptUrl(show(order.txNumber))" target="_blank" rel="noopener"
                              :data-testid="`customer-info-claim-${order.txNumber}`">
                              <v-icon icon="mdi-file-document-outline" />
                            </v-btn>
                          </template>
                        </v-tooltip>
                      </div>
                    </td>
                  </tr>
                  <tr v-if="sortedPurchases.length === 0">
                    <td colspan="7" class="text-medium-emphasis">No orders.</td>
                  </tr>
                </tbody>
              </v-table>
            </v-window-item>
          </v-window>
        </v-card-text>

        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" data-testid="customer-info-cancel" @click="dialogOpen = false">Close</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>
  </div>
</template>

<style scoped>
.sortable-header {
  cursor: pointer;
  user-select: none;
}

.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
