import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import OrdersByOrderNoPage from '@/features/reports/OrdersByOrderNoPage.vue'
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
    if (url.includes('/orders-by-order-no/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''OrdersNo.xlsx" } })
    }
    if (url.includes('/orders-by-order-no?')) return json({
      txNumberFrom: 'SA160170',
      txNumberTo: 'SA160180',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', orderNumber: 'SA160170',
          date: '2019-11-29', staffCode: '103',
          particulars: '30591233/CIBA VISION', skus: ['30591233'],
          depositMethod: '', invoiceNumber: 'RC00191549',
          orderAmount: 0, depositReceived: 0, balanceDue: 0, salesAmount: 150, salesDeposit: 0 },
        { rowKind: 'total', sortOrder: '000002', orderNumber: '',
          date: '', staffCode: '', particulars: 'Grand Total', skus: [],
          depositMethod: '', invoiceNumber: '',
          orderAmount: 0, depositReceived: 0, balanceDue: 0, salesAmount: 150, salesDeposit: 0 },
      ],
      totalOrderAmount: 0,
      totalDepositReceived: 0,
      totalBalanceDue: 0,
      totalSalesAmount: 150,
      totalSalesDeposit: 0,
      orderCount: 1,
      voidCount: 0,
      averageGrossSalesPerOrder: 150,
      grossSalesTotal: 150,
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

describe('OrdersByOrderNoPage', () => {
  it('shows the sample order-number range', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(OrdersByOrderNoPage, {
      path: '/admin/reports/sales/orders-by-order-no',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    // Numeric part only; the "SA" prefix is shown separately (legacy form).
    expect((wrapper.get('[data-testid="orders-by-order-no-from"] input')
      .element as HTMLInputElement).value).toBe('160170')
    expect((wrapper.get('[data-testid="orders-by-order-no-to"] input')
      .element as HTMLInputElement).value).toBe('160180')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('Deposit + Sales')
    expect(headers).toContain('Deposit Only')
    expect(wrapper.text()).toContain('SA160170')
    expect(wrapper.text()).toContain('2019-11-29')
    expect(wrapper.get('[data-testid="orders-by-order-no-sku-30591233-000001"]').text())
      .toBe('30591233')
    expect(wrapper.text()).toContain('RC00191549')
    expect(wrapper.text()).toContain('Grand Total')
    // Record count excludes the Grand Total row (1 order, not 2 rows).
    expect(wrapper.text()).toContain('1 records')
    expect(calls.some((call) => call.url.includes('/orders-by-order-no?')
      && call.url.includes('txNumberFrom=SA160170')
      && call.url.includes('txNumberTo=SA160180'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected range to the report and export without rewriting while typing', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(OrdersByOrderNoPage, {
      path: '/admin/reports/sales/orders-by-order-no',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="orders-by-order-no-to"] input').setValue('91000009')
    await wrapper.get('[data-testid="orders-by-order-no-from"] input').setValue('91000001')
    await flushPromises()
    expect((wrapper.get('[data-testid="orders-by-order-no-from"] input')
      .element as HTMLInputElement).value).toBe('91000001')
    expect(calls.some((call) => call.url.includes('txNumberFrom=SA91000001'))).toBe(false)
    await new Promise((resolve) => setTimeout(resolve, 600))
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/orders-by-order-no?')
      && call.url.includes('txNumberFrom=SA91000001')
      && call.url.includes('txNumberTo=SA91000009'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.sales.orders-by-order-no.filters') ?? '{}'))
      .toEqual({ txNumberFrom: '91000001', txNumberTo: '91000009' })

    await wrapper.get('[data-testid="orders-by-order-no-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/orders-by-order-no/export?')
      && call.url.includes('txNumberFrom=SA91000001'))).toBe(true)
    expect(wrapper.get('[data-testid="orders-by-order-no-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
