import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import StockAdjustmentPage from '@/features/admin/StockAdjustmentPage.vue'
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
  averageCost: 40, leastSellingPrice: 100, lotTracked: true,
}

function adjustmentDocument(overrides: Record<string, unknown> = {}) {
  return {
    txNumber: 'SJ00001234',
    controlNumber: '00001234',
    status: '0',
    statusText: 'Draft',
    adjustedOn: '2024-11-17',
    staffCode: 'S1',
    referenceNumber: 'REF123',
    particulars: 'Test adjust',
    totalQtyIncr: 2,
    totalQtyDecr: 1,
    lines: [
      { rowNo: 1, sku: '30110359', qtyIncr: 2, qtyDecr: 0, remarks: 'counted', unitAmount: 40, amount: 80 },
      { rowNo: 2, sku: '30110360', qtyIncr: 0, qtyDecr: 1, remarks: 'broken', unitAmount: 30, amount: -30 },
    ],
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
    if (url.includes('/purchasing/branches')) return json({
      defaultBranchCode: '01',
      branches: [{ code: '01', name: 'Main Branch' }],
    })
    if (url.includes('/purchasing/skus/')) return json(skuDetail)
    if (/\/purchasing\/skus\?/.test(url)) {
      return json([{ sku: '30110359', name: 'Frame', brandDescription: 'ACME', categoryName: 'Designer' }])
    }
    if (url.includes('/inventory/adjustments/drafts')) {
      return options.save?.() ?? json(adjustmentDocument(), method === 'POST' ? 201 : 200)
    }
    if (/\/inventory\/adjustments\/[^/]+\/post/.test(url)) {
      return options.post?.() ?? json(adjustmentDocument({ status: '1', statusText: 'Posted' }))
    }
    if (url.includes('/inventory/adjustments/recent')) {
      return json([
        { txNumber: 'SJ00000005', status: '1', statusText: 'Posted', dateOfEntry: '2024-11-01',
          totalQty: 2, referenceNumber: 'REF1' },
        { txNumber: 'SJ00000004', status: '0', statusText: 'Draft', dateOfEntry: '2024-10-31',
          totalQty: -1, referenceNumber: 'REF2' },
      ])
    }
    if (/\/inventory\/adjustments\/SJ/.test(url) && method === 'GET') {
      return options.find?.() ?? json(adjustmentDocument())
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

describe('StockAdjustmentPage', () => {
  it('fills a line from the SKU lookup and totals Qty + / Qty -', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentPage, { path: '/admin/stock-adjustment' })

    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-sku-0"] input').trigger('keyup.enter')
    await flushPromises()

    const text = wrapper.text()
    expect(text).toContain('Designer')
    expect(text).toContain('ACME')
    expect(text).toContain('MODEL-X')
    expect(text).toContain('18')
    expect(text).toContain('135')

    await wrapper.get('[data-testid="line-qty-incr-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-remarks-0"] input').setValue('counted')
    await flushPromises()

    expect((wrapper.get('[data-testid="stock-adjustment-total-qty-incr"] input').element as HTMLInputElement).value)
      .toBe('2')
    expect((wrapper.get('[data-testid="stock-adjustment-total-qty-decr"] input').element as HTMLInputElement).value)
      .toBe('0')
    wrapper.unmount()
  })

  it('saves a draft with the legacy fields, then posts it', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentPage, { path: '/admin/stock-adjustment' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-adjustment-staff"] input').setValue('Receiving Staff')
    await wrapper.get('[data-testid="stock-adjustment-date"] input').setValue('2024-11-17')
    await wrapper.get('[data-testid="stock-adjustment-reference"] input').setValue('REF123')
    await wrapper.get('[data-testid="stock-adjustment-particular"] input').setValue('Test adjust')
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-qty-incr-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-remarks-0"] input').setValue('counted')

    await wrapper.get('[data-testid="stock-adjustment-save"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const draft = captured.find((call) =>
      call.method === 'POST' && call.url.includes('/inventory/adjustments/drafts'))
    expect(draft?.body).toMatchObject({
      staffCode: 'S1',
      referenceNumber: 'REF123',
      particulars: 'Test adjust',
      adjustedOn: '2024-11-17',
      lines: [{ sku: '30110359', qtyIncr: 2, qtyDecr: 0, remarks: 'counted' }],
    })
    expect(captured.some((call) => call.url.includes('/post'))).toBe(false)
    expect(wrapper.get('[data-testid="stock-adjustment-saved"]').text()).toContain('Draft')

    await wrapper.get('[data-testid="stock-adjustment-post"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const post = captured.find((call) => call.url.includes('/inventory/adjustments/SJ00001234/post'))
    expect(post?.body).toEqual({ branchCode: '01' })
    expect(wrapper.get('[data-testid="stock-adjustment-saved"]').text()).toContain('Posted')
    expect((wrapper.get('[data-testid="stock-adjustment-save"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    expect((wrapper.get('[data-testid="stock-adjustment-post"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    wrapper.unmount()
  })

  it('rejects a line with both Qty + and Qty -', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentPage, { path: '/admin/stock-adjustment' })
    await flushPromises()
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-qty-incr-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-qty-decr-0"] input').setValue('1')

    await wrapper.get('[data-testid="stock-adjustment-save"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="stock-adjustment-error"]').text())
      .toContain('Enter only one of Qty + or Qty -.')
    wrapper.unmount()
  })

  it('disables POST on a new document and loads recent adjustments for FIND', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentPage, { path: '/admin/stock-adjustment' })
    await flushPromises()

    expect((wrapper.get('[data-testid="stock-adjustment-post"]').element as HTMLButtonElement).disabled)
      .toBe(true)

    await wrapper.get('[data-testid="stock-adjustment-find"]').trigger('click')
    await flushPromises()

    expect(captured.some((call) => call.url.includes('/inventory/adjustments/recent'))).toBe(true)
    wrapper.unmount()
  })

  it('runs the FIND lookup as soon as a recent transaction is picked', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentPage, { path: '/admin/stock-adjustment' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-adjustment-find"]').trigger('click')
    await flushPromises()
    const recentSelect = wrapper.findAllComponents({ name: 'VSelect' })
      .find((component) => component.props('label') === 'Recent transactions')
    expect(recentSelect).toBeDefined()
    recentSelect!.vm.$emit('update:modelValue', 'SJ00000005')
    await flushPromises()
    await flushPromises()

    expect(captured.some((call) =>
      call.method === 'GET' && call.url.includes('/inventory/adjustments/SJ00000005'))).toBe(true)
    wrapper.unmount()
  })

  it('focuses the SKU field of a newly added line', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentPage, { path: '/admin/stock-adjustment' })

    await wrapper.get('[data-testid="stock-adjustment-add-line"]').trigger('click')
    await flushPromises()

    expect(document.activeElement).toBe(
      wrapper.get('[data-testid="line-sku-1"] input').element)
    wrapper.unmount()
  })

  it('pins Qty +, Qty -, Remarks and the action after the scrolling dimensions', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockAdjustmentPage, { path: '/admin/stock-adjustment' })

    const headers = wrapper.findAll('[data-testid="stock-adjustment-lines"] thead th')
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
