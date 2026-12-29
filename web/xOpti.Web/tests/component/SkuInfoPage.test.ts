import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SkuInfoPage from '@/features/admin/SkuInfoPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const sku = 'RX000001'
const row = {
  sku, departmentName: 'Accessories', className: 'Clips', categoryName: 'Category 1',
  supplierName: 'Acme Optical', brandDescription: 'Brand One', model: 'Frame 1',
  materialDescription: 'Zyl', color: 'BLK', size: '52', bridge: 18, temple: 145,
  sphere: -2.5, cylinder: -0.75, diameter: 42, baseCurve: 8.6,
}
const detail = {
  sku, name: 'Frame One', departmentCode: 'AC', classCode: 'CL', categoryCode: '01',
  supplierCode: 'S001', brandCode: 'B001', materialCode: 'ZY',
  model: 'Frame 1', color: 'BLK', size: '52', bridge: 18, temple: 145,
  sphere: -2.5, cylinder: -0.75, diameter: 42, baseCurve: 8.6,
  remarks: 'note', reorderLevel: 5, reorderQty: 10, qtyOnHand: 12,
  qtySaleOrder: 3, qtyPurchaseOrder: 4, qtyHolded: 2, averageCost: 45.67,
  dateLastIssued: '2025-03-02T00:00:00Z', dateLastReceived: '2025-04-15T00:00:00Z',
  lotTracked: false, retailPriceFlag: true, wholesalePriceFlag: true,
}
const prices = {
  sku, retailPrice: 120, leastSellingPrice: 90, retailMarkdownAmount: 10,
}

interface Call { url: string; method: string; body: unknown }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    const text = request ? await request.clone().text() : null
    const body = text ? JSON.parse(text) : init?.body ? JSON.parse(String(init.body)) : undefined
    calls.push({ url, method, body })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/admin/skus/RX000001/retire') && method === 'POST') return json(detail)
    if (url.includes('/admin/skus/RX000001/prices') && method === 'PUT') return json(prices)
    if (url.includes('/admin/skus/RX000001/prices')) return json(prices)
    if (url.includes('/admin/skus/RX000001') && method === 'GET') return json(detail)
    if (url.includes('/admin/skus/RX000001') && method === 'PUT') return json(detail)
    if (url.includes('/api/v1/admin/suppliers') && method === 'GET') {
      return json({ items: [{ supplierCode: 'S001', name: 'Acme Optical' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Department')) {
      return json({ items: [{ kind: 'Department', key: 'AC', name: 'Accessories' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Class')) {
      return json({ items: [{ kind: 'Class', key: 'AC/CL', name: 'Clips', parent: 'AC' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Category')) {
      return json({ items: [{ kind: 'Category', key: 'AC/CL/01', name: 'Category 1', parent: 'AC/CL' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Brand')) {
      return json({ items: [{ kind: 'Brand', key: 'B001', name: 'Brand One' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Material')) {
      return json({ items: [{ kind: 'Material', key: 'ZY', name: 'Zyl' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/skus') && method === 'GET') {
      return json({ items: [row], nextCursor: null, totalCount: 1 })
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

async function openSku(wrapper: Awaited<ReturnType<typeof mountInApp>>['wrapper']): Promise<DOMWrapper<Element>> {
  await wrapper.get('[data-testid="grid-link-RX000001"]').trigger('click')
  await flushPromises()
  await flushPromises()
  const element = document.body.querySelector('[data-testid="sku-info-dialog"]')
  if (!element) throw new Error('SKU dialog was not rendered')
  return new DOMWrapper(element)
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('SkuInfoPage', () => {
  it('shows resolved-name columns and a read-only SKU dialog with General/Summary tabs', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SkuInfoPage, {
      path: '/admin/catalogue',
      pinia: piniaWithInventory(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'SKU', 'Department Name', 'Class Name', 'Category Name', 'Supplier Name',
      'Brand Description', 'Model', 'Material Description', 'Color', 'Size',
      'Bridge', 'Temple', 'Sphere', 'Cylinder', 'Diameter', 'Base Curve',
    ])
    expect(wrapper.get('[data-testid="sku-info-row-RX000001"]').text()).toContain('Acme Optical')

    const dialog = await openSku(wrapper)
    expect(dialog.find('.dialog-drag-handle').exists()).toBe(true)
    expect((dialog.get('[data-testid="sku-info-model"] input').element as HTMLInputElement).value).toBe('Frame 1')
    expect((dialog.get('[data-testid="sku-info-class"] input').element as HTMLInputElement).value).toBe('Clips')
    expect((dialog.get('[data-testid="sku-info-category"] input').element as HTMLInputElement).value).toBe('Category 1')

    await dialog.get('[data-testid="sku-info-tab-summary"]').trigger('click')
    await flushPromises()
    expect(dialog.text()).toContain('Retail Price')
    expect(dialog.text()).toContain('Onhand')
    expect((dialog.get('[data-testid="sku-info-qty-sale-order"] input').element as HTMLInputElement).value)
      .toBe('3')
    expect((dialog.get('[data-testid="sku-info-qty-purchase-order"] input').element as HTMLInputElement).value)
      .toBe('4')
    expect((dialog.get('[data-testid="sku-info-qty-holded"] input').element as HTMLInputElement).value)
      .toBe('2')
    expect((dialog.get('[data-testid="sku-info-date-last-issued"] input').element as HTMLInputElement).value)
      .toBe('2025-03-02')
    expect((dialog.get('[data-testid="sku-info-date-last-received"] input').element as HTMLInputElement).value)
      .toBe('2025-04-15')
    expect((dialog.get('[data-testid="sku-info-average-cost"] input').element as HTMLInputElement).value)
      .toBe('45.67')

    await dialog.get('[data-testid="sku-info-tab-general"]').trigger('click')
    await flushPromises()
    expect((dialog.get('[data-testid="sku-info-model"] input').element as HTMLInputElement).readOnly).toBe(true)
    expect(document.body.querySelector('[data-testid="sku-info-save"]')).toBeNull()
    expect(document.body.querySelector('[data-testid="sku-info-retire"]')).toBeNull()
    expect(calls.some((call) => call.method === 'PUT')).toBe(false)
    wrapper.unmount()
  })
})
