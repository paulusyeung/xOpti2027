import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import OrdersByDatePage from '@/features/reports/OrdersByDatePage.vue'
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
    if (url.includes('/orders-by-date/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Orders.xlsx" } })
    }
    if (url.includes('/orders-by-date?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-01', orderNumber: 'SA160172',
          staffCode: '285', particulars: '30657625/JOHNSON & JOHNSON', skus: ['30657625'],
          depositMethod: '', invoiceNumber: 'RC00191438',
          orderAmount: 0, depositReceived: 0, balanceDue: 0, salesAmount: 220, salesDeposit: 0 },
        { rowKind: 'daily', sortOrder: '000002', date: '2019-12-01', orderNumber: '',
          staffCode: '', particulars: '', skus: [], depositMethod: '', invoiceNumber: '',
          orderAmount: 0, depositReceived: 0, balanceDue: 0, salesAmount: 220, salesDeposit: 0 },
        { rowKind: 'total', sortOrder: '000003', date: '', orderNumber: '',
          staffCode: '', particulars: 'Grand Total', skus: [], depositMethod: '', invoiceNumber: '',
          orderAmount: 0, depositReceived: 0, balanceDue: 0, salesAmount: 220, salesDeposit: 0 },
      ],
      totalOrderAmount: 0,
      totalDepositReceived: 0,
      totalBalanceDue: 0,
      totalSalesAmount: 220,
      totalSalesDeposit: 0,
      orderCount: 1,
      voidCount: 0,
      averageGrossSalesPerOrder: 220,
      grossSalesTotal: 220,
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

describe('OrdersByDatePage', () => {
  it('shows ISO dates and the transferred-to-sales columns', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(OrdersByDatePage, {
      path: '/admin/reports/sales/orders-by-date',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="orders-by-date-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="orders-by-date-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('Deposit + Sales')
    expect(headers).toContain('Deposit Only')
    expect(wrapper.text()).toContain('2019-12-01')
    expect(wrapper.text()).toContain('SA160172')
    expect(wrapper.get('[data-testid="orders-by-date-sku-30657625-000001"]').text())
      .toBe('30657625')
    expect(wrapper.text()).toContain('RC00191438')
    expect(wrapper.text()).toContain('Grand Total')
    // Record count excludes the Grand Total row only (daily row counts).
    expect(wrapper.text()).toContain('2 records')
    expect(calls.some((call) => call.url.includes('/orders-by-date?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(OrdersByDatePage, {
      path: '/admin/reports/sales/orders-by-date',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="orders-by-date-date-to"] input').setValue('2023-05-31')
    await wrapper.get('[data-testid="orders-by-date-date-from"] input').setValue('2023-05-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/orders-by-date?')
      && call.url.includes('dateFrom=2023-05-01')
      && call.url.includes('dateTo=2023-05-31'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.orders-by-date.filters') ?? '{}'))
      .toEqual({ dateFrom: '2023-05-01', dateTo: '2023-05-31' })

    await wrapper.get('[data-testid="orders-by-date-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/orders-by-date/export?')
      && call.url.includes('dateFrom=2023-05-01'))).toBe(true)
    expect(wrapper.get('[data-testid="orders-by-date-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
