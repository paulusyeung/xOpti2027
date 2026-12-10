import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InventoryOnHandSummaryPage from '@/features/reports/InventoryOnHandSummaryPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const tabs = [
  {
    key: 'all', title: 'All Sales Departments',
    columns: [{ code: 'CL', name: 'Clips-on' }, { code: 'FM', name: 'Frame' }],
    rows: [
      { rowCode: 'AC', rowName: 'Acessories', measure: '*** Quantity',
        values: { CL: 20, FM: 0 }, total: 20 },
      { rowCode: 'AC', rowName: 'Acessories', measure: '$ Dollars Cost',
        values: { CL: 456.66, FM: 0 }, total: 456.66 },
    ],
  },
  {
    key: 'accessories', title: 'Accessories',
    columns: [{ code: 'C1', name: 'Clips' }, { code: 'C2', name: 'FLIP' }],
    rows: [
      { rowCode: 'CL', rowName: 'Clips-on', measure: '*** Quantity',
        values: { C1: 18, C2: 2 }, total: 20 },
    ],
  },
  {
    key: 'glasses', title: 'Glasses',
    columns: [{ code: 'L1', name: 'LOCAL' }, { code: 'L2', name: 'Non-Bonus' }],
    rows: [
      { rowCode: 'FM', rowName: 'Frame', measure: '*** Quantity',
        values: { L1: 1082, L2: 105 }, total: 1187 },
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
    if (url.includes('/on-hand-summary/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Summary.xlsx" } })
    }
    if (url.includes('/on-hand-summary?')) {
      return json(url.includes('includeLsp=true')
        ? { tabs, includeLsp: true }
        : { tabs, includeLsp: false })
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

describe('InventoryOnHandSummaryPage', () => {
  it('renders three index tabs with their own cross-tabs', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventoryOnHandSummaryPage, {
      path: '/admin/reports/inventory/inventory-on-hand-summary',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="on-hand-summary-include-lsp"] input')
      .element as HTMLInputElement).checked).toBe(false)
    for (const tab of tabs) {
      expect(wrapper.get(`[data-testid="on-hand-summary-tab-${tab.key}"]`).text())
        .toContain(tab.title)
    }
    expect(wrapper.findAll('thead th').map((th) => th.text()))
      .toEqual(['Department', 'Measure', 'Clips-on', 'Frame', 'Total'])
    expect(wrapper.text()).toContain('456.66')
    expect(calls.some((call) => call.url.includes('/on-hand-summary?') &&
      !call.url.includes('includeLsp'))).toBe(true)
    wrapper.unmount()
  })

  it('reloads with LSP included, persists it and exports to Excel', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventoryOnHandSummaryPage, {
      path: '/admin/reports/inventory/inventory-on-hand-summary',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="on-hand-summary-include-lsp"] input').trigger('click')
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/on-hand-summary?includeLsp=true'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.inventory.inventory-on-hand-summary.filters') ?? '{}'))
      .toEqual({ includeLsp: true })

    await wrapper.get('[data-testid="on-hand-summary-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/on-hand-summary/export?includeLsp=true'))).toBe(true)
    expect(wrapper.get('[data-testid="on-hand-summary-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
