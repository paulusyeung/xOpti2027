import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import SalesByLspPage from '@/features/analytics/SalesByLspPage.vue'
import { setRuntimeConfigForTests } from '@/runtime/config'
import { mockState } from '../mocks/webpivottable'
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
    if (url.includes('/olap-sales-by-lsp')) return json({
      dateFrom: '2019-12-01',
      dateTo: '2019-12-31',
      rows: [
        { department: 'Glasses', class: 'Frame', category: 'Designer', supplier: 'ACME',
          brand: 'OLAP BRAND', model: 'MODEL-X', color: 'RED', size: '54',
          year: 2019, quarter: 4, month: 12, qty: 2, lsp: 32, sales: 150, margin: 130 },
        { department: '', class: 'Frame', category: 'Designer', supplier: 'ACME',
          brand: 'OLAP BRAND', model: 'MODEL-X', color: 'RED', size: '54',
          year: 2019, quarter: 4, month: 12, qty: -1, lsp: -40, sales: -75, margin: -65 },
      ],
      truncated: false,
      rowCap: 20000,
    })
    return json({}, 404)
  }))
  return calls
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  localStorage.clear()
  document.body.innerHTML = ''
  setRuntimeConfigForTests({ analyticsEnabled: false, wptLicenseKey: null })
  mockState.options = []
  mockState.rows = []
  mockState.configures = []
  mockState.sheets = []
})

describe('SalesByLspPage', () => {
  it('loads the default December 2019 range into the pivot with the legacy layout', async () => {
    setRuntimeConfigForTests({ analyticsEnabled: false, wptLicenseKey: 'TEST-KEY' })
    const calls = stubApi()
    const { wrapper } = await mountInApp(SalesByLspPage, {
      path: '/admin/olap/sales-by-lsp',
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="sales-by-lsp-date-from"] input')
      .element as HTMLInputElement).value).toBe('2019-12-01')
    expect((wrapper.get('[data-testid="sales-by-lsp-date-to"] input')
      .element as HTMLInputElement).value).toBe('2019-12-31')
    expect(calls.some((call) => call.url.includes('/olap-sales-by-lsp?')
      && call.url.includes('dateFrom=2019-12-01')
      && call.url.includes('dateTo=2019-12-31'))).toBe(true)
    expect(wrapper.get('[data-testid="sales-by-lsp-row-count"]').text())
      .toContain('2 sale lines')

    expect(mockState.rows).toEqual([
      { Department: 'Glasses', Class: 'Frame', Category: 'Designer', Supplier: 'ACME',
        Brand: 'OLAP BRAND', Model: 'MODEL-X', Color: 'RED', Size: '54',
        Year: 2019, Quarter: 4, Month: 12, Qty: 2, LSP: 32, Sales: 150, Margin: 130 },
      { Department: '(Blank)', Class: 'Frame', Category: 'Designer', Supplier: 'ACME',
        Brand: 'OLAP BRAND', Model: 'MODEL-X', Color: 'RED', Size: '54',
        Year: 2019, Quarter: 4, Month: 12, Qty: -1, LSP: -40, Sales: -75, Margin: -65 },
    ])

    const config = mockState.configures.at(-1) as Record<string, unknown>
    expect(config.rows).toEqual(['Department', 'Class', 'Category'])
    expect(config.columns).toEqual(['Year', 'Month', 'Quarter'])
    const values = config.values as Array<Record<string, unknown>>
    expect(values.map((value) => value.field)).toEqual(['Qty', 'LSP', 'Sales', 'Margin', 'Ratio'])
    expect(values.at(-1)?.format).toEqual({ category: 'NUMBER', decimal: 2, separatorFlag: true })
    expect(typeof values.at(-1)?.formatter).toBe('function')
    expect((values.at(-1)?.formatter as (value: unknown) => string)(75.05)).toBe('% 75.05')
    wrapper.unmount()
  })

  it('passes the selected dates on Run and persists them', async () => {
    setRuntimeConfigForTests({ analyticsEnabled: false, wptLicenseKey: 'TEST-KEY' })
    const calls = stubApi()
    const { wrapper } = await mountInApp(SalesByLspPage, {
      path: '/admin/olap/sales-by-lsp',
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    calls.length = 0

    await wrapper.get('[data-testid="sales-by-lsp-date-to"] input').setValue('2024-11-30')
    await wrapper.get('[data-testid="sales-by-lsp-date-from"] input').setValue('2024-11-01')
    await wrapper.get('[data-testid="sales-by-lsp-run"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect(calls.some((call) => call.url.includes('/olap-sales-by-lsp?')
      && call.url.includes('dateFrom=2024-11-01')
      && call.url.includes('dateTo=2024-11-30'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.olap.sales-by-lsp.filters') ?? '{}'))
      .toEqual({ dateFrom: '2024-11-01', dateTo: '2024-11-30' })
    wrapper.unmount()
  })

  it('restores a saved pivot layout instead of the default config', async () => {
    setRuntimeConfigForTests({ analyticsEnabled: false, wptLicenseKey: null })
    localStorage.setItem('xopti.olap.sales-by-lsp.pivot', JSON.stringify({
      pivot: { rows: ['Department'], columns: ['Year'], values: [], fields: {} },
      collapsed: { 'Glasses': true },
      options: { expandRows: false },
    }))
    stubApi()

    const { wrapper } = await mountInApp(SalesByLspPage, {
      path: '/admin/olap/sales-by-lsp',
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect(mockState.sheets).toHaveLength(1)
    expect(mockState.sheets[0]).toMatchObject({
      pivot: { rows: ['Department'], columns: ['Year'] },
      collapsed: { Glasses: true },
    })
    // The default configurePivot layout is not applied when restoring.
    expect(mockState.configures).toHaveLength(0)
    wrapper.unmount()
  })

  it('persists pivot changes and clears them on Reset', async () => {
    setRuntimeConfigForTests({ analyticsEnabled: false, wptLicenseKey: null })
    stubApi()

    const { wrapper } = await mountInApp(SalesByLspPage, {
      path: '/admin/olap/sales-by-lsp',
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    const element = document.querySelector('web-pivot-table') as unknown as {
      emitChanged(): void
    }
    element.emitChanged()
    await new Promise((resolve) => setTimeout(resolve, 350))

    const saved = localStorage.getItem('xopti.olap.sales-by-lsp.pivot')
    expect(saved).not.toBeNull()
    expect(JSON.parse(saved!)).toMatchObject({
      pivot: { rows: ['Department', 'Class', 'Category'] },
    })

    await wrapper.get('[data-testid="sales-by-lsp-reset"]').trigger('click')
    await flushPromises()

    expect(localStorage.getItem('xopti.olap.sales-by-lsp.pivot')).toBeNull()
    wrapper.unmount()
  })

  it('loads on the free community licence without a licence key', async () => {
    setRuntimeConfigForTests({ analyticsEnabled: false, wptLicenseKey: null })
    const calls = stubApi()

    const { wrapper } = await mountInApp(SalesByLspPage, {
      path: '/admin/olap/sales-by-lsp',
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect(wrapper.find('[data-testid="sales-by-lsp-config-error"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="wpt-view"]').exists()).toBe(true)
    expect(calls.some((call) => call.url.includes('/olap-sales-by-lsp'))).toBe(true)
    const config = mockState.configures.at(-1) as Record<string, unknown>
    expect(config.expandRows).toBe(false)
    expect(config.expandCols).toBe(false)
    wrapper.unmount()
  })
})
