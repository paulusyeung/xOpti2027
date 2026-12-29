<script setup lang="ts">
import { computed, ref } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError } from '@/api/problems'
import DataGridPanel, { type GridColumn } from '@/components/grid/DataGridPanel.vue'
import AppChatBubble from '@/components/AppChatBubble.vue'
import CustomerCodingDialog, { type CustomerSavedEvent } from './CustomerCodingDialog.vue'

interface CustomerRow {
  id: number
  vipCode?: string | null
  firstName?: string | null
  lastName?: string | null
  homePhone?: string | null
  bizPhone?: string | null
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
const error = ref<string | null>(null)
const notice = ref<string | null>(null)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: 'id' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})

const dialogOpen = ref(false)
const editingCustomerId = ref<number | null>(null)

function handleError(caught: unknown): void {
  error.value = caught instanceof AppError ? caught.userMessage : 'The request failed. Please try again.'
}

function openCreate(): void {
  error.value = null
  notice.value = null
  editingCustomerId.value = null
  dialogOpen.value = true
}

function openEdit(row: CustomerRow): void {
  error.value = null
  notice.value = null
  editingCustomerId.value = row.id
  dialogOpen.value = true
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

function onSaved(event: CustomerSavedEvent): void {
  notice.value = `Customer ${event.id} ${event.action === 'create' ? 'created' : 'saved'}.`
  void load()
}

function onRetired(id: number): void {
  notice.value = `Customer ${id} retired.`
  void load()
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

    <CustomerCodingDialog v-model="dialogOpen" :customer-id="editingCustomerId"
      @saved="onSaved" @retired="onRetired" />
  </div>
</template>
