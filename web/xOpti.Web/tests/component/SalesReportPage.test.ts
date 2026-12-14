import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SalesReportPage from '@/features/reports/SalesReportPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

interface Call { url: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = input instanceof Request ? input.url : String(input)
    calls.push({ url })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/sales-report/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Sales.xlsx" } })
    }
    if (url.includes('/sales-report?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-01', invoiceNumber: 'RC00191305',
          staffCode: '106', orderNumber: 'SA160148', particulars: '30712249/JOHNSON & JOHNSON',
          skus: ['30712249'],
          salesAmount: 380, gst: 0, pst: 0, grossSales: 380, depositToSales: 0, paymentReceived: 380 },
        { rowKind: 'detail', sortOrder: '000002', date: '2019-12-01',
          invoiceNumber: 'RC00184677,  Refund as per RS00028231',
          staffCode: '', orderNumber: '', particulars: '', skus: [],
          salesAmount: -178.57, gst: -21.43, pst: 0, grossSales: -200, depositToSales: 0,
          paymentReceived: -200 },
        { rowKind: 'dailyPerInvoice', sortOrder: '000003', date: '', invoiceNumber: '',
          staffCode: '', orderNumber: '', particulars: 'Per Invoice:', skus: [],
          salesAmount: 380, gst: 0, pst: 0, grossSales: 380, depositToSales: 0, paymentReceived: 380 },
        { rowKind: 'dailyRefund', sortOrder: '000004', date: '', invoiceNumber: '',
          staffCode: '', orderNumber: '', particulars: 'Minus Refund:', skus: [],
          salesAmount: -178.57, gst: -21.43, pst: 0, grossSales: -200, depositToSales: 0,
          paymentReceived: -200 },
        { rowKind: 'dailyActual', sortOrder: '000005', date: '2019-12-01', invoiceNumber: '',
          staffCode: '', orderNumber: '', particulars: 'Actual Amount:', skus: [],
          salesAmount: 201.43, gst: -21.43, pst: 0, grossSales: 180, depositToSales: 0,
          paymentReceived: 180 },
        { rowKind: 'total', sortOrder: '000006', date: '', invoiceNumber: '',
          staffCode: '', orderNumber: '', particulars: 'Grand Total: Per Invoice:', skus: [],
          salesAmount: 380, gst: 0, pst: 0, grossSales: 380, depositToSales: 0, paymentReceived: 380 },
        { rowKind: 'total', sortOrder: '000007', date: '', invoiceNumber: '',
          staffCode: '', orderNumber: '', particulars: 'Minus Refund:', skus: [],
          salesAmount: -178.57, gst: -21.43, pst: 0, grossSales: -200, depositToSales: 0,
          paymentReceived: -200 },
        { rowKind: 'total', sortOrder: '000008', date: '', invoiceNumber: '',
          staffCode: '', orderNumber: '', particulars: 'Actual Amount:', skus: [],
          salesAmount: 201.43, gst: -21.43, pst: 0, grossSales: 180, depositToSales: 0,
          paymentReceived: 180 },
      ],
      totalSalesAmount: 201.43,
      totalGst: -21.43,
      totalPst: 0,
      totalGrossSales: 180,
      totalDepositToSales: 0,
      totalPaymentReceived: 180,
      invoiceCount: 1,
      refundCount: 1,
      averageGrossSalesPerInvoice: 380,
    })
    return json({}, 404)
  }))
  return calls
}

function piniaWithFinancialReport() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager', permissions: [PermissionNames.ReportFinancial],
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  localStorage.clear()
})

describe('SalesReportPage', () => {
  it('shows ISO dates with HST labelling and the refund row', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SalesReportPage, {
      path: '/admin/reports/sales/sales-report',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="sales-report-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="sales-report-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('HST')
    expect(headers).not.toContain('PST')
    expect(wrapper.text()).toContain('RC00191305')
    expect(wrapper.text()).toContain('RC00184677,  Refund as per RS00028231')
    expect(wrapper.get('[data-testid="sales-report-sku-30712249-000001"]').text())
      .toBe('30712249')
    expect(wrapper.text()).toContain('Per Invoice:')
    expect(wrapper.text()).toContain('Minus Refund:')
    expect(wrapper.text()).toContain('Actual Amount:')
    expect(wrapper.text()).toContain('Grand Total: Per Invoice:')
    // Record count excludes the three Grand Total rows (5 rows shown).
    expect(wrapper.text()).toContain('5 records')
    expect(calls.some((call) => call.url.includes('/sales-report?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SalesReportPage, {
      path: '/admin/reports/sales/sales-report',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="sales-report-date-to"] input').setValue('2024-09-30')
    await wrapper.get('[data-testid="sales-report-date-from"] input').setValue('2024-09-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/sales-report?')
      && call.url.includes('dateFrom=2024-09-01')
      && call.url.includes('dateTo=2024-09-30'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.sales-report.filters') ?? '{}'))
      .toEqual({ dateFrom: '2024-09-01', dateTo: '2024-09-30' })

    await wrapper.get('[data-testid="sales-report-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/sales-report/export?')
      && call.url.includes('dateFrom=2024-09-01'))).toBe(true)
    expect(wrapper.get('[data-testid="sales-report-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
