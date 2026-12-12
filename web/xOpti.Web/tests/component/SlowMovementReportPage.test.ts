import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SlowMovementReportPage from '@/features/reports/SlowMovementReportPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const parent = {
  sku: 'ZSLOW0000001', lastIssued: '2020-01-15',
  departmentName: 'Glasses', className: 'Frame', categoryName: 'LOCAL',
  brandCode: 'BAA', model: 'MODEL', supplierName: 'Acme Optical', color: 'BLK', size: '52',
  materialDescription: 'Zyl', diameter: 50, sphere: -1.5, cylinder: -0.25, baseCurve: 8.2,
  qtyOnHand: 2, unitCost: 60.72, totalCost: 121.44,
}

interface Call { url: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = input instanceof Request ? input.url : String(input)
    calls.push({ url })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/slow-movement/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''SlowMovement.xlsx" } })
    }
    if (url.includes('/admin/skus/ZSLOW0000001/prices')) {
      return json({ sku: 'ZSLOW0000001', retailPrice: 120, leastSellingPrice: 60.72, retailMarkdownAmount: 10 })
    }
    if (url.includes('/admin/skus/ZSLOW0000001')) return json({ ...parent, name: 'Model' })
    if (url.includes('/admin/suppliers')) {
      return json({ items: [{ supplierCode: 'S001', name: 'Acme Optical' }], nextCursor: null })
    }
    for (const kind of ['Department', 'Class', 'Category', 'Brand', 'Material']) {
      if (url.includes(`/admin/reference/${kind}`)) return json({ items: [], nextCursor: null })
    }
    if (url.includes('/slow-movement?')) return json({ items: [parent], totalCount: 1 })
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
  vi.restoreAllMocks()
  localStorage.clear()
})

describe('SlowMovementReportPage', () => {
  it('shows SKU first, links it to SKU Info, and defaults to 30 days', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SlowMovementReportPage, {
      path: '/admin/reports/inventory/slow-movement-inventory-listing',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="slow-movement-days"] input')
      .element as HTMLInputElement).value).toBe('30')
    expect(wrapper.find('[data-testid="slow-movement-department"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="slow-movement-class"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="slow-movement-category"]').exists()).toBe(false)

    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers.slice(0, 3)).toEqual(['SKU No.', 'LSaleDate', 'Department'])
    expect(headers).toContain('Unit Cost')
    expect(headers).toContain('Total Cost')
    expect(wrapper.get('[data-testid="grid-row-ZSLOW0000001"]').text()).toContain('121.44')
    expect(calls.some((call) => call.url.includes('/slow-movement?')
      && call.url.includes('days=30'))).toBe(true)

    await wrapper.get('[data-testid="grid-link-ZSLOW0000001"]').trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="sku-info-dialog"]')).not.toBeNull()
    wrapper.unmount()
  })

  it('allows any days value, persists it, and passes it to export', async () => {
    const calls = stubApi()
    localStorage.setItem('xopti.report.inventory.slow-movement-inventory-listing.filters',
      JSON.stringify({ days: 9999 }))
    const { wrapper } = await mountInApp(SlowMovementReportPage, {
      path: '/admin/reports/inventory/slow-movement-inventory-listing',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="slow-movement-days"] input')
      .element as HTMLInputElement).value).toBe('9999')
    expect(calls.some((call) => call.url.includes('/slow-movement?')
      && call.url.includes('days=9999'))).toBe(true)

    await wrapper.get('[data-testid="slow-movement-days"] input').setValue('-5')
    await wrapper.get('[data-testid="slow-movement-run"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/slow-movement?')
      && call.url.includes('days=-5'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.inventory.slow-movement-inventory-listing.filters') ?? '{}'))
      .toEqual({ days: -5 })

    await wrapper.get('[data-testid="slow-movement-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/slow-movement/export?')
      && call.url.includes('days=-5'))).toBe(true)
    expect(wrapper.get('[data-testid="slow-movement-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
