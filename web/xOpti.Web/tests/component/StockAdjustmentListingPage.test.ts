import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import StockAdjustmentListingPage from '@/features/reports/StockAdjustmentListingPage.vue'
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
    if (url.includes('/stock-adjustment/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''StockAdjustment.xlsx" } })
    }
    if (url.includes('/admin/skus/20008314/prices')) {
      return json({ sku: '20008314', retailPrice: 120, leastSellingPrice: 60, retailMarkdownAmount: 10 })
    }
    if (url.includes('/admin/skus/20008314')) return json({ sku: '20008314', name: 'Lens' })
    if (url.includes('/admin/suppliers')) {
      return json({ items: [], nextCursor: null })
    }
    for (const kind of ['Department', 'Class', 'Category', 'Brand', 'Material']) {
      if (url.includes(`/admin/reference/${kind}`)) return json({ items: [], nextCursor: null })
    }
    if (url.includes('/stock-adjustment?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', sku: '20008314', date: '2019-12-10',
          adjustmentNumber: 'SJ00002942', referenceNumber: '', staffCode: '103',
          particulars: '', particular: 'Single Vision - HOYA', quantity: 3, amount: 4.2 },
        { rowKind: 'detail', sortOrder: '000002', sku: '30844636', date: '2019-12-10',
          adjustmentNumber: 'SJ00002942', referenceNumber: '', staffCode: '103',
          particulars: '', particular: 'LOCAL - ALEXANDER McQUEEN', quantity: -1, amount: -187.06 },
        { rowKind: 'daily', sortOrder: '000003', sku: '', date: '2019-12-10',
          adjustmentNumber: '', referenceNumber: '', staffCode: '',
          particulars: '', particular: '', quantity: 2, amount: -182.86 },
        { rowKind: 'total', sortOrder: '000004', sku: '', date: '',
          adjustmentNumber: 'Grand Total', referenceNumber: '', staffCode: '',
          particulars: '', particular: '', quantity: 14, amount: 130.04 },
      ],
      totalQuantity: 14,
      totalAmount: 130.04,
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

describe('StockAdjustmentListingPage', () => {
  it('shows SKU first with the date range, daily subtotal and grand total', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentListingPage, {
      path: '/admin/reports/inventory/stock-adjustment',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="stock-adjustment-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="stock-adjustment-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    expect(wrapper.findAll('thead th').map((th) => th.text()).slice(0, 4)).toEqual([
      'SKU No.', 'Date', 'Adjustment Number', 'Reference Number',
    ])
    expect(wrapper.text()).toContain('20008314')
    expect(wrapper.text()).toContain('Dec 10, 2019')
    expect(wrapper.text()).toContain('(1)')
    expect(wrapper.text()).toContain('-182.86')
    expect(wrapper.text()).toContain('Grand Total')
    expect(wrapper.text()).toContain('130.04')
    expect(calls.some((call) => call.url.includes('/stock-adjustment?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentListingPage, {
      path: '/admin/reports/inventory/stock-adjustment',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="stock-adjustment-date-to"] input').setValue('2020-01-31')
    await wrapper.get('[data-testid="stock-adjustment-date-from"] input').setValue('2020-01-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/stock-adjustment?')
      && call.url.includes('dateFrom=2020-01-01')
      && call.url.includes('dateTo=2020-01-31'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.inventory.stock-adjustment.filters') ?? '{}'))
      .toEqual({ dateFrom: '2020-01-01', dateTo: '2020-01-31' })

    await wrapper.get('[data-testid="stock-adjustment-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/stock-adjustment/export?')
      && call.url.includes('dateFrom=2020-01-01'))).toBe(true)
    expect(wrapper.get('[data-testid="stock-adjustment-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })

  it('opens the shared SKU Info dialog from the first column', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentListingPage, {
      path: '/admin/reports/inventory/stock-adjustment',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="stock-adjustment-sku-20008314"]').trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="sku-info-dialog"]')).not.toBeNull()
    wrapper.unmount()
  })
})
