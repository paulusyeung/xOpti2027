<script setup lang="ts">
import { ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { useDialogDrag } from '@/composables/useDialogDrag'
import type { CustomerRecord } from './types'

const props = defineProps<{ modelValue: boolean }>()
const emit = defineEmits<{
  'update:modelValue': [value: boolean]
  select: [customer: CustomerRecord]
  add: []
}>()

const drag = useDialogDrag()
const phoneQuery = ref('')
const nameQuery = ref('')
const results = ref<CustomerRecord[]>([])
const selectedId = ref<number | null>(null)
const busy = ref(false)
const error = ref<string | null>(null)
const cursors: Array<string | null> = [null]
const pageIndex = ref(0)
const nextCursor = ref<string | null>(null)
const mode = ref<'phone' | 'name'>('name')

interface CustomerSummary {
  id: number
  displayName?: string | null
  vipCode?: string | null
  homePhone?: string | null
  bizPhone?: string | null
  homeAddress?: string | null
}

watch(() => props.modelValue, (open) => {
  if (!open) return
  phoneQuery.value = ''
  nameQuery.value = ''
  results.value = []
  selectedId.value = null
  error.value = null
  cursors.splice(0, cursors.length, null)
  pageIndex.value = 0
  nextCursor.value = null
  drag.reset()
})

function close(): void {
  emit('update:modelValue', false)
}

function mapRows(rows: CustomerSummary[], onlyPhones: boolean): CustomerRecord[] {
  return rows
    .filter((row) => !onlyPhones || (row.homePhone ?? '').trim() || (row.bizPhone ?? '').trim())
    .map((row) => ({
      id: row.id,
      fullName: row.displayName ?? '',
      vipCode: row.vipCode,
      homePhone: row.homePhone,
      bizPhone: row.bizPhone,
      homeAddress: row.homeAddress,
    }))
}

async function fetchPage(search: string, cursor: string | null, onlyPhones: boolean): Promise<void> {
  busy.value = true
  error.value = null
  try {
    const page = await unwrap(await api.client.GET('/api/v1/customers', {
      params: { query: { pageSize: 50, ...(search ? { search } : {}), ...(cursor ? { cursor } : {}) } },
    })) as { items?: CustomerSummary[]; nextCursor?: string | null }
    results.value = mapRows(page.items ?? [], onlyPhones)
    nextCursor.value = page.nextCursor ?? null
    selectedId.value = null
  } catch {
    error.value = 'The customer lookup failed.'
    results.value = []
    nextCursor.value = null
  } finally {
    busy.value = false
  }
}

function searchByPhone(): void {
  const needle = phoneQuery.value.trim()
  if (!needle) return
  mode.value = 'phone'
  cursors.splice(0, cursors.length, null)
  pageIndex.value = 0
  void fetchPage(needle, null, true)
}

function searchByName(): void {
  const needle = nameQuery.value.trim()
  if (!needle) return
  mode.value = 'name'
  cursors.splice(0, cursors.length, null)
  pageIndex.value = 0
  void fetchPage(needle, null, false)
}

function nextPage(): void {
  if (!nextCursor.value) return
  cursors[pageIndex.value + 1] = nextCursor.value
  pageIndex.value += 1
  const query = mode.value === 'phone' ? phoneQuery.value.trim() : nameQuery.value.trim()
  void fetchPage(query, nextCursor.value, mode.value === 'phone')
}

function previousPage(): void {
  if (pageIndex.value === 0) return
  pageIndex.value -= 1
  const query = mode.value === 'phone' ? phoneQuery.value.trim() : nameQuery.value.trim()
  void fetchPage(query, cursors[pageIndex.value] ?? null, mode.value === 'phone')
}

function copy(): void {
  const chosen = results.value.find((row) => row.id === selectedId.value)
  if (!chosen) return
  emit('select', chosen)
  close()
}

function add(): void {
  close()
  emit('add')
}
</script>

<template>
  <v-dialog
    :model-value="modelValue"
    max-width="860"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <v-card class="draggable-dialog" rounded="lg" data-testid="customer-lookup-dialog">
      <v-card-title class="dialog-drag-handle" @mousedown="drag.onDragStart">
        Lookup Customer
      </v-card-title>
      <v-card-text>
        <v-alert v-if="error" type="error" variant="tonal" density="compact" class="mb-3">
          {{ error }}
        </v-alert>
        <div class="d-flex align-center flex-wrap ga-3 mb-4">
          <span class="text-body-2" style="min-width: 110px">Phone Number</span>
          <v-text-field
            v-model="phoneQuery"
            density="compact"
            hide-details
            variant="outlined"
            style="width: 220px"
            data-testid="customer-lookup-phone"
            @keyup.enter.prevent="searchByPhone"
          />
          <v-btn icon="mdi-magnify" size="small" variant="tonal"
            :loading="busy" data-testid="customer-lookup-find-phone" @click="searchByPhone" />
          <v-spacer />
          <v-btn min-width="76" variant="outlined" data-testid="customer-lookup-copy"
            :disabled="selectedId === null" @click="copy">Copy</v-btn>
        </div>

        <div class="d-flex align-center flex-wrap ga-3 mb-4">
          <span class="text-body-2" style="min-width: 110px">Full Name</span>
          <v-text-field
            v-model="nameQuery"
            density="compact"
            hide-details
            variant="outlined"
            style="width: 220px"
            data-testid="customer-lookup-name"
            @keyup.enter.prevent="searchByName"
          />
          <v-btn icon="mdi-magnify" size="small" variant="tonal"
            :loading="busy" data-testid="customer-lookup-find-name" @click="searchByName" />
          <v-spacer />
          <v-btn min-width="76" variant="outlined" data-testid="customer-lookup-add" @click="add">Add</v-btn>
        </div>

        <v-table density="compact" height="300" fixed-header data-testid="customer-lookup-results">
          <thead>
            <tr>
              <th style="width: 44px" />
              <th>Home Phone</th>
              <th>Work Phone</th>
              <th>Name</th>
              <th>Home Address</th>
              <th>VIP Code</th>
            </tr>
          </thead>
          <tbody>
            <tr
              v-for="row in results"
              :key="row.id"
              :data-testid="`customer-lookup-row-${row.id}`"
              class="cursor-pointer"
              @click="selectedId = row.id"
              @dblclick="selectedId = row.id; copy()"
            >
              <td>
                <v-radio
                  :model-value="selectedId === row.id"
                  density="compact"
                  hide-details
                  :data-testid="`customer-lookup-select-${row.id}`"
                  @click="selectedId = row.id"
                />
              </td>
              <td>{{ row.homePhone ?? '' }}</td>
              <td>{{ row.bizPhone ?? '' }}</td>
              <td>{{ row.fullName }}</td>
              <td>{{ row.homeAddress ?? '' }}</td>
              <td>{{ row.vipCode ?? '' }}</td>
            </tr>
            <tr v-if="results.length === 0 && !busy">
              <td colspan="6" class="text-medium-emphasis">No matching customers.</td>
            </tr>
          </tbody>
        </v-table>
        <div class="d-flex align-center justify-end ga-2 mt-2">
          <v-btn size="small" variant="text" :disabled="pageIndex === 0 || busy"
            data-testid="customer-lookup-prev" @click="previousPage">Previous</v-btn>
          <span class="text-caption">Page {{ pageIndex + 1 }}</span>
          <v-btn size="small" variant="text" :disabled="!nextCursor || busy"
            data-testid="customer-lookup-next" @click="nextPage">Next</v-btn>
        </div>
      </v-card-text>
      <v-card-actions>
        <v-spacer />
        <v-btn data-testid="customer-lookup-close" @click="close">Close</v-btn>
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
