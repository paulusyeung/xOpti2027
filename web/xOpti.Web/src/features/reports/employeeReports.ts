import type { GridColumn } from '@/components/grid/DataGridPanel.vue'

/** Columns in the same order as the legacy Employee Listing Crystal report. */
export const EMPLOYEE_REPORT_COLUMNS: readonly GridColumn[] = [
  { key: 'code', title: 'Code' },
  { key: 'jobTitle', title: 'JobTitle' },
  { key: 'hired', title: 'Hired' },
  { key: 'name', title: 'Name' },
  { key: 'initial', title: 'Initial' },
  { key: 'status', title: 'Status' },
  { key: 'sex', title: 'Sex' },
  { key: 'maritalStatus', title: 'Marital Status' },
  { key: 'level', title: 'Level' },
  { key: 'birthday', title: 'Birthday' },
  { key: 'sin', title: 'SIN' },
  { key: 'salary', title: 'Salary' },
  { key: 'address', title: 'Address' },
  { key: 'pay', title: 'Pay' },
  { key: 'homePhone', title: 'Home Phone' },
  { key: 'homeFax', title: 'Home Fax' },
  { key: 'salaryBasic', title: 'Salary Basic', align: 'end' },
  { key: 'bankAccount', title: 'Bank Account' },
  { key: 'commissionRate', title: 'Commission Rate' },
  { key: 'commissionBonus', title: 'Commission Bonus' },
  { key: 'leaved', title: 'Leaved' },
]
