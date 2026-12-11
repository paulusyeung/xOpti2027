import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SalesByCategoryPage from '@/features/reports/SalesByCategoryPage.vue'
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
    if (url.includes('/sales-by-category/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''SalesByCategory.xlsx" } })
    }
    if (url.includes('/sales-by-category')) return json({
      rows: [
        { rowKind: 'monthHeader', sortOrder: '000001', goodsAndServices: 'January, 1997',
          quantity: 0, sales: 0, cost: 0, margin: 0, grossMarginPercent: 0 },
        { rowKind: 'detail', sortOrder: '000002', goodsAndServices: 'Non-Bonus - Frame',
          quantity: 1137, sales: 228775.17, cost: 108281.61, margin: 120493.56,
          grossMarginPercent: 0.77 },
        { rowKind: 'monthly', sortOrder: '000003', goodsAndServices: 'January, 1997',
          quantity: 8113, sales: 615289.25, cost: 202233.62, margin: 413055.63,
          grossMarginPercent: 2.62 },
        { rowKind: 'total', sortOrder: '000004', goodsAndServices: 'Grand Total',
          quantity: 501602, sales: 37005389.27, cost: 21254620.75, margin: 15750768.52,
          grossMarginPercent: 100 },
      ],
      totalQuantity: 501602,
      totalSales: 37005389.27,
      totalCost: 21254620.75,
      totalMargin: 15750768.52,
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

describe('SalesByCategoryPage', () => {
  it('shows the monthly grid without selection filters', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SalesByCategoryPage, {
      path: '/admin/reports/inventory/sales-by-category',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect(wrapper.findAll('[data-testid*="date"]')).toHaveLength(0)
    expect(wrapper.findAll('[data-testid*="include"]')).toHaveLength(0)
    expect(wrapper.text()).not.toContain('Run report')
    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Goods and Services', 'Sold Quantity', 'Sales', 'Cost', 'Margin', '% in Gross Margin',
    ])
    expect(wrapper.text()).toContain('January, 1997')
    expect(wrapper.text()).toContain('Non-Bonus - Frame')
    expect(wrapper.text()).toContain('413,055.63')
    expect(wrapper.text()).toContain('Grand Total')
    expect(wrapper.text()).toContain('100.00')
    expect(calls.some((call) => call.url.endsWith('/sales-by-category'))).toBe(true)
    wrapper.unmount()
  })

  it('exports the report to Excel', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SalesByCategoryPage, {
      path: '/admin/reports/inventory/sales-by-category',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="sales-category-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect(calls.some((call) => call.url.endsWith('/sales-by-category/export'))).toBe(true)
    expect(wrapper.get('[data-testid="sales-category-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
