import type { GridColumn } from '@/components/grid/DataGridPanel.vue'

export interface CustomerReportDefinition {
  /** Stable route id appended to /admin/reports/customers/. */
  id: string
  /** Exact legacy Report > Customer menu label. */
  label: string
  /** API report kind. */
  kind: string
  title: string
  subtitle: string
  filter: 'days' | 'general' | 'none'
  defaultSortKey: string
  columns: readonly GridColumn[]
}

const standardColumns: readonly GridColumn[] = [
  { key: 'customerId', title: 'Customer No.' },
  { key: 'vipCard', title: 'VIP Card' },
  { key: 'netPurchase', title: 'Year-to-date Purchase Amounts', align: 'end' },
  { key: 'name', title: 'Name' },
  { key: 'address', title: 'Address' },
  { key: 'homePhone', title: 'Home' },
  { key: 'officePhone', title: 'Office' },
  { key: 'joinDate', title: 'JoinDate' },
  { key: 'lastPurchase', title: 'Purchased Last On' },
]

const generalColumns: readonly GridColumn[] = [
  { key: 'customerId', title: 'Customer No.' },
  { key: 'country', title: 'Country' },
  { key: 'birthday', title: 'Birthday' },
  { key: 'name', title: 'Name' },
  { key: 'joinDate', title: 'JoinDate' },
  { key: 'address', title: 'Address' },
  { key: 'lastPurchase', title: 'Last Purchase' },
  { key: 'purchaseAmount', title: 'Purchase Amount', align: 'end' },
  { key: 'refundAmount', title: 'Refund Amount', align: 'end' },
  { key: 'markdownSave', title: 'Markdown Save', align: 'end' },
  { key: 'couponSave', title: 'Coupon Save', align: 'end' },
  { key: 'homePhone', title: 'Home' },
  { key: 'officePhone', title: 'Office' },
  { key: 'vipCard', title: 'Card No' },
  { key: 'vipDiscountPct', title: 'Disc %', align: 'end' },
  { key: 'insuranceDate', title: 'Insurance Date' },
  { key: 'prescriptionReminder', title: 'Prescription Reminder', sortable: false },
]

export const CUSTOMER_REPORTS: readonly CustomerReportDefinition[] = [
  {
    id: 'birthday-reminder',
    label: 'Birthday Reminder',
    kind: 'BirthdayReminder',
    title: 'Birthday Reminder',
    subtitle: 'Birthdays between the selected months, with the legacy zero-purchase option.',
    filter: 'days',
    defaultSortKey: 'birthday',
    columns: [
      { key: 'customerId', title: 'Customer No.' },
      { key: 'vipCard', title: 'VIP Card' },
      { key: 'netPurchase', title: 'Year-to-date Purchase Amounts', align: 'end' },
      { key: 'name', title: 'Name' },
      { key: 'birthday', title: 'Birthday' },
      { key: 'address', title: 'Address' },
      { key: 'homePhone', title: 'Home' },
      { key: 'officePhone', title: 'Office' },
      { key: 'joinDate', title: 'JoinDate' },
      { key: 'lastPurchase', title: 'Purchased Last On' },
    ],
  },
  {
    id: 'customer-listing-active',
    label: 'Customer Listing (Active)',
    kind: 'CustomerListingActive',
    title: 'Customer Listing (Active)',
    subtitle: 'Customers who purchased within the selected number of days.',
    filter: 'days',
    defaultSortKey: 'name',
    columns: standardColumns,
  },
  {
    id: 'customer-listing-general',
    label: 'Customer Listing (General)',
    kind: 'CustomerListingGeneral',
    title: 'Customer Listing (General)',
    subtitle: 'All customers, optionally narrowed to one home country and last name.',
    filter: 'general',
    defaultSortKey: 'name',
    columns: generalColumns,
  },
  {
    id: 'customer-listing-inactive',
    label: 'Customer Listing (Inactive)',
    kind: 'CustomerListingInactive',
    title: 'Customer Listing (Inactive)',
    subtitle: 'Customers whose last purchase is older than the selected number of days.',
    filter: 'days',
    defaultSortKey: 'name',
    columns: standardColumns,
  },
  {
    id: 'insurance-reminder',
    label: 'Insurance Reminder',
    kind: 'InsuranceReminder',
    title: 'Insurance Reminder',
    subtitle: 'Insurance policies that have matured, grouped by maturity month.',
    filter: 'days',
    defaultSortKey: 'insuranceDate',
    columns: [
      ...standardColumns.slice(0, -1),
      { key: 'lastPurchase', title: 'Purchased Last On' },
      { key: 'insuranceDate', title: 'Insurance Date' },
    ],
  },
  {
    id: 'prescription-reminder',
    label: 'Prescription Reminder',
    kind: 'PrescriptionReminder',
    title: 'Prescription Reminder',
    subtitle: 'Outstanding orders that lack prescription details.',
    filter: 'none',
    defaultSortKey: 'name',
    columns: standardColumns,
  },
  {
    id: 'vip-listing-inactive',
    label: 'VIP Listing (Inactive)',
    kind: 'VipListingInactive',
    title: 'VIP Listing (Inactive)',
    subtitle: 'VIP customers whose last purchase is older than the selected number of days.',
    filter: 'days',
    defaultSortKey: 'name',
    columns: standardColumns,
  },
]

export const DEFAULT_CUSTOMER_REPORT = CUSTOMER_REPORTS[0]!

export function customerReportById(id: string): CustomerReportDefinition | undefined {
  return CUSTOMER_REPORTS.find((report) => report.id === id)
}

export function customerReportByLabel(label: string): CustomerReportDefinition | undefined {
  return CUSTOMER_REPORTS.find((report) => report.label === label)
}

export function customerReportPath(report: CustomerReportDefinition): string {
  return `/admin/reports/customers/${report.id}`
}
