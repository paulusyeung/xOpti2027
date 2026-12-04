import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InventoryCodingPage from '@/features/admin/InventoryCodingPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const sku = 'RX000001'
const row = {
  sku, departmentCode: 'AC', classCode: 'CL', categoryCode: '01',
  supplierCode: 'S001', brandCode: 'B001', model: 'Frame 1', materialCode: 'Zyl',
  color: 'BLK', size: '52', bridge: 18, temple: 145,
  sphere: -2.5, cylinder: -0.75, diameter: 42, baseCurve: 8.6,
}
const detail = {
  ...row, name: 'Frame One', remarks: 'test remarks', reorderLevel: 5, reorderQty: 10,
  lotTracked: false, retailPriceFlag: true, wholesalePriceFlag: true,
}
const prices = {
  sku, retailPrice: 120, leastSellingPrice: 90, retailMarkdownAmount: 10,
  suggestedRetailPrice: 0, gradeA: 0, gradeB: 0, gradeC: 0,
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
      return json({ items: [{ kind: 'Material', key: 'Zyl', name: 'Zyl' }], nextCursor: null })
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
  const element = document.body.querySelector('[data-testid="inventory-coding-dialog"]')
  if (!element) throw new Error('Inventory dialog was not rendered')
  return new DOMWrapper(element)
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('InventoryCodingPage', () => {
  it('shows the requested columns and edits the SKU', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventoryCodingPage, {
      path: '/admin/coding/inventory',
      pinia: piniaWithInventory(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'SKU', 'Department Code', 'Class Code', 'Category Code', 'Supplier Code', 'Brand Code',
      'Model', 'Material', 'Color', 'Size', 'Bridge', 'Temple', 'Sphere',
      'Cylinder', 'Diameter', 'Base Curve',
    ])

    const dialog = await openSku(wrapper)
    expect(dialog.find('.dialog-drag-handle').exists()).toBe(true)
    expect((dialog.get('[data-testid="inventory-coding-model"] input').element as HTMLInputElement).value)
      .toBe('Frame 1')
    expect((dialog.get('[data-testid="inventory-coding-sku"] input').element as HTMLInputElement).value)
      .toBe(sku)

    await dialog.get('[data-testid="inventory-coding-model"] input').setValue('Frame 2')
    await dialog.get('[data-testid="inventory-coding-save"]').trigger('click')
    await flushPromises()

    const put = calls.find((call) => call.method === 'PUT' && call.url.includes('/admin/skus/RX000001'))
    expect(put).toBeDefined()
    expect((put!.body as { model: string }).model).toBe('Frame 2')
    expect((put!.body as { baseCurve: number }).baseCurve).toBe(8.6)

    const pricesPut = calls.find((call) => call.method === 'PUT' && call.url.includes('/prices'))
    expect(pricesPut).toBeDefined()
    expect((pricesPut!.body as { retailPrice: number }).retailPrice).toBe(120)
    expect((pricesPut!.body as { retailMarkdownAmount: number }).retailMarkdownAmount).toBe(10)
    expect((pricesPut!.body as { retailMarkdownPercent: number }).retailMarkdownPercent).toBe(0)

    const edit = await openSku(wrapper)
    await edit.get('[data-testid="inventory-coding-retire"]').trigger('click')
    await flushPromises()
    const retireDialog = document.body.querySelector('[data-testid="inventory-coding-retire-dialog"]')
    expect(retireDialog).not.toBeNull()
    await new DOMWrapper(retireDialog!).get('[data-testid="inventory-coding-retire-confirm"]').trigger('click')
    await flushPromises()
    expect(calls.some((call) => call.method === 'POST' && call.url.includes('/admin/skus/RX000001/retire'))).toBe(true)
    wrapper.unmount()
  })
})
