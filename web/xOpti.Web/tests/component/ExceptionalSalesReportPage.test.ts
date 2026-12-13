import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import ExceptionalSalesReportPage from '@/features/reports/ExceptionalSalesReportPage.vue'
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
    if (url.includes('/exceptional-sales/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''ExceptionalSales.xlsx" } })
    }
    if (url.includes('/exceptional-sales?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      pctBelow: 30,
      pctAbove: 80,
      rows: [
        { rowKind: 'detail', sortOrder: '000001', invoiceNumber: 'RC00191305',
          date: '2019-12-01', staffCode: '106', orderNumber: 'SA160148',
          customerName: 'CHRISTIANNE NG', particulars: '30712249/JOHNSON & JOHNSON',
          sku: '30712249', units: 4, salesAmount: 380, costAmounts: 269,
          margin: 111, marginPct: 29.21 },
        { rowKind: 'detail', sortOrder: '000002', invoiceNumber: 'RC00191306',
          date: '2019-12-01', staffCode: '106', orderNumber: 'SA356411',
          customerName: 'BIK WAN KWOK MA', particulars: '50002348/JEAN LOUIS',
          sku: '50002348', units: 1, salesAmount: 80, costAmounts: 125,
          margin: -45, marginPct: -56.25 },
      ],
      recordsPrinted: 2,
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

describe('ExceptionalSalesReportPage', () => {
  it('shows ISO dates and the default margin thresholds', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(ExceptionalSalesReportPage, {
      path: '/admin/reports/sales/exceptional-sales-report',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="exceptional-sales-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="exceptional-sales-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    expect((wrapper.get('[data-testid="exceptional-sales-pct-below"] input')
      .element as HTMLInputElement).value).toBe('30')
    expect((wrapper.get('[data-testid="exceptional-sales-pct-above"] input')
      .element as HTMLInputElement).value).toBe('80')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('Margin %')
    expect(headers).toContain('Particular')
    expect(wrapper.text()).toContain('2019-12-01')
    expect(wrapper.text()).toContain('30712249/JOHNSON & JOHNSON')
    expect(wrapper.text()).toContain('29.21')
    expect(wrapper.text()).toContain('(56.25)')
    expect(calls.some((call) => call.url.includes('/exceptional-sales?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31')
      && call.url.includes('pctBelow=30')
      && call.url.includes('pctAbove=80'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates and thresholds to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(ExceptionalSalesReportPage, {
      path: '/admin/reports/sales/exceptional-sales-report',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="exceptional-sales-date-to"] input').setValue('2021-06-30')
    await wrapper.get('[data-testid="exceptional-sales-date-from"] input').setValue('2021-06-01')
    await wrapper.get('[data-testid="exceptional-sales-pct-above"] input').setValue('90')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/exceptional-sales?')
      && call.url.includes('dateFrom=2021-06-01')
      && call.url.includes('dateTo=2021-06-30')
      && call.url.includes('pctAbove=90'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.exceptional-sales-report.filters') ?? '{}'))
      .toEqual({ dateFrom: '2021-06-01', dateTo: '2021-06-30', pctBelow: 30, pctAbove: 90 })

    await wrapper.get('[data-testid="exceptional-sales-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/exceptional-sales/export?')
      && call.url.includes('dateFrom=2021-06-01')
      && call.url.includes('pctAbove=90'))).toBe(true)
    expect(wrapper.get('[data-testid="exceptional-sales-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
