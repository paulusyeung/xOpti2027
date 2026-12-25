<script setup lang="ts">
import { computed, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface CustomerRow {
  id: number
  vipCode?: string | null
  firstName?: string | null
  lastName?: string | null
  homePhone?: string | null
  bizPhone?: string | null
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
  homeAddress?: string | null
  homeCity?: number
  homeProvince?: string | null
  homePostalCode?: string | null
  homeCountry?: string | null
  homePhone?: string | null
  homeFax?: string | null
  cellular?: string | null
  email?: string | null
  bizCompanyName?: string | null
  bizJobTitle?: string | null
  bizAddress?: string | null
  bizCity?: number
  bizProvince?: string | null
  bizPostalCode?: string | null
  bizCountry?: string | null
  bizPhone?: string | null
  bizFax?: string | null
  creditLimit?: number | string
  paymentTerms?: string | null
  vipMarkDownPct?: number
  summaryFlag?: boolean | null
  accountingFlag?: boolean | null
  remarks?: string | null
  jointDate?: string | null
  homeCityName?: string | null
  homeProvinceName?: string | null
  homeCountryName?: string | null
  homeCountryPhoneCode?: string | null
  homeCityPhoneCode?: string | null
  bizCityName?: string | null
  bizProvinceName?: string | null
  bizCountryName?: string | null
  bizCountryPhoneCode?: string | null
  bizCityPhoneCode?: string | null
}

interface PrescriptionHistory {
  medical?: {
    insMaturityDate?: string | null
    careCardNo?: string | null
    careCardValidPeriod?: string | null
    careCardType?: string | null
  } | null
  spectacle?: Array<Record<string, unknown>>
  contact?: Array<Record<string, unknown>>
}

const columns = computed<GridColumn[]>(() => [
  { key: 'id', title: 'Customer No.', sortable: true },
  { key: 'vipCode', title: 'VIP No.', sortable: true },
  { key: 'firstName', title: 'First Name', sortable: true },
  { key: 'lastName', title: 'Last Name', sortable: true },
  { key: 'homePhone', title: 'Home Phone', sortable: true },
  { key: 'bizPhone', title: 'Work Phone', sortable: true },
])

const items = ref<CustomerRow[]>([])
const total = ref(0)
const search = ref('')
const loading = ref(true)
const saving = ref(false)
const error = ref<string | null>(null)
const notice = ref<string | null>(null)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: 'id' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const dialogOpen = ref(false)
const retireOpen = ref(false)
const retireReason = ref('')
const tab = ref('home')
const selected = ref<CustomerDetail | null>(null)
const history = ref<PrescriptionHistory | null>(null)

function blankForm() {
  return {
    vipCode: '', salutation: '', firstName: '', initial: '', lastName: '', fullName: '',
    birthday: '', jointDate: '', homeAddress: '', homeCity: 0, homeProvince: '', homePostalCode: '',
    homeCountry: '', homePhone: '', homeFax: '', cellular: '', email: '',
    bizCompanyName: '', bizJobTitle: '', bizAddress: '', bizCity: 0, bizProvince: '',
    bizPostalCode: '', bizCountry: '', bizPhone: '', bizFax: '', creditLimit: 0,
    paymentTerms: '', vipMarkDownPct: 0, summaryFlag: false, accountingFlag: false, remarks: '',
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
  if (dragCard) {
    dragCard.style.transform = `translate(${dragOffsetX}px, ${dragOffsetY}px)`
  }
}

function onDragEnd(): void {
  document.removeEventListener('mousemove', onDragMove)
  document.removeEventListener('mouseup', onDragEnd)
}

function onDragStart(event: MouseEvent): void {
  if ((event.target as HTMLElement).closest('button')) return
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>(
    '[data-testid="customer-coding-dialog"]',
  )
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
  if (caught instanceof AppError) {
    error.value = caught.userMessage
  } else {
    error.value = 'The request failed. Please try again.'
  }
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

function applyDetail(customer: CustomerDetail): void {
  Object.assign(form, blankForm(), {
    vipCode: customer.vipCode ?? '',
    salutation: customer.salutation ?? '',
    firstName: customer.firstName ?? '',
    initial: customer.initial ?? '',
    lastName: customer.lastName ?? '',
    fullName: customer.fullName ?? '',
    birthday: customer.birthday ? customer.birthday.slice(0, 10) : '',
    jointDate: customer.jointDate ? customer.jointDate.slice(0, 10) : '',
    homeAddress: customer.homeAddress ?? '',
    homeCity: customer.homeCity ?? 0,
    homeProvince: customer.homeProvince ?? '',
    homePostalCode: customer.homePostalCode ?? '',
    homeCountry: customer.homeCountry ?? '',
    homePhone: customer.homePhone ?? '',
    homeFax: customer.homeFax ?? '',
    cellular: customer.cellular ?? '',
    email: customer.email ?? '',
    bizCompanyName: customer.bizCompanyName ?? '',
    bizJobTitle: customer.bizJobTitle ?? '',
    bizAddress: customer.bizAddress ?? '',
    bizCity: customer.bizCity ?? 0,
    bizProvince: customer.bizProvince ?? '',
    bizPostalCode: customer.bizPostalCode ?? '',
    bizCountry: customer.bizCountry ?? '',
    bizPhone: customer.bizPhone ?? '',
    bizFax: customer.bizFax ?? '',
    creditLimit: Number(customer.creditLimit ?? 0),
    paymentTerms: customer.paymentTerms ?? '',
    vipMarkDownPct: customer.vipMarkDownPct ?? 0,
    summaryFlag: customer.summaryFlag ?? false,
    accountingFlag: customer.accountingFlag ?? false,
    remarks: customer.remarks ?? '',
  })
}

async function openEdit(row: CustomerRow): Promise<void> {
  error.value = null
  notice.value = null
  tab.value = 'home'
  loading.value = true
  try {
    const view = await unwrap(await api.client.GET('/api/v1/customers/{customerId}', {
      params: { path: { customerId: row.id } },
    }))
    selected.value = view.customer as CustomerDetail
    applyDetail(selected.value)
    history.value = await unwrap(await api.client.GET('/api/v1/customers/{customerId}/prescriptions', {
      params: { path: { customerId: row.id } },
    })) as PrescriptionHistory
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
    birthday: form.birthday || null,
    jointDate: form.jointDate || null,
    homeCity: Number(form.homeCity || 0),
    bizCity: Number(form.bizCity || 0),
    creditLimit: Number(form.creditLimit || 0),
    vipMarkDownPct: Number(form.vipMarkDownPct || 0),
  }
}

async function save(): Promise<void> {
  if (!selected.value) return
  saving.value = true
  error.value = null
  notice.value = null
  try {
    await unwrap(await api.client.PUT('/api/v1/customers/{customerId}', {
      params: { path: { customerId: selected.value.id } },
      body: { input: inputPayload(), confirmDuplicate: false, reason: 'customer maintenance' },
    }))
    notice.value = `Customer ${selected.value.id} saved.`
    dialogOpen.value = false
    await load()
  } catch (caught) {
    handleError(caught)
  } finally {
    saving.value = false
  }
}

function askRetire(): void {
  retireReason.value = 'Retired via customer coding'
  retireOpen.value = true
}

async function retire(): Promise<void> {
  if (!selected.value) return
  saving.value = true
  error.value = null
  notice.value = null
  try {
    await unwrap(await api.client.POST('/api/v1/customers/{customerId}/retire', {
      params: { path: { customerId: selected.value.id } },
      body: { reason: retireReason.value },
    }))
    notice.value = `Customer ${selected.value.id} retired.`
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

function displayDate(value: unknown): string {
  return typeof value === 'string' ? value.slice(0, 10) : ''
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
  <div data-testid="customer-coding-page">
    <AppChatBubble v-if="error" :message="error" tone="error" test-id="customer-coding-error" @dismiss="error = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="customer-coding-notice" @dismiss="notice = null" />

    <DataGridPanel
      view-id="customer-coding"
      :columns="columns"
      :items="items"
      :total="total"
      v-model:search="search"
      :loading="loading"
      :item-key="'id'"
      link-key="id"
      row-test-id-prefix="customer-coding-row-"
      empty-text="No customers."
      search-label="Search customers"
      data-testid="customer-coding-grid"
      @fetch="onGridFetch"
      @open="openEdit($event as unknown as CustomerRow)"
    />

    <v-dialog v-model="dialogOpen" max-width="min(100%, 960px)" scrollable>
      <v-card rounded="xl" elevation="6" data-testid="customer-coding-dialog">
        <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
          <v-icon icon="mdi-account-edit-outline" />
          <span>{{ selected ? `Customer ${selected.id}` : 'Customer' }}</span>
          <v-spacer />
          <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
            data-testid="customer-coding-close" @click="dialogOpen = false" />
        </v-card-title>

        <v-card-text>
          <v-alert v-if="error" type="error" variant="tonal" class="mb-4">{{ error }}</v-alert>

          <v-tabs v-model="tab" density="compact" color="primary">
            <v-tab value="home" data-testid="customer-coding-tab-home">Home</v-tab>
            <v-tab value="work" data-testid="customer-coding-tab-work">Work</v-tab>
            <v-tab value="personal" data-testid="customer-coding-tab-personal">Personal</v-tab>
            <v-tab value="contact" data-testid="customer-coding-tab-contact">Pres (Cont)</v-tab>
            <v-tab value="lens" data-testid="customer-coding-tab-lens">Pres (Lens)</v-tab>
          </v-tabs>

          <v-window v-model="tab" class="mt-4">
            <v-window-item value="home">
              <v-row dense>
                <v-col cols="12" sm="4"><v-text-field v-model="form.firstName" label="First Name" data-testid="customer-coding-first-name" /></v-col>
                <v-col cols="12" sm="2"><v-text-field v-model="form.initial" label="Initial" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.lastName" label="Last Name" data-testid="customer-coding-last-name" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.fullName" label="Full Name" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.vipCode" label="VIP No." /></v-col>
                <v-col cols="12"><v-text-field v-model="form.homeAddress" label="Address" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.homeCityName)" label="City" readonly data-testid="customer-coding-home-city-name" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.homeProvinceName)" label="Province" readonly data-testid="customer-coding-home-province-name" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.homeCountryName)" label="Country" readonly data-testid="customer-coding-home-country-name" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.homePostalCode" label="Postal Code" /></v-col>
                <v-col cols="12" sm="2"><v-text-field :model-value="show(selected?.homeCountryPhoneCode)" label="Country Code" readonly data-testid="customer-coding-home-country-phone-code" /></v-col>
                <v-col cols="12" sm="2"><v-text-field :model-value="show(selected?.homeCityPhoneCode)" label="City Code" readonly data-testid="customer-coding-home-city-phone-code" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.homePhone" label="Phone" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.homeFax" label="Fax" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.cellular" label="Cellular" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.email" label="Email" /></v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="work">
              <v-row dense>
                <v-col cols="12" sm="6"><v-text-field v-model="form.bizCompanyName" label="Company" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.bizJobTitle" label="Job Title" /></v-col>
                <v-col cols="12"><v-text-field v-model="form.bizAddress" label="Address" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.bizCityName)" label="City" readonly data-testid="customer-coding-work-city-name" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.bizProvinceName)" label="Province" readonly data-testid="customer-coding-work-province-name" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(selected?.bizCountryName)" label="Country" readonly data-testid="customer-coding-work-country-name" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.bizPostalCode" label="Postal Code" /></v-col>
                <v-col cols="12" sm="2"><v-text-field :model-value="show(selected?.bizCountryPhoneCode)" label="Country Code" readonly data-testid="customer-coding-work-country-phone-code" /></v-col>
                <v-col cols="12" sm="2"><v-text-field :model-value="show(selected?.bizCityPhoneCode)" label="City Code" readonly data-testid="customer-coding-work-city-phone-code" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.bizPhone" label="Phone" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.bizFax" label="Fax" /></v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="personal">
              <v-row dense>
                <v-col cols="12" sm="4"><v-text-field v-model="form.salutation" label="Salutation" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.birthday" label="Birthday" placeholder="YYYY-MM-DD" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.jointDate" label="Joint Date" placeholder="YYYY-MM-DD" data-testid="customer-coding-joint-date" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.vipMarkDownPct" label="VIP Discount (%)" type="number" /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="displayDate(history?.medical?.insMaturityDate)" label="Insurance Maturity Date" readonly /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(history?.medical?.careCardNo)" label="Care Card Number" readonly /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(history?.medical?.careCardValidPeriod)" label="Care Card Valid Period" readonly /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(history?.medical?.careCardType)" label="Care Card Type" readonly /></v-col>
                <v-col cols="12"><v-textarea v-model="form.remarks" label="Remarks" rows="3" /></v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="contact">
              <v-row dense>
                <v-col cols="12" sm="6"><v-text-field :model-value="displayDate(currentContact?.issuedOn)" label="Issued on" readonly data-testid="customer-coding-contact-issued-on" /></v-col>
                <v-col cols="12" sm="6"><v-text-field :model-value="show(currentContact?.prescriberName)" label="Issued by Doctor" readonly data-testid="customer-coding-contact-doctor" /></v-col>
              </v-row>
              <v-table density="compact" class="mt-2">
                <thead>
                  <tr><th></th><th>Sphere</th><th>Cylinder</th><th>Axis</th><th>K-reading V</th>
                    <th>K-reading H</th><th>Palp</th><th>Corn</th><th>Pupil</th></tr>
                </thead>
                <tbody>
                  <tr v-for="side in ['right', 'left'] as const" :key="side">
                    <td class="font-weight-bold">{{ side === 'right' ? 'R' : 'L' }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Power')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Cylinder')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Axis')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'KReadingV')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'KReadingH')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Palp')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Corn')) }}</td>
                    <td>{{ show(eyeValue(currentContact, side, 'Pupil')) }}</td>
                  </tr>
                </tbody>
              </v-table>
              <v-row dense class="mt-2">
                <v-col cols="12" sm="6"><v-textarea :model-value="show(currentContact?.history)" label="History" rows="2" readonly /></v-col>
                <v-col cols="12" sm="6"><v-textarea :model-value="show(currentContact?.clinicalReason)" label="Reason" rows="2" readonly /></v-col>
                <v-col cols="12" sm="6"><v-textarea :model-value="show(currentContact?.medical)" label="Medical" rows="2" readonly /></v-col>
                <v-col cols="12" sm="6"><v-textarea :model-value="show(currentContact?.evaluation)" label="Evaluation" rows="2" readonly /></v-col>
                <v-col cols="12" sm="6"><v-textarea :model-value="show(currentContact?.allergy)" label="Allergy" rows="2" readonly /></v-col>
                <v-col cols="12" sm="6"><v-textarea :model-value="show(currentContact?.test)" label="Test" rows="2" readonly /></v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="lens">
              <v-row dense>
                <v-col cols="12" sm="6"><v-text-field :model-value="displayDate(currentSpectacle?.issuedOn)" label="Issued on" readonly data-testid="customer-coding-lens-issued-on" /></v-col>
                <v-col cols="12" sm="6"><v-text-field :model-value="show(currentSpectacle?.prescriberName)" label="Issued by Doctor" readonly data-testid="customer-coding-lens-doctor" /></v-col>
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
          </v-window>
        </v-card-text>

        <v-card-actions>
          <v-btn color="error" variant="text" class="mr-auto" prepend-icon="mdi-delete-outline"
            data-testid="customer-coding-retire" @click="askRetire">Retire</v-btn>
          <v-spacer />
          <v-btn variant="text" data-testid="customer-coding-cancel" @click="dialogOpen = false">Close</v-btn>
          <v-btn color="primary" :loading="saving" data-testid="customer-coding-save" @click="save">Save</v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>

    <v-dialog v-model="retireOpen" max-width="min(100%, 460px)">
      <v-card rounded="xl" elevation="6" data-testid="customer-coding-retire-dialog">
        <v-card-title>Retire customer {{ selected?.id }}</v-card-title>
        <v-card-text>
          Retirement hides the customer from the directory. Existing transactions remain intact.
          <v-text-field v-model="retireReason" label="Reason" class="mt-3" data-testid="customer-coding-retire-reason" />
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" @click="retireOpen = false">Cancel</v-btn>
          <v-btn color="error" :loading="saving" data-testid="customer-coding-retire-confirm" @click="retire">Retire</v-btn>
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
