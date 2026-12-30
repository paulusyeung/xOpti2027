<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { useDialogDrag } from '@/composables/useDialogDrag'
import CustomerCodingDialog, { type CustomerSavedEvent } from '@/features/customers/CustomerCodingDialog.vue'
import CustomerInfoDialog from '@/features/customers/CustomerInfoDialog.vue'
import type { CustomerRecord } from './types'

const props = defineProps<{ modelValue: boolean }>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  select: [customer: CustomerRecord]
  'select-with-remarks': [customer: CustomerRecord]
}>()

const PAGE_SIZE_OPTIONS = [10, 25, 50, 100]

const drag = useDialogDrag()
const searchQuery = ref('')
const results = ref<CustomerRecord[]>([])
const busy = ref(false)
const error = ref<string | null>(null)
const pageSize = ref(50)
const page = ref(1)
const total = ref(0)
const newCustomerOpen = ref(false)
const customerInfoOpen = ref(false)
const customerInfoId = ref<number | null>(null)

interface CustomerSummary {
  id: number
  displayName?: string | null
  vipCode?: string | null
  homePhone?: string | null
  bizPhone?: string | null
  homeAddress?: string | null
  remarks?: string | null
}

const pageCount = computed(() => Math.max(1, Math.ceil(total.value / pageSize.value)))

watch(() => props.modelValue, (open) => {
  if (!open) return
  searchQuery.value = ''
  results.value = []
  error.value = null
  pageSize.value = 50
  page.value = 1
  total.value = 0
  drag.reset()
})

function close(): void {
  emit('update:modelValue', false)
}

function showCustomerDetails(customer: CustomerRecord): void {
  customerInfoId.value = customer.id
  customerInfoOpen.value = true
}

function mapRows(rows: CustomerSummary[]): CustomerRecord[] {
  return rows.map((row) => ({
    id: row.id,
    fullName: row.displayName ?? '',
    vipCode: row.vipCode,
    homePhone: row.homePhone,
    bizPhone: row.bizPhone,
    homeAddress: row.homeAddress,
    remarks: row.remarks,
  }))
}

async function fetchPage(search: string, targetPage: number): Promise<void> {
  busy.value = true
  error.value = null
  try {
    const response = await unwrap(await api.client.GET('/api/v1/customers', {
      params: { query: { page: targetPage, pageSize: pageSize.value, ...(search ? { search } : {}) } },
    })) as { items?: CustomerSummary[]; totalCount?: number }
    results.value = mapRows(response.items ?? [])
    total.value = Number(response.totalCount ?? 0)
  } catch {
    error.value = 'The customer lookup failed.'
    results.value = []
    total.value = 0
  } finally {
    busy.value = false
  }
}

function searchCustomers(): void {
  const needle = searchQuery.value.trim()
  page.value = 1
  void fetchPage(needle, 1)
}

function changePage(target: number): void {
  page.value = target
  void fetchPage(searchQuery.value.trim(), target)
}

function changePageSize(size: number): void {
  pageSize.value = size
  page.value = 1
  void fetchPage(searchQuery.value.trim(), 1)
}

function chooseCustomer(chosen: CustomerRecord): void {
  emit('select', chosen)
  close()
}

function chooseCustomerWithRemarks(chosen: CustomerRecord): void {
  emit('select-with-remarks', chosen)
  close()
}

function onCustomerSaved(event: CustomerSavedEvent): void {
  if (event.action !== 'create') return
  results.value = [{
    id: event.id,
    fullName: event.fullName ?? '',
    vipCode: event.vipCode,
    homePhone: event.homePhone,
    bizPhone: event.bizPhone,
    homeAddress: event.homeAddress,
    remarks: event.remarks,
  }]
  total.value = Math.max(total.value, 1)
  page.value = 1
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="min(100%, 1100px)"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="customer-lookup-dialog">
      <v-card-title class="dialog-drag-handle d-flex align-center" @mousedown="drag.onDragStart">
        <span>Lookup Customer</span>
        <v-spacer />
        <v-btn icon="mdi-close" variant="text" density="compact" aria-label="Close"
          data-testid="customer-lookup-close-icon" @mousedown.stop @click.stop="close" />
      </v-card-title>
      <v-card-text>
        <v-alert v-if="error" type="error" variant="tonal" density="compact" class="mb-3">
          {{ error }}
        </v-alert>
        <div class="d-flex align-center flex-wrap ga-3 mb-4">
          <span class="text-body-2" style="min-width: 110px">Search</span>
          <v-text-field
            v-model="searchQuery"
            density="compact"
            hide-details
            variant="outlined"
            style="width: min(100%, 420px)"
            placeholder="Name, phone, address, or VIP code"
            data-testid="customer-lookup-search"
            @keyup.enter.prevent="searchCustomers"
          />
          <v-btn icon="mdi-magnify" size="small" variant="tonal"
            :loading="busy" data-testid="customer-lookup-find" @click="searchCustomers" />
        </div>

        <div>
          <v-table density="compact" height="300" fixed-header style="flex: 1"
            data-testid="customer-lookup-results">
            <thead>
              <tr>
                <th>Home Phone</th>
                <th>Work Phone</th>
                <th>Name</th>
                <th>Home Address</th>
                <th>VIP Code</th>
                <th>Remarks</th>
                <th class="text-center">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="row in results"
                :key="row.id"
                :data-testid="`customer-lookup-row-${row.id}`"
              >
                <td>{{ row.homePhone ?? '' }}</td>
                <td>{{ row.bizPhone ?? '' }}</td>
                <td>{{ row.fullName }}</td>
                <td>{{ row.homeAddress ?? '' }}</td>
                <td>{{ row.vipCode ?? '' }}</td>
                <td>{{ row.remarks ?? '' }}</td>
                <td class="text-center text-no-wrap">
                  <v-tooltip text="Customer">
                    <template #activator="{ props: tooltipProps }">
                      <v-btn
                        v-bind="tooltipProps"
                        icon="mdi-account-check-outline"
                        size="small"
                        variant="text"
                        :data-testid="`customer-lookup-action-${row.id}`"
                        aria-label="Customer"
                        @click.stop="chooseCustomer(row)"
                      />
                    </template>
                  </v-tooltip>
                  <v-tooltip text="Customer + Remarks">
                    <template #activator="{ props: tooltipProps }">
                      <v-btn
                        v-bind="tooltipProps"
                        icon="mdi-account-check"
                        size="small"
                        variant="text"
                        :data-testid="`customer-lookup-action-remarks-${row.id}`"
                        aria-label="Customer + Remarks"
                        @click.stop="chooseCustomerWithRemarks(row)"
                      />
                    </template>
                  </v-tooltip>
                  <v-tooltip text="Customer Details">
                    <template #activator="{ props: tooltipProps }">
                      <v-btn
                        v-bind="tooltipProps"
                        icon="mdi-account-details-outline"
                        size="small"
                        variant="text"
                        :data-testid="`customer-lookup-action-details-${row.id}`"
                        aria-label="Customer Details"
                        @click.stop="showCustomerDetails(row)"
                      />
                    </template>
                  </v-tooltip>
                </td>
              </tr>
              <tr v-if="results.length === 0 && !busy">
                <td colspan="7" class="text-medium-emphasis">No matching customers.</td>
              </tr>
            </tbody>
          </v-table>
        </div>

        <div class="d-flex flex-wrap align-center ga-3 mt-3" data-testid="customer-lookup-pagination">
          <v-select v-model="pageSize" :items="PAGE_SIZE_OPTIONS" density="compact"
            hide-details style="max-width: 100px" label="Rows"
            data-testid="customer-lookup-page-size" @update:model-value="changePageSize" />
          <v-pagination v-model="page" :length="pageCount"
            density="compact" size="small" data-testid="customer-lookup-pages"
            @update:model-value="changePage" />
          <span class="text-caption text-medium-emphasis">
            {{ total ? (page - 1) * pageSize + 1 : 0 }}–{{ Math.min(page * pageSize, total) }}
            of {{ total }} customer(s)
          </span>
        </div>
      </v-card-text>
      <v-card-actions>
        <v-spacer />
        <v-btn data-testid="customer-lookup-close" @click="close">Close</v-btn>
        <v-btn color="primary" data-testid="customer-lookup-add" @click="newCustomerOpen = true">
          NEW CUSTOMER
        </v-btn>
      </v-card-actions>
    </v-card>
  </v-dialog>

  <CustomerCodingDialog v-model="newCustomerOpen" @saved="onCustomerSaved" />
  <CustomerInfoDialog v-model="customerInfoOpen" :customer-id="customerInfoId" />
</template>

<style scoped>
.dialog-drag-handle {
  cursor: move;
  user-select: none;
}
</style>
