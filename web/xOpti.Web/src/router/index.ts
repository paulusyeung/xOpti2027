import { createRouter, createWebHistory, type RouteRecordRaw, type Router, type RouterHistory } from 'vue-router'
import { getRuntimeConfig } from '@/runtime/config'
import { useSessionStore } from '@/stores/session'
import { useShellStore } from '@/stores/shell'
import { isFeatureEnabled, isMenuAccessAllowedForPath } from './nav'
import { REFERENCE_PAGES, referencePath } from './referencePages'
import { CUSTOMER_REPORTS, customerReportPath } from '@/features/reports/customerReports'
import { INVENTORY_REPORTS, inventoryReportPath } from '@/features/reports/inventoryReports'
import {
  COST_MARGIN_GOODS_SOLD_PATH,
  COST_MARGIN_GOODS_SOLD_REPORT,
  DAILY_CASH_RECEIPTS_PATH,
  DAILY_CASH_RECEIPTS_REPORT,
  EXCEPTIONAL_SALES_PATH,
  EXCEPTIONAL_SALES_REPORT,
  INVOICE_LIST_BY_DATE_PATH,
  INVOICE_LIST_BY_DATE_REPORT,
  INVOICE_LIST_BY_INVOICE_NO_PATH,
  INVOICE_LIST_BY_INVOICE_NO_REPORT,
  ORDERS_BY_DATE_PATH,
  ORDERS_BY_DATE_REPORT,
  ORDERS_BY_ORDER_NO_PATH,
  ORDERS_BY_ORDER_NO_REPORT,
  OUTSTANDING_ORDERS_PATH,
  OUTSTANDING_ORDERS_REPORT,
  RECEIPTS_REPORT,
  RECEIPTS_REPORT_PATH,
  SALES_RETURN_JOURNAL_PATH,
  SALES_RETURN_JOURNAL_REPORT,
  SALES_REPORT,
  SALES_REPORT_PATH,
} from '@/features/reports/salesReports'
import {
  WHOLESALES_SUMMARY_BY_DATE_PATH,
  WHOLESALES_SUMMARY_BY_DATE_REPORT,
  WHOLESALES_SUMMARY_BY_NO_PATH,
  WHOLESALES_SUMMARY_BY_NO_REPORT,
} from '@/features/reports/wholesaleReports'
import { PermissionNames } from '@/security/permissions'

const referenceAdminPage = () => import('@/features/admin/ReferenceAdminPage.vue')
const customerReportPage = () => import('@/features/reports/CustomerReportPage.vue')
const inventoryReportPage = () => import('@/features/reports/InsufficientStockReportPage.vue')
const inventoryLedgerPage = () => import('@/features/reports/InventoryLedgerPage.vue')
const inventoryLspPage = () => import('@/features/reports/InventoryLspReportPage.vue')
const inventoryShortPage = () => import('@/features/reports/InventoryShortReportPage.vue')
const inventoryOnHandSummaryPage = () => import('@/features/reports/InventoryOnHandSummaryPage.vue')
const inventorySpecialOnHandPage = () => import('@/features/reports/InventorySpecialOnHandPage.vue')
const inventorySpecialPurchasePage = () => import('@/features/reports/InventorySpecialPurchasePage.vue')
const restockingReportPage = () => import('@/features/reports/RestockingReportPage.vue')
const salesByCategoryPage = () => import('@/features/reports/SalesByCategoryPage.vue')
const slowMovementReportPage = () => import('@/features/reports/SlowMovementReportPage.vue')
const stockAdjustmentListingPage = () => import('@/features/reports/StockAdjustmentListingPage.vue')
const stockReceivedListingPage = () => import('@/features/reports/StockReceivedListingPage.vue')
const stockReceivedBySupplierPage = () => import('@/features/reports/StockReceivedBySupplierPage.vue')
const stockRejectedListingPage = () => import('@/features/reports/StockRejectedListingPage.vue')
const costMarginGoodsSoldPage = () => import('@/features/reports/CostMarginGoodsSoldPage.vue')
const dailyCashReceiptsPage = () => import('@/features/reports/DailyCashReceiptsPage.vue')
const exceptionalSalesPage = () => import('@/features/reports/ExceptionalSalesReportPage.vue')
const invoiceListByDatePage = () => import('@/features/reports/InvoiceListByDatePage.vue')
const invoiceListByInvoiceNoPage = () => import('@/features/reports/InvoiceListByInvoiceNoPage.vue')
const ordersByDatePage = () => import('@/features/reports/OrdersByDatePage.vue')
const ordersByOrderNoPage = () => import('@/features/reports/OrdersByOrderNoPage.vue')
const outstandingOrdersPage = () => import('@/features/reports/OutstandingOrdersPage.vue')
const receiptsReportPage = () => import('@/features/reports/ReceiptsReportPage.vue')
const salesReturnJournalPage = () => import('@/features/reports/SalesReturnJournalPage.vue')
const salesReportPage = () => import('@/features/reports/SalesReportPage.vue')
const wholesalesSummaryByDatePage = () =>
  import('@/features/reports/WholesalesSummaryByDatePage.vue')
const wholesalesSummaryByNoPage = () =>
  import('@/features/reports/WholesalesSummaryByNoPage.vue')

declare module 'vue-router' {
  interface RouteMeta {
    /** Reachable without a session (sign-in only). */
    public?: boolean
    /** Permission claim required to open the route. */
    permission?: string
    /** Deployment feature that must be enabled for the route to exist. */
    feature?: 'analytics'
    title?: string
    /** Report > Customer/Inventory listing rendered by a shared report page. */
    reportId?: string
  }
}

export const routes: RouteRecordRaw[] = [
  {
    path: '/sign-in',
    name: 'sign-in',
    component: () => import('@/pages/SignInPage.vue'),
    meta: { public: true, title: 'Sign in' },
  },
  {
    path: '/',
    name: 'home',
    component: () => import('@/pages/HomePage.vue'),
    meta: { title: 'Home' },
  },
  {
    path: '/analytics',
    name: 'analytics',
    component: () => import('@/features/analytics/AnalyticsPage.vue'),
    meta: { permission: PermissionNames.ReportFinancial, feature: 'analytics', title: 'Analytics' },
  },
  {
    path: '/admin/olap/sales-by-cost',
    name: 'olap-sales-by-cost',
    component: () => import('@/features/analytics/SalesByCostPage.vue'),
    meta: { permission: PermissionNames.ReportFinancial, title: 'Sales by Cost' },
  },
  {
    path: '/admin/olap/sales-by-lsp',
    name: 'olap-sales-by-lsp',
    component: () => import('@/features/analytics/SalesByLspPage.vue'),
    meta: { permission: PermissionNames.ReportFinancial, title: 'Sales by LSP' },
  },
  {
    path: '/admin/olap/order-in-progress',
    name: 'olap-order-in-progress',
    component: () => import('@/features/analytics/OrderInProgressPage.vue'),
    meta: { permission: PermissionNames.ReportFinancial, title: 'Order In Progress' },
  },
  {
    path: '/admin/wholesale/returns',
    name: 'wholesale-returns',
    component: () => import('@/features/wholesale/WholesaleReturnPage.vue'),
    meta: { permission: PermissionNames.WholesaleInvoicePost, title: 'Wholesale returns' },
  },
  {
    path: '/admin/wholesale/invoices',
    name: 'wholesale-invoices',
    component: () => import('@/features/wholesale/WholesaleInvoicePage.vue'),
    meta: { permission: PermissionNames.WholesaleInvoicePost, title: 'Wholesale invoices' },
  },
  {
    path: '/admin/wholesale',
    name: 'wholesale',
    component: () => import('@/features/wholesale/WholesalePage.vue'),
    meta: { permission: PermissionNames.WholesaleInvoicePost, title: 'Wholesale' },
  },
  {
    path: '/admin/reports',
    name: 'reports',
    component: () => import('@/features/reports/ReportsPage.vue'),
    meta: { permission: PermissionNames.ReportFinancial, title: 'Reports' },
  },
  ...CUSTOMER_REPORTS.map((report) => ({
    path: customerReportPath(report),
    name: `customer-report-${report.id}`,
    component: customerReportPage,
    meta: {
      permission: PermissionNames.SalesOrderCreate,
      title: report.title,
      reportId: report.id,
    },
  })),
  ...INVENTORY_REPORTS.map((report) => ({
    path: inventoryReportPath(report),
    name: `inventory-report-${report.id}`,
    component: report.id === 'inventory-ledger' ? inventoryLedgerPage
      : report.id === 'inventory-listing-by-lsp' ? inventoryLspPage
      : report.id === 'inventory-listing-short' ? inventoryShortPage
      : report.id === 'inventory-on-hand-summary' ? inventoryOnHandSummaryPage
      : report.id === 'inventory-special-on-hand' ? inventorySpecialOnHandPage
      : report.id === 'inventory-special-purchase' ? inventorySpecialPurchasePage
      : report.id === 'restocking-report' ? restockingReportPage
      : report.id === 'sales-by-category' ? salesByCategoryPage
      : report.id === 'slow-movement-inventory-listing' ? slowMovementReportPage
      : report.id === 'stock-adjustment' ? stockAdjustmentListingPage
      : report.id === 'stock-received' ? stockReceivedListingPage
      : report.id === 'stock-received-by-supplier' ? stockReceivedBySupplierPage
      : report.id === 'stock-rejected' ? stockRejectedListingPage
      : inventoryReportPage,
    meta: {
      permission: report.id === 'sales-by-category'
        ? PermissionNames.ReportFinancial
        : PermissionNames.InventoryAdjust,
      title: report.title,
      reportId: report.id,
    },
  })),
  {
    path: COST_MARGIN_GOODS_SOLD_PATH,
    name: 'sales-report-cost-margin-goods-sold',
    component: costMarginGoodsSoldPage,
    meta: {
      permission: PermissionNames.CostView,
      title: COST_MARGIN_GOODS_SOLD_REPORT.title,
      reportId: COST_MARGIN_GOODS_SOLD_REPORT.id,
    },
  },
  {
    path: DAILY_CASH_RECEIPTS_PATH,
    name: 'sales-report-daily-cash-receipts',
    component: dailyCashReceiptsPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: DAILY_CASH_RECEIPTS_REPORT.title,
      reportId: DAILY_CASH_RECEIPTS_REPORT.id,
    },
  },
  {
    path: EXCEPTIONAL_SALES_PATH,
    name: 'sales-report-exceptional-sales-report',
    component: exceptionalSalesPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: EXCEPTIONAL_SALES_REPORT.title,
      reportId: EXCEPTIONAL_SALES_REPORT.id,
    },
  },
  {
    path: INVOICE_LIST_BY_DATE_PATH,
    name: 'sales-report-invoice-list-by-date',
    component: invoiceListByDatePage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: INVOICE_LIST_BY_DATE_REPORT.title,
      reportId: INVOICE_LIST_BY_DATE_REPORT.id,
    },
  },
  {
    path: INVOICE_LIST_BY_INVOICE_NO_PATH,
    name: 'sales-report-invoice-list-by-invoice-no',
    component: invoiceListByInvoiceNoPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: INVOICE_LIST_BY_INVOICE_NO_REPORT.title,
      reportId: INVOICE_LIST_BY_INVOICE_NO_REPORT.id,
    },
  },
  {
    path: ORDERS_BY_DATE_PATH,
    name: 'sales-report-orders-by-date',
    component: ordersByDatePage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: ORDERS_BY_DATE_REPORT.title,
      reportId: ORDERS_BY_DATE_REPORT.id,
    },
  },
  {
    path: ORDERS_BY_ORDER_NO_PATH,
    name: 'sales-report-orders-by-order-no',
    component: ordersByOrderNoPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: ORDERS_BY_ORDER_NO_REPORT.title,
      reportId: ORDERS_BY_ORDER_NO_REPORT.id,
    },
  },
  {
    path: OUTSTANDING_ORDERS_PATH,
    name: 'sales-report-outstanding-orders-on-hand',
    component: outstandingOrdersPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: OUTSTANDING_ORDERS_REPORT.title,
      reportId: OUTSTANDING_ORDERS_REPORT.id,
    },
  },
  {
    path: RECEIPTS_REPORT_PATH,
    name: 'sales-report-receipts-report',
    component: receiptsReportPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: RECEIPTS_REPORT.title,
      reportId: RECEIPTS_REPORT.id,
    },
  },
  {
    path: SALES_RETURN_JOURNAL_PATH,
    name: 'sales-report-sales-return-journal',
    component: salesReturnJournalPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: SALES_RETURN_JOURNAL_REPORT.title,
      reportId: SALES_RETURN_JOURNAL_REPORT.id,
    },
  },
  {
    path: SALES_REPORT_PATH,
    name: 'sales-report-sales-report',
    component: salesReportPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: SALES_REPORT.title,
      reportId: SALES_REPORT.id,
    },
  },
  {
    path: WHOLESALES_SUMMARY_BY_DATE_PATH,
    name: 'wholesale-wholesales-summary-by-date',
    component: wholesalesSummaryByDatePage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: WHOLESALES_SUMMARY_BY_DATE_REPORT.title,
      reportId: WHOLESALES_SUMMARY_BY_DATE_REPORT.id,
    },
  },
  {
    path: WHOLESALES_SUMMARY_BY_NO_PATH,
    name: 'wholesale-wholesales-summary-by-no',
    component: wholesalesSummaryByNoPage,
    meta: {
      permission: PermissionNames.ReportFinancial,
      title: WHOLESALES_SUMMARY_BY_NO_REPORT.title,
      reportId: WHOLESALES_SUMMARY_BY_NO_REPORT.id,
    },
  },
  {
    path: '/admin/reports/employees',
    name: 'employee-report',
    component: () => import('@/features/reports/EmployeeReportPage.vue'),
    meta: { permission: PermissionNames.MasterDataMaintain, title: 'Employee Listing' },
  },
  {
    path: '/admin/claims',
    name: 'claims',
    component: () => import('@/features/claims/ClaimsPage.vue'),
    meta: { permission: PermissionNames.ReportFinancial, title: 'Claims' },
  },
  {
    path: '/admin/order-planner',
    name: 'order-planner',
    component: () => import('@/features/orders/OrderPlannerPage.vue'),
    meta: { permission: PermissionNames.SalesOrderCreate, title: 'Order planner' },
  },
  {
    path: '/admin/optical',
    name: 'optical-orders',
    component: () => import('@/features/optical/OpticalOrderPage.vue'),
    meta: { permission: PermissionNames.SalesOrderCreate, title: 'Optical orders' },
  },
  {
    path: '/admin/prescriptions',
    name: 'prescriptions',
    component: () => import('@/features/prescriptions/PrescriptionPage.vue'),
    meta: { permission: PermissionNames.PrescriptionView, title: 'Prescriptions' },
  },
  {
    path: '/admin/customers',
    name: 'customer-directory',
    component: () => import('@/features/customers/CustomerInfoPage.vue'),
    meta: { permission: PermissionNames.SalesOrderCreate, title: 'Customers' },
  },
  {
    path: '/admin/coding/customers',
    name: 'customer-coding',
    component: () => import('@/features/customers/CustomerCodingPage.vue'),
    meta: { permission: PermissionNames.SalesOrderCreate, title: 'Customer coding' },
  },
  {
    path: '/admin/pos',
    name: 'pos-order-entry',
    component: () => import('@/features/pos/OrderEntryPage.vue'),
    meta: { permission: PermissionNames.SalesOrderCreate, title: 'POS' },
  },
  {
    path: '/admin/pos/sale',
    name: 'pos-sale',
    component: () => import('@/features/pos/RetailSalePage.vue'),
    meta: { permission: PermissionNames.SalesInvoicePost, title: 'POS sale' },
  },
  {
    path: '/admin/pos/refund',
    name: 'pos-refund',
    component: () => import('@/features/pos/RetailRefundPage.vue'),
    meta: { permission: PermissionNames.SalesInvoicePost, title: 'POS refund' },
  },
  {
    path: '/admin/pos/cash',
    name: 'pos-daily-closing',
    component: () => import('@/features/pos/DailyClosingPage.vue'),
    meta: { permission: PermissionNames.ReportFinancial, title: 'Daily Closing' },
  },
  {
    path: '/admin/pos/cash-management',
    name: 'pos-cash-management',
    component: () => import('@/features/pos/CashManagementPage.vue'),
    meta: { permission: PermissionNames.SalesInvoicePost, title: 'Cash drawer' },
  },
  {
    path: '/admin/staff',
    name: 'staff-admin',
    component: () => import('@/features/admin/StaffAdminPage.vue'),
    meta: { permission: PermissionNames.MasterDataMaintain, title: 'Staff' },
  },
  {
    path: '/admin/security',
    name: 'admin-security',
    component: () => import('@/features/admin/SecurityPage.vue'),
    meta: { permission: PermissionNames.MasterDataMaintain, title: 'Security' },
  },
  {
    path: '/admin/special-reports',
    name: 'special-reports',
    component: () => import('@/features/admin/SpecialReportsPage.vue'),
    meta: { permission: PermissionNames.ReportFinancial, title: 'Special Report' },
  },
  {
    path: '/admin/reference',
    redirect: referencePath(REFERENCE_PAGES[0]!),
  },
  ...REFERENCE_PAGES.map((page) => ({
    path: referencePath(page),
    name: `reference-${page.id}`,
    component: referenceAdminPage,
    meta: {
      permission: PermissionNames.MasterDataMaintain,
      title: page.title,
    },
  })),
  {
    path: '/admin/catalogue',
    name: 'catalogue-admin',
    component: () => import('@/features/admin/SkuInfoPage.vue'),
    meta: { permission: PermissionNames.InventoryAdjust, title: 'SKU Info' },
  },
  {
    path: '/admin/import',
    name: 'import-admin',
    component: () => import('@/features/admin/ImportPage.vue'),
    meta: { permission: PermissionNames.MasterDataMaintain, title: 'Import' },
  },
  {
    path: '/admin/coding/inventory',
    name: 'inventory-coding',
    component: () => import('@/features/admin/InventoryCodingPage.vue'),
    meta: { permission: PermissionNames.InventoryAdjust, title: 'Inventory coding' },
  },
  {
    path: '/admin/inventory',
    name: 'inventory-admin',
    component: () => import('@/features/admin/InventoryAdminPage.vue'),
    meta: { permission: PermissionNames.InventoryAdjust, title: 'Inventory' },
  },
  {
    path: '/admin/purchasing',
    name: 'purchasing-admin',
    component: () => import('@/features/admin/PurchasingPage.vue'),
    meta: { permission: PermissionNames.InventoryReceive, title: 'Purchasing' },
  },
  {
    path: '/admin/stock-received',
    name: 'stock-received',
    component: () => import('@/features/admin/StockReceivedPage.vue'),
    meta: { permission: PermissionNames.InventoryReceive, title: 'Stock Received' },
  },
  {
    path: '/admin/stock-rejected',
    name: 'stock-rejected',
    component: () => import('@/features/admin/StockRejectedPage.vue'),
    meta: { permission: PermissionNames.InventoryReceive, title: 'Stock Rejected' },
  },
  {
    path: '/admin/stock-adjustment',
    name: 'stock-adjustment',
    component: () => import('@/features/admin/StockAdjustmentPage.vue'),
    meta: { permission: PermissionNames.InventoryAdjust, title: 'Stock Adjustment' },
  },
  {
    path: '/admin/stock-ops',
    name: 'stock-ops',
    component: () => import('@/features/admin/StockOpsPage.vue'),
    meta: { permission: PermissionNames.InventoryAdjust, title: 'Stock ops' },
  },
  {
    path: '/admin/stock-take',
    name: 'stock-take',
    component: () => import('@/features/admin/StockTakePage.vue'),
    meta: { permission: PermissionNames.InventoryAdjust, title: 'Stock take' },
  },
  {
    path: '/admin/coding/suppliers',
    name: 'supplier-coding',
    component: () => import('@/features/admin/SupplierCodingPage.vue'),
    meta: { permission: PermissionNames.MasterDataMaintain, title: 'Supplier coding' },
  },
  {
    path: '/admin/supplier-activity',
    name: 'supplier-activity',
    component: () => import('@/features/admin/SupplierInfoPage.vue'),
    meta: { permission: PermissionNames.InventoryReceive, title: 'Supplier info' },
  },
  {
    path: '/forbidden',
    name: 'forbidden',
    component: () => import('@/pages/ForbiddenPage.vue'),
    meta: { title: 'Not permitted' },
  },
  {
    path: '/:pathMatch(.*)*',
    name: 'not-found',
    component: () => import('@/pages/NotFoundPage.vue'),
    meta: { title: 'Not found' },
  },
]

/** Accepts only same-origin application paths, to prevent open redirects. */
export function safeRedirect(value: unknown): string | null {
  if (typeof value !== 'string' || !value.startsWith('/') || value.startsWith('//') || value.startsWith('/\\')) {
    return null
  }
  return value
}

export function createAppRouter(history: RouterHistory = createWebHistory(import.meta.env.BASE_URL)): Router {
  const router = createRouter({ history, routes })

  router.beforeEach(async (to) => {
    const session = useSessionStore()

    if (session.status === 'unknown') {
      await session.restore()
    }

    if (to.meta.public) {
      if (session.isShellVisible && to.name === 'sign-in') {
        return { path: '/' }
      }
      return true
    }

    if (session.status === 'anonymous') {
      return { name: 'sign-in', query: { redirect: to.fullPath } }
    }

    // 'expired' keeps the current route mounted; the session dialog handles re-authentication.
    if (to.meta.feature && !isFeatureEnabled(to.meta.feature, getRuntimeConfig())) {
      return { path: '/' }
    }

    if (to.meta.permission && !session.hasPermission(to.meta.permission)) {
      return { path: '/forbidden' }
    }

    if (!isMenuAccessAllowedForPath(to.path, session.identity?.menuAccess)) {
      return { path: '/forbidden' }
    }

    return true
  })

  router.onError(recordNavigationError)

  return router
}

/** Remembers a lazy route whose module failed to load so the shell can offer a retry. */
export function recordNavigationError(error: unknown, to: { fullPath: string }): void {
  if (isChunkLoadError(error)) {
    useShellStore().setChunkError(to.fullPath)
  }
}

/** Matches the messages browsers raise when a dynamically imported module cannot be fetched. */
export function isChunkLoadError(error: unknown): boolean {
  const message = error instanceof Error ? error.message : String(error)
  return /Failed to fetch dynamically imported module|Importing a module script failed|error loading dynamically imported module|ChunkLoadError/i.test(
    message,
  )
}
