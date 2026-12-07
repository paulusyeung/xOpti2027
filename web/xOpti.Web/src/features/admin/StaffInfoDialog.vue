<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'

type Mode = 'view' | 'role' | 'branch' | 'reset' | 'disable' | 'enable'

interface StaffAccount {
  id: string
  userName: string
  displayName?: string | null
  roles: string[]
  branchCode?: string | null
  legacyLevel: number
  resetRequired: boolean
  disabled: boolean
}

interface StaffResponse {
  items: StaffAccount[]
}

interface RoleCatalogue {
  roles: Array<{ role: string; permissions: string[] }>
}

interface BranchCatalogue {
  items: Array<{ branchCode: string }>
}

const visible = defineModel<boolean>({ default: false })
const props = defineProps<{
  code: string | null
  firstName?: string | null
  lastName?: string | null
  jobTitleName?: string | null
}>()
const emit = defineEmits<{ saved: [] }>()

const account = ref<StaffAccount | null>(null)
const mode = ref<Mode>('view')
const loading = ref(false)
const saving = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const fieldErrors = ref<Record<string, string[]>>({})
const roleOptions = ref<string[]>([])
const branches = ref<string[]>([])
const form = ref({ role: 'clerk', branchCode: '' as string | null, reason: '' })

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

async function loadOptions(): Promise<void> {
  try {
    const [rolesResult, branchResult] = await Promise.all([
      api.client.GET('/api/v1/admin/roles'),
      api.client.GET('/api/v1/branches', { params: { query: { pageSize: 20 } } }),
    ])
    roleOptions.value = (await unwrap(rolesResult) as RoleCatalogue).roles.map((grant) => grant.role)
    branches.value = (await unwrap(branchResult) as BranchCatalogue).items
      .map((branch) => branch.branchCode)
  } catch {
    // The view dialog still works without these option lists.
  }
}

async function load(code: string): Promise<void> {
  loading.value = true
  errorMessage.value = null
  mode.value = 'view'
  account.value = null
  try {
    const result = await unwrap(await api.client.GET('/api/v1/admin/staff', {
      params: { query: { search: code, pageSize: 200 } },
    })) as StaffResponse
    account.value = result.items.find((row) =>
      row.userName.toLowerCase() === code.toLowerCase()) ?? null
    form.value.role = account.value?.roles[0] ?? roleOptions.value[0] ?? 'clerk'
    form.value.branchCode = account.value?.branchCode ?? ''
  } catch (caught) {
    handleError(caught)
  } finally {
    loading.value = false
  }
}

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

watch([visible, () => props.code], ([open, code]) => {
  if (!open || !code) return
  notice.value = null
  void load(code)
})

onMounted(() => { void loadOptions() })

function openMode(next: Mode): void {
  mode.value = next
  errorMessage.value = null
  fieldErrors.value = {}
  notice.value = null
  form.value.reason = ''
  if (next === 'role') form.value.role = account.value?.roles[0] ?? roleOptions.value[0] ?? 'clerk'
  if (next === 'branch') form.value.branchCode = account.value?.branchCode ?? ''
}

function close(): void {
  visible.value = false
}

async function submit(): Promise<void> {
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
        body: { role: form.value.role, reason: form.value.reason },
      }))
      notice.value = `Role updated for '${userName}'.`
    } else if (mode.value === 'branch') {
      await unwrap(await api.client.PUT('/api/v1/admin/staff/{id}/branch', {
        params: { path: { id } },
        body: { branchCode: form.value.branchCode || null, reason: form.value.reason },
      }))
      notice.value = `Branch scope updated for '${userName}'.`
    } else if (mode.value === 'reset') {
      const result = await unwrap(await api.client.POST('/api/v1/admin/staff/{id}/force-reset', {
        params: { path: { id } },
        body: { reason: form.value.reason },
      }))
      notice.value = `A reset was forced for '${userName}'. Reset token: ${result.resetToken}`
    } else if (mode.value === 'disable') {
      await unwrap(await api.client.POST('/api/v1/admin/staff/{id}/disable', {
        params: { path: { id } },
        body: { reason: form.value.reason },
      }))
      notice.value = `'${userName}' was disabled.`
    } else if (mode.value === 'enable') {
      await unwrap(await api.client.POST('/api/v1/admin/staff/{id}/enable', {
        params: { path: { id } },
        body: { reason: form.value.reason },
      }))
      notice.value = `'${userName}' was re-enabled.`
    }

    mode.value = 'view'
    await load(props.code ?? userName)
    emit('saved')
  } catch (caught) {
    handleError(caught)
  } finally {
    saving.value = false
  }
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
    default: return `Staff account — ${props.code ?? ''}`
  }
})
</script>

<template>
  <v-dialog v-model="visible" max-width="min(100%, 680px)" scrollable>
    <v-card rounded="xl" elevation="6" data-testid="staff-dialog-view">
      <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
        <span>{{ modeTitle }}</span>
        <v-spacer />
        <v-btn
          icon="mdi-close"
          variant="text"
          density="compact"
          aria-label="Close"
          data-testid="staff-dialog-close"
          @click="close"
        />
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
          <v-alert v-if="!loading && !account" type="info" variant="tonal" class="mb-4">
            This staff code has no application account yet. Only legacy details are available.
          </v-alert>

          <v-row dense>
            <v-col cols="12" sm="4">
              <v-text-field label="Code" :model-value="props.code ?? ''" readonly />
            </v-col>
            <v-col cols="12" sm="4">
              <v-text-field label="First name" :model-value="props.firstName || '—'" readonly />
            </v-col>
            <v-col cols="12" sm="4">
              <v-text-field label="Last name" :model-value="props.lastName || '—'" readonly />
            </v-col>
            <v-col cols="12" sm="6">
              <v-text-field label="Job title (role)" :model-value="props.jobTitleName || '—'" readonly />
            </v-col>
            <v-col cols="12" sm="6">
              <v-text-field
                label="Application role"
                :model-value="account?.roles.join(', ') || 'No role (denied)'"
                readonly
              />
            </v-col>
            <v-col cols="12" sm="4">
              <v-text-field label="Branch" :model-value="account?.branchCode || '—'" readonly />
            </v-col>
            <v-col cols="12" sm="4">
              <v-text-field
                label="Status"
                :model-value="account ? statusOf(account) : 'No application account'"
                readonly
              />
            </v-col>
            <v-col cols="12" sm="4">
              <v-text-field label="Legacy security level" :model-value="account?.legacyLevel" readonly />
            </v-col>
          </v-row>
        </template>

        <template v-else-if="mode === 'role'">
          <v-select
            v-model="form.role"
            :items="roleOptions"
            label="Role"
            data-testid="staff-role-select"
            :error-messages="errorFor('Role')"
          />
        </template>

        <template v-else-if="mode === 'branch'">
          <v-select
            v-model="form.branchCode"
            :items="branches"
            label="Branch"
            clearable
            data-testid="staff-branch-select"
            :error-messages="errorFor('BranchCode')"
          />
        </template>

        <v-text-field
          v-if="mode !== 'view'"
          v-model="form.reason"
          label="Reason (recorded in the audit trail)"
          data-testid="staff-reason"
          :error-messages="errorFor('Reason')"
        />
      </v-card-text>

      <v-card-actions>
        <template v-if="mode === 'view'">
          <template v-if="account">
            <v-btn size="small" variant="text" color="primary"
              :data-testid="`staff-role-${account.userName}`" @click="openMode('role')">
              Change role
            </v-btn>
            <v-btn size="small" variant="text" :data-testid="`staff-branch-${account.userName}`"
              @click="openMode('branch')">
              Branch
            </v-btn>
            <v-btn size="small" variant="text" :data-testid="`staff-reset-${account.userName}`"
              @click="openMode('reset')">
              Force reset
            </v-btn>
            <v-btn v-if="account.disabled" size="small" variant="text"
              :data-testid="`staff-enable-${account.userName}`" @click="openMode('enable')">
              Enable
            </v-btn>
            <v-btn v-else size="small" variant="text" color="error"
              :data-testid="`staff-disable-${account.userName}`" @click="openMode('disable')">
              Disable
            </v-btn>
          </template>
          <v-spacer />
          <v-btn variant="text" data-testid="staff-dialog-cancel" @click="close">Close</v-btn>
        </template>
        <template v-else>
          <v-spacer />
          <v-btn variant="text" data-testid="staff-dialog-cancel" @click="openMode('view')">Cancel</v-btn>
          <v-btn color="primary" data-testid="staff-dialog-submit" :loading="saving" @click="submit">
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
