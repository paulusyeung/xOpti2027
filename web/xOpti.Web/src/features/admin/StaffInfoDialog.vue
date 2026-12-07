<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'

type AccountMode = 'view' | 'role' | 'branch' | 'reset' | 'disable' | 'enable'

interface StaffOption {
  code: string
  name: string
}

interface StaffFormOptions {
  jobTitles: StaffOption[]
  jobNatures: StaffOption[]
  sexes: StaffOption[]
  maritalStatuses: StaffOption[]
  payPers: StaffOption[]
  payPeriods: StaffOption[]
  cities: StaffOption[]
  provinces: StaffOption[]
  countries: StaffOption[]
}

interface LegacyStaffDetails {
  code: string
  fullName?: string | null
  firstName?: string | null
  initial?: string | null
  lastName?: string | null
  jobTitle?: string | null
  jobTitleName?: string | null
  jobNature?: string | null
  jobNatureName?: string | null
  securityLevel: number
  password?: string | null
  dateHired?: string | null
  dateLeaved?: string | null
  salaryBasic: number
  salaryPer?: string | null
  salaryPerName?: string | null
  salaryPayPeriod?: string | null
  salaryPayPeriodName?: string | null
  commissionRate: number
  commissionBonus: number
  commissionGeneral: number
  sin?: string | null
  sex?: string | null
  sexName?: string | null
  maritalStatus?: string | null
  maritalStatusName?: string | null
  birthday?: string | null
  homeAddress?: string | null
  homeCity: number
  homeCityName?: string | null
  homeProvince?: string | null
  homeProvinceName?: string | null
  homePostalCode?: string | null
  homeCountry?: string | null
  homeCountryName?: string | null
  homeCountryPhoneCode?: string | null
  homeCityPhoneCode?: string | null
  homePhone?: string | null
  homeFax?: string | null
}

interface StaffAccount {
  id: string
  userName: string
  roles: string[]
  branchCode?: string | null
  legacyLevel: number
  resetRequired: boolean
  disabled: boolean
}

interface StaffResponse {
  items: StaffAccount[]
}

const visible = defineModel<boolean>({ default: false })
const props = defineProps<{ code: string | null }>()
const emit = defineEmits<{ saved: [] }>()

const details = ref<LegacyStaffDetails | null>(null)
const account = ref<StaffAccount | null>(null)
const options = ref<StaffFormOptions | null>(null)
const mode = ref<AccountMode>('view')
const tab = ref('general')
const loading = ref(false)
const saving = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const fieldErrors = ref<Record<string, string[]>>({})
const roleOptions = ref<string[]>([])
const branches = ref<string[]>([])
const reason = ref('')
const form = reactive({
  fullName: '' as string | null,
  firstName: '' as string | null,
  initial: '' as string | null,
  lastName: '' as string | null,
  jobTitle: '' as string | null,
  jobNature: '' as string | null,
  securityLevel: 0,
  password: '' as string | null,
  dateHired: '' as string | null,
  dateLeaved: '' as string | null,
  salaryBasic: 0,
  salaryPer: '' as string | null,
  salaryPayPeriod: '' as string | null,
  commissionRate: 0,
  commissionBonus: 0,
  commissionGeneral: 0,
  sin: '' as string | null,
  sex: '' as string | null,
  maritalStatus: '' as string | null,
  birthday: '' as string | null,
  homeAddress: '' as string | null,
  homeCity: '' as string,
  homeProvince: '' as string | null,
  homePostalCode: '' as string | null,
  homeCountry: '' as string | null,
  homePhone: '' as string | null,
  homeFax: '' as string | null,
})
const accountForm = reactive({ role: 'clerk', branchCode: '' as string | null })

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
  if ((event.target as HTMLElement).closest('button, input, .v-select, .v-field')) return
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="staff-dialog-view"]')
  if (!dragCard) return
  dragStartX = event.clientX - dragOffsetX
  dragStartY = event.clientY - dragOffsetY
  document.addEventListener('mousemove', onDragMove)
  document.addEventListener('mouseup', onDragEnd)
}

onBeforeUnmount(onDragEnd)

watch(visible, (open) => {
  if (open) return
  dragOffsetX = 0
  dragOffsetY = 0
  if (dragCard) dragCard.style.transform = ''
})

function handleError(caught: unknown): void {
  if (caught instanceof AppError) {
    if (caught.kind === 'validation') {
      fieldErrors.value = Object.fromEntries(
        Object.entries(caught.fieldErrors).map(([field, messages]) => [field, [...messages]]),
      )
    }
    errorMessage.value = caught.userMessage
    return
  }
  errorMessage.value = 'The request failed. Please try again.'
}

function errorFor(field: string): string[] {
  return fieldErrors.value[field] ?? []
}

function fillForm(value: LegacyStaffDetails): void {
  Object.assign(form, {
    fullName: value.fullName ?? '',
    firstName: value.firstName ?? '',
    initial: value.initial ?? '',
    lastName: value.lastName ?? '',
    jobTitle: value.jobTitle ?? '',
    jobNature: value.jobNature ?? '',
    securityLevel: value.securityLevel,
    password: value.password ?? '',
    dateHired: value.dateHired ?? '',
    dateLeaved: value.dateLeaved ?? '',
    salaryBasic: value.salaryBasic,
    salaryPer: value.salaryPer ?? '',
    salaryPayPeriod: value.salaryPayPeriod ?? '',
    commissionRate: value.commissionRate,
    commissionBonus: value.commissionBonus,
    commissionGeneral: value.commissionGeneral,
    sin: value.sin ?? '',
    sex: value.sex ?? '',
    maritalStatus: value.maritalStatus ?? '',
    birthday: value.birthday ?? '',
    homeAddress: value.homeAddress ?? '',
    homeCity: String(value.homeCity ?? ''),
    homeProvince: value.homeProvince ?? '',
    homePostalCode: value.homePostalCode ?? '',
    homeCountry: value.homeCountry ?? '',
    homePhone: value.homePhone ?? '',
    homeFax: value.homeFax ?? '',
  })
}

async function loadOptions(): Promise<void> {
  try {
    const [optionsResult, rolesResult, branchResult] = await Promise.all([
      api.client.GET('/api/v1/admin/staff/options'),
      api.client.GET('/api/v1/admin/roles'),
      api.client.GET('/api/v1/branches', { params: { query: { pageSize: 20 } } }),
    ])
    options.value = await unwrap(optionsResult) as StaffFormOptions
    roleOptions.value = (await unwrap(rolesResult)).roles.map((grant: { role: string }) => grant.role)
    branches.value = (await unwrap(branchResult)).items
      .map((branch: { branchCode: string }) => branch.branchCode)
  } catch (caught) {
    handleError(caught)
  }
}

async function load(code: string): Promise<void> {
  loading.value = true
  errorMessage.value = null
  fieldErrors.value = {}
  mode.value = 'view'
  details.value = null
  account.value = null
  try {
    const [detailsResult, accountResult] = await Promise.all([
      api.client.GET('/api/v1/admin/staff/legacy/{code}', {
        params: { path: { code } },
      }),
      api.client.GET('/api/v1/admin/staff', {
        params: { query: { search: code, pageSize: 200 } },
      }),
    ])
    details.value = await unwrap(detailsResult) as LegacyStaffDetails
    fillForm(details.value)
    const accounts = await unwrap(accountResult) as StaffResponse
    account.value = accounts.items.find((row) =>
      row.userName.toLowerCase() === code.toLowerCase()) ?? null
    accountForm.role = account.value?.roles[0] ?? roleOptions.value[0] ?? 'clerk'
    accountForm.branchCode = account.value?.branchCode ?? ''
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

watch([visible, () => props.code], ([open, code]) => {
  if (!open || !code) return
  notice.value = null
  void load(code)
})

onMounted(() => { void loadOptions() })

function close(): void {
  visible.value = false
}

function openMode(next: AccountMode): void {
  mode.value = next
  errorMessage.value = null
  fieldErrors.value = {}
  notice.value = null
  reason.value = ''
  if (next === 'role') accountForm.role = account.value?.roles[0] ?? roleOptions.value[0] ?? 'clerk'
  if (next === 'branch') accountForm.branchCode = account.value?.branchCode ?? ''
}

function statusOf(row: StaffAccount): string {
  if (row.disabled) return 'Disabled'
  if (row.resetRequired) return 'Reset required'
  return 'Active'
}

const modeTitle = computed(() => {
  switch (mode.value) {
    case 'role': return 'Change role'
    case 'branch': return 'Branch scope'
    case 'reset': return 'Force password reset'
    case 'disable': return 'Disable account'
    case 'enable': return 'Enable account'
    default: return `Staff ${props.code ?? ''} — General / Personal`
  }
})

async function submitDetails(): Promise<void> {
  if (!props.code) return
  saving.value = true
  errorMessage.value = null
  fieldErrors.value = {}
  notice.value = null
  try {
    const result = await unwrap(await api.client.PUT('/api/v1/admin/staff/legacy/{code}', {
      params: { path: { code: props.code } },
      body: {
        fullName: form.fullName,
        firstName: form.firstName,
        initial: form.initial,
        lastName: form.lastName,
        jobTitle: form.jobTitle,
        jobNature: form.jobNature,
        securityLevel: form.securityLevel,
        password: form.password,
        dateHired: form.dateHired || null,
        dateLeaved: form.dateLeaved || null,
        salaryBasic: form.salaryBasic,
        salaryPer: form.salaryPer,
        salaryPayPeriod: form.salaryPayPeriod,
        commissionRate: form.commissionRate,
        commissionBonus: form.commissionBonus,
        commissionGeneral: form.commissionGeneral,
        sin: form.sin,
        sex: form.sex,
        maritalStatus: form.maritalStatus,
        birthday: form.birthday || null,
        homeAddress: form.homeAddress,
        homeCity: Number(form.homeCity) || 0,
        homeProvince: form.homeProvince,
        homePostalCode: form.homePostalCode,
        homeCountry: form.homeCountry,
        homePhone: form.homePhone,
        homeFax: form.homeFax,
        reason: reason.value,
      },
    })) as LegacyStaffDetails
    details.value = result
    fillForm(result)
    notice.value = `Staff ${result.code} was updated.`
    reason.value = ''
    emit('saved')
  } catch (caught) {
    handleError(caught)
  } finally {
    saving.value = false
  }
}

async function submitAccount(): Promise<void> {
  if (!account.value) return
  saving.value = true
  errorMessage.value = null
  fieldErrors.value = {}
  notice.value = null
  const id = account.value.id
  const userName = account.value.userName
  try {
    if (mode.value === 'role') {
      await unwrap(await api.client.PUT('/api/v1/admin/staff/{id}/role', {
        params: { path: { id } },
        body: { role: accountForm.role, reason: reason.value },
      }))
      notice.value = `Role updated for '${userName}'.`
    } else if (mode.value === 'branch') {
      await unwrap(await api.client.PUT('/api/v1/admin/staff/{id}/branch', {
        params: { path: { id } },
        body: { branchCode: accountForm.branchCode || null, reason: reason.value },
      }))
      notice.value = `Branch scope updated for '${userName}'.`
    } else if (mode.value === 'reset') {
      const result = await unwrap(await api.client.POST('/api/v1/admin/staff/{id}/force-reset', {
        params: { path: { id } },
        body: { reason: reason.value },
      }))
      notice.value = `A reset was forced for '${userName}'. Reset token: ${result.resetToken}`
    } else if (mode.value === 'disable') {
      await unwrap(await api.client.POST('/api/v1/admin/staff/{id}/disable', {
        params: { path: { id } },
        body: { reason: reason.value },
      }))
      notice.value = `'${userName}' was disabled.`
    } else if (mode.value === 'enable') {
      await unwrap(await api.client.POST('/api/v1/admin/staff/{id}/enable', {
        params: { path: { id } },
        body: { reason: reason.value },
      }))
      notice.value = `'${userName}' was re-enabled.`
    }

    mode.value = 'view'
    reason.value = ''
    await load(props.code ?? userName)
    emit('saved')
  } catch (caught) {
    handleError(caught)
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <v-dialog v-model="visible" max-width="min(100%, 980px)" scrollable>
    <v-card rounded="xl" elevation="6" data-testid="staff-dialog-view">
      <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
        <span>{{ modeTitle }}</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="staff-dialog-close" @click="close" />
      </v-card-title>

      <v-card-text>
        <v-progress-linear v-if="loading || saving" indeterminate class="mb-4" />
        <v-alert v-if="errorMessage" type="error" variant="tonal" dense class="mb-4"
          data-testid="staff-dialog-error">
          {{ errorMessage }}
        </v-alert>
        <v-alert v-if="notice" type="success" variant="tonal" dense class="mb-4"
          data-testid="staff-dialog-notice">
          {{ notice }}
        </v-alert>

        <template v-if="mode === 'view'">
          <v-alert v-if="!loading && !details" type="info" variant="tonal" class="mb-4">
            This staff code has no legacy record.
          </v-alert>

          <v-row dense>
            <v-col cols="12" sm="3">
              <v-text-field label="Staff Code" :model-value="props.code ?? ''" readonly />
            </v-col>
            <v-col cols="12" sm="3">
              <v-text-field v-model="form.firstName" label="First Name" />
            </v-col>
            <v-col cols="12" sm="2">
              <v-text-field v-model="form.initial" label="Initial" />
            </v-col>
            <v-col cols="12" sm="4">
              <v-text-field v-model="form.lastName" label="Last Name" />
            </v-col>
            <v-col cols="12">
              <v-text-field v-model="form.fullName" label="Full Name" />
            </v-col>
          </v-row>

          <v-tabs v-model="tab" density="compact" color="primary" class="mt-2">
            <v-tab value="general" data-testid="staff-tab-general">General</v-tab>
            <v-tab value="personal" data-testid="staff-tab-personal">Personal</v-tab>
          </v-tabs>

          <v-window v-model="tab" class="mt-4">
            <v-window-item value="general">
              <v-row dense>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">Job</div>
                  <v-select v-model="form.jobTitle" :items="options?.jobTitles ?? []"
                    item-title="name" item-value="code" label="Job Title" clearable />
                  <v-select v-model="form.jobNature" :items="options?.jobNatures ?? []"
                    item-title="name" item-value="code" label="Job Nature" clearable />
                  <v-text-field v-model.number="form.securityLevel" type="number" label="Security Level" />
                  <v-text-field v-model="form.password" label="Password" />
                  <v-text-field v-model="form.dateHired" label="Date Hired (yyyy-MM-dd)" />
                  <v-text-field v-model="form.dateLeaved" label="Date Leaved (yyyy-MM-dd)" clearable />
                </v-col>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">Salary</div>
                  <v-text-field v-model.number="form.salaryBasic" type="number" label="Basic" />
                  <v-select v-model="form.salaryPer" :items="options?.payPers ?? []"
                    item-title="name" item-value="code" label="Per" clearable />
                  <v-select v-model="form.salaryPayPeriod" :items="options?.payPeriods ?? []"
                    item-title="name" item-value="code" label="Pay Period" clearable />
                </v-col>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">Commission Rates</div>
                  <v-text-field v-model.number="form.commissionRate" type="number" label="Basic" />
                  <v-text-field v-model.number="form.commissionBonus" type="number" label="Bonus" />
                  <v-text-field v-model.number="form.commissionGeneral" type="number" label="General" />
                </v-col>
              </v-row>
            </v-window-item>

            <v-window-item value="personal">
              <v-row dense>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">General</div>
                  <v-text-field v-model="form.sin" label="SIN" />
                  <v-select v-model="form.sex" :items="options?.sexes ?? []"
                    item-title="name" item-value="code" label="Sex" clearable />
                  <v-select v-model="form.maritalStatus" :items="options?.maritalStatuses ?? []"
                    item-title="name" item-value="code" label="Marital Status" clearable />
                  <v-text-field v-model="form.birthday" label="Birthday (yyyy-MM-dd)" clearable />
                </v-col>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">Home Address</div>
                  <v-text-field v-model="form.homeAddress" label="Street" />
                  <v-select v-model="form.homeCity" :items="options?.cities ?? []"
                    item-title="name" item-value="code" label="City" clearable />
                  <v-select v-model="form.homeProvince" :items="options?.provinces ?? []"
                    item-title="name" item-value="code" label="Province" clearable />
                  <v-select v-model="form.homeCountry" :items="options?.countries ?? []"
                    item-title="name" item-value="code" label="Country" clearable />
                  <v-text-field v-model="form.homePostalCode" label="Postal Code" />
                </v-col>
                <v-col cols="12" md="4">
                  <div class="text-subtitle-2 mb-2">Phone</div>
                  <v-text-field :model-value="details?.homeCountryPhoneCode || ''"
                    label="Country Code" readonly />
                  <v-text-field :model-value="details?.homeCityPhoneCode || ''"
                    label="City Code" readonly />
                  <v-text-field v-model="form.homePhone" label="Phone" />
                  <v-text-field v-model="form.homeFax" label="Fax" />
                </v-col>
              </v-row>
            </v-window-item>
          </v-window>

          <v-text-field v-model="reason" label="Reason (optional, recorded in the audit trail)"
            data-testid="staff-reason" class="mt-4" :error-messages="errorFor('Reason')" />

          <v-row v-if="account" dense class="mt-2 text-caption">
            <v-col cols="12" sm="4"><span class="text-medium-emphasis">Application role:</span> {{ account.roles.join(', ') || 'No role (denied)' }}</v-col>
            <v-col cols="12" sm="4"><span class="text-medium-emphasis">Branch:</span> {{ account.branchCode || '—' }}</v-col>
            <v-col cols="12" sm="4"><span class="text-medium-emphasis">Status:</span> {{ statusOf(account) }}</v-col>
          </v-row>
        </template>

        <template v-else-if="mode === 'role'">
          <v-select v-model="accountForm.role" :items="roleOptions" label="Role"
            data-testid="staff-role-select" :error-messages="errorFor('Role')" />
        </template>
        <template v-else-if="mode === 'branch'">
          <v-select v-model="accountForm.branchCode" :items="branches" label="Branch" clearable
            data-testid="staff-branch-select" :error-messages="errorFor('BranchCode')" />
        </template>
        <v-text-field v-if="mode !== 'view'" v-model="reason"
          label="Reason (recorded in the audit trail)" data-testid="staff-reason"
          :error-messages="errorFor('Reason')" />
      </v-card-text>

      <v-card-actions>
        <template v-if="mode === 'view'">
          <v-btn color="primary" size="small" :loading="saving"
            data-testid="staff-save-details" @click="submitDetails">
            Save changes
          </v-btn>
          <template v-if="account">
            <v-btn size="small" variant="text" color="primary"
              :data-testid="`staff-role-${account.userName}`" @click="openMode('role')">
              Change role
            </v-btn>
            <v-btn size="small" variant="text" :data-testid="`staff-branch-${account.userName}`"
              @click="openMode('branch')">Branch</v-btn>
            <v-btn size="small" variant="text" :data-testid="`staff-reset-${account.userName}`"
              @click="openMode('reset')">Force reset</v-btn>
            <v-btn v-if="account.disabled" size="small" variant="text"
              :data-testid="`staff-enable-${account.userName}`" @click="openMode('enable')">Enable</v-btn>
            <v-btn v-else size="small" variant="text" color="error"
              :data-testid="`staff-disable-${account.userName}`" @click="openMode('disable')">Disable</v-btn>
          </template>
          <v-spacer />
          <v-btn variant="text" data-testid="staff-dialog-cancel" @click="close">Close</v-btn>
        </template>
        <template v-else>
          <v-spacer />
          <v-btn variant="text" data-testid="staff-dialog-cancel" @click="openMode('view')">Cancel</v-btn>
          <v-btn color="primary" data-testid="staff-dialog-submit" :loading="saving" @click="submitAccount">
            Save
          </v-btn>
        </template>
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
