import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import ReceiptsReportPage from '@/features/reports/ReceiptsReportPage.vue'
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
    if (url.includes('/receipts/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Receipts.xlsx" } })
    }
    if (url.includes('/receipts?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-01', orderNumber: '* SA356583',
          invoiceNumber: 'RC00191322', particulars: ' ',
          depositToSales: 0, balanceReceived: 0, depositReceived: 140, rowTotal: 140 },
        { rowKind: 'paymentMethodTotal', sortOrder: '000002', date: '', orderNumber: '',
          invoiceNumber: '', particulars: 'Amex',
          depositToSales: 0, balanceReceived: 0, depositReceived: 140, rowTotal: 140 },
        { rowKind: 'daily', sortOrder: '000003', date: '2019-12-01', orderNumber: '',
          invoiceNumber: '', particulars: '',
          depositToSales: 0, balanceReceived: 0, depositReceived: 140, rowTotal: 140 },
        { rowKind: 'total', sortOrder: '000004', date: '', orderNumber: '',
          invoiceNumber: '', particulars: 'Grand Total',
          depositToSales: 0, balanceReceived: 0, depositReceived: 140, rowTotal: 140 },
      ],
      summaryRows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-01', depositMethod: 'Amex',
          originalTender: 140, equivalentAmounts: 140, changeAmounts: 0, netEquivalentTender: 140 },
        { rowKind: 'detail', sortOrder: '000002', date: '2019-12-01', depositMethod: 'MC',
          originalTender: 1930, equivalentAmounts: 1930, changeAmounts: -0.01, netEquivalentTender: 1929.99 },
        { rowKind: 'daily', sortOrder: '000003', date: '2019-12-01', depositMethod: 'Total',
          originalTender: 2070, equivalentAmounts: 2070, changeAmounts: -0.01, netEquivalentTender: 2069.99 },
        { rowKind: 'total', sortOrder: '000004', date: '', depositMethod: 'Total',
          originalTender: 2070, equivalentAmounts: 2070, changeAmounts: -0.01, netEquivalentTender: 2069.99 },
      ],
      totalDepositToSales: 0,
      totalBalanceReceived: 0,
      totalDepositReceived: 140,
      totalRow: 140,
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

describe('ReceiptsReportPage', () => {
  it('shows the detail tab with grouped receipts', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(ReceiptsReportPage, {
      path: '/admin/reports/sales/receipts-report',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="receipts-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="receipts-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('Deposit To Sales')
    expect(headers).toContain('Balance Received')
    expect(wrapper.text()).toContain('* SA356583')
    expect(wrapper.text()).toContain('RC00191322')
    expect(wrapper.text()).toContain('Amex')
    expect(wrapper.text()).toContain('Grand Total')
    // Record count excludes the Grand Total row (3 rows shown, not 4).
    expect(wrapper.text()).toContain('3 records')
    expect(calls.some((call) => call.url.includes('/receipts?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)

    // Summary tab: cross-tab matrix with dates as rows and payment
    // methods as columns (as in the Crystal sample, page 3).
    await wrapper.get('[data-testid="receipts-tab-summary"]').trigger('click')
    await flushPromises()
    await flushPromises()
    const summaryHeaders = wrapper.findAll('[data-testid="receipts-summary-grid"] thead th')
      .map((th) => th.text())
    expect(summaryHeaders).toContain('Amex')
    expect(summaryHeaders).toContain('MC')
    expect(summaryHeaders).toContain('Total')
    const summaryText = wrapper.get('[data-testid="receipts-summary-grid"]').text()
    expect(summaryText).toContain('1,930.00')
    expect(summaryText).toContain('-0.01')
    expect(summaryText).toContain('1,929.99')
    expect(summaryText).toContain('2,069.99')
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(ReceiptsReportPage, {
      path: '/admin/reports/sales/receipts-report',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="receipts-date-to"] input').setValue('2024-07-31')
    await wrapper.get('[data-testid="receipts-date-from"] input').setValue('2024-07-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/receipts?')
      && call.url.includes('dateFrom=2024-07-01')
      && call.url.includes('dateTo=2024-07-31'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.receipts-report.filters') ?? '{}'))
      .toEqual({ dateFrom: '2024-07-01', dateTo: '2024-07-31' })

    await wrapper.get('[data-testid="receipts-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/receipts/export?')
      && call.url.includes('dateFrom=2024-07-01'))).toBe(true)
    expect(wrapper.get('[data-testid="receipts-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
