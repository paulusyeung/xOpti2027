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
