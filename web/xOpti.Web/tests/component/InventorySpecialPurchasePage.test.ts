import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InventorySpecialPurchasePage from '@/features/reports/InventorySpecialPurchasePage.vue'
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
        values: { '11': 176, '12': 3409, ALL: 3944 }, total: 3944 },
      { rowCode: 'TOTAL', rowName: 'Total', measure: '$ Dollars Cost',
        values: { '11': 35846.52, '12': 675500.45, ALL: 752878.41 }, total: 752878.41 },
    ],
  },
  {
    key: 'separately', title: 'Frame / Sun Glasses',
    columns: [{ code: 'FM|11', name: 'Frame Bonus' }, { code: 'ALL', name: 'Grand Total' }],
    rows: [
      { rowCode: 'TOTAL', rowName: 'Total', measure: '*** Quantity',
        values: { 'FM|11': 169, ALL: 3944 }, total: 3944 },
    ],
  },
  {
    key: 'brands', title: 'Brands',
    columns: [{ code: 'FM|11', name: 'Frame Bonus' }, { code: 'ALL', name: 'Grand Total' }],
    rows: [
      { rowCode: 'ZP02', rowName: 'PURCHASE BRAND', measure: '*** Quantity',
        values: { 'FM|11': 5, ALL: 5 }, total: 5 },
      { rowCode: 'TOTAL', rowName: 'Total', measure: '*** Quantity',
        values: { 'FM|11': 169, ALL: 3944 }, total: 3944 },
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
    if (url.includes('/special-purchase/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Purchase.xlsx" } })
    }
    if (url.includes('/special-purchase?')) return json({ tabs })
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

describe('InventorySpecialPurchasePage', () => {
  it('shows three tabs, the LOCAL checkbox, the date range and the legacy totals', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventorySpecialPurchasePage, {
      path: '/admin/reports/inventory/inventory-special-purchase',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="special-purchase-include-local"] input')
      .element as HTMLInputElement).checked).toBe(true)
    expect((wrapper.get('[data-testid="special-purchase-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-01-01')
    expect((wrapper.get('[data-testid="special-purchase-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    expect(wrapper.text()).not.toContain('Including LSP Cost')
    for (const tab of tabs) {
      expect(wrapper.get(`[data-testid="special-purchase-tab-${tab.key}"]`).text())
        .toContain(tab.title)
    }
    expect(wrapper.findAll('thead th').map((th) => th.text()).slice(0, 5))
      .toEqual(['Total', 'Measure', 'Bonus', 'LOCAL', 'Total'])
    expect(wrapper.text()).toContain('752,878.41')
    expect(calls.some((call) => call.url.includes('/special-purchase?')
      && call.url.includes('dateFrom=2019-01-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the LOCAL flag and the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventorySpecialPurchasePage, {
      path: '/admin/reports/inventory/inventory-special-purchase',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="special-purchase-include-local"] input').trigger('click')
    await wrapper.get('[data-testid="special-purchase-date-to"] input').setValue('2020-12-31')
    await wrapper.get('[data-testid="special-purchase-date-from"] input').setValue('2020-01-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/special-purchase?')
      && call.url.includes('includeLocal=false')
      && call.url.includes('dateFrom=2020-01-01')
      && call.url.includes('dateTo=2020-12-31'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.inventory.inventory-special-purchase.filters') ?? '{}'))
      .toEqual({ includeLocal: false, dateFrom: '2020-01-01', dateTo: '2020-12-31' })

    await wrapper.get('[data-testid="special-purchase-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/special-purchase/export?')
      && call.url.includes('includeLocal=false')
      && call.url.includes('dateFrom=2020-01-01'))).toBe(true)
    expect(wrapper.get('[data-testid="special-purchase-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
