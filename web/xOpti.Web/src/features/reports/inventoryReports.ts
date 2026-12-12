import type { GridColumn } from '@/components/grid/DataGridPanel.vue'

export interface InventoryReportDefinition {
  /** Stable route id appended to /admin/reports/inventory/. */
  id: string
  /** Exact legacy Report > Inventory menu label. */
  label: string
  title: string
  subtitle: string
  defaultSortKey: string
  columns: readonly GridColumn[]
}

export const INVENTORY_REPORTS: readonly InventoryReportDefinition[] = [
  {
    id: 'insufficient-stock',
    label: 'Insufficient Stock Listing',
    title: 'Insufficient Stock Listing',
    subtitle: 'Inventory items whose open sales orders exceed the quantity on hand.',
    defaultSortKey: 'sku',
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
      { key: 'qtyOnHand', title: 'On Hand', align: 'end' },
      { key: 'qtySaleOrder', title: 'On Order', align: 'end' },
      { key: 'insufficient', title: 'Insufficient', align: 'end' },
    ],
  },
  {
    id: 'inventory-ledger',
    label: 'Inventory Ledger',
    title: 'Inventory Ledger',
    subtitle: 'SKU movements and running on-hand balances, with optional balance and received-date filters.',
    defaultSortKey: 'sku',
    columns: [
      { key: 'sku', title: 'SKU No.' },
      { key: 'departmentName', title: 'Department' },
      { key: 'className', title: 'Class' },
      { key: 'categoryName', title: 'Category' },
      { key: 'supplierName', title: 'Supplier' },
      { key: 'brandDescription', title: 'Brand' },
      { key: 'model', title: 'Model' },
      { key: 'color', title: 'Color' },
      { key: 'size', title: 'Size' },
      { key: 'materialDescription', title: 'Material' },
      { key: 'qtyOnHand', title: 'On Hand', align: 'end' },
      { key: 'averageCost', title: 'Average Cost', align: 'end' },
      { key: 'currentValue', title: 'C/D Amounts', align: 'end' },
      { key: 'reorderLevel', title: 'Re-order Level', align: 'end' },
      { key: 'reorderQty', title: 'Re-order Qty', align: 'end' },
      { key: 'saleOrderQty', title: 'Sale-order Qty', align: 'end' },
      { key: 'holdQty', title: 'Hold Qty', align: 'end' },
      { key: 'lastIssued', title: 'Last Sales Date' },
      { key: 'lastReceived', title: 'Last Received Date' },
    ],
  },
  {
    id: 'inventory-listing-by-lsp',
    label: 'Inventory Listing (By LSP)',
    title: 'Inventory Listing (By LSP)',
    subtitle: 'On-hand stock with least selling prices, with optional balance and received-date filters.',
    defaultSortKey: 'sku',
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
      { key: 'lastReceived', title: 'LR Date' },
      { key: 'qtyOnHand', title: 'Quantity', align: 'end' },
      { key: 'unitLsp', title: 'Unit LSP', align: 'end' },
      { key: 'totalLsp', title: 'Total LSP', align: 'end' },
    ],
  },
  {
    id: 'inventory-listing-short',
    label: 'Inventory Listing (Short)',
    title: 'Inventory Listing (Short)',
    subtitle: 'On-hand stock with average cost, extended cost and optical measurements, with optional balance and received-date filters.',
    defaultSortKey: 'brand',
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
      { key: 'lastReceived', title: 'LR Date' },
      { key: 'qtyOnHand', title: 'Quantity', align: 'end' },
      { key: 'unitCost', title: 'Unit Cost', align: 'end' },
      { key: 'totalCost', title: 'Total Cost', align: 'end' },
    ],
  },
  {
    id: 'inventory-on-hand-summary',
    label: 'Inventory On Hand Summary',
    title: 'Inventory On Hand Summary',
    subtitle: 'Department-by-class stock quantities and values across all sales departments.',
    defaultSortKey: 'departmentName',
    columns: [
      { key: 'departmentName', title: 'Department' },
      { key: 'measure', title: 'Measure' },
      { key: 'total', title: 'Total', align: 'end' },
    ],
  },
  {
    id: 'inventory-special-on-hand',
    label: 'Inventory Special On Hand Analysis',
    title: 'Inventory Special On Hand Analysis',
    subtitle: 'Frame and sunglasses stock analysis by category and brand.',
    defaultSortKey: 'rowName',
    columns: [
      { key: 'rowName', title: 'Total' },
      { key: 'measure', title: 'Measure' },
      { key: 'total', title: 'Total', align: 'end' },
    ],
  },
  {
    id: 'inventory-special-purchase',
    label: 'Inventory Special Purchase Analysis',
    title: 'Inventory Special Purchase Analysis',
    subtitle: 'Frame and sunglasses purchases by category and brand for a selected date range.',
    defaultSortKey: 'rowName',
    columns: [
      { key: 'rowName', title: 'Total' },
      { key: 'measure', title: 'Measure' },
      { key: 'total', title: 'Total', align: 'end' },
    ],
  },
  {
    id: 'restocking-report',
    label: 'Re-stocking Report',
    title: 'Re-stocking Report',
    subtitle: 'Refunded items returned to stock, grouped by date.',
    defaultSortKey: 'sortOrder',
    columns: [
      { key: 'number', title: 'Number' },
      { key: 'date', title: 'Date' },
      { key: 'staffCode', title: 'Staff Code' },
      { key: 'invoiceNumber', title: 'Invoice Number' },
      { key: 'customer', title: 'Customer' },
      { key: 'particular', title: 'Particular' },
      { key: 'quantity', title: 'Quantity', align: 'end' },
      { key: 'unitCost', title: 'Unit Cost', align: 'end' },
      { key: 'costAmounts', title: 'Cost Amounts', align: 'end' },
    ],
  },
  {
    id: 'sales-by-category',
    label: 'Sales by Category',
    title: 'Sales by Category',
    subtitle: 'Monthly sold quantity, sales, cost and margin by goods and services category.',
    defaultSortKey: 'sortOrder',
    columns: [
      { key: 'goodsAndServices', title: 'Goods and Services' },
      { key: 'quantity', title: 'Sold Quantity', align: 'end' },
      { key: 'sales', title: 'Sales', align: 'end' },
      { key: 'cost', title: 'Cost', align: 'end' },
      { key: 'margin', title: 'Margin', align: 'end' },
      { key: 'grossMarginPercent', title: '% in Gross Margin', align: 'end' },
    ],
  },
  {
    id: 'slow-movement-inventory-listing',
    label: 'Slow Movement Inventory Listing',
    title: 'Slow Movement Inventory Listing',
    subtitle: 'Inventory with no sale on or after the period cutoff, based on last sale date.',
    defaultSortKey: 'departmentName',
    columns: [
      { key: 'sku', title: 'SKU No.' },
      { key: 'lastIssued', title: 'LSaleDate' },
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
      { key: 'qtyOnHand', title: 'Quantity', align: 'end' },
      { key: 'unitCost', title: 'Unit Cost', align: 'end' },
      { key: 'totalCost', title: 'Total Cost', align: 'end' },
    ],
  },
  {
    id: 'stock-adjustment',
    label: 'Stock Adjustment',
    title: 'Stock Adjustment',
    subtitle: 'Stock adjustment quantities and amounts for a selected date range.',
    defaultSortKey: 'sortOrder',
    columns: [
      { key: 'sku', title: 'SKU No.' },
      { key: 'date', title: 'Date' },
      { key: 'adjustmentNumber', title: 'Adjustment Number' },
      { key: 'referenceNumber', title: 'Reference Number' },
      { key: 'staffCode', title: 'Staff Code' },
      { key: 'particulars', title: 'Particulars' },
      { key: 'particular', title: 'Particular' },
      { key: 'quantity', title: 'Quantity', align: 'end' },
      { key: 'amount', title: 'Amount', align: 'end' },
    ],
  },
]

export const DEFAULT_INVENTORY_REPORT = INVENTORY_REPORTS[0]!

export function inventoryReportById(id: string): InventoryReportDefinition | undefined {
  return INVENTORY_REPORTS.find((report) => report.id === id)
}

export function inventoryReportByLabel(label: string): InventoryReportDefinition | undefined {
  return INVENTORY_REPORTS.find((report) => report.label === label)
}

export function inventoryReportPath(report: InventoryReportDefinition): string {
  return `/admin/reports/inventory/${report.id}`
}
