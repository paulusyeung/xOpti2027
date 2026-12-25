<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { api } from '@/api/client'
import { appErrorFromResponse } from '@/api/problems'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface DailyClosingReport {
  id: string
  title: string
  url: string | null
  error: string | null
}

const REPORTS: readonly Pick<DailyClosingReport, 'id' | 'title'>[] = [
  { id: 'daily-cash-receipts', title: 'Daily Cash Receipts' },
  { id: 'sales-return-journal', title: 'Sales Return Journal' },
  { id: 'receipts-report', title: 'Receipts Report' },
  { id: 'orders-by-date', title: 'Orders Report (By Date)' },
]

function todayIso(value: Date): string {
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
}

function toIsoDate(value: unknown): string | null {
  if (typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value)) return value
  if (value instanceof Date && !Number.isNaN(value.getTime())) return todayIso(value)
  return null
}

const selectedDate = ref(todayIso(new Date()))
const dateMenu = ref(false)
const busy = ref(false)
const error = ref<string | null>(null)
const notice = ref<string | null>(null)
const activeReportId = ref(REPORTS[0].id)
const reports = ref<DailyClosingReport[]>(REPORTS.map((report) => ({
  ...report, url: null, error: null,
})))
const activeReport = computed(() =>
  reports.value.find((report) => report.id === activeReportId.value) ?? reports.value[0])

function selectDate(value: unknown): void {
  const iso = toIsoDate(value)
  if (iso) selectedDate.value = iso
  dateMenu.value = false
}

function revokeReports(): void {
  for (const report of reports.value) {
    if (report.url) URL.revokeObjectURL(report.url)
  }
}

async function generateReports(): Promise<void> {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(selectedDate.value)) {
    error.value = 'Select a valid report date.'
    return
  }

  revokeReports()
  error.value = null
  notice.value = null
  busy.value = true
  activeReportId.value = REPORTS[0].id
  reports.value = REPORTS.map((report) => ({ ...report, url: null, error: null }))

  try {
    const generated = await Promise.all(REPORTS.map(async (report) => {
      try {
        const response = await api.request(
          `/api/v1/admin/pos/daily-closing/${report.id}/pdf?date=${encodeURIComponent(selectedDate.value)}`)
        if (!response.ok) throw await appErrorFromResponse(response, null)
        const url = URL.createObjectURL(await response.blob())
        return { ...report, url, error: null }
      } catch (caught) {
        const message = caught instanceof Error
          ? caught.message
          : 'This report could not be generated.'
        return { ...report, url: null, error: message }
      }
    }))

    reports.value = generated
    const failed = generated.filter((report) => report.error).length
    notice.value = failed === 0
      ? `All four reports are ready for ${selectedDate.value}.`
      : `${4 - failed} of 4 reports are ready for ${selectedDate.value}.`
  } finally {
    busy.value = false
  }
}

onBeforeUnmount(revokeReports)
</script>

<template>
  <div data-testid="daily-closing-page">
    <AppChatBubble v-if="error" :message="error" tone="error" test-id="daily-closing-error" @dismiss="error = null" />
    <AppChatBubble v-if="notice" :message="notice"
      :tone="reports.some((report) => report.error) ? 'warning' : 'success'"
      test-id="daily-closing-notice" @dismiss="notice = null" />

    <v-card variant="outlined" class="mb-4" data-testid="daily-closing-controls">
      <v-card-item>
        <v-card-title>Daily Closing</v-card-title>
        <v-card-subtitle>
          Generate the four point-of-sale closing reports for one business date.
        </v-card-subtitle>
      </v-card-item>
      <v-card-text>
        <div class="d-flex align-center flex-wrap ga-4">
          <v-menu v-model="dateMenu" :close-on-content-click="false">
            <template #activator="{ props: activatorProps }">
              <v-text-field v-bind="activatorProps" v-model="selectedDate"
                label="Report date (yyyy-MM-dd)" density="compact" hide-details
                style="max-width: 220px" data-testid="daily-closing-date" />
            </template>
            <v-date-picker data-testid="daily-closing-date-picker"
              :model-value="selectedDate" @update:model-value="selectDate" />
          </v-menu>
          <v-btn color="primary" prepend-icon="mdi-play" data-testid="daily-closing-go"
            :loading="busy" @click="generateReports">
            GO
          </v-btn>
        </div>
      </v-card-text>
    </v-card>

    <v-alert v-if="reports.every((report) => !report.url && !report.error)"
      type="info" variant="tonal" data-testid="daily-closing-empty">
      Choose a date and select GO to generate the reports.
    </v-alert>

    <section v-else data-testid="daily-closing-reports">
      <v-tabs v-model="activeReportId" color="primary" show-arrows
        class="mb-3" data-testid="daily-closing-tabs">
        <v-tab v-for="report in reports" :key="report.id" :value="report.id"
          :data-testid="`daily-closing-tab-${report.id}`">
          {{ report.title }}
        </v-tab>
      </v-tabs>

      <v-card v-if="activeReport" variant="outlined" data-testid="daily-closing-report">
        <v-card-title class="d-flex align-center ga-2">
          {{ activeReport.title }}
          <v-spacer />
          <v-btn v-if="activeReport.url" :href="activeReport.url"
            :download="`${activeReport.id}-${selectedDate}.pdf`"
            variant="tonal" size="small" prepend-icon="mdi-download"
            :data-testid="`daily-closing-download-${activeReport.id}`">
            Download PDF
          </v-btn>
        </v-card-title>
        <v-card-text>
          <v-alert v-if="activeReport.error" type="error" variant="tonal"
            :data-testid="`daily-closing-report-error-${activeReport.id}`">
            {{ activeReport.error }}
          </v-alert>
          <iframe v-else-if="activeReport.url" :src="activeReport.url"
            :title="activeReport.title" class="daily-closing-preview"
            :data-testid="`daily-closing-preview-${activeReport.id}`" />
          <v-progress-linear v-else-if="busy" indeterminate color="primary" />
        </v-card-text>
      </v-card>
    </section>
  </div>
</template>

<style scoped>
.daily-closing-preview {
  display: block;
  width: 100%;
  height: min(78vh, 880px);
  min-height: 480px;
  border: 0;
  background: #f5f5f5;
}
</style>
