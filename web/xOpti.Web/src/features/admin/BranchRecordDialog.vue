<script setup lang="ts">
import { onBeforeUnmount, reactive, watch } from 'vue'

export interface BranchFormRecord {
  branchCode: string
  branchName: string | null
  contactPerson?: string | null
  jobTitle?: string | null
  address1?: string | null
  address2?: string | null
  city?: string | null
  province?: string | null
  postalCode?: string | null
  country?: string | null
  phone?: string | null
  fax?: string | null
  retired?: boolean
}

export interface BranchFormPayload {
  branchCode: string
  branchName: string
  contactPerson: string | null
  jobTitle: string | null
  address1: string | null
  address2: string | null
  city: string | null
  province: string | null
  postalCode: string | null
  country: string | null
  phone: string | null
  fax: string | null
  reason: string | null
}

const props = withDefaults(defineProps<{
  modelValue: boolean
  mode: 'view' | 'edit' | 'create'
  record?: BranchFormRecord | null
  saving?: boolean
  fieldErrors?: Record<string, string[]>
  errorMessage?: string | null
}>(), {
  record: null,
  saving: false,
  fieldErrors: () => ({}),
  errorMessage: null,
})

const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  save: [payload: BranchFormPayload]
  retire: []
  restore: []
}>()

const form = reactive({
  branchCode: '',
  branchName: '',
  contactPerson: '',
  jobTitle: '',
  address1: '',
  address2: '',
  city: '',
  province: '',
  postalCode: '',
  country: '',
  phone: '',
  fax: '',
  reason: '',
})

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
  if ((event.target as HTMLElement).closest('button, input, .v-field')) return
  dragCard = (event.currentTarget as HTMLElement).closest<HTMLElement>('[data-testid="branch-record-dialog"]')
  if (!dragCard) return
  dragStartX = event.clientX - dragOffsetX
  dragStartY = event.clientY - dragOffsetY
  document.addEventListener('mousemove', onDragMove)
  document.addEventListener('mouseup', onDragEnd)
}

onBeforeUnmount(onDragEnd)

watch(() => props.modelValue, (open) => {
  if (!open) return
  dragOffsetX = 0
  dragOffsetY = 0
  if (dragCard) dragCard.style.transform = ''
})

watch(
  () => [props.modelValue, props.mode, props.record] as const,
  ([open, mode, record]) => {
    if (!open) return
    form.branchCode = mode === 'create' ? '' : record?.branchCode ?? ''
    form.branchName = record?.branchName ?? ''
    form.contactPerson = record?.contactPerson ?? ''
    form.jobTitle = record?.jobTitle ?? ''
    form.address1 = record?.address1 ?? ''
    form.address2 = record?.address2 ?? ''
    form.city = record?.city ?? ''
    form.province = record?.province ?? ''
    form.postalCode = record?.postalCode ?? ''
    form.country = record?.country ?? ''
    form.phone = record?.phone ?? ''
    form.fax = record?.fax ?? ''
    form.reason = ''
  },
  { immediate: true },
)

function errorFor(field: string): string[] {
  return props.fieldErrors[field] ?? []
}

function submit(): void {
  emit('save', {
    branchCode: form.branchCode,
    branchName: form.branchName,
    contactPerson: form.contactPerson || null,
    jobTitle: form.jobTitle || null,
    address1: form.address1 || null,
    address2: form.address2 || null,
    city: form.city || null,
    province: form.province || null,
    postalCode: form.postalCode || null,
    country: form.country || null,
    phone: form.phone || null,
    fax: form.fax || null,
    reason: form.reason || null,
  })
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="min(100%, 960px)"
    scrollable
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card rounded="xl" elevation="6" data-testid="branch-record-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center ga-2" @mousedown="onDragStart">
        <v-icon icon="mdi-store-outline" />
        <span>{{ mode === 'create' ? 'New Branch' : `Branch ${record?.branchCode ?? ''}` }}</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          @click="emit('update:modelValue', false)" />
      </v-card-title>

      <v-card-text>
        <v-alert v-if="errorMessage" type="error" variant="tonal" class="mb-3"
          data-testid="branch-dialog-error">
          {{ errorMessage }}
        </v-alert>

        <v-row dense class="branch-record-row">
          <v-col cols="12" md="6">
            <div class="text-subtitle-2 mb-2">General</div>
            <v-row dense>
              <v-col cols="12" sm="4">
                <v-text-field v-model="form.branchCode" label="Branch Code" maxlength="3"
                  :disabled="mode !== 'create'" hide-details="auto"
                  :error-messages="errorFor('BranchCode')" data-testid="branch-code" />
              </v-col>
              <v-col cols="12" sm="8">
                <v-text-field v-model="form.branchName" label="Branch Name" maxlength="40"
                  :readonly="mode === 'view'" hide-details="auto"
                  :error-messages="errorFor('Input.BranchName')" data-testid="branch-name" />
              </v-col>
              <v-col cols="12">
                <v-text-field v-model="form.contactPerson" label="Contact Person" maxlength="40"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-contact-person" />
              </v-col>
              <v-col cols="12">
                <v-text-field v-model="form.jobTitle" label="Job Title" maxlength="30"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-job-title" />
              </v-col>
              <v-col cols="12" sm="6">
                <v-text-field v-model="form.phone" label="Phone" maxlength="13"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-phone" />
              </v-col>
              <v-col cols="12" sm="6">
                <v-text-field v-model="form.fax" label="Fax" maxlength="13"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-fax" />
              </v-col>
            </v-row>
          </v-col>

          <v-col cols="12" md="6">
            <div class="text-subtitle-2 mb-2">Address</div>
            <v-row dense>
              <v-col cols="12">
                <v-text-field v-model="form.address1" label="Street" maxlength="40"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-address1" />
              </v-col>
              <v-col cols="12">
                <v-text-field v-model="form.address2" label="Address 2" maxlength="40"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-address2" />
              </v-col>
              <v-col cols="12" sm="6">
                <v-text-field v-model="form.city" label="City" maxlength="20"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-city" />
              </v-col>
              <v-col cols="12" sm="6">
                <v-text-field v-model="form.province" label="Province" maxlength="20"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-province" />
              </v-col>
              <v-col cols="12" sm="6">
                <v-text-field v-model="form.country" label="Country" maxlength="20"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-country" />
              </v-col>
              <v-col cols="12" sm="6">
                <v-text-field v-model="form.postalCode" label="Postal Code" maxlength="8"
                  :readonly="mode === 'view'" hide-details="auto" data-testid="branch-postal-code" />
              </v-col>
            </v-row>
          </v-col>
        </v-row>

        <v-text-field v-if="mode !== 'view'" v-model="form.reason"
          label="Reason (optional, recorded in the audit trail)"
          hide-details="auto" class="mt-3" data-testid="branch-reason"
          :error-messages="errorFor('Reason')" />
      </v-card-text>

      <v-card-actions>
        <template v-if="mode !== 'create'">
          <v-btn v-if="record?.retired" color="success" variant="text" class="mr-auto"
            prepend-icon="mdi-restore" data-testid="branch-record-restore" @click="emit('restore')">
            Restore
          </v-btn>
          <v-btn v-else color="error" variant="text" class="mr-auto"
            prepend-icon="mdi-delete-outline" data-testid="branch-record-retire" @click="emit('retire')">
            Retire
          </v-btn>
        </template>
        <v-spacer />
        <v-btn variant="text" data-testid="branch-record-cancel"
          @click="emit('update:modelValue', false)">Close</v-btn>
        <v-btn v-if="mode !== 'view'" color="primary" :loading="saving"
          data-testid="branch-record-save" @click="submit">
          {{ mode === 'create' ? 'Create' : 'Save changes' }}
        </v-btn>
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}

.branch-record-row :deep(.v-input) {
  margin-bottom: 8px;
}

.branch-record-row :deep(.v-field__input) {
  text-align: left;
}

.branch-record-row :deep(.v-row) {
  margin-top: 3px !important;
  margin-bottom: 3px !important;
  margin-left: 0 !important;
  margin-right: 0 !important;
}

.branch-record-row :deep(.v-col) {
  padding-top: 3px !important;
  padding-bottom: 3px !important;
  padding-left: 4px !important;
  padding-right: 4px !important;
}

.text-subtitle-2 {
  padding-left: 8px !important;
}
</style>
