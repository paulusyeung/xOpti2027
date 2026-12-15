import type { InventoryReportDefinition } from './inventoryReports'

export const WHOLESALES_SUMMARY_BY_DATE_REPORT: InventoryReportDefinition = {
  id: 'wholesales-summary-by-date',
  label: 'Wholesales Summary (By Date)',
  title: 'Wholesales Summary (By Date)',
  subtitle: 'Wholesale invoices and credit returns by date, with tax and freight.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'wholesalesNumber', title: 'Wholesales Number' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'referenceNumber', title: 'Reference Number' },
    { key: 'particulars', title: 'Particular' },
    { key: 'salesAmount', title: 'Sales Amount', align: 'end' },
    { key: 'totalTax', title: 'Total Tax', align: 'end' },
    { key: 'freight', title: 'Freight', align: 'end' },
    { key: 'totalAmount', title: 'Total Amount', align: 'end' },
  ],
}

export const WHOLESALES_SUMMARY_BY_DATE_PATH =
  '/admin/reports/wholesale/wholesales-summary-by-date'

export function wholesalesSummaryByDateReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === WHOLESALES_SUMMARY_BY_DATE_REPORT.id
    ? WHOLESALES_SUMMARY_BY_DATE_REPORT
    : undefined
}

export const WHOLESALES_SUMMARY_BY_NO_REPORT: InventoryReportDefinition = {
  id: 'wholesales-summary-by-no',
  label: 'Wholesales Summary (By No.)',
  title: 'Wholesales Summary (By No.)',
  subtitle: 'Wholesale invoices and credit returns by wholesales number range, with tax and freight.',
  defaultSortKey: 'sortOrder',
  columns: [
    { key: 'date', title: 'Date', width: '120px' },
    { key: 'wholesalesNumber', title: 'Wholesales Number' },
    { key: 'staffCode', title: 'Staff Code' },
    { key: 'referenceNumber', title: 'Reference Number' },
    { key: 'particulars', title: 'Particular' },
    { key: 'salesAmount', title: 'Sales Amount', align: 'end' },
    { key: 'totalTax', title: 'Total Tax', align: 'end' },
    { key: 'freight', title: 'Freight', align: 'end' },
    { key: 'totalAmount', title: 'Total Amount', align: 'end' },
  ],
}

export const WHOLESALES_SUMMARY_BY_NO_PATH =
  '/admin/reports/wholesale/wholesales-summary-by-no'

export function wholesalesSummaryByNoReportById(
  id: string,
): InventoryReportDefinition | undefined {
  return id === WHOLESALES_SUMMARY_BY_NO_REPORT.id
    ? WHOLESALES_SUMMARY_BY_NO_REPORT
    : undefined
}
