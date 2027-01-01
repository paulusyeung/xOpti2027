import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import HomePage from '@/pages/HomePage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function piniaFor(permissions: string[], menuAccess: Record<string, boolean> | null = null) {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'dashboard-user',
    displayName: 'Dashboard User',
    permissions,
    menuAccess,
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('HomePage', () => {
  it('shows permitted quick actions, today metrics, and low-stock attention', async () => {
    const calls: string[] = []
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const url = input instanceof Request ? input.url : String(input)
      calls.push(url)
      if (url.includes('/admin/inventory-reports/sales-report')) {
        return json({
          dateFrom: '2026-12-25',
          dateTo: '2026-12-25',
          rows: [],
          totalSalesAmount: 1200,
          totalGst: 20,
          totalPst: 0,
          totalGrossSales: 1220,
          totalDepositToSales: 0,
          totalPaymentReceived: 1220,
          invoiceCount: 14,
          refundCount: 2,
          averageGrossSalesPerInvoice: 87.14,
        })
      }
      if (url.includes('/admin/inventory-reports/insufficient-stock')) {
        return json({ items: [], totalCount: 6 })
      }
      return json({}, 404)
    }))

    const { wrapper } = await mountInApp(HomePage, {
      path: '/',
      pinia: piniaFor([
        PermissionNames.SalesOrderCreate,
        PermissionNames.InventoryReceive,
        PermissionNames.InventoryAdjust,
        PermissionNames.ReportFinancial,
      ]),
    })
    await flushPromises()
    await vi.waitFor(
      () => expect(wrapper.find('[data-testid="home-gross-sales"]').exists()).toBe(true),
      { timeout: 10_000 },
    )

    expect(wrapper.get('[data-testid="home-title"]').text()).toContain('Dashboard User')
    expect(wrapper.find('[data-testid="home-action-new-order"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="home-action-receive-stock"]').exists()).toBe(true)
    expect(wrapper.get('[data-testid="home-gross-sales"]').text()).toContain('1,220')
    expect(wrapper.get('[data-testid="home-invoice-count"]').text()).toContain('14')
    expect(wrapper.get('[data-testid="home-refund-count"]').text()).toContain('2')
    expect(wrapper.get('[data-testid="home-insufficient-stock"]').text()).toContain('6 items need review')
    expect(calls.some((url) => url.includes('/admin/inventory-reports/sales-report'))).toBe(true)
    expect(calls.some((url) => url.includes('/admin/inventory-reports/insufficient-stock'))).toBe(true)
    wrapper.unmount()
  })

  it('hides dashboard actions and widgets only when menu access explicitly denies them', async () => {
    const fetchMock = vi.fn(async () => json({}))
    vi.stubGlobal('fetch', fetchMock)

    const { wrapper } = await mountInApp(HomePage, {
      path: '/',
      pinia: piniaFor([PermissionNames.SalesOrderCreate], {
        '/admin/stock-received': false,
        '/admin/pos/cash': false,
        '/admin/catalogue': false,
        '/admin/reports/sales/sales-report': false,
        '/admin/reports/inventory/insufficient-stock': false,
      }),
    })
    await flushPromises()

    expect(wrapper.find('[data-testid="home-action-new-order"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="home-action-receive-stock"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="home-today-summary"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="home-attention-section"]').exists()).toBe(false)
    expect(fetchMock).not.toHaveBeenCalled()
    wrapper.unmount()
  })
})
