import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InvoiceListByInvoiceNoPage from '@/features/reports/InvoiceListByInvoiceNoPage.vue'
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
    if (url.includes('/invoice-list-by-invoice-no/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''InvoiceListNo.xlsx" } })
    }
    if (url.includes('/invoice-list-by-invoice-no?')) return json({
      txNumberFrom: 'RC00191305',
      txNumberTo: 'RC00191338',
      includePst: false,
      rows: [
        { rowKind: 'detail', sortOrder: '000001', invoiceNumber: 'RC00191305',
          date: '2019-12-01', staffCode: '106', orderNumber: 'SA160148',
          particulars: '30712249/JOHNSON & JOHNSON', skus: ['30712249'],
          salesAmount: 380, gst: 0, pst: 0, grossSales: 380, depositToSales: 0, paymentReceived: 380 },
        { rowKind: 'total', sortOrder: '000002', invoiceNumber: '',
          date: '', staffCode: '', orderNumber: '', particulars: 'Grand Total', skus: [],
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

describe('InvoiceListByInvoiceNoPage', () => {
  it('shows the sample invoice-number range with HST labelling', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InvoiceListByInvoiceNoPage, {
      path: '/admin/reports/sales/invoice-list-by-invoice-no',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    // Numeric part only; the "RC" prefix is shown separately (legacy form).
    expect((wrapper.get('[data-testid="invoice-list-by-invoice-no-from"] input')
      .element as HTMLInputElement).value).toBe('00191305')
    expect((wrapper.get('[data-testid="invoice-list-by-invoice-no-to"] input')
      .element as HTMLInputElement).value).toBe('00191338')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('HST')
    expect(headers).not.toContain('PST')
    expect(wrapper.text()).toContain('RC00191305')
    expect(wrapper.text()).toContain('2019-12-01')
    expect(wrapper.get('[data-testid="invoice-list-by-invoice-no-sku-30712249-000001"]').text())
      .toBe('30712249')
    expect(wrapper.text()).toContain('Grand Total')
    // Record count excludes the Grand Total row (1 invoice, not 2 rows).
    expect(wrapper.text()).toContain('1 records')
    expect(calls.some((call) => call.url.includes('/invoice-list-by-invoice-no?')
      && call.url.includes('txNumberFrom=RC00191305')
      && call.url.includes('txNumberTo=RC00191338'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected range to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InvoiceListByInvoiceNoPage, {
      path: '/admin/reports/sales/invoice-list-by-invoice-no',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="invoice-list-by-invoice-no-to"] input').setValue('90000009')
    await wrapper.get('[data-testid="invoice-list-by-invoice-no-from"] input').setValue('90000001')
    await flushPromises()
    // While typing, the value is not rewritten (no padding under the caret)
    // and no query fires until the debounce pause elapses.
    expect((wrapper.get('[data-testid="invoice-list-by-invoice-no-from"] input')
      .element as HTMLInputElement).value).toBe('90000001')
    expect(calls.some((call) => call.url.includes('txNumberFrom=RC90000001'))).toBe(false)
    await new Promise((resolve) => setTimeout(resolve, 600))
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/invoice-list-by-invoice-no?')
      && call.url.includes('txNumberFrom=RC90000001')
      && call.url.includes('txNumberTo=RC90000009'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.invoice-list-by-invoice-no.filters') ?? '{}'))
      .toEqual({ txNumberFrom: '90000001', txNumberTo: '90000009' })

    await wrapper.get('[data-testid="invoice-list-by-invoice-no-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/invoice-list-by-invoice-no/export?')
      && call.url.includes('txNumberFrom=RC90000001'))).toBe(true)
    expect(wrapper.get('[data-testid="invoice-list-by-invoice-no-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
