import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InsufficientStockReportPage from '@/features/reports/InsufficientStockReportPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const row = {
  sku: 'RX000001', departmentCode: 'AC', departmentName: 'Accessories',
  classCode: 'CL', className: 'Clips', categoryCode: '01', categoryName: 'Category 1',
  brandCode: 'B001', model: 'Frame 1', supplierCode: 'S001', supplierName: 'Acme Optical',
  color: 'BLK', size: '52', materialCode: 'ZY', materialDescription: 'Zyl',
  diameter: 50, sphere: -1.5, cylinder: -0.25, baseCurve: 8.2,
  qtyOnHand: 1, qtySaleOrder: 3, insufficient: -2,
}

const detail = {
  sku: 'RX000001', name: 'Frame One', departmentCode: 'AC', classCode: 'CL', categoryCode: '01',
  supplierCode: 'S001', brandCode: 'B001', materialCode: 'ZY',
  model: 'Frame 1', color: 'BLK', size: '52', bridge: 18, temple: 145,
  sphere: -1.5, cylinder: -0.25, diameter: 50, baseCurve: 8.2,
  remarks: 'note', reorderLevel: 5, reorderQty: 10, qtyOnHand: 1,
  lotTracked: false, retailPriceFlag: true, wholesalePriceFlag: true,
}

const options = {
  departments: [{ code: 'AC', name: 'Accessories', parent: null }],
  classes: [{ code: 'CL', name: 'Clips', parent: 'AC' }],
  categories: [{ code: '01', name: 'Category 1', parent: 'AC/CL' }],
}

interface Call { url: string; method: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    calls.push({ url, method })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/inventory-reports/insufficient-stock/options')) return json(options)
    if (url.includes('/inventory-reports/insufficient-stock/export')) {
      return new Response('xlsx', { status: 200 })
    }
    if (url.includes('/inventory-reports/insufficient-stock')) {
      return json({ items: [row], totalCount: 1 })
    }
    if (url.includes('/admin/skus/RX000001/prices')) {
      return json({ sku: 'RX000001', retailPrice: 120, leastSellingPrice: 90, retailMarkdownAmount: 10 })
    }
    if (url.includes('/admin/skus/RX000001')) return json(detail)
    if (url.includes('/admin/suppliers')) {
      return json({ items: [{ supplierCode: 'S001', name: 'Acme Optical' }], nextCursor: null })
    }
    if (url.includes('/admin/reference/Department')) {
      return json({ items: [{ kind: 'Department', key: 'AC', name: 'Accessories' }], nextCursor: null })
    }
    if (url.includes('/admin/reference/Class')) {
      return json({ items: [{ kind: 'Class', key: 'AC/CL', name: 'Clips', parent: 'AC' }], nextCursor: null })
    }
    if (url.includes('/admin/reference/Category')) {
      return json({ items: [{ kind: 'Category', key: 'AC/CL/01', name: 'Category 1', parent: 'AC/CL' }], nextCursor: null })
    }
    if (url.includes('/admin/reference/Brand')) {
      return json({ items: [{ kind: 'Brand', key: 'B001', name: 'Brand One' }], nextCursor: null })
    }
    if (url.includes('/admin/reference/Material')) {
      return json({ items: [{ kind: 'Material', key: 'ZY', name: 'Zyl' }], nextCursor: null })
    }
    return json({}, 404)
  }))
  return calls
}

function piniaWithInventory() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager', permissions: [PermissionNames.InventoryAdjust],
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('InsufficientStockReportPage', () => {
  it('lists insufficient stock with SKU first and opens the SKU dialog from it', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InsufficientStockReportPage, {
      path: '/admin/reports/inventory/insufficient-stock',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text()).slice(0, 4)).toEqual([
      'SKU No.', 'Department', 'Class', 'Category',
    ])
    const rowText = wrapper.get('[data-testid="grid-row-RX000001"]').text()
    expect(rowText).toContain('Acme Optical')
    expect(rowText).toContain('-1.50')
    expect(rowText).toContain('(2)')

    await wrapper.get('[data-testid="grid-link-RX000001"]').trigger('click')
    await flushPromises()
    await flushPromises()
    const dialog = document.body.querySelector('[data-testid="sku-info-dialog"]')
    expect(dialog).not.toBeNull()
    expect((dialog!.querySelector('[data-testid="sku-info-model"] input') as HTMLInputElement).value)
      .toBe('Frame 1')

    expect(calls.some((call) =>
      call.url.includes('/api/v1/admin/inventory-reports/insufficient-stock?')
      && call.url.includes('page=1')
      && call.url.includes('sortBy=sku'))).toBe(true)
    wrapper.unmount()
  })

  it('restores persisted selection filters and clears them on reset', async () => {
    const storageKey = 'xopti.report.inventory.insufficient-stock.filters'
    localStorage.setItem(storageKey,
      JSON.stringify({ department: 'AC', class: 'CL', category: '01' }))
    const calls = stubApi()
    const { wrapper } = await mountInApp(InsufficientStockReportPage, {
      path: '/admin/reports/inventory/insufficient-stock',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()

    expect(calls.some((call) =>
      call.url.includes('/inventory-reports/insufficient-stock?')
      && call.url.includes('department=AC')
      && call.url.includes('class=CL')
      && call.url.includes('category=01'))).toBe(true)

    await wrapper.get('[data-testid="inventory-report-reset"]').trigger('click')
    await flushPromises()
    await flushPromises()

    expect(JSON.parse(localStorage.getItem(storageKey) ?? '{}'))
      .toEqual({ department: null, class: null, category: null })
    const listingCalls = calls.filter((call) =>
      call.url.includes('/inventory-reports/insufficient-stock?'))
    expect(listingCalls.at(-1)!.url.includes('department=')).toBe(false)
    wrapper.unmount()
  })

  it('shows an error when the API denies access', async () => {
    vi.stubGlobal('fetch', vi.fn(async () =>
      json({ type: 'https://errors.xopti/authorization', title: 'Forbidden', status: 403 }, 403)))
    const { wrapper } = await mountInApp(InsufficientStockReportPage, {
      path: '/admin/reports/inventory/insufficient-stock',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    expect(wrapper.find('[data-testid="inventory-report-error"]').exists()).toBe(true)
    wrapper.unmount()
  })
})
