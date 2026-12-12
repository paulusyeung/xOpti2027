import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import CostMarginGoodsSoldPage from '@/features/reports/CostMarginGoodsSoldPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const parent = {
  sku: '30447448', departmentName: 'Glasses', className: 'Frame', categoryName: 'LOCAL',
  brandCode: 'HOYA', model: '1.67 CR39 WITH A/R', supplierName: 'STOCK CLUB', color: '', size: '',
  materialDescription: 'High-Index Plastic', diameter: 0, sphere: 0, cylinder: 0, baseCurve: 0,
  quantity: 1, salesAmount: 75, totalCost: 0, grossMargin: 75, percentInTotalSales: 0.11,
}

const options = {
  departments: [{ code: 'GL', name: 'Glasses', parent: null }],
  classes: [{ code: 'FM', name: 'Frame', parent: 'GL' }],
  categories: [
    { code: '12', name: 'LOCAL', parent: 'GL/FM' },
    { code: '11', name: 'Bonus', parent: 'GL/FM' },
  ],
}

interface Call { url: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = input instanceof Request ? input.url : String(input)
    calls.push({ url })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/cost-margin/options')) return json(options)
    if (url.includes('/cost-margin/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''CostMargin.xlsx" } })
    }
    if (url.includes('/admin/skus/30447448/prices')) {
      return json({ sku: '30447448', retailPrice: 100, leastSellingPrice: 75, retailMarkdownAmount: 10 })
    }
    if (url.includes('/admin/skus/30447448')) return json({ ...parent, name: 'Lens' })
    if (url.includes('/admin/suppliers')) {
      return json({ items: [{ supplierCode: 'S001', name: 'STOCK CLUB' }], nextCursor: null })
    }
    for (const kind of ['Department', 'Class', 'Category', 'Brand', 'Material']) {
      if (url.includes(`/admin/reference/${kind}`)) return json({ items: [], nextCursor: null })
    }
    if (url.includes('/cost-margin?')) return json({
      items: [parent],
      totalCount: 1014,
      totalQuantity: 1014,
      totalSalesAmount: 145830.67,
      totalCost: 76053.97,
      totalGrossMargin: 69776.7,
    })
    return json({}, 404)
  }))
  return calls
}

function piniaWithCostView() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager',
    permissions: [PermissionNames.CostView, PermissionNames.ReportFinancial],
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  localStorage.clear()
})

describe('CostMarginGoodsSoldPage', () => {
  it('defaults to Glasses/Frame/LOCAL and shows cost and margin columns', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(CostMarginGoodsSoldPage, {
      path: '/admin/reports/sales/cost-margin-goods-sold',
      pinia: piniaWithCostView(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers.slice(0, 3)).toEqual(['SKU No.', 'Department', 'Class'])
    expect(headers).toContain('Sales Amounts')
    expect(headers).toContain('Gross Margin')
    expect(headers).toContain('% in Total Sales')
    expect(wrapper.text()).toContain('30447448')
    expect(wrapper.text()).toContain('75.00')
    expect(calls.some((call) => call.url.includes('/cost-margin?')
      && call.url.includes('department=GL')
      && call.url.includes('class=FM')
      && call.url.includes('category=12'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected filters to the report and export', async () => {
    const calls = stubApi()
    localStorage.setItem('xopti.report.sales.cost-margin-goods-sold.filters', JSON.stringify({
      department: 'GL', class: 'FM', category: '11',
    }))
    const { wrapper } = await mountInApp(CostMarginGoodsSoldPage, {
      path: '/admin/reports/sales/cost-margin-goods-sold',
      pinia: piniaWithCostView(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect(calls.some((call) => call.url.includes('/cost-margin?')
      && call.url.includes('category=11'))).toBe(true)

    await wrapper.get('[data-testid="cost-margin-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/cost-margin/export?')
      && call.url.includes('category=11'))).toBe(true)
    expect(wrapper.get('[data-testid="cost-margin-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })

  it('opens the shared SKU Info dialog from the SKU column', async () => {
    stubApi()
    const { wrapper } = await mountInApp(CostMarginGoodsSoldPage, {
      path: '/admin/reports/sales/cost-margin-goods-sold',
      pinia: piniaWithCostView(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    const skuButton = wrapper.findAll('button')
      .find((button) => button.text().includes('30447448'))
    expect(skuButton).toBeDefined()
    await skuButton!.trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="sku-info-dialog"]')).not.toBeNull()
    wrapper.unmount()
  })
})
