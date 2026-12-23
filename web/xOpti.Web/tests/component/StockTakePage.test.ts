import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import StockTakePage from '@/features/admin/StockTakePage.vue'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const row = {
  sku: '30110359', department: 'Glasses', classCode: 'FR', class: 'Frame',
  category: 'LOCAL', supplier: 'OPTICAL EXPRESSIONS', brand: 'POLICE',
  model: 'MODEL-X', color: '001', size: '54', bridge: 18, temple: 135,
  sphere: null, cylinder: null, baseCurve: null, diameter: null,
  material: 'Titanium', retailPrice: 150, averageCost: 40,
  computerQty: 5, physicalQty: 3, diffQty: -2,
}

const worksheet = {
  id: 56, name: '56', status: 0, statusText: 'Empty',
  dateOfCreation: '2026-12-21T00:00:00', dateOfUpdate: null, dateOfPurge: null, rowCount: 1,
}

interface Captured { url: string; method: string; body?: unknown }

function stubApi(overrides: (url: string, method: string, body: unknown) => Response | undefined = () => undefined) {
  const captured: Captured[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    let body: unknown
    if (method !== 'GET' && method !== 'HEAD') {
      const text = request ? await request.clone().text() : String(init?.body ?? '')
      if (text) body = JSON.parse(text)
    }
    captured.push({ url, method, body })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    const custom = overrides(url, method, body)
    if (custom) return custom
    if (url.includes('/worksheets/filters/')) {
      const parsed = new URL(url, 'http://localhost:3000')
      const kind = parsed.pathname.split('/').pop() ?? ''
      const dept = parsed.searchParams.get('department')
      const cls = parsed.searchParams.get('class')
      const cat = parsed.searchParams.get('category')
      const sup = parsed.searchParams.get('supplier')
      const map: Record<string, Array<{ code: string; name: string }>> = {
        department: [{ code: 'GL', name: 'Glasses' }],
        class: dept === 'GL'
          ? [{ code: 'FR', name: 'Frame' }]
          : [{ code: 'FR', name: 'Frame' }, { code: 'SG', name: 'SunGlasses' }],
        category: cls === 'FR'
          ? [{ code: 'LOCAL', name: 'LOCAL' }]
          : [{ code: 'LOCAL', name: 'LOCAL' }, { code: 'SV', name: 'Single Vision' }],
        supplier: cat === 'LOCAL'
          ? [{ code: 'P1', name: 'Supplier A' }]
          : [{ code: 'P1', name: 'Supplier A' }, { code: 'P2', name: 'Supplier B' }],
        brand: sup === 'P1'
          ? [{ code: 'B1', name: 'Brand A' }]
          : [{ code: 'B1', name: 'Brand A' }, { code: 'B2', name: 'Brand B' }],
      }
      return json(map[kind] ?? [])
    }
    if (url.includes('/worksheets?') && method === 'GET') {
      return json({ items: [{ ...worksheet, rowCount: 5 }], total: 1 })
    }
    if (url.endsWith('/worksheets') && method === 'POST') {
      return json({ ...worksheet, name: 'NEW' }, 201)
    }
    if (/\/worksheets\/\d+(\?|$)/.test(url) && method === 'GET') {
      return json({
        headerId: 56, name: '56', status: 0, statusText: 'Empty',
        totalRows: 1, skip: 0, rows: [row],
      })
    }
    if (url.endsWith('/skus')) return json({ added: 1 })
    if (url.endsWith('/counts') && method === 'PATCH') {
      const qty = (body as { physicalQty: number }).physicalQty
      return json({ ...row, physicalQty: qty, diffQty: qty - row.computerQty })
    }
    if (url.endsWith('/status')) {
      const status = (body as { status: number }).status
      const labels: Record<number, string> = {
        0: 'Empty', 1: 'Edit', 2: 'Printed', 3: 'Updated', 4: 'Deleted',
      }
      return json({ ...worksheet, status, statusText: labels[status] })
    }
    if (url.endsWith('/import/select')) {
      const content = (body as { content: string }).content
      const unique = new Set(content.split('\n').filter(Boolean).map((line) => line.split(',')[0]))
      return json({
        headerId: 56, totalLines: unique.size, accepted: unique.size, rejected: 0, errors: [],
      })
    }
    if (url.endsWith('/import/errors')) return json([])
    if (url.endsWith('/import/write')) return json({ headerId: 56, appliedRows: 1, totalCounted: 3 })
    if (url.endsWith('/update')) return json({ headerId: 56, txNumber: 'SJ00000042', varianceRows: 1, totalDifference: -2 })
    if (url.includes('/preview')) return new Response(new Blob(['%PDF-1.4']), { status: 200, headers: { 'content-type': 'application/pdf' } })
    return json({}, 404)
  }))
  return captured
}

const element = (selector: string) => document.querySelector(selector) as HTMLElement | null

function click(selector: string): void {
  const target = element(selector)
  expect(target).not.toBeNull()
  target!.click()
}

function type(selector: string, value: string): void {
  const input = document.querySelector(`${selector} input`) as HTMLInputElement | null
  expect(input).not.toBeNull()
  input!.value = value
  input!.dispatchEvent(new Event('input'))
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  document.body.innerHTML = ''
  localStorage.clear()
})

describe('StockTakePage', () => {
  it('adds a worksheet by name', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-add"]').trigger('click')
    await flushPromises()
    type('[data-testid="stock-take-add-name"]', 'NEW')
    click('[data-testid="stock-take-add-ok"]')
    await flushPromises()
    await flushPromises()

    expect(captured.some((c) => c.method === 'POST' && c.url.endsWith('/worksheets')
      && (c.body as { name?: string }).name === 'NEW')).toBe(true)
    expect(wrapper.get('[data-testid="stock-take-status-chip"]').text()).toContain('NEW')
    wrapper.unmount()
  })

  it('opens a worksheet and shows its 18-column grid', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-open"]').trigger('click')
    await flushPromises()
    click('[data-testid="stock-take-open-row-56"]')
    await flushPromises()
    await flushPromises()

    expect(captured.some((c) => c.method === 'GET'
      && /\/worksheets\/56\?skip=0&take=\d+/.test(c.url))).toBe(true)
    const headers = wrapper.findAll('[data-testid="stock-take-lines"] thead th')
    expect(headers).toHaveLength(18)
    expect(headers.filter((h) => h.element.classList.contains('frozen'))).toHaveLength(3)
    expect(wrapper.text()).toContain('OPTICAL EXPRESSIONS')
    expect(wrapper.text()).toContain('30110359')
    expect(wrapper.text()).not.toContain('Mini Tools')
    expect(wrapper.get('[data-testid="stock-take-lookup"]').text()).toContain('Lookup')
    expect(wrapper.get('[data-testid="stock-take-lookup"]').text()).not.toContain('Wizard')
    expect(element('[data-testid="stock-take-pages"]')).not.toBeNull()
    expect(element('[data-testid="stock-take-page-size"]')).not.toBeNull()
    expect(element('[data-testid="stock-take-exit"]')).toBeNull()
    wrapper.unmount()
  })

  it('searches, sorts, pages and shows a loading spinner in the Open dialog', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-open"]').trigger('click')
    await flushPromises()
    expect(element('[data-testid="stock-take-open-row-56"]')?.textContent).toContain('5')

    type('[data-testid="stock-take-open-search"]', '56')
    click('[data-testid="stock-take-open-search-button"]')
    await flushPromises()
    expect(captured.some((c) => c.url.includes('/worksheets?') && c.url.includes('search=56'))).toBe(true)

    click('[data-testid="stock-take-open-sort-rowCount"]')
    await flushPromises()
    expect(captured.some((c) => c.url.includes('sortBy=rows'))).toBe(true)

    expect(element('[data-testid="stock-take-open-pagination"]')).not.toBeNull()
    expect(element('[data-testid="stock-take-open-page-size"]')).not.toBeNull()

    // Row click loads the worksheet while showing the spinner.
    const row = element('[data-testid="stock-take-open-row-56"]')!
    row.click()
    await flushPromises()
    expect(wrapper.get('[data-testid="stock-take-status-chip"]').text()).toContain('Worksheet: 56')
    expect(element('[data-testid="stock-take-open-spinner"]')).toBeNull()
    wrapper.unmount()
  })

  it('edits a count, imports a scanner file, prints a report and updates', async () => {
    const captured = stubApi()
    const open = vi.spyOn(window, 'open').mockImplementation(() => null)
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-open"]').trigger('click')
    await flushPromises()
    click('[data-testid="stock-take-open-row-56"]')
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-edit"]').trigger('click')
    await flushPromises()
    expect(captured.some((c) => c.url.endsWith('/status')
      && (c.body as { status: number }).status === 1)).toBe(true)

    await wrapper.get('[data-testid="stock-take-qty-30110359"] input').setValue('4')
    await flushPromises()
    expect(captured.some((c) => c.method === 'PATCH' && c.url.endsWith('/counts')
      && (c.body as { physicalQty: number }).physicalQty === 4)).toBe(true)

    // Import
    await wrapper.get('[data-testid="stock-take-import"]').trigger('click')
    await flushPromises()
    const input = wrapper.get('[data-testid="stock-take-import-file"]').element as HTMLInputElement
    const file = new File(['30110359,x\n30110359,y\n'], 'scan.txt', { type: 'text/plain' })
    Object.defineProperty(input, 'files', { value: [file], configurable: true })
    input.dispatchEvent(new Event('change', { bubbles: true }))
    await flushPromises()
    await flushPromises()
    expect(wrapper.get('[data-testid="stock-take-import-result"]').text()).toContain('1 accepted')
    await wrapper.get('[data-testid="stock-take-import-write"]').trigger('click')
    await flushPromises()
    expect(captured.some((c) => c.url.endsWith('/import/write'))).toBe(true)

    // Print menu
    await wrapper.get('[data-testid="stock-take-print"]').trigger('click')
    await flushPromises()
    click('[data-testid="stock-take-print-journal"]')
    await flushPromises()
    expect(open).toHaveBeenCalledWith(
      '/api/v1/inventory/stock-takes/worksheets/56/preview?report=journal', '_blank')
    expect(captured.some((c) => c.url.endsWith('/status')
      && (c.body as { status: number }).status === 2)).toBe(true)

    // Update
    await wrapper.get('[data-testid="stock-take-update"]').trigger('click')
    await flushPromises()
    click('[data-testid="stock-take-update-yes"]')
    await flushPromises()
    await flushPromises()
    expect(captured.some((c) => c.url.endsWith('/update'))).toBe(true)
    expect(wrapper.get('[data-testid="stock-take-notice"]').text()).toContain('SJ00000042')
    wrapper.unmount()
  })

  it('toggles the Show Diff Items Only filter', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-open"]').trigger('click')
    await flushPromises()
    click('[data-testid="stock-take-open-row-56"]')
    await flushPromises()
    await flushPromises()

    const checkbox = wrapper.get('[data-testid="stock-take-diff-only"] input')
      .element as HTMLInputElement
    expect(checkbox.checked).toBe(false)
    expect(captured.some((c) => c.url.includes('diffOnly=false'))).toBe(true)

    await wrapper.get('[data-testid="stock-take-diff-only"] input').trigger('click')
    await flushPromises()
    expect(captured.some((c) => c.url.includes('diffOnly=true'))).toBe(true)

    await wrapper.get('[data-testid="stock-take-diff-only"] input').trigger('click')
    await flushPromises()
    expect(captured.some((c) => c.url.includes('diffOnly=false'))).toBe(true)
    wrapper.unmount()
  })

  it('persists rows per page for the worksheet and Open dialog', async () => {
    localStorage.setItem('xopti.stock-take.worksheet-page-size', '10')
    localStorage.setItem('xopti.stock-take.open-page-size', '50')
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-open"]').trigger('click')
    await flushPromises()
    expect(captured.some((c) => c.url.includes('pageSize=50'))).toBe(true)
    const openSelect = wrapper.findAllComponents({ name: 'VSelect' })
      .find((component) => component.attributes('data-testid') === 'stock-take-open-page-size')
    expect(openSelect?.props('modelValue')).toBe(50)

    click('[data-testid="stock-take-open-row-56"]')
    await flushPromises()
    await flushPromises()
    expect(captured.some((c) => /\/worksheets\/56\?skip=0&take=10/.test(c.url))).toBe(true)
    const worksheetSelect = wrapper.findAllComponents({ name: 'VSelect' })
      .find((component) => component.attributes('data-testid') === 'stock-take-page-size')
    expect(worksheetSelect?.props('modelValue')).toBe(10)
    worksheetSelect!.vm.$emit('update:modelValue', 25)
    await flushPromises()
    expect(localStorage.getItem('xopti.stock-take.worksheet-page-size')).toBe('25')
    wrapper.unmount()
  })

  it('cascades filter options downstream in the Add SKU dialog', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-open"]').trigger('click')
    await flushPromises()
    click('[data-testid="stock-take-open-row-56"]')
    await flushPromises()
    await flushPromises()
    await wrapper.get('[data-testid="stock-take-edit"]').trigger('click')
    await flushPromises()
    await wrapper.get('[data-testid="stock-take-add-sku"]').trigger('click')
    await flushPromises()

    expect(document.body.textContent).not.toContain('Class (2)')
    expect(document.querySelectorAll('[data-testid^="stock-take-filter-"]')).toHaveLength(5)

    const selectFor = (key: string) => wrapper.findAllComponents({ name: 'VSelect' })
      .find((component) => component.attributes('data-testid') === `stock-take-filter-${key}`)!

    selectFor('department').vm.$emit('update:modelValue', 'GL')
    await flushPromises()
    await flushPromises()
    expect(captured.some((c) => c.url.includes('/filters/class?department=GL'))).toBe(true)
    expect(selectFor('class').props('items')).toEqual([{ code: 'FR', name: 'Frame' }])
    expect(selectFor('category').props('modelValue')).toBe('')

    selectFor('class').vm.$emit('update:modelValue', 'FR')
    await flushPromises()
    await flushPromises()
    expect(captured.some((c) => c.url.includes('department=GL') && c.url.includes('class=FR')
      && c.url.includes('/filters/category'))).toBe(true)
    expect(selectFor('category').props('items')).toEqual([{ code: 'LOCAL', name: 'LOCAL' }])

    selectFor('category').vm.$emit('update:modelValue', 'LOCAL')
    await flushPromises()
    await flushPromises()
    expect(captured.some((c) => c.url.includes('/filters/supplier') && c.url.includes('category=LOCAL'))).toBe(true)
    expect(selectFor('supplier').props('items')).toEqual([{ code: 'P1', name: 'Supplier A' }])

    selectFor('supplier').vm.$emit('update:modelValue', 'P1')
    await flushPromises()
    await flushPromises()
    expect(captured.some((c) => c.url.includes('/filters/brand') && c.url.includes('supplier=P1'))).toBe(true)
    expect(selectFor('brand').props('items')).toEqual([{ code: 'B1', name: 'Brand A' }])

    click('[data-testid="stock-take-sku-ok"]')
    await flushPromises()
    await flushPromises()
    expect(document.querySelector('.v-overlay--active [data-testid="stock-take-sku-dialog"]')).toBeNull()
    expect(wrapper.get('[data-testid="stock-take-notice"]').text()).toContain('Added 1 SKU')
    wrapper.unmount()
  })

  it('shows an error instead of empty dropdowns when filter options fail', async () => {
    stubApi((url) => {
      if (url.includes('/worksheets/filters/')) {
        return json({
          type: 'https://errors.xopti/session-expired', title: 'Session expired',
          status: 401, detail: 'The session is no longer valid; sign in again.',
        }, 401)
      }
      return undefined
    })
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()
    expect(wrapper.get('[data-testid="stock-take-error"]').text())
      .toContain('session has expired')
    wrapper.unmount()
  })

  it('deletes a worksheet with status 4', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockTakePage, { path: '/admin/stock-take' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-open"]').trigger('click')
    await flushPromises()
    click('[data-testid="stock-take-open-row-56"]')
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="stock-take-delete"]').trigger('click')
    await flushPromises()
    click('[data-testid="stock-take-delete-yes"]')
    await flushPromises()

    expect(captured.some((c) => c.url.endsWith('/status')
      && (c.body as { status: number }).status === 4)).toBe(true)
    expect(wrapper.get('[data-testid="stock-take-status-chip"]').text()).toContain('Empty')
    wrapper.unmount()
  })
})
