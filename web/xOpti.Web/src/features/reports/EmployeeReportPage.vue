<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '@/api/client'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import StaffInfoDialog from '@/features/admin/StaffInfoDialog.vue'
import { EMPLOYEE_REPORT_COLUMNS } from './employeeReports'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface EmployeeReportRow {
  code: string
  name?: string | null
  firstName?: string | null
  lastName?: string | null
  initial?: string | null
  jobTitle?: string | null
  status?: string | null
  sex?: string | null
  maritalStatus?: string | null
  level: number
  sin?: string | null
  birthday?: string | null
  hired?: string | null
  leaved?: string | null
  address?: string | null
  homePhone?: string | null
  homeFax?: string | null
  salaryBasic: number
  bankAccount?: string | null
  salary?: string | null
  pay?: string | null
  commissionRate: number
  commissionBonus: number
}

interface EmployeeReportResponse {
  items: EmployeeReportRow[]
  totalCount: number
}

const columns = EMPLOYEE_REPORT_COLUMNS
const items = ref<EmployeeReportRow[]>([])
const total = ref(0)
const search = ref('')
const loading = ref(true)
const exporting = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const pagination = ref({
  page: 1,
  pageSize: 50,
  sortKey: 'name' as string | null,
  sortDirection: 'asc' as 'asc' | 'desc',
})
const staffDialogOpen = ref(false)
const selectedStaff = ref<EmployeeReportRow | null>(null)

const currencyFormatter = new Intl.NumberFormat('en-CA', {
  style: 'currency',
  currency: 'CAD',
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
})

function queryParameters(includePaging: boolean): URLSearchParams {
  const query = new URLSearchParams()
  const term = (search.value ?? '').trim()
  if (term) query.set('search', term)
  if (includePaging) {
    query.set('page', String(pagination.value.page))
    query.set('pageSize', String(pagination.value.pageSize))
  }
  if (pagination.value.sortKey) {
    query.set('sortBy', pagination.value.sortKey)
    query.set('sortDirection', pagination.value.sortDirection)
  }
  return query
}

function handleError(response: Response): void {
  errorMessage.value = response.status === 403
    ? 'You do not have permission to view the employee listing.'
    : 'The employee listing could not be loaded.'
}

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const response = await api.request(
      `/api/v1/admin/reports/employees?${queryParameters(true).toString()}`)
    if (!response.ok) {
      handleError(response)
      return
    }

    const body = await response.json() as EmployeeReportResponse
    items.value = body.items
    total.value = body.totalCount
  } catch {
    errorMessage.value = 'The employee listing could not be loaded.'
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
  pagination.value = { ...params }
  void load()
}

function openStaff(item: Record<string, unknown>): void {
  selectedStaff.value = item as unknown as EmployeeReportRow
  staffDialogOpen.value = true
}

async function exportReport(): Promise<void> {
  exporting.value = true
  errorMessage.value = null
  try {
    const response = await api.request(
      `/api/v1/admin/reports/employees/export?${queryParameters(false).toString()}`)
    if (!response.ok) {
      handleError(response)
      return
    }

    const blob = await response.blob()
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = exportFileName(response) ?? 'Employee Listing.xlsx'
    link.click()
    URL.revokeObjectURL(url)
    notice.value = 'Export generated for the employee listing.'
  } catch {
    errorMessage.value = 'The export failed. Please try again.'
  } finally {
    exporting.value = false
  }
}

function exportFileName(response: Response): string | null {
  const disposition = response.headers.get('content-disposition')
  if (!disposition) return null
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
  if (encoded?.[1]) return decodeURIComponent(encoded[1])
  return /filename="?([^";]+)"?/i.exec(disposition)?.[1] ?? null
}

function money(value: unknown): string {
  const amount = Number(value ?? 0)
  return !Number.isFinite(amount) || amount === 0 ? '' : currencyFormatter.format(amount)
}

onMounted(() => {
  void load()
})
</script>

<template>
  <div data-testid="employee-report-page">
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error" test-id="employee-report-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-if="notice" :message="notice" tone="success" test-id="employee-report-notice" @dismiss="notice = null" />

    <DataGridPanel
      view-id="employee-report"
      :columns="columns"
      :items="items"
      :total="total"
      v-model:search="search"
      :loading="loading"
      item-key="code"
      link-key="code"
      search-label="Search employees"
      empty-text="No employees."
      data-testid="employee-report-grid"
      @refresh="load()"
      @fetch="onGridFetch"
      @open="openStaff($event)"
    >
      <template #toolbar-actions>
        <v-btn
          variant="outlined"
          size="small"
          prepend-icon="mdi-file-excel-outline"
          :loading="exporting"
          data-testid="employee-report-export"
          @click="exportReport"
        >
          Export
        </v-btn>
      </template>
      <template #cell-salaryBasic="{ value }">{{ money(value) }}</template>
    </DataGridPanel>

    <StaffInfoDialog
      v-model="staffDialogOpen"
      :code="selectedStaff?.code ?? null"
      :first-name="selectedStaff?.firstName"
      :last-name="selectedStaff?.lastName"
      :job-title-name="selectedStaff?.jobTitle"
      @saved="load()"
    />
  </div>
</template>
