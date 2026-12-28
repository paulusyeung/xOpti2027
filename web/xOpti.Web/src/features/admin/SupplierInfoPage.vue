<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface SupplierRow {
  supplierCode: string
  name?: string | null
  address?: string | null
  phone?: string | null
  accountNo?: string | null
  contactPerson?: string | null
  toolFreePhone?: string
}

interface SupplierDetail {
  supplierCode: string
  name?: string | null
  address?: string | null
  postCode?: string | null
  cityCode?: number | null
  province?: string | null
  country?: string | null
  phone?: string | null
  phoneGenFax?: string | null
  phoneSaleExt?: string | null
  phoneSaleFax?: string | null
  phoneServiceExt?: string | null
  phoneServiceFax?: string | null
  phoneAcDeptExt?: string | null
  phoneAcDeptFax?: string | null
  tollFreePhone1?: string | null
  tollFreePhone2?: string | null
  tollFreeFax1?: string | null
  tollFreeFax2?: string | null
  accountNo?: string | null
  dateStarted?: string | null
  creditLimit?: number | string | null
  paymentTerms?: string | null
  contactPerson?: string | null
  remarks?: string | null
  gstNumber?: string | null
  pstNumber?: string | null
  cityName?: string | null
  provinceName?: string | null
  countryName?: string | null
  countryPhoneCode?: string | null
  cityPhoneCode?: string | null
}

const columns = computed<GridColumn[]>(() => [
  { key: 'supplierCode', title: 'Supplier Code', sortable: true },
  { key: 'name', title: 'Supplier Name', sortable: true },
  { key: 'address', title: 'Address', sortable: true },
  { key: 'phone', title: 'Phone (Main)', sortable: true },
  { key: 'accountNo', title: 'Account No.', sortable: true },
  { key: 'contactPerson', title: 'Contact Person', sortable: true },
  { key: 'toolFreePhone', title: 'Tool Free Phone', sortable: true },
])

const items = ref<SupplierRow[]>([])
const total = ref(0)
const search = ref('')
const loading = ref(true)
const error = ref<string | null>(null)
const pagination = ref({
  page: 1, pageSize: 50,
  sortKey: 'supplierCode' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const dialogOpen = ref(false)
const tab = ref('general')
const selected = ref<SupplierDetail | null>(null)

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
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="supplier-info-dialog"]')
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
    const result = await unwrap(await api.client.GET('/api/v1/admin/suppliers', {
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
    items.value = result.items as SupplierRow[]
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

async function openEdit(row: SupplierRow): Promise<void> {
  error.value = null
  tab.value = 'general'
  loading.value = true
  try {
    selected.value = await unwrap(await api.client.GET('/api/v1/admin/suppliers/{code}', {
      params: { path: { code: row.supplierCode } },
    })) as SupplierDetail
    dialogOpen.value = true
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

function displayDate(value: unknown): string {
  return typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : ''
}

function show(value: unknown): string {
  return value === null || value === undefined || value === '' ? '' : String(value)
}
</script>

<template>
  <div data-testid="supplier-info-page">
    <AppChatBubble v-if="error" :message="error" tone="error" test-id="supplier-info-error" @dismiss="error = null" />

    <DataGridPanel
      view-id="supplier-info"
      :columns="columns"
      :items="items"
      :total="total"
      v-model:search="search"
      :loading="loading"
      :item-key="'supplierCode'"
      link-key="supplierCode"
      row-test-id-prefix="supplier-info-row-"
      empty-text="No suppliers."
      search-label="Search suppliers"
      data-testid="supplier-info-grid"
      @fetch="onGridFetch"
      @open="openEdit($event as unknown as SupplierRow)"
    />

    <v-dialog v-model="dialogOpen" max-width="min(100%, 1100px)" scrollable>
      <v-card rounded="xl" elevation="6" data-testid="supplier-info-dialog">
        <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
          <v-icon icon="mdi-account-cash-outline" />
          <span>{{ selected ? `Supplier ${selected.supplierCode}` : 'Supplier' }}</span>
          <v-spacer />
          <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
            data-testid="supplier-info-close" @click="dialogOpen = false" />
        </v-card-title>

        <v-card-text>
          <v-alert v-if="error" type="error" variant="tonal" class="mb-4">{{ error }}</v-alert>

          <v-tabs v-model="tab" density="compact" color="primary">
            <v-tab value="general" data-testid="supplier-info-tab-general">General</v-tab>
            <v-tab value="summary" data-testid="supplier-info-tab-summary">Summary</v-tab>
          </v-tabs>

          <v-window v-model="tab" class="supplier-info-window mt-4">
            <v-window-item value="general">
              <v-row dense>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">Location</div>
                  <v-text-field readonly :model-value="show(selected?.address)" label="Address" />
                  <v-text-field readonly :model-value="show(selected?.cityName)" label="City" />
                  <v-text-field readonly :model-value="show(selected?.provinceName)" label="Province" />
                  <v-text-field readonly :model-value="show(selected?.countryName)" label="Country" />
                  <v-text-field readonly :model-value="show(selected?.postCode)" label="Postal Code" />
                </v-col>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">Phone Number</div>
                  <v-row dense class="phone-row">
                    <v-col cols="6"><v-text-field readonly :model-value="show(selected?.countryPhoneCode)" label="Country Code" /></v-col>
                    <v-col cols="6"><v-text-field readonly :model-value="show(selected?.cityPhoneCode)" label="City Code" /></v-col>
                  </v-row>
                  <v-row v-for="line in [
                    { label: 'Main', phone: 'phone', fax: 'phoneGenFax' },
                    { label: 'Sales Dept', phone: 'phoneSaleExt', fax: 'phoneSaleFax' },
                    { label: 'Service Dept', phone: 'phoneServiceExt', fax: 'phoneServiceFax' },
                    { label: 'Account Dept', phone: 'phoneAcDeptExt', fax: 'phoneAcDeptFax' },
                    { label: 'Toll Free 1', phone: 'tollFreePhone1', fax: 'tollFreeFax1' },
                    { label: 'Toll Free 2', phone: 'tollFreePhone2', fax: 'tollFreeFax2' },
                  ] as const" :key="line.phone" dense class="phone-row">
                    <v-col cols="12" sm="3"><v-text-field readonly :model-value="line.label" variant="plain" density="compact" /></v-col>
                    <v-col cols="12" sm="5"><v-text-field readonly :model-value="show(selected?.[line.phone])" label="Phone" /></v-col>
                    <v-col cols="12" sm="4"><v-text-field readonly :model-value="show(selected?.[line.fax])" label="Fax" /></v-col>
                  </v-row>
                </v-col>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">Identity</div>
                  <v-text-field readonly :model-value="show(selected?.supplierCode)" label="Supplier Code" />
                  <v-text-field readonly :model-value="show(selected?.name)" label="Supplier Name" />
                </v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="summary">
              <v-row dense>
                <v-col cols="12" md="4">
                  <v-text-field readonly :model-value="show(selected?.accountNo)" label="Account No." />
                  <v-text-field readonly :model-value="displayDate(selected?.dateStarted)" label="Date Started" />
                  <v-text-field readonly :model-value="show(selected?.creditLimit)" label="Credit Limit" />
                  <v-text-field readonly :model-value="show(selected?.paymentTerms)" label="Payment Terms" />
                  <v-text-field readonly :model-value="show(selected?.pstNumber)" label="PST Number" />
                  <v-text-field readonly :model-value="show(selected?.gstNumber)" label="GST Number" />
                </v-col>
                <v-col cols="12" md="8">
                  <v-text-field readonly :model-value="show(selected?.contactPerson)" label="Contact Person" />
                  <v-textarea readonly :model-value="show(selected?.remarks)" label="Remarks" rows="4" />
                </v-col>
              </v-row>
            </v-window-item>
          </v-window>
        </v-card-text>

        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" data-testid="supplier-info-cancel" @click="dialogOpen = false">Close</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>
  </div>
</template>

<style scoped>
.phone-row {
  height: 78px !important;
  margin-top: 0 !important;
  margin-bottom: 0 !important;
}

.phone-row > div {
  height: 78px !important;
  margin-top: 0 !important;
  margin-bottom: 0 !important;
  padding-top: 0 !important;
  padding-bottom: 0 !important;
}

.dialog-drag-handle {
  cursor: move;
  user-select: none;
}

/* Keep both tabs at the General pane's height so switching tabs does not
   resize the dialog. Let longer content scroll within the pane. */
.supplier-info-window {
  height: 600px;
}

.supplier-info-window :deep(.v-window__container),
.supplier-info-window :deep(.v-window-item) {
  height: 100%;
}

.supplier-info-window :deep(.v-window-item) {
  overflow-x: hidden;
  overflow-y: auto;
}
</style>
