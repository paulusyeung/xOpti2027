<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError, appErrorFromResponse } from '@/api/problems'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface Counter {
  prefix: string
  nextNumber: number | string
  description: string
  value: string | null
  remarks: string | null
}

interface EditableCounter extends Counter {
  draftNextNumber: number
  draftDescription: string
  draftValue: string
  draftRemarks: string
}

type SortKey = 'prefix' | 'nextNumber' | 'description' | 'value' | 'remarks'

const rows = ref<EditableCounter[]>([])
const sortKey = ref<SortKey>('prefix')
const sortDescending = ref(false)
const loading = ref(false)
const savingPrefix = ref<string | null>(null)
const editingPrefix = ref<string | null>(null)
const reason = ref('')
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)

const sortedRows = computed(() => [...rows.value].sort((left, right) => {
  const comparison = sortKey.value === 'nextNumber'
    ? Number(left.nextNumber) - Number(right.nextNumber)
    : String(left[sortKey.value] ?? '').localeCompare(String(right[sortKey.value] ?? ''))
  return sortDescending.value ? -comparison : comparison
}))

onMounted(load)

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const settings = await unwrap(await api.client.GET('/api/v1/admin/preferences'))
    rows.value = settings.counters.map(toEditable)
    editingPrefix.value = null
  } catch (caught) {
    errorMessage.value = message(caught, 'Transaction numbers could not be loaded.')
  } finally {
    loading.value = false
  }
}

function toEditable(counter: Counter): EditableCounter {
  return {
    ...counter,
    nextNumber: Number(counter.nextNumber),
    draftNextNumber: Number(counter.nextNumber),
    draftDescription: counter.description,
    draftValue: counter.value ?? '',
    draftRemarks: counter.remarks ?? '',
  }
}

function beginEdit(row: EditableCounter): void {
  notice.value = null
  errorMessage.value = null
  reason.value = ''
  editingPrefix.value = row.prefix
}

function cancelEdit(row: EditableCounter): void {
  Object.assign(row, toEditable(row))
  editingPrefix.value = null
}

function toggleSort(key: SortKey): void {
  if (sortKey.value === key) {
    sortDescending.value = !sortDescending.value
  } else {
    sortKey.value = key
    sortDescending.value = false
  }
}

function sortIcon(key: SortKey): string {
  if (sortKey.value !== key) return 'mdi-swap-vertical'
  return sortDescending.value ? 'mdi-arrow-down' : 'mdi-arrow-up'
}

async function save(row: EditableCounter): Promise<void> {
  savingPrefix.value = row.prefix
  errorMessage.value = null
  notice.value = null
  try {
    const response = await api.request(
      `/api/v1/admin/preferences/transaction-numbers/${encodeURIComponent(row.prefix)}`,
      {
        method: 'PUT',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({
          nextNumber: row.draftNextNumber,
          description: row.draftDescription,
          value: row.draftValue || null,
          remarks: row.draftRemarks || null,
          reason: reason.value.trim() || 'Updated from the Transaction Numbers tab',
        }),
      },
    )
    if (!response.ok) throw await appErrorFromResponse(response, null)
    const updated = await response.json() as Counter
    const index = rows.value.findIndex((item) => item.prefix === row.prefix)
    if (index >= 0) rows.value[index] = toEditable(updated)
    editingPrefix.value = null
    notice.value = `Transaction number ${row.prefix} was updated.`
  } catch (caught) {
    errorMessage.value = message(caught, 'The transaction number could not be updated.')
  } finally {
    savingPrefix.value = null
  }
}

function message(caught: unknown, fallback: string): string {
  if (caught instanceof AppError) return caught.userMessage
  return caught instanceof Error ? caught.message : fallback
}

</script>

<template>
  <div data-testid="transaction-numbers-tab">
    <p class="text-caption text-medium-emphasis mb-4">
      Transaction prefixes are fixed because they identify transaction families. Next numbers can
      only move forward to avoid reusing document numbers. Changes are audited.
    </p>
    <v-alert type="info" variant="tonal" density="compact" class="mb-4">
      Enter sale order numbers (SA) manually in Point-of-Sale → Order Entry; they are not assigned
      from a transaction counter.
    </v-alert>
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error"
      test-id="transaction-numbers-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-else-if="notice" :message="notice" tone="success"
      test-id="transaction-numbers-notice" @dismiss="notice = null" />

    <v-table density="comfortable" class="transaction-number-table" data-testid="transaction-number-grid">
      <thead>
        <tr>
          <th v-for="column in [
            { key: 'prefix', title: 'Prefix' },
            { key: 'nextNumber', title: 'Next number' },
            { key: 'description', title: 'Description' },
            { key: 'value', title: 'Value' },
            { key: 'remarks', title: 'Remarks' },
          ]" :key="column.key" scope="col"
            :aria-sort="sortKey === column.key ? (sortDescending ? 'descending' : 'ascending') : 'none'">
            <button
              type="button"
              class="sort-header"
              :data-testid="`transaction-number-sort-${column.key}`"
              @click="toggleSort(column.key as SortKey)"
            >
              {{ column.title }}
              <v-icon :icon="sortIcon(column.key as SortKey)" size="small" />
            </button>
          </th>
          <th scope="col">Actions</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="row in sortedRows" :key="row.prefix" :data-testid="`transaction-number-row-${row.prefix}`">
          <td class="font-weight-medium">{{ row.prefix }}</td>
          <td>
            <v-text-field
              v-if="editingPrefix === row.prefix"
              v-model.number="row.draftNextNumber"
              type="number"
              density="compact"
              variant="outlined"
              hide-details
              :min="row.nextNumber"
              :disabled="savingPrefix === row.prefix"
              :aria-label="`${row.prefix} next number`"
              :data-testid="`transaction-number-next-${row.prefix}`"
            />
            <span v-else>{{ row.nextNumber }}</span>
          </td>
          <td>
            <v-text-field
              v-if="editingPrefix === row.prefix"
              v-model="row.draftDescription"
              maxlength="30"
              density="compact"
              variant="outlined"
              hide-details
              :disabled="savingPrefix === row.prefix"
              :aria-label="`${row.prefix} description`"
            />
            <span v-else>{{ row.description }}</span>
          </td>
          <td>
            <v-text-field
              v-if="editingPrefix === row.prefix"
              v-model="row.draftValue"
              maxlength="3"
              density="compact"
              variant="outlined"
              hide-details
              :disabled="savingPrefix === row.prefix"
              :aria-label="`${row.prefix} value`"
            />
            <span v-else>{{ row.value || '—' }}</span>
          </td>
          <td>
            <v-text-field
              v-if="editingPrefix === row.prefix"
              v-model="row.draftRemarks"
              maxlength="30"
              density="compact"
              variant="outlined"
              hide-details
              :disabled="savingPrefix === row.prefix"
              :aria-label="`${row.prefix} remarks`"
            />
            <span v-else>{{ row.remarks || '—' }}</span>
          </td>
          <td class="text-right text-no-wrap">
            <template v-if="editingPrefix === row.prefix">
              <v-btn
                icon="mdi-content-save-outline"
                color="primary"
                variant="text"
                size="small"
                aria-label="Save transaction number"
                :loading="savingPrefix === row.prefix"
                :disabled="savingPrefix !== null || !row.draftDescription.trim()"
                data-testid="transaction-number-save"
                @click="save(row)"
              />
              <v-btn
                icon="mdi-close"
                variant="text"
                size="small"
                aria-label="Cancel transaction number edit"
                :disabled="savingPrefix === row.prefix"
                @click="cancelEdit(row)"
              />
            </template>
            <v-btn
              v-else
              icon="mdi-pencil"
              variant="text"
              size="small"
              :aria-label="`Edit ${row.prefix}`"
              :disabled="loading || editingPrefix !== null"
              :data-testid="`transaction-number-edit-${row.prefix}`"
              @click="beginEdit(row)"
            />
          </td>
        </tr>
        <tr v-if="!loading && rows.length === 0">
          <td colspan="6" class="text-center text-medium-emphasis py-6">
            No transaction number records found.
          </td>
        </tr>
      </tbody>
    </v-table>

    <v-row v-if="editingPrefix" class="mt-2">
      <v-col cols="12" sm="8" md="6">
        <v-text-field
          v-model="reason"
          label="Reason for change (optional)"
          variant="outlined"
          density="compact"
          hide-details="auto"
          :disabled="savingPrefix !== null"
          data-testid="transaction-number-reason"
        />
      </v-col>
    </v-row>
    <v-progress-linear v-if="loading" indeterminate class="mt-3" />
  </div>
</template>

<style scoped>
.transaction-number-table {
  border: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  border-radius: 8px;
}

th {
  white-space: nowrap;
}

td {
  min-width: 120px;
}

.sort-header {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.sort-header:focus-visible {
  outline: 2px solid rgb(var(--v-theme-primary));
  outline-offset: 2px;
}
</style>
