import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import RestockingReportPage from '@/features/reports/RestockingReportPage.vue'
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
    if (url.includes('/restocking/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Restocking.xlsx" } })
    }
    if (url.includes('/restocking?')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', number: 'RS00028263', date: '2019-12-02',
          staffCode: '103', invoiceNumber: 'RC00191430', customer: 'VIVIAN HONG YAU',
          particular: 'Single Vision    :   SKU# 30819191 / CENTOPIC',
          sku: '30819191', quantity: 1, unitCost: 12, costAmounts: 12 },
        { rowKind: 'daily', sortOrder: '000002', number: '2019-12-02', date: '',
          staffCode: '', invoiceNumber: '', customer: '', particular: '', sku: '',
          quantity: 1, unitCost: 0, costAmounts: 12 },
        { rowKind: 'total', sortOrder: '000003', number: 'Grand Total', date: '',
          staffCode: '', invoiceNumber: '', customer: '', particular: '', sku: '',
          quantity: 16, unitCost: 0, costAmounts: 1355.68 },
      ],
      totalQuantity: 16,
      totalCost: 1355.68,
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

describe('RestockingReportPage', () => {
  it('shows the date range, the detail grid and the grand total', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(RestockingReportPage, {
      path: '/admin/reports/inventory/restocking-report',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="restocking-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="restocking-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Number', 'Date', 'Staff Code', 'Invoice Number', 'Customer',
      'Particular', 'Quantity', 'Unit Cost', 'Cost Amounts',
    ])
    expect(wrapper.text()).toContain('RS00028263')
    expect(wrapper.text()).toContain('Dec 02, 2019')
    expect(wrapper.text()).toContain('1,355.68')
    expect(calls.some((call) => call.url.includes('/restocking?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected dates to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(RestockingReportPage, {
      path: '/admin/reports/inventory/restocking-report',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="restocking-date-to"] input').setValue('2020-01-31')
    await wrapper.get('[data-testid="restocking-date-from"] input').setValue('2020-01-01')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/restocking?')
      && call.url.includes('dateFrom=2020-01-01')
      && call.url.includes('dateTo=2020-01-31'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.inventory.restocking-report.filters') ?? '{}'))
      .toEqual({ dateFrom: '2020-01-01', dateTo: '2020-01-31' })

    await wrapper.get('[data-testid="restocking-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/restocking/export?')
      && call.url.includes('dateFrom=2020-01-01'))).toBe(true)
    expect(wrapper.get('[data-testid="restocking-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })

  it('opens the shared SKU Info dialog from the particular column', async () => {
    stubApi()
    const { wrapper } = await mountInApp(RestockingReportPage, {
      path: '/admin/reports/inventory/restocking-report',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="restocking-sku-30819191"]').trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="sku-info-dialog"]')).not.toBeNull()
    wrapper.unmount()
  })
})
