<script setup lang="ts">
import { ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import { useDialogDrag } from '@/composables/useDialogDrag'

interface CustomerDetail {
  vipCode?: string | null
  salutation?: string | null
  firstName?: string | null
  initial?: string | null
  lastName?: string | null
  fullName?: string | null
  birthday?: string | null
  homeAddress?: string | null
  homeCity?: number | string | null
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
  bizCity?: number | string | null
  bizProvince?: string | null
  bizPostalCode?: string | null
  bizCountry?: string | null
  bizPhone?: string | null
  bizFax?: string | null
  creditLimit?: number | string | null
  paymentTerms?: string | null
  vipMarkDownPct?: number | string | null
  summaryFlag?: boolean | null
  accountingFlag?: boolean | null
  remarks?: string | null
  jointDate?: string | null
}

const props = defineProps<{
  modelValue: boolean
  customerId: number | null
  customerName: string
}>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  saved: []
}>()

const drag = useDialogDrag()
const original = ref<CustomerDetail | null>(null)
const draft = ref('')
const loading = ref(false)
const saving = ref(false)
const error = ref<string | null>(null)

watch(() => props.modelValue, async (open) => {
  if (!open) return
  original.value = null
  draft.value = ''
  error.value = null
  drag.reset()
  if (props.customerId === null) return
  loading.value = true
  try {
    const view = await unwrap(await api.client.GET('/api/v1/customers/{customerId}', {
      params: { path: { customerId: props.customerId } },
    })) as { customer?: CustomerDetail } | CustomerDetail
    const detail = 'customer' in (view ?? {}) ? (view as { customer: CustomerDetail }).customer : view as CustomerDetail
    original.value = detail ?? null
    draft.value = detail?.remarks ?? ''
  } catch (caught) {
    error.value = caught instanceof AppError
      ? caught.userMessage
      : 'Customer remarks could not be loaded.'
  } finally {
    loading.value = false
  }
})

function close(): void {
  emit('update:modelValue', false)
}

function customerInput(detail: CustomerDetail, remarks: string) {
  return {
    vipCode: detail.vipCode ?? null,
    salutation: detail.salutation ?? null,
    firstName: detail.firstName ?? '',
    initial: detail.initial ?? null,
    lastName: detail.lastName ?? '',
    fullName: detail.fullName ?? '',
    birthday: detail.birthday ? detail.birthday.slice(0, 10) : null,
    jointDate: detail.jointDate ? detail.jointDate.slice(0, 10) : null,
    homeAddress: detail.homeAddress ?? '',
    homeCity: Number(detail.homeCity ?? 0),
    homeProvince: detail.homeProvince ?? '',
    homePostalCode: detail.homePostalCode ?? '',
    homeCountry: detail.homeCountry ?? '',
    homePhone: detail.homePhone ?? '',
    homeFax: detail.homeFax ?? '',
    cellular: detail.cellular ?? '',
    email: detail.email ?? '',
    bizCompanyName: detail.bizCompanyName ?? '',
    bizJobTitle: detail.bizJobTitle ?? '',
    bizAddress: detail.bizAddress ?? '',
    bizCity: Number(detail.bizCity ?? 0),
    bizProvince: detail.bizProvince ?? '',
    bizPostalCode: detail.bizPostalCode ?? '',
    bizCountry: detail.bizCountry ?? '',
    bizPhone: detail.bizPhone ?? '',
    bizFax: detail.bizFax ?? '',
    creditLimit: Number(detail.creditLimit ?? 0),
    paymentTerms: detail.paymentTerms ?? '',
    vipMarkDownPct: Number(detail.vipMarkDownPct ?? 0),
    summaryFlag: detail.summaryFlag ?? false,
    accountingFlag: detail.accountingFlag ?? false,
    remarks,
  }
}

async function save(): Promise<void> {
  if (props.customerId === null || !original.value || saving.value) return
  saving.value = true
  error.value = null
  try {
    await unwrap(await api.client.PUT('/api/v1/customers/{customerId}', {
      params: { path: { customerId: props.customerId } },
      body: {
        input: customerInput(original.value, draft.value),
        confirmDuplicate: false,
        reason: 'update customer remarks',
      },
    }))
    emit('saved')
    close()
  } catch (caught) {
    error.value = caught instanceof AppError
      ? caught.userMessage
      : 'Customer remarks could not be saved.'
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="560"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="remarks-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center" @mousedown="drag.onDragStart">
        <span>Customer - Remarks</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="remarks-close-icon" @mousedown.stop @click.stop="close" />
      </v-card-title>
      <v-card-text>
        <p class="text-body-2 mb-3">{{ customerName }}</p>
        <v-alert v-if="error" type="error" variant="tonal" density="compact" class="mb-3">
          {{ error }}
        </v-alert>
        <v-textarea v-model="draft" label="Edit Remarks" rows="5" density="compact"
          :loading="loading" :disabled="loading || original === null"
          data-testid="remarks-text" />
      </v-card-text>
      <v-card-actions>
        <v-spacer />
        <v-btn data-testid="remarks-cancel" @click="close">Cancel</v-btn>
        <v-btn color="primary" :loading="saving" :disabled="original === null"
          data-testid="remarks-save" @click="save">Save</v-btn>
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
