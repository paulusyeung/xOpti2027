<script setup lang="ts">
import { computed, ref } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import CustomerInfoDialog from './CustomerInfoDialog.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'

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
const selectedCustomerId = ref<number | null>(null)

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

function openEdit(row: CustomerRow): void {
  error.value = null
  selectedCustomerId.value = row.id
  dialogOpen.value = true
}

void load()
</script>

<template>
  <div data-testid="customer-info-page">
    <AppChatBubble v-if="error" :message="error" tone="error" test-id="customer-info-error" @dismiss="error = null" />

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

    <CustomerInfoDialog v-model="dialogOpen" :customer-id="selectedCustomerId" />
  </div>
</template>
