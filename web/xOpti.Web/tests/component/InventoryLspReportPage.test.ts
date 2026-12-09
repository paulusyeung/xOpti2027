import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InventoryLspReportPage from '@/features/reports/InventoryLspReportPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const parent = {
  sku: 'LSP000001', departmentName: 'Glasses', className: 'Frame', categoryName: 'LOCAL',
  brandCode: 'BAA', model: 'MODEL', supplierName: 'Acme Optical', color: 'BLK', size: '52',
  materialDescription: 'Zyl', lastReceived: '2021-01-15',
  qtyOnHand: 2, unitLsp: 60.72, totalLsp: 121.44,
}

const options = {
  departments: [{ code: 'GL', name: 'Glasses', parent: null }],
  classes: [{ code: 'FM', name: 'Frame', parent: 'GL' }],
  categories: [{ code: '12', name: 'LOCAL', parent: 'GL/FM' }],
}

interface Call { url: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = input instanceof Request ? input.url : String(input)
    calls.push({ url })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/inventory-reports/insufficient-stock/options')) return json(options)
    if (url.includes('/inventory-reports/lsp/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''LSP.xlsx" } })
    }
    if (url.includes('/inventory-reports/lsp?')) return json({ items: [parent], totalCount: 1 })
    if (url.includes('/admin/skus/LSP000001/prices')) {
      return json({ sku: 'LSP000001', retailPrice: 120, leastSellingPrice: 60.72, retailMarkdownAmount: 10 })
    }
    if (url.includes('/admin/skus/LSP000001')) return json({ ...parent, name: 'Model' })
    if (url.includes('/admin/suppliers')) {
      return json({ items: [{ supplierCode: 'S001', name: 'Acme Optical' }], nextCursor: null })
    }
    for (const kind of ['Department', 'Class', 'Category', 'Brand', 'Material']) {
      if (url.includes(`/admin/reference/${kind}`)) return json({ items: [], nextCursor: null })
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
  vi.restoreAllMocks()
  localStorage.clear()
})

describe('InventoryLspReportPage', () => {
  it('shows the legacy LSP columns and exports to Excel', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventoryLspReportPage, {
      path: '/admin/reports/inventory/inventory-listing-by-lsp',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()

    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('Unit LSP')
    expect(headers).toContain('Total LSP')
    expect(headers).toContain('SKU No.')
    expect(wrapper.get('[data-testid="grid-row-LSP000001"]').text()).toContain('121.44')

    expect((wrapper.get('[data-testid="inventory-lsp-exclude-zero"] input')
      .element as HTMLInputElement).checked).toBe(false)
    expect((wrapper.get('[data-testid="inventory-lsp-use-received-date"] input')
      .element as HTMLInputElement).checked).toBe(false)
    expect((wrapper.get('[data-testid="inventory-lsp-received-date"] input')
      .element as HTMLInputElement).disabled).toBe(true)

    await wrapper.get('[data-testid="inventory-lsp-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/inventory-reports/lsp/export?'))).toBe(true)
    expect(wrapper.get('[data-testid="inventory-lsp-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })

  it('uses the Order Planner-style calendar picker and keeps filters selected', async () => {
    const calls = stubApi()
    localStorage.setItem('xopti.report.inventory.inventory-listing-by-lsp.filters', JSON.stringify({
      department: 'GL', class: 'FM', category: '12',
      excludeZero: true, useReceivedDate: true, lastReceivedBefore: '2021-01-01',
    }))
    const { wrapper } = await mountInApp(InventoryLspReportPage, {
      path: '/admin/reports/inventory/inventory-listing-by-lsp',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()

    const url = calls.find((call) => call.url.includes('/inventory-reports/lsp?'))?.url ?? ''
    expect(url).toContain('department=GL')
    expect(url).toContain('class=FM')
    expect(url).toContain('category=12')
    expect(url).toContain('excludeZero=true')
    expect(url).toContain('lastReceivedBefore=2021-01-01')

    await wrapper.get('[data-testid="inventory-lsp-received-date"]').trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="inventory-lsp-received-date-picker"]'))
      .not.toBeNull()
    wrapper.unmount()
  })
})
