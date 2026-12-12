import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import StockRejectedListingPage from '@/features/reports/StockRejectedListingPage.vue'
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
    if (url.includes('/stock-rejected/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''StockRejected.xlsx" } })
    }
    if (url.includes('/admin/skus/30598065/prices')) {
      return json({ sku: '30598065', retailPrice: 300, leastSellingPrice: 271, retailMarkdownAmount: 10 })
    }
    if (url.includes('/admin/skus/30598065')) return json({ sku: '30598065', name: 'Frame' })
    if (url.includes('/admin/suppliers')) return json({ items: [], nextCursor: null })
    for (const kind of ['Department', 'Class', 'Category', 'Brand', 'Material']) {
      if (url.includes(`/admin/reference/${kind}`)) return json({ items: [], nextCursor: null })
    }
    if (url.includes('/stock-rejected?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-01', rejectNumber: 'RJ00007092',
          staffCode: '157', purchaseNumber: '', supplierName: 'IC ! BERLIN BRILLEN GMBH',
          particular: 'LOCAL - 30598065/IC ! BERLIN', sku: '30598065',
          quantity: -1, unitCost: -271, netAmount: -271, gst: 0, pst: 0, grossAmount: -271 },
        { rowKind: 'daily', sortOrder: '000002', date: '2019-12-01', rejectNumber: '',
          staffCode: '', purchaseNumber: '', supplierName: '', particular: '', sku: '',
          quantity: -12, unitCost: 0, netAmount: -3005.68, gst: 0, pst: 0, grossAmount: -3005.68 },
        { rowKind: 'total', sortOrder: '000003', date: '', rejectNumber: 'Grand Total',
          staffCode: '', purchaseNumber: '', supplierName: '', particular: '', sku: '',
          quantity: -89, unitCost: 0, netAmount: -13960.17, gst: 0, pst: 0, grossAmount: -13960.17 },
      ],
      totalQuantity: -89,
      totalNetAmount: -13960.17,
      totalGst: 0,
      totalPst: 0,
      totalGrossAmount: -13960.17,
    })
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

describe('StockRejectedListingPage', () => {
  it('shows ISO dates, the journal columns and the grand total', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(StockRejectedListingPage, {
      path: '/admin/reports/inventory/stock-rejected',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="stock-rejected-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="stock-rejected-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Date', 'Reject Number', 'Staff Code', 'Purchase Number', 'Supplier',
      'SKU Brief Note', 'Quantity', 'Unit Cost', 'Net Amounts', 'GST', 'PST', 'Gross Amounts',
    ])
    expect(wrapper.text()).toContain('RJ00007092')
    expect(wrapper.text()).toContain('2019-12-01')
    expect(wrapper.text()).toContain('-3,005.68')
    expect(wrapper.text()).toContain('Grand Total')
    expect(calls.some((call) => call.url.includes('/stock-rejected?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(StockRejectedListingPage, {
      path: '/admin/reports/inventory/stock-rejected',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="stock-rejected-date-to"] input').setValue('2021-06-30')
    await wrapper.get('[data-testid="stock-rejected-date-from"] input').setValue('2021-06-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/stock-rejected?')
      && call.url.includes('dateFrom=2021-06-01')
      && call.url.includes('dateTo=2021-06-30'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.inventory.stock-rejected.filters') ?? '{}'))
      .toEqual({ dateFrom: '2021-06-01', dateTo: '2021-06-30' })

    await wrapper.get('[data-testid="stock-rejected-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/stock-rejected/export?')
      && call.url.includes('dateFrom=2021-06-01'))).toBe(true)
    expect(wrapper.get('[data-testid="stock-rejected-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })

  it('opens the shared SKU Info dialog from the SKU Brief Note', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockRejectedListingPage, {
      path: '/admin/reports/inventory/stock-rejected',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="stock-rejected-sku-30598065"]').trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="sku-info-dialog"]')).not.toBeNull()
    wrapper.unmount()
  })
})
