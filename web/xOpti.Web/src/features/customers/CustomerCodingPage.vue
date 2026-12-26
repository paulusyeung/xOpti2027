<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'
import { toIsoDate } from '@/features/pos/orderEntry/detailsDefaults'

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

interface LocationOption {
  key: string
  name: string
  parent?: string | null
  phoneCode?: string | null
}

interface CustomerCodingOptions {
  cities: LocationOption[]
  provinces: LocationOption[]
  countries: LocationOption[]
  doctors: LocationOption[]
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

interface LegacyPrescriptionCoding {
  contact: Record<string, unknown> | null
  lens: Record<string, unknown> | null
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
const creating = ref(false)
const confirmDuplicate = ref(false)
const duplicateWarning = ref(false)
const retireOpen = ref(false)
const retireReason = ref('')
const tab = ref('home')
const selected = ref<CustomerDetail | null>(null)
const history = ref<PrescriptionHistory | null>(null)
const locations = ref<CustomerCodingOptions>({ cities: [], provinces: [], countries: [], doctors: [] })
const homeCities = computed(() => withCurrentOption(locations.value.cities, form.homeCity))
const bizCities = computed(() => withCurrentOption(locations.value.cities, form.bizCity))
const homeProvinces = computed(() => withCurrentOption(locations.value.provinces, form.homeProvince))
const bizProvinces = computed(() => withCurrentOption(locations.value.provinces, form.bizProvince))
const homeCountries = computed(() => withCurrentOption(locations.value.countries, form.homeCountry))
const bizCountries = computed(() => withCurrentOption(locations.value.countries, form.bizCountry))
const contactDoctors = computed(() => withCurrentOption(locations.value.doctors, contactPrescription.issuedByDr))
const lensDoctors = computed(() => withCurrentOption(locations.value.doctors, lensPrescription.issuedByDr))

function withCurrentOption(options: LocationOption[], current: string | number | null | undefined): LocationOption[] {
  const key = current == null || current === '' ? null : String(current)
  if (!key || options.some((option) => option.key === key)) return options
  return [{ key, name: key }, ...options]
}

function blankForm() {
  return {
    vipCode: '', salutation: '', firstName: '', initial: '', lastName: '', fullName: '',
    birthday: '', jointDate: '', insMaturityDate: '', homeAddress: '', homeCity: '', homeProvince: '', homePostalCode: '',
    homeCountry: '', homePhone: '', homeFax: '', cellular: '', email: '',
    bizCompanyName: '', bizJobTitle: '', bizAddress: '', bizCity: '', bizProvince: '',
    bizPostalCode: '', bizCountry: '', bizPhone: '', bizFax: '', creditLimit: 0,
    paymentTerms: '', vipMarkDownPct: 0, summaryFlag: false, accountingFlag: false, remarks: '',
  }
}

function blankContactPrescription() {
  return {
    issuedOn: '', issuedByDr: '',
    rightPower: '', rightCylinder: '', rightAxis: '', rightKReadingV: '', rightKReadingH: '',
    rightPalp: '', rightCorn: '', rightPupil: '',
    leftPower: '', leftCylinder: '', leftAxis: '', leftKReadingV: '', leftKReadingH: '',
    leftPalp: '', leftCorn: '', leftPupil: '',
    history: '', reason: '', medical: '', evaluation: '', allergy: '', test: '',
  }
}

function blankLensPrescription() {
  return {
    issuedOn: '', issuedByDr: '',
    rightSphere: '', rightCylinder: '', rightAxis: '', rightPdDist: '', rightPdNear: '',
    rightPrism: '', rightAdd: '', rightPupil: '',
    leftSphere: '', leftCylinder: '', leftAxis: '', leftPdDist: '', leftPdNear: '',
    leftPrism: '', leftAdd: '', leftPupil: '',
  }
}

const form = reactive(blankForm())
const contactPrescription = reactive(blankContactPrescription())
const lensPrescription = reactive(blankLensPrescription())
const contactIssuedOnMenu = ref(false)
const lensIssuedOnMenu = ref(false)
const birthdayMenu = ref(false)
const jointDateMenu = ref(false)
const insMaturityDateMenu = ref(false)

function selectInsMaturityDate(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) form.insMaturityDate = iso
  insMaturityDateMenu.value = false
}

function selectBirthday(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) form.birthday = iso
  birthdayMenu.value = false
}

function selectJointDate(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) form.jointDate = iso
  jointDateMenu.value = false
}

function selectContactIssuedOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) contactPrescription.issuedOn = iso
  contactIssuedOnMenu.value = false
}

function selectLensIssuedOn(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) lensPrescription.issuedOn = iso
  lensIssuedOnMenu.value = false
}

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
onMounted(() => { void loadLocations() })

watch(dialogOpen, (open) => {
  if (!open) return
  dragOffsetX = 0
  dragOffsetY = 0
  if (dragCard) dragCard.style.transform = ''
})

function handleError(caught: unknown): void {
  if (caught instanceof AppError) {
    duplicateWarning.value = caught.kind === 'validation'
      && Object.keys(caught.fieldErrors).some((key) => key.toLowerCase() === 'duplicate')
    error.value = caught.userMessage
  } else {
    error.value = 'The request failed. Please try again.'
  }
}

function openCreate(): void {
  error.value = null
  notice.value = null
  duplicateWarning.value = false
  confirmDuplicate.value = false
  selected.value = null
  history.value = null
  tab.value = 'home'
  Object.assign(form, blankForm())
  Object.assign(contactPrescription, blankContactPrescription())
  Object.assign(lensPrescription, blankLensPrescription())
  creating.value = true
  dialogOpen.value = true
}

async function loadLocations(): Promise<void> {
  try {
    locations.value = await unwrap(await api.client.GET('/api/v1/customers/coding-options'))
  } catch {
    // Leave coding selectors empty if the reference data cannot be read.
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
    homeCity: customer.homeCity != null ? String(customer.homeCity) : '',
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
    bizCity: customer.bizCity != null ? String(customer.bizCity) : '',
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

function fieldText(value: unknown): string {
  return value === null || value === undefined ? '' : String(value)
}

function contactPrescriptionPayload() {
  const c = contactPrescription
  const n = (value: string): number => Number(value || 0)
  return {
    issuedOn: c.issuedOn ? `${c.issuedOn}T00:00:00Z` : null,
    issuedByDr: n(c.issuedByDr),
    rightPower: n(c.rightPower), rightCylinder: n(c.rightCylinder), rightAxis: n(c.rightAxis),
    rightKReadingV: n(c.rightKReadingV), rightKReadingH: n(c.rightKReadingH),
    rightPalp: n(c.rightPalp), rightCorn: n(c.rightCorn), rightPupil: n(c.rightPupil),
    leftPower: n(c.leftPower), leftCylinder: n(c.leftCylinder), leftAxis: n(c.leftAxis),
    leftKReadingV: n(c.leftKReadingV), leftKReadingH: n(c.leftKReadingH),
    leftPalp: n(c.leftPalp), leftCorn: n(c.leftCorn), leftPupil: n(c.leftPupil),
    history: c.history || null, medical: c.medical || null, allergy: c.allergy || null,
    reason: c.reason || null, evaluation: c.evaluation || null, test: c.test || null,
  }
}

function lensPrescriptionPayload() {
  const l = lensPrescription
  const n = (value: string): number => Number(value || 0)
  return {
    issuedOn: l.issuedOn ? `${l.issuedOn}T00:00:00Z` : null,
    issuedByDr: n(l.issuedByDr),
    rightSphere: n(l.rightSphere), rightCylinder: n(l.rightCylinder), rightAxis: n(l.rightAxis),
    rightPdDist: n(l.rightPdDist), rightPdNear: n(l.rightPdNear),
    rightPrism: n(l.rightPrism), rightAdd: n(l.rightAdd), rightPupil: n(l.rightPupil),
    leftSphere: n(l.leftSphere), leftCylinder: n(l.leftCylinder), leftAxis: n(l.leftAxis),
    leftPdDist: n(l.leftPdDist), leftPdNear: n(l.leftPdNear),
    leftPrism: n(l.leftPrism), leftAdd: n(l.leftAdd), leftPupil: n(l.leftPupil),
  }
}

function applyPrescriptionCoding(coding: LegacyPrescriptionCoding): void {
  const contact = coding.contact ?? {}
  Object.assign(contactPrescription, blankContactPrescription(),
    Object.fromEntries(Object.keys(blankContactPrescription()).map((key) => {
      const value = contact[key]
      if (key === 'issuedOn') return [key, typeof value === 'string' ? value.slice(0, 10) : '']
      if (key === 'issuedByDr') return [key, fieldText(value || 0)]
      return [key, fieldText(value)]
    })))
  const lens = coding.lens ?? {}
  Object.assign(lensPrescription, blankLensPrescription(),
    Object.fromEntries(Object.keys(blankLensPrescription()).map((key) => {
      const value = lens[key]
      if (key === 'issuedOn') return [key, typeof value === 'string' ? value.slice(0, 10) : '']
      if (key === 'issuedByDr') return [key, fieldText(value || 0)]
      return [key, fieldText(value)]
    })))
}

async function openEdit(row: CustomerRow): Promise<void> {
  error.value = null
  notice.value = null
  duplicateWarning.value = false
  confirmDuplicate.value = false
  creating.value = false
  tab.value = 'home'
  loading.value = true
  try {
    const [view, historyBody, coding] = await Promise.all([
      unwrap(await api.client.GET('/api/v1/customers/{customerId}', {
        params: { path: { customerId: row.id } },
      })),
      unwrap(await api.client.GET('/api/v1/customers/{customerId}/prescriptions', {
        params: { path: { customerId: row.id } },
      })),
      unwrap(await api.client.GET('/api/v1/customers/{customerId}/prescription-coding', {
        params: { path: { customerId: row.id } },
      })),
    ])
    selected.value = view.customer as CustomerDetail
    applyDetail(selected.value)
    form.insMaturityDate = displayDate(historyBody.medical?.insMaturityDate)
    history.value = historyBody as PrescriptionHistory
    applyPrescriptionCoding(coding as LegacyPrescriptionCoding)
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
    insMaturityDate: form.insMaturityDate ? `${form.insMaturityDate}T00:00:00Z` : null,
    homeCity: Number(form.homeCity || 0),
    bizCity: Number(form.bizCity || 0),
    creditLimit: Number(form.creditLimit || 0),
    vipMarkDownPct: Number(form.vipMarkDownPct || 0),
  }
}

async function save(): Promise<void> {
  saving.value = true
  error.value = null
  notice.value = null
  try {
    const body = {
      input: inputPayload(),
      prescriptionCoding: {
        contact: contactPrescriptionPayload(),
        lens: lensPrescriptionPayload(),
      },
      confirmDuplicate: confirmDuplicate.value,
      reason: creating.value ? 'customer create' : 'customer maintenance',
    }
    if (creating.value) {
      const view = await unwrap(await api.client.POST('/api/v1/customers', { body }))
      notice.value = `Customer ${view.customer.id} created.`
      creating.value = false
    } else {
      if (!selected.value) return
      await unwrap(await api.client.PUT('/api/v1/customers/{customerId}', {
        params: { path: { customerId: selected.value.id } },
        body,
      }))
      notice.value = `Customer ${selected.value.id} saved.`
    }
    duplicateWarning.value = false
    confirmDuplicate.value = false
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
      @refresh="load()"
      @open="openEdit($event as unknown as CustomerRow)"
    >
      <template #toolbar-actions>
        <v-btn color="primary" size="small" prepend-icon="mdi-plus"
          data-testid="customer-coding-add" @click="openCreate">ADD CUSTOMER</v-btn>
      </template>
    </DataGridPanel>

    <v-dialog v-model="dialogOpen" max-width="min(100%, 960px)" scrollable>
      <v-card rounded="xl" elevation="6" data-testid="customer-coding-dialog">
        <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
          <v-icon icon="mdi-account-edit-outline" />
          <span>{{ creating ? 'New Customer' : (selected ? `Customer ${selected.id}` : 'Customer') }}</span>
          <v-spacer />
          <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
            data-testid="customer-coding-close" @click="dialogOpen = false" />
        </v-card-title>

        <v-card-text>
          <v-alert v-if="error" type="error" variant="tonal" class="mb-4">{{ error }}</v-alert>
          <v-checkbox v-if="duplicateWarning" v-model="confirmDuplicate"
            label="Confirm possible duplicate" data-testid="customer-coding-duplicate-confirm" />

          <v-tabs v-model="tab" density="compact" color="primary">
            <v-tab value="home" data-testid="customer-coding-tab-home">Home</v-tab>
            <v-tab value="work" data-testid="customer-coding-tab-work">Work</v-tab>
            <v-tab value="personal" data-testid="customer-coding-tab-personal">Personal</v-tab>
            <v-tab value="contact" data-testid="customer-coding-tab-contact">Pres (Cont)</v-tab>
            <v-tab value="lens" data-testid="customer-coding-tab-lens">Pres (Lens)</v-tab>
          </v-tabs>

          <v-window v-model="tab" class="mt-4 customer-coding-window">
            <v-window-item value="home">
              <v-row dense>
                <v-col cols="12" sm="4"><v-text-field v-model="form.firstName" label="First Name" data-testid="customer-coding-first-name" /></v-col>
                <v-col cols="12" sm="2"><v-text-field v-model="form.initial" label="Initial" /></v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.lastName" label="Last Name" data-testid="customer-coding-last-name" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.fullName" label="Full Name" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="form.vipCode" label="VIP No." /></v-col>
                <v-col cols="12"><v-text-field v-model="form.homeAddress" label="Address" /></v-col>
                <v-col cols="12" sm="4"><v-autocomplete v-model="form.homeCity" :items="homeCities"
                  item-title="name" item-value="key" label="City" density="compact" clearable
                  data-testid="customer-coding-home-city" /></v-col>
                <v-col cols="12" sm="4"><v-select v-model="form.homeProvince" :items="homeProvinces"
                  item-title="name" item-value="key" label="Province" density="compact" clearable
                  data-testid="customer-coding-home-province" /></v-col>
                <v-col cols="12" sm="4"><v-select v-model="form.homeCountry" :items="homeCountries"
                  item-title="name" item-value="key" label="Country" density="compact" clearable
                  data-testid="customer-coding-home-country" /></v-col>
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
                <v-col cols="12" sm="4"><v-autocomplete v-model="form.bizCity" :items="bizCities"
                  item-title="name" item-value="key" label="City" density="compact" clearable
                  data-testid="customer-coding-work-city" /></v-col>
                <v-col cols="12" sm="4"><v-select v-model="form.bizProvince" :items="bizProvinces"
                  item-title="name" item-value="key" label="Province" density="compact" clearable
                  data-testid="customer-coding-work-province" /></v-col>
                <v-col cols="12" sm="4"><v-select v-model="form.bizCountry" :items="bizCountries"
                  item-title="name" item-value="key" label="Country" density="compact" clearable
                  data-testid="customer-coding-work-country" /></v-col>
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
                <v-col cols="12" sm="4">
                  <v-menu v-model="birthdayMenu" :close-on-content-click="false">
                    <template #activator="{ props: activatorProps }">
                      <v-text-field v-bind="activatorProps" v-model="form.birthday"
                        label="Birthday (yyyy-MM-dd)" density="compact" clearable
                        data-testid="customer-coding-birthday" />
                    </template>
                    <v-date-picker data-testid="customer-coding-birthday-picker"
                      :model-value="form.birthday" @update:model-value="selectBirthday" />
                  </v-menu>
                </v-col>
                <v-col cols="12" sm="4">
                  <v-menu v-model="jointDateMenu" :close-on-content-click="false">
                    <template #activator="{ props: activatorProps }">
                      <v-text-field v-bind="activatorProps" v-model="form.jointDate"
                        label="Joint Date (yyyy-MM-dd)" density="compact" clearable
                        data-testid="customer-coding-joint-date" />
                    </template>
                    <v-date-picker data-testid="customer-coding-joint-date-picker"
                      :model-value="form.jointDate" @update:model-value="selectJointDate" />
                  </v-menu>
                </v-col>
                <v-col cols="12" sm="4"><v-text-field v-model="form.vipMarkDownPct" label="VIP Discount (%)" type="number" /></v-col>
                <v-col cols="12" sm="4">
                  <v-menu v-model="insMaturityDateMenu" :close-on-content-click="false">
                    <template #activator="{ props: activatorProps }">
                      <v-text-field v-bind="activatorProps" v-model="form.insMaturityDate"
                        label="Insurance Maturity Date (yyyy-MM-dd)" density="compact" clearable
                        data-testid="customer-coding-ins-maturity-date" />
                    </template>
                    <v-date-picker data-testid="customer-coding-ins-maturity-date-picker"
                      :model-value="form.insMaturityDate" @update:model-value="selectInsMaturityDate" />
                  </v-menu>
                </v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(history?.medical?.careCardNo)" label="Care Card Number" readonly /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(history?.medical?.careCardValidPeriod)" label="Care Card Valid Period" readonly /></v-col>
                <v-col cols="12" sm="4"><v-text-field :model-value="show(history?.medical?.careCardType)" label="Care Card Type" readonly /></v-col>
                <v-col cols="12"><v-textarea v-model="form.remarks" label="Remarks" rows="3" /></v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="contact">
              <v-row dense>
                <v-col cols="12" sm="6">
                  <v-menu v-model="contactIssuedOnMenu" :close-on-content-click="false">
                    <template #activator="{ props: activatorProps }">
                      <v-text-field v-bind="activatorProps" v-model="contactPrescription.issuedOn"
                        label="Issued on (yyyy-MM-dd)" density="compact"
                        data-testid="customer-coding-contact-issued-on" />
                    </template>
                    <v-date-picker data-testid="customer-coding-contact-issued-on-picker"
                      :model-value="contactPrescription.issuedOn"
                      @update:model-value="selectContactIssuedOn" />
                  </v-menu>
                </v-col>
                <v-col cols="12" sm="6"><v-select v-model="contactPrescription.issuedByDr" :items="contactDoctors"
                  item-title="name" item-value="key" label="Issued by Doctor" density="compact" clearable
                  data-testid="customer-coding-contact-doctor" /></v-col>
              </v-row>
              <v-table density="compact" class="mt-2 prescription-grid">
                <thead>
                  <tr><th></th><th>Sphere</th><th>Cylinder</th><th>Axis</th><th>K-reading V</th>
                    <th>K-reading H</th><th>Palp</th><th>Corn</th><th>Pupil</th></tr>
                </thead>
                <tbody>
                  <tr v-for="side in ['right', 'left'] as const" :key="side">
                    <td class="font-weight-bold">{{ side === 'right' ? 'R' : 'L' }}</td>
                    <td v-for="field in ['Power', 'Cylinder', 'Axis', 'KReadingV', 'KReadingH', 'Palp', 'Corn', 'Pupil'] as const"
                      :key="field" :data-testid="`customer-coding-contact-${side}${field}`">
                      <v-text-field v-model="contactPrescription[`${side}${field}`]" type="number" density="compact" hide-details />
                    </td>
                  </tr>
                </tbody>
              </v-table>
              <v-row dense class="mt-2">
                <v-col cols="12" sm="6"><v-text-field v-model="contactPrescription.history" label="History" density="compact" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="contactPrescription.reason" label="Reason" density="compact" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="contactPrescription.medical" label="Medical" density="compact" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="contactPrescription.evaluation" label="Evaluation" density="compact" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="contactPrescription.allergy" label="Allergy" density="compact" /></v-col>
                <v-col cols="12" sm="6"><v-text-field v-model="contactPrescription.test" label="Test" density="compact" /></v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="lens">
              <v-row dense>
                <v-col cols="12" sm="6">
                  <v-menu v-model="lensIssuedOnMenu" :close-on-content-click="false">
                    <template #activator="{ props: activatorProps }">
                      <v-text-field v-bind="activatorProps" v-model="lensPrescription.issuedOn"
                        label="Issued on (yyyy-MM-dd)" density="compact"
                        data-testid="customer-coding-lens-issued-on" />
                    </template>
                    <v-date-picker data-testid="customer-coding-lens-issued-on-picker"
                      :model-value="lensPrescription.issuedOn"
                      @update:model-value="selectLensIssuedOn" />
                  </v-menu>
                </v-col>
                <v-col cols="12" sm="6"><v-select v-model="lensPrescription.issuedByDr" :items="lensDoctors"
                  item-title="name" item-value="key" label="Issued by Doctor" density="compact" clearable
                  data-testid="customer-coding-lens-doctor" /></v-col>
              </v-row>
              <v-table density="compact" class="mt-2 prescription-grid">
                <thead>
                  <tr><th></th><th>Sphere</th><th>Cylinder</th><th>Axis</th><th>PD Dist</th>
                    <th>PD Near</th><th>Prism</th><th>Add</th><th>Pupil</th></tr>
                </thead>
                <tbody>
                  <tr v-for="side in ['right', 'left'] as const" :key="side">
                    <td class="font-weight-bold">{{ side === 'right' ? 'R' : 'L' }}</td>
                    <td v-for="field in ['Sphere', 'Cylinder', 'Axis', 'PdDist', 'PdNear', 'Prism', 'Add', 'Pupil'] as const"
                      :key="field" :data-testid="`customer-coding-lens-${side}${field}`">
                      <v-text-field v-model="lensPrescription[`${side}${field}`]" type="number" density="compact" hide-details />
                    </td>
                  </tr>
                </tbody>
              </v-table>
            </v-window-item>
          </v-window>
        </v-card-text>

        <v-card-actions>
          <v-btn v-if="!creating" color="error" variant="text" class="mr-auto" prepend-icon="mdi-delete-outline"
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

/* Match every tab pane to the tallest (Home) pane so switching tabs does not
   resize the dialog; shorter panes scroll only when their content overflows. */
.customer-coding-window {
  height: 520px;
}

.customer-coding-window :deep(.v-window__container),
.customer-coding-window :deep(.v-window-item) {
  height: 100%;
}

.customer-coding-window :deep(.v-window-item) {
  overflow-y: auto;
}

.prescription-grid :deep(th),
.prescription-grid :deep(td) {
  padding: 2px 4px !important;
}

.prescription-grid :deep(.v-field__input) {
  min-height: 30px;
  padding: 2px 4px !important;
}
</style>
