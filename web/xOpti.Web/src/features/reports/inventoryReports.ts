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
