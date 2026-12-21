import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import WholesaleInvoicePage from '@/features/wholesale/WholesaleInvoicePage.vue'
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

function invoiceDocument(overrides: Record<string, unknown> = {}) {
  return {
    txNumber: 'WC00001234',
    customerId: 7,
    customerName: 'Wholesale Buyer',
    staffCode: 'S1',
    status: 'draft',
    dateOfEntry: '2024-11-17T00:00:00Z',
    termsCode: null,
    dueDate: null,
    purchaseOrderNumber: null,
    totalSale: 72,
    taxA: 5.04,
    taxB: 7.056,
    totalAmount: 84.096,
    paid: 0,
    totalQty: 2,
    lines: [{
      rowNo: 1, sku: '30110359', description: 'Designer / ACME', quantity: 2,
      unitAmount: 40, discountAmount: 8, amount: 72, taxA: 5.04, taxB: 7.056,
      taxCode: 'B', backorderQuantity: 0,
    }],
    tenders: [{ method: 'C', amount: 0, reference: null }],
    refNumber: 'REF123',
    particulars: 'Test invoice',
    freight: 6,
    ...overrides,
  }
}

interface Captured { url: string; method: string; body?: unknown }

function stubApi() {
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
    if (url.includes('/purchasing/staff')) return json([{ code: 'S1', fullName: 'Sold Staff' }])
    if (url.includes('/purchasing/suppliers')) return json([{ code: '0001', name: 'Seed Supplier' }])
    if (url.includes('/sales/payment-methods')) return json([{ code: 'C', nameShort: 'Cash' }])
    if (url.includes('/wholesale/tax-rates')) return json({ gstRate: 5, pstRate: 7 })
    if (url.includes('/purchasing/skus/')) return json(skuDetail)
    if (/\/purchasing\/skus\?/.test(url)) {
      return json([{ sku: '30110359', name: 'Frame', brandDescription: 'ACME', categoryName: 'Designer' }])
    }
    if (url.includes('/wholesale/invoices/recent')) {
      return json([{ txNumber: 'WC00000005', status: 'posted', customerName: 'Buyer',
        totalAmount: 10, dateOfEntry: '2024-11-01' }])
    }
    if (/\/wholesale\/invoices\/[^/]+\/prints/.test(url)) {
      return new Response(new Blob(['%PDF-1.4']),
        { status: 200, headers: { 'content-type': 'application/pdf' } })
    }
    if (/\/wholesale\/invoices\/[^/]+\/post/.test(url)) {
      return json(invoiceDocument({ status: 'posted', paid: 84.096 }))
    }
    if (/\/wholesale\/invoices\/[^/]+\/backorders/.test(url)) return json([])
    if (/\/wholesale\/invoices\/[^/]+\/packing-list/.test(url)) {
      return json({ txNumber: 'WC00001234', lines: [
        { rowNo: 1, sku: '30110359', quantity: 2 },
      ] })
    }
    if (/\/wholesale\/invoices\/WC/.test(url) && method === 'GET') {
      const number = /invoices\/(WC[^/?]+)/.exec(url)?.[1]
      return json(invoiceDocument({ txNumber: number ?? 'WC00001234' }))
    }
    if (url.includes('/wholesale/invoices') && method === 'POST') return json(invoiceDocument(), 201)
    if (url.includes('/wholesale/invoices') && method === 'PUT') return json(invoiceDocument())
    return json({}, 404)
  }))
  return captured
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  document.body.innerHTML = ''
  localStorage.clear()
})

describe('WholesaleInvoicePage', () => {
  it('fills a line from the SKU lookup and totals the invoice', async () => {
    stubApi()
    const { wrapper } = await mountInApp(WholesaleInvoicePage, {
      path: '/admin/wholesale/invoices',
    })
    await flushPromises()

    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-sku-0"] input').trigger('keyup.enter')
    await flushPromises()

    expect(wrapper.text()).toContain('Designer')
    expect(wrapper.text()).toContain('ACME')
    await wrapper.get('[data-testid="line-qty-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-markdown-amount-0"] input').setValue('4')
    await flushPromises()

    expect((wrapper.get('[data-testid="invoice-total-qty"] input').element as HTMLInputElement).value)
      .toBe('2')
    expect((wrapper.get('[data-testid="invoice-net-sold"] input').element as HTMLInputElement).value)
      .toBe('$72.00')
    wrapper.unmount()
  })

  it('saves the legacy header and line fields as a draft, then posts it', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(WholesaleInvoicePage, {
      path: '/admin/wholesale/invoices',
    })
    await flushPromises()

    await wrapper.get('[data-testid="invoice-date"] input').setValue('2024-11-17')
    await wrapper.get('[data-testid="invoice-staff"] input').setValue('Sold Staff')
    await wrapper.get('[data-testid="invoice-customer"] input').setValue('Seed Supplier')
    await wrapper.get('[data-testid="invoice-ref"] input').setValue('REF123')
    await wrapper.get('[data-testid="invoice-particular"] input').setValue('Test invoice')
    await wrapper.get('[data-testid="invoice-freight"] input').setValue('6')
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-qty-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-unit-cost-0"] input').setValue('40')
    await wrapper.get('[data-testid="line-markdown-amount-0"] input').setValue('4')

    await wrapper.get('[data-testid="invoice-save"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const draft = captured.find((call) =>
      call.method === 'POST' && call.url.endsWith('/wholesale/invoices'))
    expect(draft?.body).toMatchObject({
      customerId: 0,
      supplierCode: '0001',
      staffCode: 'S1',
      soldOn: '2024-11-17',
      refNumber: 'REF123',
      particulars: 'Test invoice',
      freight: 6,
      lines: [{
        sku: '30110359', quantity: 2, unitAmount: 40, discountAmount: 8, taxCode: 'B',
      }],
    })

    await wrapper.get('[data-testid="invoice-post"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const post = captured.find((call) => call.url.includes('/wholesale/invoices/WC00001234/post'))
    expect(post).toBeDefined()
    expect((post?.body as { tenders: Array<{ amount: number }> }).tenders[0].amount)
      .toBe(84.096)
    wrapper.unmount()
  })

  it('loads recent invoices and applies a document from Find', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(WholesaleInvoicePage, {
      path: '/admin/wholesale/invoices',
    })
    await flushPromises()

    await wrapper.get('[data-testid="invoice-find"]').trigger('click')
    await flushPromises()
    expect(captured.some((call) => call.url.includes('/wholesale/invoices/recent'))).toBe(true)

    const recentSelect = wrapper.findAllComponents({ name: 'VSelect' })
      .find((component) => component.props('label') === 'Recent invoices')
    expect(recentSelect).toBeDefined()
    recentSelect!.vm.$emit('update:modelValue', 'WC00000005')
    await flushPromises()
    await flushPromises()

    expect(captured.some((call) =>
      call.method === 'GET' && call.url.includes('/wholesale/invoices/WC00000005'))).toBe(true)
    wrapper.unmount()
  })

  it('opens the packing list PDF instead of loading JSON', async () => {
    const captured = stubApi()
    const open = vi.spyOn(window, 'open').mockImplementation(() => null)
    const { wrapper } = await mountInApp(WholesaleInvoicePage, {
      path: '/admin/wholesale/invoices',
    })
    await flushPromises()

    await wrapper.get('[data-testid="invoice-find"]').trigger('click')
    await flushPromises()
    const recentSelect = wrapper.findAllComponents({ name: 'VSelect' })
      .find((component) => component.props('label') === 'Recent invoices')
    recentSelect!.vm.$emit('update:modelValue', 'WC00000005')
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="invoice-print"]').trigger('click')
    await flushPromises()
    const packingItem = document.querySelector(
      '[data-testid="invoice-print-packing"]') as HTMLElement
    expect(packingItem).not.toBeNull()
    packingItem.click()
    await flushPromises()
    await flushPromises()

    expect(captured.some((call) =>
      call.method === 'POST' && call.url.includes('/packing-list/prints'))).toBe(true)
    expect(open).toHaveBeenCalledWith(
      '/api/v1/wholesale/invoices/WC00000005/packing-list/preview', '_blank')
    wrapper.unmount()
  })

  it('disables POST on a new document', async () => {
    stubApi()
    const { wrapper } = await mountInApp(WholesaleInvoicePage, {
      path: '/admin/wholesale/invoices',
    })
    await flushPromises()

    expect((wrapper.get('[data-testid="invoice-post"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    wrapper.unmount()
  })

  it('switches the markdown entry column and remembers the choice', async () => {
    stubApi()
    const { wrapper } = await mountInApp(WholesaleInvoicePage, {
      path: '/admin/wholesale/invoices',
    })
    await flushPromises()

    expect(wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(false)

    await wrapper.get('[data-testid="invoice-markdown"]').trigger('click')
    await flushPromises()

    const percent = document.querySelector(
      '[data-testid="invoice-markdown-percent"] input') as HTMLInputElement
    percent.click()
    await flushPromises()
    ;(document.querySelector('[data-testid="invoice-markdown-ok"]') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(true)
    expect(localStorage.getItem('xopti.wholesale-invoice.markdown-mode')).toBe('percent')
    wrapper.unmount()

    // The saved choice is restored on the next mount.
    const again = await mountInApp(WholesaleInvoicePage, { path: '/admin/wholesale/invoices' })
    expect(again.wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(true)
    expect(again.wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(false)
    again.wrapper.unmount()
  })

  it('pins the measure columns while the dimension columns scroll', async () => {
    stubApi()
    const { wrapper } = await mountInApp(WholesaleInvoicePage, {
      path: '/admin/wholesale/invoices',
    })
    await flushPromises()

    // One of the two markdown columns is hidden, so 19 of the 20 headers show.
    const headers = wrapper.findAll('[data-testid="invoice-lines"] thead th')
    expect(headers).toHaveLength(19)
    const frozen = headers.filter((cell) => cell.element.classList.contains('frozen'))
    expect(frozen).toHaveLength(6)
    const widths = frozen.map((cell) =>
      Number.parseFloat((cell.element as HTMLElement).style.width) || 0)
    frozen.forEach((cell, index) => {
      const expected = widths.slice(index + 1).reduce((sum, width) => sum + width, 0)
      expect((cell.element as HTMLElement).style.right).toBe(`${expected}px`)
    })
    wrapper.unmount()
  })
})
