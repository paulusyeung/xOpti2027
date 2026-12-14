import type { InventoryReportDefinition } from './inventoryReports'

export const COST_MARGIN_GOODS_SOLD_REPORT: InventoryReportDefinition = {
  id: 'cost-margin-goods-sold',
  label: 'Cost and Margin of Goods Sold',
  title: 'Cost and Margin of Goods Sold',
  subtitle: 'Sales amounts, total cost and gross margin by department, class and category.',
  defaultSortKey: 'departmentName',
  columns: [
    { key: 'sku', title: 'SKU No.' },
    { key: 'departmentName', title: 'Department' },
    { key: 'className', title: 'Class' },
    { key: 'categoryName', title: 'Category' },
    { key: 'brandCode', title: 'Brand' },
    { key: 'model', title: 'Model' },
    { key: 'supplierName', title: 'Supplier' },
    { key: 'color', title: 'Color' },
    { key: 'size', title: 'Size' },
    { key: 'materialDescription', title: 'Material' },
    { key: 'diameter', title: 'Diameter', align: 'end' },
    { key: 'sphere', title: 'Sp.', align: 'end' },
    { key: 'cylinder', title: 'Cy.', align: 'end' },
    { key: 'baseCurve', title: 'B.C.', align: 'end' },
    { key: 'quantity', title: 'Quantity', align: 'end' },
    { key: 'salesAmount', title: 'Sales Amounts', align: 'end' },
    { key: 'totalCost', title: 'Total Cost', align: 'end' },
    { key: 'grossMargin', title: 'Gross Margin', align: 'end' },
    { key: 'percentInTotalSales', title: '% in Total Sales', align: 'end' },
  ],
}

export const COST_MARGIN_GOODS_SOLD_PATH = '/admin/reports/sales/cost-margin-goods-sold'

export function costMarginGoodsSoldReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === COST_MARGIN_GOODS_SOLD_REPORT.id ? COST_MARGIN_GOODS_SOLD_REPORT : undefined
}

export const DAILY_CASH_RECEIPTS_REPORT: InventoryReportDefinition = {
  id: 'daily-cash-receipts',
  label: 'Daily Cash Receipts',
  title: 'Daily Cash Receipts',
  subtitle: 'Daily cash sales, deposits and balances received for a selected date range.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'date', title: 'Date' },
    { key: 'invoiceNumber', title: 'Invoice Number' },
    { key: 'orderNumber', title: 'Order Number' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'particulars', title: 'Particulars' },
    { key: 'sales', title: 'Sales', align: 'end' },
    { key: 'gst', title: 'GST', align: 'end' },
    { key: 'pst', title: 'PST', align: 'end' },
    { key: 'grossSales', title: 'Gross Sales', align: 'end' },
    { key: 'depositToSales', title: 'Deposit to Sales', align: 'end' },
    { key: 'balanceReceived', title: 'Balance Received', align: 'end' },
    { key: 'depositReceived', title: 'Deposit Received', align: 'end' },
    { key: 'rowTotal', title: 'Total', align: 'end' },
  ],
}

export const DAILY_CASH_RECEIPTS_PATH = '/admin/reports/sales/daily-cash-receipts'

export function dailyCashReceiptsReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === DAILY_CASH_RECEIPTS_REPORT.id ? DAILY_CASH_RECEIPTS_REPORT : undefined
}

export const EXCEPTIONAL_SALES_REPORT: InventoryReportDefinition = {
  id: 'exceptional-sales-report',
  label: 'Exceptional Sales Report',
  title: 'Exceptional Sales Report',
  subtitle: 'Sales lines with gross margin below or above the selected percentages for a selected date range.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'invoiceNumber', title: 'Invoice Number' },
    { key: 'date', title: 'Date' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'orderNumber', title: 'Order Number' },
    { key: 'customerName', title: 'Customer' },
    { key: 'particulars', title: 'Particular' },
    { key: 'units', title: 'Units', align: 'end' },
    { key: 'salesAmount', title: 'Sales Amount', align: 'end' },
    { key: 'costAmounts', title: 'Cost Amounts', align: 'end' },
    { key: 'margin', title: 'Margin', align: 'end' },
    { key: 'marginPct', title: 'Margin %', align: 'end' },
  ],
}

export const EXCEPTIONAL_SALES_PATH = '/admin/reports/sales/exceptional-sales-report'

export function exceptionalSalesReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === EXCEPTIONAL_SALES_REPORT.id ? EXCEPTIONAL_SALES_REPORT : undefined
}

export const INVOICE_LIST_BY_DATE_REPORT: InventoryReportDefinition = {
  id: 'invoice-list-by-date',
  label: 'Invoice List (By Date)',
  title: 'Invoice List (By Date)',
  subtitle: 'Retail invoices by date with sales, tax, deposit and payment received.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'invoiceNumber', title: 'Invoice Number' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'orderNumber', title: 'Order Number' },
    { key: 'particulars', title: 'Particular' },
    { key: 'salesAmount', title: 'Sales Amount', align: 'end' },
    { key: 'gst', title: 'GST', align: 'end' },
    { key: 'pst', title: 'PST', align: 'end' },
    { key: 'grossSales', title: 'Gross Sales', align: 'end' },
    { key: 'depositToSales', title: 'Deposit To Sales', align: 'end' },
    { key: 'paymentReceived', title: 'Payment Received', align: 'end' },
  ],
}

export const INVOICE_LIST_BY_DATE_PATH = '/admin/reports/sales/invoice-list-by-date'

export function invoiceListByDateReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === INVOICE_LIST_BY_DATE_REPORT.id ? INVOICE_LIST_BY_DATE_REPORT : undefined
}

export const INVOICE_LIST_BY_INVOICE_NO_REPORT: InventoryReportDefinition = {
  id: 'invoice-list-by-invoice-no',
  label: 'Invoice List (By Invoice No.)',
  title: 'Invoice List (By Invoice No.)',
  subtitle: 'Retail invoices in an invoice-number range with sales, tax, deposit and payment received.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'invoiceNumber', title: 'Invoice Number' },
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'orderNumber', title: 'Order Number' },
    { key: 'particulars', title: 'Particular' },
    { key: 'salesAmount', title: 'Sales Amount', align: 'end' },
    { key: 'gst', title: 'GST', align: 'end' },
    { key: 'pst', title: 'PST', align: 'end' },
    { key: 'grossSales', title: 'Gross Sales', align: 'end' },
    { key: 'depositToSales', title: 'Deposit To Sales', align: 'end' },
    { key: 'paymentReceived', title: 'Payment Received', align: 'end' },
  ],
}

export const INVOICE_LIST_BY_INVOICE_NO_PATH = '/admin/reports/sales/invoice-list-by-invoice-no'

export function invoiceListByInvoiceNoReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === INVOICE_LIST_BY_INVOICE_NO_REPORT.id ? INVOICE_LIST_BY_INVOICE_NO_REPORT : undefined
}

export const ORDERS_BY_DATE_REPORT: InventoryReportDefinition = {
  id: 'orders-by-date',
  label: 'Orders Report (By Date)',
  title: 'Orders Report (By Date)',
  subtitle: 'Orders in progress and transferred to sales, with deposits and balances due.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'orderNumber', title: 'Order Number' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'particulars', title: 'Particular' },
    { key: 'depositMethod', title: 'Deposit Method' },
    { key: 'orderAmount', title: 'Order Amount', align: 'end' },
    { key: 'depositReceived', title: 'Deposit Received', align: 'end' },
    { key: 'balanceDue', title: 'Balance Due', align: 'end' },
    { key: 'invoiceNumber', title: 'Invoice Number' },
    { key: 'salesAmount', title: 'Deposit + Sales', align: 'end' },
    { key: 'salesDeposit', title: 'Deposit Only', align: 'end' },
  ],
}

export const ORDERS_BY_DATE_PATH = '/admin/reports/sales/orders-by-date'

export function ordersByDateReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === ORDERS_BY_DATE_REPORT.id ? ORDERS_BY_DATE_REPORT : undefined
}

export const ORDERS_BY_ORDER_NO_REPORT: InventoryReportDefinition = {
  id: 'orders-by-order-no',
  label: 'Orders Report (By Order No.)',
  title: 'Orders Report (By Order No.)',
  subtitle: 'Orders in progress and transferred to sales in an order-number range, with deposits and balances due.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'orderNumber', title: 'Order Number' },
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'particulars', title: 'Particular' },
    { key: 'depositMethod', title: 'Deposit Method' },
    { key: 'orderAmount', title: 'Order Amount', align: 'end' },
    { key: 'depositReceived', title: 'Deposit Received', align: 'end' },
    { key: 'balanceDue', title: 'Balance Due', align: 'end' },
    { key: 'invoiceNumber', title: 'Invoice Number' },
    { key: 'salesAmount', title: 'Deposit + Sales', align: 'end' },
    { key: 'salesDeposit', title: 'Deposit Only', align: 'end' },
  ],
}

export const ORDERS_BY_ORDER_NO_PATH = '/admin/reports/sales/orders-by-order-no'

export function ordersByOrderNoReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === ORDERS_BY_ORDER_NO_REPORT.id ? ORDERS_BY_ORDER_NO_REPORT : undefined
}

export const OUTSTANDING_ORDERS_REPORT: InventoryReportDefinition = {
  id: 'outstanding-orders-on-hand',
  label: 'Outstanding Orders on hand',
  title: 'Outstanding Orders on hand',
  subtitle: 'Confirmed orders still outstanding, with customer contact details and balances due.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'orderNumber', title: 'Order No' },
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'particulars', title: 'Particular' },
    { key: 'customerName', title: 'Customer Name' },
    { key: 'homePhone', title: 'Home Phone' },
    { key: 'officePhone', title: 'Office Phone' },
    { key: 'depositMethod', title: 'Deposit Method' },
    { key: 'grossSales', title: 'Gross Sales', align: 'end' },
    { key: 'depositReceived', title: 'Deposit Received', align: 'end' },
    { key: 'balanceDue', title: 'Balance Due', align: 'end' },
  ],
}

export const OUTSTANDING_ORDERS_PATH = '/admin/reports/sales/outstanding-orders-on-hand'

export function outstandingOrdersReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === OUTSTANDING_ORDERS_REPORT.id ? OUTSTANDING_ORDERS_REPORT : undefined
}

export const RECEIPTS_REPORT: InventoryReportDefinition = {
  id: 'receipts-report',
  label: 'Receipts Report',
  title: 'Receipts Report',
  subtitle: 'Deposits and balances received by date and payment method.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'orderNumber', title: 'Order Number' },
    { key: 'invoiceNumber', title: 'Invoice Number' },
    { key: 'particulars', title: 'Particulars' },
    { key: 'depositToSales', title: 'Deposit To Sales', align: 'end' },
    { key: 'balanceReceived', title: 'Balance Received', align: 'end' },
    { key: 'depositReceived', title: 'Deposit Received', align: 'end' },
    { key: 'rowTotal', title: 'Total', align: 'end' },
  ],
}

export const RECEIPTS_REPORT_PATH = '/admin/reports/sales/receipts-report'

export function receiptsReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === RECEIPTS_REPORT.id ? RECEIPTS_REPORT : undefined
}

export const SALES_RETURN_JOURNAL_REPORT: InventoryReportDefinition = {
  id: 'sales-return-journal',
  label: 'Sales Return Journal',
  title: 'Sales Return Journal',
  subtitle: 'Void orders and refund invoices by date, with refunds and advance deposits.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'returnNumber', title: 'Return Number' },
    { key: 'referenceNumber', title: 'Reference Number' },
    { key: 'particulars', title: 'Particulars' },
    { key: 'sales', title: 'Sales', align: 'end' },
    { key: 'gst', title: 'GST', align: 'end' },
    { key: 'pst', title: 'PST', align: 'end' },
    { key: 'grossSales', title: 'Gross Sales', align: 'end' },
    { key: 'depositToSales', title: 'Deposit To Sales', align: 'end' },
    { key: 'refundSales', title: 'Refund Sales', align: 'end' },
    { key: 'advancedDeposit', title: 'Advanced Deposit', align: 'end' },
  ],
}

export const SALES_RETURN_JOURNAL_PATH = '/admin/reports/sales/sales-return-journal'

export function salesReturnJournalReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === SALES_RETURN_JOURNAL_REPORT.id ? SALES_RETURN_JOURNAL_REPORT : undefined
}

export const SALES_REPORT: InventoryReportDefinition = {
  id: 'sales-report',
  label: 'Sales Report',
  title: 'Sales Report',
  subtitle: 'Invoices and refunds against them by date, with deposits and payments received.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'invoiceNumber', title: 'Invoice Number' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'orderNumber', title: 'Order Number' },
    { key: 'particulars', title: 'Particular' },
    { key: 'salesAmount', title: 'Sales Amount', align: 'end' },
    { key: 'gst', title: 'GST', align: 'end' },
    { key: 'pst', title: 'PST', align: 'end' },
    { key: 'grossSales', title: 'Gross Sales', align: 'end' },
    { key: 'depositToSales', title: 'Deposit To Sales', align: 'end' },
    { key: 'paymentReceived', title: 'Payment Received', align: 'end' },
  ],
}

export const SALES_REPORT_PATH = '/admin/reports/sales/sales-report'

export function salesReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === SALES_REPORT.id ? SALES_REPORT : undefined
}
