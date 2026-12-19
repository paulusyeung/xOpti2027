import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import StockRejectedPage from '@/features/admin/StockRejectedPage.vue'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const skuDetail = {
  sku: '30110359', name: 'Frame', departmentName: 'Glasses', className: 'Frame',
  categoryName: 'Designer', supplierCode: '0001', supplierName: 'Seed Supplier',
  brandCode: 'AC', brandDescription: 'ACME', materialCode: 'TI',
  materialDescription: 'Titanium', model: 'MODEL-X', color: 'RED', size: '54',
  sphere: -1.25, cylinder: 0, baseCurve: 7.5, bridge: 18, temple: 135, qtyOnHand: 4,
  averageCost: 40, retailPrice: 150, leastSellingPrice: 100, lotTracked: true,
}

function rejectDocument(overrides: Record<string, unknown> = {}) {
  return {
    txNumber: 'RJ00001234',
    controlNumber: '00001234',
    status: '0',
    statusText: 'Draft',
    rejectedOn: '2024-11-17',
    staffCode: 'S1',
    supplierCode: '0001',
    originalInvoiceNumber: 'INV123',
    particulars: 'Test reject',
    totalQty: 2,
    totalAmount: 72,
    lines: [{ rowNo: 1, sku: '30110359', qty: 2, unitAmount: 36, amount: 72 }],
    ...overrides,
  }
}

interface Captured { url: string; method: string; body?: unknown }

function stubApi(options: {
  save?: () => Response
  post?: () => Response
  find?: () => Response
} = {}) {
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
    if (url.includes('/purchasing/staff')) return json([{ code: 'S1', fullName: 'Receiving Staff' }])
    if (url.includes('/purchasing/suppliers')) return json([{ code: '0001', name: 'Seed Supplier' }])
    if (url.includes('/purchasing/branches')) return json({
      defaultBranchCode: '01',
      branches: [{ code: '01', name: 'Main Branch' }],
    })
    if (url.includes('/purchasing/skus/')) return json(skuDetail)
    if (/\/purchasing\/skus\?/.test(url)) {
      return json([{ sku: '30110359', name: 'Frame', brandDescription: 'ACME', categoryName: 'Designer' }])
    }
    if (url.includes('/purchasing/rejections/drafts')) {
      return options.save?.() ?? json(rejectDocument(), method === 'POST' ? 201 : 200)
    }
    if (/\/purchasing\/rejections\/[^/]+\/post/.test(url)) {
      return options.post?.() ?? json(rejectDocument({ status: '1', statusText: 'Posted' }))
    }
    if (url.includes('/purchasing/rejections/recent')) {
      return json([
        { txNumber: 'RJ00000005', status: '1', statusText: 'Posted', dateOfEntry: '2024-11-01',
          totalAmount: 10, supplierCode: '0001', supplierName: 'Seed Supplier' },
        { txNumber: 'RJ00000004', status: '0', statusText: 'Draft', dateOfEntry: '2024-10-31',
          totalAmount: 8, supplierCode: '0001', supplierName: 'Seed Supplier' },
      ])
    }
    if (/\/purchasing\/rejections\/RJ/.test(url) && method === 'GET') {
      return options.find?.() ?? json(rejectDocument())
    }
    return json({}, 404)
  }))
  return captured
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  document.body.innerHTML = ''
})

describe('StockRejectedPage', () => {
  it('fills a line from the SKU lookup and calculates the totals', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockRejectedPage, { path: '/admin/stock-rejected' })

    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-sku-0"] input').trigger('keyup.enter')
    await flushPromises()

    const text = wrapper.text()
    expect(text).toContain('Designer')
    expect(text).toContain('ACME')
    expect(text).toContain('MODEL-X')
    expect(text).toContain('Titanium')
    expect(text).toContain('18')
    expect(text).toContain('135')
    expect((wrapper.get('[data-testid="line-unit-amount-0"] input').element as HTMLInputElement).value)
      .toBe('40')

    await wrapper.get('[data-testid="line-qty-0"] input').setValue('2')
    await flushPromises()

    expect((wrapper.get('[data-testid="stock-rejected-total-qty"] input').element as HTMLInputElement).value)
      .toBe('2')
    expect((wrapper.get('[data-testid="stock-rejected-total-amount"] input').element as HTMLInputElement).value)
      .toBe('$80.00')
    wrapper.unmount()
  })

  it('saves a draft with the legacy header and line fields, then posts it', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockRejectedPage, { path: '/admin/stock-rejected' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-rejected-supplier"] input').setValue('Seed Supplier')
    await wrapper.get('[data-testid="stock-rejected-date"] input').setValue('2024-11-17')
    await wrapper.get('[data-testid="stock-rejected-staff"] input').setValue('Receiving Staff')
    await wrapper.get('[data-testid="stock-rejected-original-invoice"] input').setValue('INV123')
    await wrapper.get('[data-testid="stock-rejected-particular"] input').setValue('Test reject')
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-qty-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-unit-amount-0"] input').setValue('36')

    await wrapper.get('[data-testid="stock-rejected-save"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const draft = captured.find((call) =>
      call.method === 'POST' && call.url.includes('/purchasing/rejections/drafts'))
    expect(draft?.body).toMatchObject({
      supplierCode: '0001',
      staffCode: 'S1',
      originalInvoiceNumber: 'INV123',
      particulars: 'Test reject',
      rejectedOn: '2024-11-17',
      lines: [{ sku: '30110359', qty: 2, unitAmount: 36 }],
    })
    expect(captured.some((call) => call.url.includes('/post'))).toBe(false)
    expect(wrapper.get('[data-testid="stock-rejected-saved"]').text()).toContain('Draft')

    await wrapper.get('[data-testid="stock-rejected-post"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const post = captured.find((call) => call.url.includes('/purchasing/rejections/RJ00001234/post'))
    expect(post?.body).toEqual({ branchCode: '01' })
    expect(wrapper.get('[data-testid="stock-rejected-saved"]').text()).toContain('Posted')
    expect((wrapper.get('[data-testid="stock-rejected-save"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    expect((wrapper.get('[data-testid="stock-rejected-post"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    wrapper.unmount()
  })

  it('shows field errors returned by the rejection posting', async () => {
    stubApi({
      save: () => json({
        type: 'https://errors.xopti/validation', title: 'Validation failed', status: 400,
        errors: [{ field: 'SupplierCode', code: 'not-found', message: 'Supplier was not found.' }],
      }, 400),
    })
    const { wrapper } = await mountInApp(StockRejectedPage, { path: '/admin/stock-rejected' })
    await flushPromises()
    await wrapper.get('[data-testid="stock-rejected-supplier"] input').setValue('Seed Supplier')
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')

    await wrapper.get('[data-testid="stock-rejected-save"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="stock-rejected-error"]').text())
      .toContain('Supplier was not found.')
    wrapper.unmount()
  })

  it('requires a supplier and at least one line before saving', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockRejectedPage, { path: '/admin/stock-rejected' })

    // A brand-new document has no RJ number yet, so it cannot be posted.
    expect((wrapper.get('[data-testid="stock-rejected-post"]').element as HTMLButtonElement).disabled)
      .toBe(true)

    await wrapper.get('[data-testid="stock-rejected-save"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="stock-rejected-error"]').text())
      .toContain('Correct the highlighted entries')
    expect(wrapper.get('[data-testid="stock-rejected-supplier"]').text())
      .toContain('Supplier is required.')
    wrapper.unmount()
  })

  it('loads the recent transactions from the rejection table for the FIND dropdown', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockRejectedPage, { path: '/admin/stock-rejected' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-rejected-find"]').trigger('click')
    await flushPromises()

    expect(captured.some((call) => call.url.includes('/purchasing/rejections/recent'))).toBe(true)
    wrapper.unmount()
  })

  it('runs the FIND lookup as soon as a recent transaction is picked', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockRejectedPage, { path: '/admin/stock-rejected' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-rejected-find"]').trigger('click')
    await flushPromises()
    const recentSelect = wrapper.findAllComponents({ name: 'VSelect' })
      .find((component) => component.props('label') === 'Recent transactions')
    expect(recentSelect).toBeDefined()
    recentSelect!.vm.$emit('update:modelValue', 'RJ00000005')
    await flushPromises()
    await flushPromises()

    expect(captured.some((call) =>
      call.method === 'GET' && call.url.includes('/purchasing/rejections/RJ00000005'))).toBe(true)
    wrapper.unmount()
  })

  it('focuses the SKU field of a newly added line', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockRejectedPage, { path: '/admin/stock-rejected' })

    await wrapper.get('[data-testid="stock-rejected-add-line"]').trigger('click')
    await flushPromises()

    expect(document.activeElement).toBe(
      wrapper.get('[data-testid="line-sku-1"] input').element)
    wrapper.unmount()
  })

  it('pins the measure columns while the dimension columns scroll', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockRejectedPage, { path: '/admin/stock-rejected' })

    const headers = wrapper.findAll('[data-testid="stock-rejected-lines"] thead th')
    expect(headers).toHaveLength(17)
    const frozen = headers.filter((cell) => cell.element.classList.contains('frozen'))
    expect(frozen).toHaveLength(4)
    const widths = frozen.map((cell) =>
      Number.parseFloat((cell.element as HTMLElement).style.width) || 0)
    frozen.forEach((cell, index) => {
      const expected = widths.slice(index + 1).reduce((sum, width) => sum + width, 0)
      expect((cell.element as HTMLElement).style.right).toBe(`${expected}px`)
    })
    wrapper.unmount()
  })
})
