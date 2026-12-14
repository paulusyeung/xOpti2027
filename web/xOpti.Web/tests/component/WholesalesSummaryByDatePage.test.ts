import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import WholesalesSummaryByDatePage from '@/features/reports/WholesalesSummaryByDatePage.vue'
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
    if (url.includes('/wholesales-summary-by-date/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition':
          "attachment; filename*=UTF-8''Wholesales%20Summary%20(By%20Date).xlsx" } })
    }
    if (url.includes('/wholesales-summary-by-date?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-19',
          wholesalesNumber: 'WC00000792',
          staffCode: '104', referenceNumber: '',
          particulars: '30882751/OAKLEY-OO9410 EVZERO SWIFT (A)-94100138',
          skus: ['30882751'],
          salesAmount: 102, totalTax: 0, freight: 0, totalAmount: 102 },
        { rowKind: 'detail', sortOrder: '000002', date: '2020-01-10',
          wholesalesNumber: 'WR00000052\n  * Return *',
          staffCode: '103', referenceNumber: '000000945',
          particulars: '30885042/DITA EYEWEAR-MACH-SIX ROSE GOLD-MED GRY',
          skus: ['30885042'],
          salesAmount: -520, totalTax: 0, freight: 0, totalAmount: -520 },
        { rowKind: 'daily', sortOrder: '000003', date: '2019-12-19', wholesalesNumber: '',
          staffCode: '', referenceNumber: '', particulars: '', skus: [],
          salesAmount: 102, totalTax: 0, freight: 0, totalAmount: 102 },
        { rowKind: 'daily', sortOrder: '000004', date: '2020-01-10', wholesalesNumber: '',
          staffCode: '', referenceNumber: '', particulars: '', skus: [],
          salesAmount: -520, totalTax: 0, freight: 0, totalAmount: -520 },
        { rowKind: 'total', sortOrder: '000005', date: '', wholesalesNumber: '',
          staffCode: '', referenceNumber: '', particulars: 'Grand Total:', skus: [],
          salesAmount: 300, totalTax: 0, freight: 31, totalAmount: 331 },
      ],
      totalSalesAmount: 300,
      totalTax: 0,
      totalFreight: 31,
      totalAmount: 331,
      invoiceCount: 4,
      refundCount: 1,
      averageGrossSalesPerInvoice: 82.75,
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

describe('WholesalesSummaryByDatePage', () => {
  it('shows ISO dates with tax and freight columns and the return row', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(WholesalesSummaryByDatePage, {
      path: '/admin/reports/wholesale/wholesales-summary-by-date',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="wholesales-summary-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="wholesales-summary-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('Wholesales Number')
    expect(headers).toContain('Total Tax')
    expect(headers).toContain('Freight')
    expect(headers).not.toContain('GST')
    expect(headers).not.toContain('HST')
    expect(wrapper.text()).toContain('WC00000792')
    expect(wrapper.text()).toContain('WR00000052')
    expect(wrapper.text()).toContain('* Return *')
    expect(wrapper.text()).toContain('000000945')
    expect(wrapper.get('[data-testid="wholesales-summary-sku-30882751-000001"]').text())
      .toBe('30882751')
    expect(wrapper.text()).toContain('Grand Total:')
    // Record count excludes the Grand Total row (4 rows shown).
    expect(wrapper.text()).toContain('4 records')
    expect(calls.some((call) => call.url.includes('/wholesales-summary-by-date?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(WholesalesSummaryByDatePage, {
      path: '/admin/reports/wholesale/wholesales-summary-by-date',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="wholesales-summary-date-to"] input').setValue('2024-10-31')
    await wrapper.get('[data-testid="wholesales-summary-date-from"] input').setValue('2024-10-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/wholesales-summary-by-date?')
      && call.url.includes('dateFrom=2024-10-01')
      && call.url.includes('dateTo=2024-10-31'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.wholesale.wholesales-summary-by-date.filters') ?? '{}'))
      .toEqual({ dateFrom: '2024-10-01', dateTo: '2024-10-31' })

    await wrapper.get('[data-testid="wholesales-summary-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/wholesales-summary-by-date/export?')
      && call.url.includes('dateFrom=2024-10-01'))).toBe(true)
    expect(wrapper.get('[data-testid="wholesales-summary-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
