<script setup lang="ts">
import { computed, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface SupplierRow {
  supplierCode: string
  name?: string | null
  mainPhoneFax?: string
  tollFreeNumbers?: string
}

interface SupplierDetail {
  supplierCode: string
  name?: string | null
  cityCode?: number | null
  province?: string | null
  country?: string | null
  phone?: string | null
  contactPerson?: string | null
  creditLimit?: number | string | null
  paymentTerms?: string | null
  address?: string | null
  postCode?: string | null
  phoneGenFax?: string | null
  phoneAcDeptExt?: string | null
  phoneAcDeptFax?: string | null
  phoneSaleExt?: string | null
  phoneSaleFax?: string | null
  phoneServiceExt?: string | null
  phoneServiceFax?: string | null
  accountNo?: string | null
  dateStarted?: string | null
  remarks?: string | null
  gstNumber?: string | null
  pstNumber?: string | null
  tollFreePhone1?: string | null
  tollFreePhone2?: string | null
  tollFreeFax1?: string | null
  tollFreeFax2?: string | null
  cityName?: string | null
  provinceName?: string | null
  countryName?: string | null
  countryPhoneCode?: string | null
  cityPhoneCode?: string | null
}

const columns = computed<GridColumn[]>(() => [
  { key: 'supplierCode', title: 'Supplier No.', sortable: true },
  { key: 'name', title: 'Supplier Name', sortable: true },
  { key: 'mainPhoneFax', title: 'Main Phone/Fax', sortable: true },
  { key: 'tollFreeNumbers', title: 'Toll Free numbers', sortable: true },
])

const items = ref<SupplierRow[]>([])
const total = ref(0)
const search = ref('')
const loading = ref(true)
const saving = ref(false)
const error = ref<string | null>(null)
const notice = ref<string | null>(null)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: 'supplierCode' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const dialogOpen = ref(false)
const retireOpen = ref(false)
const retireReason = ref('')
const tab = ref('general')
const selected = ref<SupplierDetail | null>(null)

function blankForm() {
  return {
    supplierCode: '', name: '', cityCode: 0, province: '', country: '',
    phone: '', contactPerson: '', creditLimit: 0, paymentTerms: '',
    address: '', postCode: '', phoneGenFax: '', phoneAcDeptExt: '', phoneAcDeptFax: '',
    phoneSaleExt: '', phoneSaleFax: '', phoneServiceExt: '', phoneServiceFax: '',
    accountNo: '', dateStarted: '', remarks: '', gstNumber: '', pstNumber: '',
    tollFreePhone1: '', tollFreePhone2: '', tollFreeFax1: '', tollFreeFax2: '',
  }
}

const form = reactive(blankForm())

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
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="supplier-coding-dialog"]')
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
  page: number
  pageSize: number
  sortKey: string | null
  sortDirection: 'asc' | 'desc'
}): void {
  pagination.value = {
    page: params.page,
    pageSize: params.pageSize,
    sortKey: params.sortKey,
    sortDirection: params.sortDirection,
  }
  void load()
}

function applyDetail(supplier: SupplierDetail): void {
  Object.assign(form, blankForm(), {
    supplierCode: supplier.supplierCode,
    name: supplier.name ?? '',
    cityCode: supplier.cityCode ?? 0,
    province: supplier.province ?? '',
    country: supplier.country ?? '',
    phone: supplier.phone ?? '',
    contactPerson: supplier.contactPerson ?? '',
    creditLimit: Number(supplier.creditLimit ?? 0),
    paymentTerms: supplier.paymentTerms ?? '',
    address: supplier.address ?? '',
    postCode: supplier.postCode ?? '',
    phoneGenFax: supplier.phoneGenFax ?? '',
    phoneAcDeptExt: supplier.phoneAcDeptExt ?? '',
    phoneAcDeptFax: supplier.phoneAcDeptFax ?? '',
    phoneSaleExt: supplier.phoneSaleExt ?? '',
    phoneSaleFax: supplier.phoneSaleFax ?? '',
    phoneServiceExt: supplier.phoneServiceExt ?? '',
    phoneServiceFax: supplier.phoneServiceFax ?? '',
    accountNo: supplier.accountNo ?? '',
    dateStarted: supplier.dateStarted ? supplier.dateStarted.slice(0, 10) : '',
    remarks: supplier.remarks ?? '',
    gstNumber: supplier.gstNumber ?? '',
    pstNumber: supplier.pstNumber ?? '',
    tollFreePhone1: supplier.tollFreePhone1 ?? '',
    tollFreePhone2: supplier.tollFreePhone2 ?? '',
    tollFreeFax1: supplier.tollFreeFax1 ?? '',
    tollFreeFax2: supplier.tollFreeFax2 ?? '',
  })
}

async function openEdit(row: SupplierRow): Promise<void> {
  error.value = null
  notice.value = null
  tab.value = 'general'
  loading.value = true
  try {
    const supplier = await unwrap(await api.client.GET('/api/v1/admin/suppliers/{code}', {
      params: { path: { code: row.supplierCode } },
    })) as SupplierDetail
    selected.value = supplier
    applyDetail(supplier)
    dialogOpen.value = true
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

function inputPayload() {
  return {
    ...form,
    cityCode: Number(form.cityCode || 0),
    creditLimit: Number(form.creditLimit || 0),
    dateStarted: form.dateStarted || null,
  }
}

async function save(): Promise<void> {
  if (!selected.value) return
  saving.value = true
  error.value = null
  notice.value = null
  try {
    await unwrap(await api.client.PUT('/api/v1/admin/suppliers/{code}', {
      params: { path: { code: selected.value.supplierCode } },
      body: { input: inputPayload(), reason: 'supplier maintenance' },
    }))
    notice.value = `Supplier ${selected.value.supplierCode} saved.`
    dialogOpen.value = false
    await load()
  } catch (caught) {
    handleError(caught)
  } finally {
    saving.value = false
  }
}

function askRetire(): void {
  retireReason.value = 'Retired via supplier coding'
  retireOpen.value = true
}

async function retire(): Promise<void> {
  if (!selected.value) return
  saving.value = true
  error.value = null
  notice.value = null
  try {
    await unwrap(await api.client.POST('/api/v1/admin/suppliers/{code}/retire', {
      params: { path: { code: selected.value.supplierCode } },
      body: { reason: retireReason.value },
    }))
    notice.value = `Supplier ${selected.value.supplierCode} retired.`
    retireOpen.value = false
    dialogOpen.value = false
    await load()
  } catch (caught) {
    handleError(caught)
  } finally {
    saving.value = false
  }
}

function show(value: unknown): string {
  return value === null || value === undefined || value === '' ? '—' : String(value)
}
</script>

<template>
  <div data-testid="supplier-coding-page">
    <AppChatBubble v-if="error" :message="error" tone="error" test-id="supplier-coding-error" @dismiss="error = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="supplier-coding-notice" @dismiss="notice = null" />

    <DataGridPanel
      view-id="supplier-coding"
      :columns="columns"
      :items="items"
      :total="total"
      v-model:search="search"
      :loading="loading"
      :item-key="'supplierCode'"
      link-key="supplierCode"
      row-test-id-prefix="supplier-coding-row-"
      empty-text="No suppliers."
      search-label="Search suppliers"
      data-testid="supplier-coding-grid"
      @fetch="onGridFetch"
      @open="openEdit($event as unknown as SupplierRow)"
    />

    <v-dialog v-model="dialogOpen" max-width="min(100%, 960px)" scrollable>
      <v-card rounded="xl" elevation="6" data-testid="supplier-coding-dialog">
        <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
          <v-icon icon="mdi-truck-outline" />
          <span>{{ selected ? `Supplier ${selected.supplierCode}` : 'Supplier' }}</span>
          <v-spacer />
          <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
            data-testid="supplier-coding-close" @click="dialogOpen = false" />
        </v-card-title>

        <v-card-text>
          <v-alert v-if="error" type="error" variant="tonal" class="mb-4">{{ error }}</v-alert>

          <v-tabs v-model="tab" density="compact" color="primary">
            <v-tab value="general" data-testid="supplier-coding-tab-general">General</v-tab>
            <v-tab value="confidential" data-testid="supplier-coding-tab-confidential">Confidential</v-tab>
          </v-tabs>

          <v-window v-model="tab" class="mt-4">
            <v-window-item value="general">
              <v-row dense>
                <v-col cols="12" sm="6"><v-text-field v-model="form.name" label="Supplier Name" data-testid="supplier-coding-name" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.supplierCode" label="Supplier No." disabled /></v-col>
                <v-col cols="12"><v-text-field v-model="form.address" label="Address" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.cityName)" label="City" readonly data-testid="supplier-coding-city-name" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.provinceName)" label="Province" readonly /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.countryName)" label="Country" readonly /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.postCode" label="Postal Code" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.countryPhoneCode)" label="Country Code" readonly data-testid="supplier-coding-country-phone-code" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.cityPhoneCode)" label="City Code" readonly data-testid="supplier-coding-city-phone-code" /></v-col>
              </v-row>

              <v-divider class="my-3" />
              <div class="text-subtitle-2 mb-2">Phone Number</div>
              <v-row v-for="line in [
                { label: 'Main', phone: 'phone', fax: 'phoneGenFax' },
                { label: 'Sales Dept.', phone: 'phoneSaleExt', fax: 'phoneSaleFax' },
                { label: 'Service Dept.', phone: 'phoneServiceExt', fax: 'phoneServiceFax' },
                { label: 'Account Dept.', phone: 'phoneAcDeptExt', fax: 'phoneAcDeptFax' },
                { label: 'Toll Free 1', phone: 'tollFreePhone1', fax: 'tollFreeFax1' },
                { label: 'Toll Free 2', phone: 'tollFreePhone2', fax: 'tollFreeFax2' },
              ] as const" :key="line.phone" dense>
                <v-col cols="12" sm="2"><v-text-field :model-value="line.label" readonly variant="plain" density="compact" /></v-col>
                <v-col cols="12" sm="5"><v-text-field v-model="form[line.phone]" :data-testid="`supplier-coding-${line.phone}`" /></v-col>
                <v-col cols="12" sm="5"><v-text-field v-model="form[line.fax]" :data-testid="`supplier-coding-${line.fax}`" /></v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="confidential">
              <v-row dense>
                <v-col cols="12" sm="6"><v-text-field v-model="form.accountNo" label="Account No." /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.dateStarted" label="Date Started" placeholder="YYYY-MM-DD" data-testid="supplier-coding-date-started" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.creditLimit" label="Credit Limit" type="number" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.paymentTerms" label="Payment Terms" /></v-col>
                <v-col cols="12"><v-text-field v-model="form.contactPerson" label="Contact Person" /></v-col>
                <v-col cols="12"><v-textarea v-model="form.remarks" label="Remarks" rows="3" /></v-col>
              </v-row>
            </v-window-item>
          </v-window>
        </v-card-text>

        <v-card-actions>
          <v-btn color="error" variant="text" class="mr-auto" prepend-icon="mdi-delete-outline"
            data-testid="supplier-coding-retire" @click="askRetire">Retire</v-btn>
          <v-spacer />
          <v-btn variant="text" data-testid="supplier-coding-cancel" @click="dialogOpen = false">Close</v-btn>
          <v-btn color="primary" :loading="saving" data-testid="supplier-coding-save" @click="save">Save</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="retireOpen" max-width="min(100%, 460px)">
      <v-card rounded="xl" elevation="6" data-testid="supplier-coding-retire-dialog">
        <v-card-title>Retire supplier {{ selected?.supplierCode }}</v-card-title>
        <v-card-text>
          Retirement hides the supplier from the directory. Existing transactions remain intact.
          <v-text-field v-model="retireReason" label="Reason" class="mt-3" data-testid="supplier-coding-retire-reason" />
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" @click="retireOpen = false">Cancel</v-btn>
          <v-btn color="error" :loading="saving" data-testid="supplier-coding-retire-confirm" @click="retire">Retire</v-btn>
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
</style>
