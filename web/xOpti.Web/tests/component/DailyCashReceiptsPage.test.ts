import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import DailyCashReceiptsPage from '@/features/reports/DailyCashReceiptsPage.vue'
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
    if (url.includes('/daily-cash-receipts/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''DailyCash.xlsx" } })
    }
    if (url.includes('/daily-cash-receipts?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'paymentMethod', sortOrder: '000001', date: '', invoiceNumber: '',
          orderNumber: '', staffCode: '', particulars: 'Cash',
          sales: 0, gst: 0, pst: 0, grossSales: 0, depositToSales: 0,
          balanceReceived: 0, depositReceived: 0, rowTotal: 0 },
        { rowKind: 'detail', sortOrder: '000002', date: '2019-12-01', invoiceNumber: '* RC001',
          orderNumber: 'SA001', staffCode: '106', particulars: 'Split payment of 1/2',
          sales: 100, gst: 13, pst: 0, grossSales: 113, depositToSales: 0,
          balanceReceived: 50, depositReceived: 0, rowTotal: 50 },
        { rowKind: 'paymentMethodTotal', sortOrder: '000003', date: '', invoiceNumber: '',
          orderNumber: '', staffCode: '', particulars: 'Cash',
          sales: 100, gst: 13, pst: 0, grossSales: 113, depositToSales: 0,
          balanceReceived: 50, depositReceived: 0, rowTotal: 50 },
        { rowKind: 'daily', sortOrder: '000004', date: '2019-12-01', invoiceNumber: '',
          orderNumber: '', staffCode: '', particulars: '',
          sales: 100, gst: 13, pst: 0, grossSales: 113, depositToSales: 0,
          balanceReceived: 50, depositReceived: 0, rowTotal: 50 },
        { rowKind: 'total', sortOrder: '000005', date: '', invoiceNumber: '',
          orderNumber: '', staffCode: '', particulars: 'Grand Total',
          sales: 100, gst: 13, pst: 0, grossSales: 113, depositToSales: 0,
          balanceReceived: 50, depositReceived: 0, rowTotal: 50 },
      ],
      totalSales: 100,
      totalGst: 13,
      totalPst: 0,
      totalGrossSales: 113,
      totalDepositToSales: 0,
      totalBalanceReceived: 50,
      totalDepositReceived: 0,
      totalRow: 50,
      netSales: 100,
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

describe('DailyCashReceiptsPage', () => {
  it('shows ISO dates with HST labelling for the default period', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(DailyCashReceiptsPage, {
      path: '/admin/reports/sales/daily-cash-receipts',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="daily-cash-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="daily-cash-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('HST')
    expect(headers).not.toContain('PST')
    expect(wrapper.text()).toContain('2019-12-01')
    expect(wrapper.text()).toContain('Split payment of 1/2')
    expect(wrapper.text()).toContain('Grand Total')
    expect(calls.some((call) => call.url.includes('/daily-cash-receipts?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(DailyCashReceiptsPage, {
      path: '/admin/reports/sales/daily-cash-receipts',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="daily-cash-date-to"] input').setValue('2021-06-30')
    await wrapper.get('[data-testid="daily-cash-date-from"] input').setValue('2021-06-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/daily-cash-receipts?')
      && call.url.includes('dateFrom=2021-06-01')
      && call.url.includes('dateTo=2021-06-30'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.daily-cash-receipts.filters') ?? '{}'))
      .toEqual({ dateFrom: '2021-06-01', dateTo: '2021-06-30' })

    await wrapper.get('[data-testid="daily-cash-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/daily-cash-receipts/export?')
      && call.url.includes('dateFrom=2021-06-01'))).toBe(true)
    expect(wrapper.get('[data-testid="daily-cash-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
