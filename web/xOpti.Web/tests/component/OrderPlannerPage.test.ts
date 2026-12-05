import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import OrderPlannerPage from '@/features/orders/OrderPlannerPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const orders = Array.from({ length: 60 }, (_, index) => ({
  orderNumber: index === 0 ? 'SA124198' : `SA${String(index).padStart(6, '0')}`,
  orderedOn: '2026-12-05T10:00:00Z',
  deliverOn: '2026-12-20T00:00:00Z',
  particular: '1 PAIR TRIAL LENS',
  orderAmount: 125.5,
  status: '1',
  statusText: 'Confirmed',
  staff: 'virginia cheung',
  customerName: 'LESLY CHEUNG',
  homePhone: '323 8652',
}))

interface Call { url: string; method: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    calls.push({ url, method })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/api/v1/sales/orders/planner')) return json(orders)
    return json({}, 404)
  }))
  return calls
}

function piniaWithSales() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager', permissions: [PermissionNames.SalesOrderCreate],
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('OrderPlannerPage', () => {
  it('shows the month calendar, status options and order grid with PDF links', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(OrderPlannerPage, {
      path: '/admin/order-planner',
      pinia: piniaWithSales(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Order Number', 'Ordered On', 'Deliver On', 'Particular', 'Order Amount',
      'Status', 'Staff', 'Customer Name', 'Home Phone',
    ])
    const fromInput = wrapper.get('[data-testid="order-planner-from"] input')
    const toInput = wrapper.get('[data-testid="order-planner-to"] input')
    expect(fromInput.attributes('type')).not.toBe('date')
    expect((fromInput.element as HTMLInputElement).value).toMatch(/^\d{4}-\d{2}-\d{2}$/)
    expect((toInput.element as HTMLInputElement).value).toMatch(/^\d{4}-\d{2}-\d{2}$/)
    expect(wrapper.find('[data-testid="order-planner-outstanding"] input').exists()).toBe(true)
    expect(wrapper.find('[data-testid="order-planner-calendar"]').exists()).toBe(true)

    const day = wrapper.find('[data-testid="order-planner-day-2026-12-05"]')
    if (day.exists()) expect(day.text()).toContain('60')

    const link = wrapper.find('[data-testid^="order-planner-link-"]')
    expect(link.exists()).toBe(true)
    expect(link.attributes('href')).toContain('/special-reports/order/preview?orderNumber=')
    expect(link.attributes('target')).toBe('_blank')

    expect(calls.some((call) => call.url.includes('/sales/orders/planner'))).toBe(true)

    const grid = wrapper.get('[data-testid="order-planner-grid"]')
    expect(grid.text()).toContain('1–50 of 60')
    const next = grid.findAll('[data-testid="grid-pagination-pages"] button')
      .find((button) => button.attributes('aria-label') === 'Go to page 2')
    expect(next).toBeDefined()
    await next!.trigger('click')
    await flushPromises()
    expect(grid.text()).toContain('51–60 of 60')

    await wrapper.get('[data-testid="order-planner-from"] input').setValue('2026-12-02')
    await flushPromises()
    await flushPromises()
    expect(wrapper.get('[data-testid="order-planner-grid"]').text()).toContain('1–50 of 60')
    wrapper.unmount()
  })

  it('reloads with selected statuses when options change', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(OrderPlannerPage, {
      path: '/admin/order-planner',
      pinia: piniaWithSales(),
    })
    await flushPromises()

    const completed = wrapper.get('[data-testid="order-planner-completed"] input')
    await completed.setValue(true)
    await flushPromises()

    const last = calls.filter((call) => call.url.includes('/sales/orders/planner')).at(-1)?.url ?? ''
    expect(last).toContain('statuses=')
    expect(decodeURIComponent(last)).toContain('3')

    await wrapper.get('[data-testid="order-planner-from"] input').setValue('2026-11-15')
    await flushPromises()
    expect((wrapper.get('[data-testid="order-planner-to"] input').element as HTMLInputElement).value)
      .toBe('2026-11-30')
    expect(JSON.parse(localStorage.getItem('xopti.order-planner.range') ?? '{}'))
      .toEqual({ from: '2026-11-15', to: '2026-11-30' })
    wrapper.unmount()
  })

  it('restores the persisted date range on mount', async () => {
    localStorage.setItem('xopti.order-planner.range',
      JSON.stringify({ from: '2022-05-01', to: '2022-05-31' }))
    stubApi()
    const { wrapper } = await mountInApp(OrderPlannerPage, {
      path: '/admin/order-planner',
      pinia: piniaWithSales(),
    })
    await flushPromises()

    expect((wrapper.get('[data-testid="order-planner-from"] input').element as HTMLInputElement).value)
      .toBe('2022-05-01')
    expect((wrapper.get('[data-testid="order-planner-to"] input').element as HTMLInputElement).value)
      .toBe('2022-05-31')
    wrapper.unmount()
  })
})
