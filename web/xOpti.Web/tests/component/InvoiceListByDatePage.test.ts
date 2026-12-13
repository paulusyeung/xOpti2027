import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InvoiceListByDatePage from '@/features/reports/InvoiceListByDatePage.vue'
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
    if (url.includes('/invoice-list-by-date/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''InvoiceList.xlsx" } })
    }
    if (url.includes('/invoice-list-by-date?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-01', invoiceNumber: 'RC00191305',
          staffCode: '106', orderNumber: 'SA160148',
          particulars: '30712249/JOHNSON & JOHNSON', skus: ['30712249'],
          salesAmount: 380, gst: 0, pst: 0, grossSales: 380, depositToSales: 0, paymentReceived: 380 },
        { rowKind: 'daily', sortOrder: '000002', date: '2019-12-01', invoiceNumber: '',
          staffCode: '', orderNumber: '', particulars: '', skus: [],
          salesAmount: 380, gst: 0, pst: 0, grossSales: 380, depositToSales: 0, paymentReceived: 380 },
        { rowKind: 'total', sortOrder: '000003', date: '', invoiceNumber: '',
          staffCode: '', orderNumber: '', particulars: 'Grand Total', skus: [],
          salesAmount: 380, gst: 0, pst: 0, grossSales: 380, depositToSales: 0, paymentReceived: 380 },
      ],
      totalSalesAmount: 380,
      totalGst: 0,
      totalPst: 0,
      totalGrossSales: 380,
      totalDepositToSales: 0,
      totalPaymentReceived: 380,
      invoiceCount: 1,
      refundCount: 0,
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

describe('InvoiceListByDatePage', () => {
  it('shows ISO dates with HST labelling for the default period', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InvoiceListByDatePage, {
      path: '/admin/reports/sales/invoice-list-by-date',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="invoice-list-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="invoice-list-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('HST')
    expect(headers).not.toContain('PST')
    expect(wrapper.text()).toContain('2019-12-01')
    expect(wrapper.text()).toContain('RC00191305')
    expect(wrapper.text()).toContain('30712249/JOHNSON & JOHNSON')
    expect(wrapper.get('[data-testid="invoice-list-sku-30712249-000001"]').text())
      .toBe('30712249')
    expect(wrapper.text()).toContain('Grand Total')
    expect(calls.some((call) => call.url.includes('/invoice-list-by-date?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InvoiceListByDatePage, {
      path: '/admin/reports/sales/invoice-list-by-date',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="invoice-list-date-to"] input').setValue('2021-06-30')
    await wrapper.get('[data-testid="invoice-list-date-from"] input').setValue('2021-06-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/invoice-list-by-date?')
      && call.url.includes('dateFrom=2021-06-01')
      && call.url.includes('dateTo=2021-06-30'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.invoice-list-by-date.filters') ?? '{}'))
      .toEqual({ dateFrom: '2021-06-01', dateTo: '2021-06-30' })

    await wrapper.get('[data-testid="invoice-list-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/invoice-list-by-date/export?')
      && call.url.includes('dateFrom=2021-06-01'))).toBe(true)
    expect(wrapper.get('[data-testid="invoice-list-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
