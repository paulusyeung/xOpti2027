import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InventoryLedgerPage from '@/features/reports/InventoryLedgerPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const parent = {
  sku: 'LEDGER001', departmentCode: 'AC', departmentName: 'Accessories',
  classCode: 'CL', className: 'Clips', categoryCode: '01', categoryName: 'Category 1',
  supplierName: 'Acme Optical', brandDescription: 'Brand One', model: 'Frame 1',
  color: 'BLK', size: '52', materialDescription: 'Zyl', description: 'Ledger frame',
  qtyOnHand: 2, averageCost: 10, currentValue: 20,
  reorderLevel: 1, reorderQty: 5, saleOrderQty: 3, holdQty: 0,
  lastIssued: '2020-02-01', lastReceived: '2020-01-15',
}

const lines = [
  { date: '', type: 'B/F Balance', txNumber: '', reference: null, quantity: 0,
    netCost: 0, amount: 0, onHandQuantity: 0, onHandAverageCost: 0, onHandAmount: 0 },
  { date: '2020-01-15', type: 'SR', txNumber: 'SR1', reference: null, quantity: 3,
    netCost: 10, amount: 30, onHandQuantity: 3, onHandAverageCost: 10, onHandAmount: 30 },
]

const options = {
  departments: [{ code: 'AC', name: 'Accessories', parent: null }],
  classes: [{ code: 'CL', name: 'Clips', parent: 'AC' }],
  categories: [{ code: '01', name: 'Category 1', parent: 'AC/CL' }],
}

interface Call { url: string; method: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    calls.push({ url, method })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/inventory-reports/insufficient-stock/options')) return json(options)
    if (url.includes('/inventory-reports/ledger/preview')) {
      return new Response('pdf', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Inventory%20Ledger.pdf" } })
    }
    if (url.includes('/inventory-reports/ledger/export-excel')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition': "attachment; filename*=UTF-8''Inventory%20Ledger.xlsx" } })
    }
    if (url.includes('/inventory-reports/ledger/LEDGER001/lines')) {
      return json({ sku: 'LEDGER001', lines })
    }
    if (url.includes('/inventory-reports/ledger?')) return json({ items: [parent], totalCount: 1 })
    if (url.includes('/admin/skus/LEDGER001/prices')) {
      return json({ sku: 'LEDGER001', retailPrice: 120, leastSellingPrice: 90, retailMarkdownAmount: 10 })
    }
    if (url.includes('/admin/skus/LEDGER001')) return json({ ...parent, name: 'Frame One' })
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

async function mountPage() {
  const calls = stubApi()
  const { wrapper } = await mountInApp(InventoryLedgerPage, {
    path: '/admin/reports/inventory/inventory-ledger',
    pinia: piniaWithInventory(),
  })
  await flushPromises()
  await flushPromises()
  return { wrapper, calls }
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  localStorage.clear()
})

describe('InventoryLedgerPage', () => {
  it('defaults both extra filters to unchecked and lists the parent grid', async () => {
    const { wrapper, calls } = await mountPage()
    const excludeZero = wrapper.get('[data-testid="inventory-ledger-exclude-zero"] input')
      .element as HTMLInputElement
    const useDate = wrapper.get('[data-testid="inventory-ledger-use-received-date"] input')
      .element as HTMLInputElement
    const date = wrapper.get('[data-testid="inventory-ledger-received-date"] input')
      .element as HTMLInputElement

    expect(excludeZero.checked).toBe(false)
    expect(useDate.checked).toBe(false)
    expect(date.disabled).toBe(true)
    expect(wrapper.findAll('thead th').map((th) => th.text()).slice(0, 4)).toEqual([
      '', 'SKU No.', 'Department', 'Class',
    ])
    expect(wrapper.get('[data-testid="grid-row-LEDGER001"]').text()).toContain('Acme Optical')
    expect(calls.some((call) =>
      call.url.includes('/inventory-reports/ledger?')
      && call.url.includes('page=1')
      && call.url.includes('sortBy=sku')
      && !call.url.includes('excludeZero'))).toBe(true)
    wrapper.unmount()
  })

  it('opens the Order Planner-style calendar picker for the last received date', async () => {
    const { wrapper } = await mountPage()
    await wrapper.get('[data-testid="inventory-ledger-use-received-date"] input').trigger('click')
    await flushPromises()
    await wrapper.get('[data-testid="inventory-ledger-received-date"]').trigger('click')
    await flushPromises()

    const picker = document.body.querySelector('[data-testid="inventory-ledger-received-date-picker"]')
    expect(picker).not.toBeNull()
    expect((wrapper.get('[data-testid="inventory-ledger-received-date"] input')
      .element as HTMLInputElement).disabled).toBe(false)
    wrapper.unmount()
  })

  it('expands a SKU and renders its child movement rows', async () => {
    const { wrapper, calls } = await mountPage()
    await wrapper.get('[data-testid="grid-expand-LEDGER001"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const lines = document.body.querySelector('[data-testid="inventory-ledger-lines"]')
    expect(lines).not.toBeNull()
    expect(lines!.textContent).toContain('B/F Balance')
    expect(lines!.textContent).toContain('SR1')
    expect(calls.some((call) => call.url.includes('/ledger/LEDGER001/lines'))).toBe(true)
    wrapper.unmount()
  })

  it('downloads an Excel workbook with one worksheet per SKU', async () => {
    const { wrapper, calls } = await mountPage()
    await wrapper.get('[data-testid="inventory-ledger-export-excel"]').trigger('click')
    await flushPromises()
    await flushPromises()

    expect(calls.some((call) => call.url.includes('/inventory-reports/ledger/export-excel?')
      && call.url.includes('sortBy=sku'))).toBe(true)
    expect(wrapper.get('[data-testid="inventory-ledger-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })

  it('shows the validation detail when the export selection is too broad', async () => {
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const url = input instanceof Request ? input.url : String(input)
      if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
      if (url.includes('/insufficient-stock/options')) return json(options)
      if (url.includes('/ledger/preview')) {
        return new Response(JSON.stringify({
          type: 'https://errors.xopti/validation', title: 'Validation failed', status: 400,
          detail: 'One or more request fields are invalid.',
          errors: [{ field: 'Selection', code: 'too-many-skus',
            message: 'Narrow the selection; the PDF export is limited to 500 SKUs.' }],
        }), { status: 400, headers: { 'content-type': 'application/problem+json' } })
      }
      if (url.includes('/ledger?')) return json({ items: [parent], totalCount: 1 })
      return json({}, 404)
    }))
    const { wrapper } = await mountInApp(InventoryLedgerPage, {
      path: '/admin/reports/inventory/inventory-ledger',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await wrapper.get('[data-testid="inventory-ledger-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    expect(wrapper.get('[data-testid="inventory-ledger-error"]').text())
      .toContain('Narrow the selection')
    wrapper.unmount()
  })

  it('restores persisted filters, runs a PDF export and clears on reset', async () => {
    localStorage.setItem('xopti.report.inventory.inventory-ledger.filters', JSON.stringify({
      department: 'AC', class: 'CL', category: '01',
      excludeZero: true, useReceivedDate: true, lastReceivedBefore: '2021-01-01',
    }))
    const openSpy = vi.spyOn(window, 'open').mockReturnValue({ opener: null, focus: () => {} } as unknown as Window)
    const { wrapper, calls } = await mountPage()
    const listing = calls.filter((call) => call.url.includes('/inventory-reports/ledger?'))
    expect(listing[0]!.url).toContain('department=AC')
    expect(listing[0]!.url).toContain('excludeZero=true')
    expect(listing[0]!.url).toContain('lastReceivedBefore=2021-01-01')

    await wrapper.get('[data-testid="inventory-ledger-export"]').trigger('click')
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/inventory-reports/ledger/preview?')
      && call.url.includes('excludeZero=true'))).toBe(true)
    expect(openSpy).toHaveBeenCalledWith(
      expect.stringContaining('/api/v1/admin/inventory-reports/ledger/preview?'), '_blank')
    expect(wrapper.get('[data-testid="inventory-ledger-notice"]').text()).toContain('Opened Inventory Ledger')

    await wrapper.get('[data-testid="inventory-ledger-reset"]').trigger('click')
    await flushPromises()
    await flushPromises()
    expect(JSON.parse(localStorage.getItem('xopti.report.inventory.inventory-ledger.filters') ?? '{}'))
      .toMatchObject({ excludeZero: false, useReceivedDate: false, lastReceivedBefore: null })
    wrapper.unmount()
  })
})
