import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import StockReceivedListingPage from '@/features/reports/StockReceivedListingPage.vue'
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
    if (url.includes('/stock-received/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''StockReceived.xlsx" } })
    }
    if (url.includes('/admin/skus/30880641/prices')) {
      return json({ sku: '30880641', retailPrice: 300, leastSellingPrice: 296, retailMarkdownAmount: 10 })
    }
    if (url.includes('/admin/skus/30880641')) return json({ sku: '30880641', name: 'Frame' })
    if (url.includes('/admin/suppliers')) return json({ items: [], nextCursor: null })
    for (const kind of ['Department', 'Class', 'Category', 'Brand', 'Material']) {
      if (url.includes(`/admin/reference/${kind}`)) return json({ items: [], nextCursor: null })
    }
    if (url.includes('/stock-received?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'header', sortOrder: '000001', date: '', receivedNumber: 'SR00105701',
          staffCode: '106', invoiceNumber: 'SH01070812', purchaseNumber: '',
          supplierName: 'LINDBERG', particular: '', sku: '',
          quantity: 0, unitLsp: 0, unitCost: 0, netPurchase: 296, allTax: 0, freight: 15, grossPurchase: 311 },
        { rowKind: 'detail', sortOrder: '000002', date: '2019-12-02', receivedNumber: 'SR00105701',
          staffCode: '106', invoiceNumber: 'SH01070812', purchaseNumber: '',
          supplierName: 'LINDBERG', particular: 'LOCAL - 30880641/LINDBERG', sku: '30880641',
          quantity: 1, unitLsp: 296, unitCost: 296, netPurchase: 296, allTax: 0, freight: 0, grossPurchase: 0 },
        { rowKind: 'daily', sortOrder: '000003', date: '2019-12-02', receivedNumber: '',
          staffCode: '', invoiceNumber: '', purchaseNumber: '', supplierName: '',
          particular: '', sku: '', quantity: 75, unitLsp: 0, unitCost: 0,
          netPurchase: 17486.12, allTax: 0, freight: 30, grossPurchase: 17516.12 },
        { rowKind: 'total', sortOrder: '000004', date: '', receivedNumber: 'Grand Total',
          staffCode: '', invoiceNumber: '', purchaseNumber: '', supplierName: '',
          particular: '', sku: '', quantity: 1010, unitLsp: 0, unitCost: 0,
          netPurchase: 73442.45, allTax: 0, freight: 205.16, grossPurchase: 73724.01 },
      ],
      totalQuantity: 1010,
      totalNetPurchase: 73442.45,
      totalAllTax: 0,
      totalFreight: 205.16,
      totalGrossPurchase: 73724.01,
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

describe('StockReceivedListingPage', () => {
  it('shows transaction rows with the linked SKU inside Particular', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(StockReceivedListingPage, {
      path: '/admin/reports/inventory/stock-received',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="stock-received-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="stock-received-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Date', 'Received Number', 'Staff Code', 'Invoice Number', 'Purchase Number',
      'Supplier', 'Particular (Description)', 'Quantity', 'Unit LSP', 'Unit Cost',
      'Net Purchase', 'All Tax', 'Freight', 'Gross Purchase',
    ])
    expect(wrapper.text()).toContain('SR00105701')
    expect(wrapper.text()).toContain('Dec 02, 2019')
    expect(wrapper.text()).toContain('17,516.12')
    expect(wrapper.text()).toContain('Grand Total')
    expect(wrapper.text()).toContain('73,724.01')
    expect(calls.some((call) => call.url.includes('/stock-received?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(StockReceivedListingPage, {
      path: '/admin/reports/inventory/stock-received',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="stock-received-date-to"] input').setValue('2020-01-31')
    await wrapper.get('[data-testid="stock-received-date-from"] input').setValue('2020-01-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/stock-received?')
      && call.url.includes('dateFrom=2020-01-01')
      && call.url.includes('dateTo=2020-01-31'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.inventory.stock-received.filters') ?? '{}'))
      .toEqual({ dateFrom: '2020-01-01', dateTo: '2020-01-31' })

    await wrapper.get('[data-testid="stock-received-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/stock-received/export?')
      && call.url.includes('dateFrom=2020-01-01'))).toBe(true)
    expect(wrapper.get('[data-testid="stock-received-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })

  it('opens the shared SKU Info dialog from the SKU inside Particular', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockReceivedListingPage, {
      path: '/admin/reports/inventory/stock-received',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="stock-received-sku-30880641"]').trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="sku-info-dialog"]')).not.toBeNull()
    wrapper.unmount()
  })
})
