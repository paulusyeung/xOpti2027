<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { api, unwrap } from '@/api/client'
import { PermissionNames } from '@/security/permissions'
import { useSessionStore } from '@/stores/session'

interface QuickAction {
  id: string
  title: string
  description: string
  icon: string
  to: string
  permission: string
}

const session = useSessionStore()
const greeting = computed(() => session.identity?.displayName || session.identity?.username || 'there')
const today = todayAsDateOnly()
const todayLabel = new Intl.DateTimeFormat(undefined, {
  weekday: 'long',
  year: 'numeric',
  month: 'long',
  day: 'numeric',
}).format(new Date(`${today}T12:00:00`))

const allQuickActions: QuickAction[] = [
  {
    id: 'new-order',
    title: 'New order',
    description: 'Start a customer order',
    icon: 'mdi-cash-register',
    to: '/admin/pos',
    permission: PermissionNames.SalesOrderCreate,
  },
  {
    id: 'find-customer',
    title: 'Find a customer',
    description: 'Look up customer details',
    icon: 'mdi-account-search-outline',
    to: '/admin/customers',
    permission: PermissionNames.SalesOrderCreate,
  },
  {
    id: 'order-planner',
    title: 'Order planner',
    description: 'Review and plan orders',
    icon: 'mdi-calendar-clock-outline',
    to: '/admin/order-planner',
    permission: PermissionNames.SalesOrderCreate,
  },
  {
    id: 'receive-stock',
    title: 'Receive stock',
    description: 'Record an incoming shipment',
    icon: 'mdi-truck-delivery-outline',
    to: '/admin/stock-received',
    permission: PermissionNames.InventoryReceive,
  },
  {
    id: 'inventory',
    title: 'Check inventory',
    description: 'Search stock and SKU details',
    icon: 'mdi-package-variant-closed',
    to: '/admin/catalogue',
    permission: PermissionNames.InventoryAdjust,
  },
  {
    id: 'daily-closing',
    title: 'Daily closing',
    description: 'Review today’s cash activity',
    icon: 'mdi-cash-lock',
    to: '/admin/pos/cash',
    permission: PermissionNames.ReportFinancial,
  },
]

const quickActions = computed(() =>
  allQuickActions.filter((action) =>
    session.hasPermission(action.permission) && session.hasMenuAccess(action.to)))
const canViewSales = computed(() =>
  session.hasPermission(PermissionNames.ReportFinancial)
  && session.hasMenuAccess('/admin/reports/sales/sales-report'))
const canViewInventory = computed(() =>
  session.hasPermission(PermissionNames.InventoryAdjust)
  && session.hasMenuAccess('/admin/reports/inventory/insufficient-stock'))

const refreshing = ref(false)
const salesSummary = ref<{
  netSales: number
  invoiceCount: number
  refundCount: number
} | null>(null)
const insufficientStockCount = ref<number | null>(null)
const salesLoadFailed = ref(false)
const stockLoadFailed = ref(false)

const formattedGrossSales = computed(() => {
  if (!salesSummary.value) return '—'
  return new Intl.NumberFormat(undefined, {
    style: 'currency',
    currency: 'CAD',
    maximumFractionDigits: 2,
  }).format(salesSummary.value.netSales)
})

const numberFormatter = new Intl.NumberFormat()

onMounted(refreshDashboard)

async function refreshDashboard(): Promise<void> {
  refreshing.value = true
  salesLoadFailed.value = false
  stockLoadFailed.value = false

  const requests: Promise<void>[] = []
  if (canViewSales.value) requests.push(loadSalesSummary())
  if (canViewInventory.value) requests.push(loadInsufficientStockCount())

  try {
    await Promise.all(requests)
  } finally {
    refreshing.value = false
  }
}

async function loadSalesSummary(): Promise<void> {
  try {
    const report = await unwrap(await api.client.GET(
      '/api/v1/admin/inventory-reports/sales-report',
      { params: { query: { dateFrom: today, dateTo: today } } },
    ))
    salesSummary.value = {
      netSales: Number(report.totalGrossSales),
      invoiceCount: Number(report.invoiceCount),
      refundCount: Number(report.refundCount),
    }
  } catch {
    salesLoadFailed.value = true
  }
}

async function loadInsufficientStockCount(): Promise<void> {
  try {
    const report = await unwrap(await api.client.GET(
      '/api/v1/admin/inventory-reports/insufficient-stock',
      { params: { query: { page: 1, pageSize: 1 } } },
    ))
    insufficientStockCount.value = Number(report.totalCount)
  } catch {
    stockLoadFailed.value = true
  }
}

function todayAsDateOnly(): string {
  const date = new Date()
  const year = date.getFullYear()
  const month = String(date.getMonth() + 1).padStart(2, '0')
  const day = String(date.getDate()).padStart(2, '0')
  return `${year}-${month}-${day}`
}
</script>

<template>
  <main class="home-page" data-testid="home-dashboard">
    <header class="home-header">
      <div>
        <h1 class="text-h4 mb-1" data-testid="home-title">Welcome, {{ greeting }}</h1>
        <p class="text-body-1 text-medium-emphasis mb-0">{{ todayLabel }}</p>
      </div>
      <v-btn
        icon="mdi-refresh"
        variant="text"
        aria-label="Refresh dashboard"
        data-testid="home-refresh"
        :loading="refreshing"
        @click="refreshDashboard"
      />
    </header>

    <section
      v-if="canViewSales"
      class="home-section"
      aria-labelledby="today-heading"
      data-testid="home-today-summary"
    >
      <div class="section-heading">
        <div>
          <h2 id="today-heading" class="text-h6">Today at a glance</h2>
          <p class="text-body-2 text-medium-emphasis mb-0">Sales summary for {{ todayLabel }}</p>
        </div>
        <v-btn
          to="/admin/reports/sales/sales-report"
          variant="text"
          color="primary"
          data-testid="home-sales-report-link"
        >
          View sales report
        </v-btn>
      </div>

      <v-alert v-if="salesLoadFailed" type="warning" variant="tonal" density="compact">
        Today’s sales summary could not be loaded.
      </v-alert>
      <v-row v-else-if="salesSummary" dense>
        <v-col cols="12" sm="4">
          <v-card variant="tonal" color="primary" class="metric-card">
            <v-card-text>
              <div class="text-body-2">Gross sales</div>
              <div class="text-h5 font-weight-bold" data-testid="home-gross-sales">
                {{ formattedGrossSales }}
              </div>
            </v-card-text>
          </v-card>
        </v-col>
        <v-col cols="12" sm="4">
          <v-card variant="tonal" class="metric-card">
            <v-card-text>
              <div class="text-body-2">Invoices</div>
              <div class="text-h5 font-weight-bold" data-testid="home-invoice-count">
                {{ numberFormatter.format(salesSummary.invoiceCount) }}
              </div>
            </v-card-text>
          </v-card>
        </v-col>
        <v-col cols="12" sm="4">
          <v-card variant="tonal" class="metric-card">
            <v-card-text>
              <div class="text-body-2">Refunds</div>
              <div class="text-h5 font-weight-bold" data-testid="home-refund-count">
                {{ numberFormatter.format(salesSummary.refundCount) }}
              </div>
            </v-card-text>
          </v-card>
        </v-col>
      </v-row>
      <v-skeleton-loader v-else type="article" data-testid="home-sales-loading" />
    </section>

    <section
      v-if="canViewInventory"
      class="home-section"
      aria-labelledby="attention-heading"
      data-testid="home-attention-section"
    >
      <div class="section-heading">
        <div>
          <h2 id="attention-heading" class="text-h6">Needs attention</h2>
          <p class="text-body-2 text-medium-emphasis mb-0">Inventory issues to review</p>
        </div>
      </div>
      <v-alert v-if="stockLoadFailed" type="warning" variant="tonal" density="compact">
        Inventory alerts could not be loaded.
      </v-alert>
      <v-card
        v-else-if="insufficientStockCount !== null"
        :to="insufficientStockCount > 0 ? '/admin/reports/inventory/insufficient-stock' : undefined"
        variant="outlined"
        class="attention-card"
        data-testid="home-insufficient-stock"
      >
        <v-card-text class="d-flex align-center ga-4">
          <v-avatar :color="insufficientStockCount > 0 ? 'warning' : 'success'" variant="tonal">
            <v-icon :icon="insufficientStockCount > 0 ? 'mdi-alert-outline' : 'mdi-check'" />
          </v-avatar>
          <div class="flex-grow-1">
            <div class="font-weight-medium">Insufficient stock</div>
            <div class="text-body-2 text-medium-emphasis">
              {{ insufficientStockCount > 0
                ? `${numberFormatter.format(insufficientStockCount)} items need review`
                : 'No items currently flagged' }}
            </div>
          </div>
          <v-icon v-if="insufficientStockCount > 0" icon="mdi-chevron-right" />
        </v-card-text>
      </v-card>
      <v-skeleton-loader v-else type="list-item-avatar-two-line" data-testid="home-stock-loading" />
    </section>

    <section class="home-section" aria-labelledby="actions-heading">
      <div class="section-heading">
        <div>
          <h2 id="actions-heading" class="text-h6">Quick actions</h2>
          <p class="text-body-2 text-medium-emphasis mb-0">Jump straight into common tasks</p>
        </div>
      </div>
      <v-row v-if="quickActions.length" dense>
        <v-col v-for="action in quickActions" :key="action.id" cols="12" sm="6" lg="4">
          <v-card
            :to="action.to"
            variant="outlined"
            class="quick-action-card h-100"
            :data-testid="`home-action-${action.id}`"
          >
            <v-card-text class="d-flex align-center ga-3">
              <v-avatar color="primary" variant="tonal">
                <v-icon :icon="action.icon" />
              </v-avatar>
              <div>
                <div class="font-weight-medium">{{ action.title }}</div>
                <div class="text-body-2 text-medium-emphasis">{{ action.description }}</div>
              </div>
              <v-spacer />
              <v-icon icon="mdi-chevron-right" color="medium-emphasis" />
            </v-card-text>
          </v-card>
        </v-col>
      </v-row>
      <v-alert v-else type="info" variant="tonal">
        No quick actions are available for this account.
      </v-alert>
    </section>
  </main>
</template>

<style scoped>
.home-page {
  max-width: 1280px;
  margin: 0 auto;
}

.home-header,
.section-heading {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
}

.home-header {
  margin-bottom: 28px;
}

.home-section {
  margin-bottom: 28px;
}

.section-heading {
  margin-bottom: 12px;
}

.metric-card,
.attention-card,
.quick-action-card {
  border-radius: 12px;
}

.quick-action-card {
  transition: border-color 120ms ease, transform 120ms ease;
}

.quick-action-card:hover {
  border-color: rgb(var(--v-theme-primary));
  transform: translateY(-1px);
}
</style>
