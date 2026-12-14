import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SalesReturnJournalPage from '@/features/reports/SalesReturnJournalPage.vue'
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
    if (url.includes('/sales-return-journal/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Returns.xlsx" } })
    }
    if (url.includes('/sales-return-journal?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-01', staffCode: '241',
          returnNumber: 'RS00028232', referenceNumber: 'RC00184676', particulars: 'OVERDUE CREDIT',
          sales: -178.57, gst: -21.43, pst: 0, grossSales: -200, depositToSales: 0,
          refundSales: -200, advancedDeposit: 0 },
        { rowKind: 'daily', sortOrder: '000002', date: '2019-12-01', staffCode: '',
          returnNumber: '', referenceNumber: '', particulars: '',
          sales: -178.57, gst: -21.43, pst: 0, grossSales: -200, depositToSales: 0,
          refundSales: -200, advancedDeposit: 0 },
        { rowKind: 'total', sortOrder: '000003', date: '', staffCode: '',
          returnNumber: '', referenceNumber: '', particulars: 'Grand Total',
          sales: -178.57, gst: -21.43, pst: 0, grossSales: -200, depositToSales: 0,
          refundSales: -200, advancedDeposit: 0 },
      ],
      totalSales: -178.57,
      totalGst: -21.43,
      totalPst: 0,
      totalGrossSales: -200,
      totalDepositToSales: 0,
      totalRefundSales: -200,
      totalAdvancedDeposit: 0,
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

describe('SalesReturnJournalPage', () => {
  it('shows ISO dates with HST labelling for the default period', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SalesReturnJournalPage, {
      path: '/admin/reports/sales/sales-return-journal',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="sales-return-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="sales-return-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('HST')
    expect(headers).not.toContain('PST')
    expect(headers).toContain('Advanced Deposit')
    expect(wrapper.text()).toContain('RS00028232')
    expect(wrapper.text()).toContain('OVERDUE CREDIT')
    expect(wrapper.text()).toContain('-21.43')
    expect(wrapper.text()).toContain('Grand Total')
    // Record count excludes the Grand Total row (2 rows shown, not 3).
    expect(wrapper.text()).toContain('2 records')
    expect(calls.some((call) => call.url.includes('/sales-return-journal?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SalesReturnJournalPage, {
      path: '/admin/reports/sales/sales-return-journal',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="sales-return-date-to"] input').setValue('2024-08-31')
    await wrapper.get('[data-testid="sales-return-date-from"] input').setValue('2024-08-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/sales-return-journal?')
      && call.url.includes('dateFrom=2024-08-01')
      && call.url.includes('dateTo=2024-08-31'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.sales-return-journal.filters') ?? '{}'))
      .toEqual({ dateFrom: '2024-08-01', dateTo: '2024-08-31' })

    await wrapper.get('[data-testid="sales-return-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/sales-return-journal/export?')
      && call.url.includes('dateFrom=2024-08-01'))).toBe(true)
    expect(wrapper.get('[data-testid="sales-return-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
