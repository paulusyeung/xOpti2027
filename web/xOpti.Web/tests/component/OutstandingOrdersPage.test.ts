import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import OutstandingOrdersPage from '@/features/reports/OutstandingOrdersPage.vue'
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
    if (url.includes('/outstanding-orders/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Outstanding.xlsx" } })
    }
    if (url.includes('/outstanding-orders?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', orderNumber: 'SA356585',
          date: '2019-12-01', particulars: '00000002/CREDIT', skus: ['00000002'],
          customerName: 'SYLVIA XIU HUI, CHANG', homePhone: '1-604-7161320', officePhone: '',
          depositMethod: 'MC', grossSales: 200, depositReceived: 200, balanceDue: 0 },
        { rowKind: 'total', sortOrder: '000002', orderNumber: '',
          date: '', particulars: 'Grand Total', skus: [],
          customerName: '', homePhone: '', officePhone: '',
          depositMethod: '', grossSales: 200, depositReceived: 200, balanceDue: 0 },
      ],
      totalGrossSales: 200,
      totalDepositReceived: 200,
      totalBalanceDue: 0,
      orderCount: 1,
      averageGrossSalesPerOrder: 200,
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

describe('OutstandingOrdersPage', () => {
  it('shows ISO dates with customer contact columns', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(OutstandingOrdersPage, {
      path: '/admin/reports/sales/outstanding-orders-on-hand',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="outstanding-orders-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="outstanding-orders-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('Customer Name')
    expect(headers).toContain('Home Phone')
    expect(headers).toContain('Office Phone')
    expect(wrapper.text()).toContain('SA356585')
    expect(wrapper.text()).toContain('2019-12-01')
    expect(wrapper.text()).toContain('SYLVIA XIU HUI, CHANG')
    expect(wrapper.text()).toContain('1-604-7161320')
    expect(wrapper.get('[data-testid="outstanding-orders-sku-00000002-000001"]').text())
      .toBe('00000002')
    expect(wrapper.text()).toContain('Grand Total')
    // Record count excludes the Grand Total row (1 order, not 2 rows).
    expect(wrapper.text()).toContain('1 records')
    expect(calls.some((call) => call.url.includes('/outstanding-orders?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(OutstandingOrdersPage, {
      path: '/admin/reports/sales/outstanding-orders-on-hand',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="outstanding-orders-date-to"] input').setValue('2024-06-30')
    await wrapper.get('[data-testid="outstanding-orders-date-from"] input').setValue('2024-06-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/outstanding-orders?')
      && call.url.includes('dateFrom=2024-06-01')
      && call.url.includes('dateTo=2024-06-30'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.outstanding-orders-on-hand.filters') ?? '{}'))
      .toEqual({ dateFrom: '2024-06-01', dateTo: '2024-06-30' })

    await wrapper.get('[data-testid="outstanding-orders-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/outstanding-orders/export?')
      && call.url.includes('dateFrom=2024-06-01'))).toBe(true)
    expect(wrapper.get('[data-testid="outstanding-orders-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
