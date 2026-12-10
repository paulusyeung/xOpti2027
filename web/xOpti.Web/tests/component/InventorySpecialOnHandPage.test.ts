import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InventorySpecialOnHandPage from '@/features/reports/InventorySpecialOnHandPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const tabs = [
  {
    key: 'together', title: 'Frame + Sun Glasses',
    columns: [{ code: '11', name: 'Bonus' }, { code: '12', name: 'LOCAL' }, { code: 'ALL', name: 'Total' }],
    rows: [
      { rowCode: 'TOTAL', rowName: 'Total', measure: '*** Quantity',
        values: { '11': 928, '12': 1539, ALL: 2589 }, total: 2589 },
      { rowCode: 'TOTAL', rowName: 'Total', measure: '$ Dollars Cost',
        values: { '11': 78877.5, '12': 320700.4, ALL: 424408.88 }, total: 424408.88 },
    ],
  },
  {
    key: 'separately', title: 'Frame / Sun Glasses',
    columns: [{ code: 'FM|11', name: 'Frame Bonus' }, { code: 'ALL', name: 'Grand Total' }],
    rows: [
      { rowCode: 'TOTAL', rowName: 'Total', measure: '*** Quantity',
        values: { 'FM|11': 920, ALL: 2589 }, total: 2589 },
    ],
  },
  {
    key: 'brands', title: 'Brands',
    columns: [{ code: 'FM|11', name: 'Frame Bonus' }, { code: 'ALL', name: 'Grand Total' }],
    rows: [
      { rowCode: 'ZS02', rowName: 'SPECIAL BRAND', measure: '*** Quantity',
        values: { 'FM|11': 5, ALL: 5 }, total: 5 },
      { rowCode: 'TOTAL', rowName: 'Total', measure: '*** Quantity',
        values: { 'FM|11': 920, ALL: 2589 }, total: 2589 },
    ],
  },
]

interface Call { url: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = input instanceof Request ? input.url : String(input)
    calls.push({ url })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/special-on-hand/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Special.xlsx" } })
    }
    if (url.includes('/special-on-hand?')) return json({ tabs, includeLsp: false })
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

describe('InventorySpecialOnHandPage', () => {
  it('shows three tabs, the two selection checkboxes and the legacy totals', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventorySpecialOnHandPage, {
      path: '/admin/reports/inventory/inventory-special-on-hand',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="special-on-hand-include-local"] input')
      .element as HTMLInputElement).checked).toBe(true)
    expect((wrapper.get('[data-testid="special-on-hand-include-lsp"] input')
      .element as HTMLInputElement).checked).toBe(false)
    for (const tab of tabs) {
      expect(wrapper.get(`[data-testid="special-on-hand-tab-${tab.key}"]`).text())
        .toContain(tab.title)
    }
    expect(wrapper.findAll('thead th').map((th) => th.text()).slice(0, 5))
      .toEqual(['Total', 'Measure', 'Bonus', 'LOCAL', 'Total'])
    expect(wrapper.text()).toContain('424,408.88')
    expect(calls.some((call) => call.url.includes('/special-on-hand?')
      && !call.url.includes('includeLocal=false'))).toBe(true)
    wrapper.unmount()
  })

  it('passes both filters to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventorySpecialOnHandPage, {
      path: '/admin/reports/inventory/inventory-special-on-hand',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="special-on-hand-include-local"] input').trigger('click')
    await wrapper.get('[data-testid="special-on-hand-include-lsp"] input').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/special-on-hand?includeLocal=false'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.inventory.inventory-special-on-hand.filters') ?? '{}'))
      .toEqual({ includeLocal: false, includeLsp: true })

    await wrapper.get('[data-testid="special-on-hand-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/special-on-hand/export?includeLocal=false'))).toBe(true)
    expect(wrapper.get('[data-testid="special-on-hand-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
