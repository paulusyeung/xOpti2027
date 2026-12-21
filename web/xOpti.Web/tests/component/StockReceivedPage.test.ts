import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import StockReceivedPage from '@/features/admin/StockReceivedPage.vue'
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

function receiptDocument(overrides: Record<string, unknown> = {}) {
  return {
    txNumber: 'SR00001234',
    controlNumber: '00001234',
    status: '0',
    statusText: 'Draft',
    receivedOn: '2024-11-17',
    staffCode: 'S1',
    supplierCode: '0001',
    purchaseOrderNumber: 'PO123',
    invoiceNumber: 'INV123',
    particulars: 'Test receipt',
    freight: 6,
    totalQuantity: 2,
    netPurchase: 72,
    totalTax: 0.75,
    grossPurchase: 78.75,
    lines: [{
      rowNo: 1, sku: '30110359', lotNo: 'LOT1', qty: 2, unitCost: 40,
      markDownAmount: 4, markDownPercent: 10, unitLsp: 100, taxCode: 'B',
      gstAmount: 0.5, pstAmount: 0.25, amount: 72,
    }],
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
    if (url.includes('/purchasing/receipts/drafts')) {
      return options.save?.() ?? json(receiptDocument(),
        method === 'POST' ? 201 : 200)
    }
    if (/\/purchasing\/receipts\/[^/]+\/post/.test(url)) {
      return options.post?.() ?? json(receiptDocument({ status: '1', statusText: 'Posted' }))
    }
    if (url.includes('/purchasing/receipts/recent')) {
      return json([
        { txNumber: 'SR00000005', status: '1', statusText: 'Posted', dateOfEntry: '2024-11-01',
          totalCost: 10, supplierCode: '0001', supplierName: 'Seed Supplier' },
        { txNumber: 'SR00000004', status: '0', statusText: 'Draft', dateOfEntry: '2024-10-31',
          totalCost: 8, supplierCode: '0001', supplierName: 'Seed Supplier' },
      ])
    }
    if (/\/purchasing\/receipts\/SR/.test(url) && method === 'GET') {
      return options.find?.() ?? json(receiptDocument())
    }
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

describe('StockReceivedPage', () => {
  it('fills a line from the SKU lookup and recalculates the totals', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })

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
    expect((wrapper.get('[data-testid="line-unit-cost-0"] input').element as HTMLInputElement).value)
      .toBe('40')
    expect((wrapper.get('[data-testid="line-lsp-0"] input').element as HTMLInputElement).value)
      .toBe('100')

    await wrapper.get('[data-testid="line-qty-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-markdown-amount-0"] input').setValue('4')
    await flushPromises()

    expect((wrapper.get('[data-testid="stock-received-total-qty"] input').element as HTMLInputElement).value)
      .toBe('2')
    expect((wrapper.get('[data-testid="stock-received-net-purchase"] input').element as HTMLInputElement).value)
      .toBe('$72.00')
    wrapper.unmount()
  })

  it('switches the markdown entry column and remembers the choice', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })

    // Default: dollar entry is shown, percent entry is hidden.
    expect(wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(false)

    await wrapper.get('[data-testid="stock-received-markdown"]').trigger('click')
    await flushPromises()
    expect(document.querySelector('[data-testid="stock-received-markdown-dialog"]')).not.toBeNull()

    const percent = document.querySelector(
      '[data-testid="stock-received-markdown-percent"] input') as HTMLInputElement
    percent.click()
    await flushPromises()
    ;(document.querySelector('[data-testid="stock-received-markdown-ok"]') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(true)
    expect(localStorage.getItem('xopti.stock-received.markdown-mode')).toBe('percent')
    wrapper.unmount()

    // The saved choice is restored on the next mount.
    const again = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    expect(again.wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(true)
    expect(again.wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(false)
    again.wrapper.unmount()
  })

  it('distributes freight into LSP through the LSP wizard', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('MANUAL')
    await wrapper.get('[data-testid="line-qty-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-unit-cost-0"] input').setValue('40')
    await wrapper.get('[data-testid="line-lsp-0"] input').setValue('10')
    await wrapper.get('[data-testid="stock-received-freight"] input').setValue('6')

    await wrapper.get('[data-testid="stock-received-lsp-wizard"]').trigger('click')
    await flushPromises()
    ;(document.querySelector('[data-testid="stock-received-lsp-ok"]') as HTMLElement).click()
    await flushPromises()

    expect((wrapper.get('[data-testid="line-lsp-0"] input').element as HTMLInputElement).value)
      .toBe('13')
    wrapper.unmount()
  })

  it('saves the legacy header and line fields as a draft, then posts it', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-received-supplier"] input').setValue('Seed Supplier')
    await wrapper.get('[data-testid="stock-received-date"] input').setValue('2024-11-17')
    await wrapper.get('[data-testid="stock-received-staff"] input').setValue('Receiving Staff')
    await wrapper.get('[data-testid="stock-received-po"] input').setValue('PO123')
    await wrapper.get('[data-testid="stock-received-invoice"] input').setValue('INV123')
    await wrapper.get('[data-testid="stock-received-particular"] input').setValue('Test receipt')
    await wrapper.get('[data-testid="stock-received-freight"] input').setValue('6')
    await wrapper.get('[data-testid="stock-received-total-tax"] input').setValue('0.75')
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-qty-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-unit-cost-0"] input').setValue('40')
    await wrapper.get('[data-testid="line-markdown-amount-0"] input').setValue('4')
    await wrapper.get('[data-testid="line-lsp-0"] input').setValue('100')

    await wrapper.get('[data-testid="stock-received-save"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const draft = captured.find((call) =>
      call.method === 'POST' && call.url.includes('/purchasing/receipts/drafts'))
    expect(draft?.body).toMatchObject({
      supplierCode: '0001',
      staffCode: 'S1',
      purchaseOrderNumber: 'PO123',
      invoiceNumber: 'INV123',
      particulars: 'Test receipt',
      freight: 6,
      receivedOn: '2024-11-17',
      taxAmount: 0.75,
      lines: [{
        sku: '30110359', lotNo: '', qty: 2, unitCost: 40,
        markDownAmount: 4, markDownPercent: 10, unitLsp: 100, taxCode: 'N',
        gstAmount: 0, pstAmount: 0,
      }],
    })
    // Saving does not post: the document is a draft and the header is unchanged.
    expect(captured.some((call) => call.url.includes('/post'))).toBe(false)
    expect(wrapper.get('[data-testid="stock-received-saved"]').text())
      .toContain('SR00001234')
    expect(wrapper.get('[data-testid="stock-received-saved"]').text()).toContain('Draft')

    await wrapper.get('[data-testid="stock-received-post"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const post = captured.find((call) => call.url.includes('/purchasing/receipts/SR00001234/post'))
    expect(post?.body).toEqual({ branchCode: '01' })
    expect(wrapper.get('[data-testid="stock-received-saved"]').text()).toContain('Posted')
    expect((wrapper.get('[data-testid="stock-received-save"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    expect((wrapper.get('[data-testid="stock-received-post"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    wrapper.unmount()
  })

  it('shows field errors returned by the receipt posting', async () => {
    stubApi({
      save: () => json({
        type: 'https://errors.xopti/validation', title: 'Validation failed', status: 400,
        errors: [{ field: 'SupplierCode', code: 'not-found', message: 'Supplier was not found.' }],
      }, 400),
    })
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    await flushPromises()
    await wrapper.get('[data-testid="stock-received-supplier"] input').setValue('Seed Supplier')
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')

    await wrapper.get('[data-testid="stock-received-save"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="stock-received-error"]').text())
      .toContain('Supplier was not found.')
    wrapper.unmount()
  })

  it('requires a supplier and at least one line before posting', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })

    // A brand-new document has no SR number yet, so it cannot be posted.
    expect((wrapper.get('[data-testid="stock-received-post"]').element as HTMLButtonElement).disabled)
      .toBe(true)

    await wrapper.get('[data-testid="stock-received-save"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="stock-received-error"]').text())
      .toContain('Correct the highlighted entries')
    expect(wrapper.get('[data-testid="stock-received-supplier"]').text())
      .toContain('Supplier is required.')
    wrapper.unmount()
  })

  it('pads the transaction number and loads a document from Find', async () => {
    const captured = stubApi({
      find: () => json(receiptDocument({ status: '1', statusText: 'Posted' })),
    })
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-received-find"]').trigger('click')
    await flushPromises()
    const input = document.querySelector(
      '[data-testid="stock-received-find-number"] input') as HTMLInputElement
    input.value = '1234'
    input.dispatchEvent(new Event('input', { bubbles: true }))
    ;(document.querySelector('[data-testid="stock-received-find-ok"]') as HTMLElement).click()
    await flushPromises()
    await flushPromises()

    expect(captured.some((call) =>
      call.method === 'GET' && call.url.includes('/purchasing/receipts/SR00001234'))).toBe(true)
    expect(wrapper.get('[data-testid="stock-received-saved"]').text()).toContain('Posted')
    expect((wrapper.get('[data-testid="stock-received-save"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    expect((wrapper.get('[data-testid="stock-received-post"]').element as HTMLButtonElement).disabled)
      .toBe(true)
    wrapper.unmount()
  })

  it('saves a line without a lot number; the receipt assigns it', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    await flushPromises()
    await wrapper.get('[data-testid="stock-received-supplier"] input').setValue('Seed Supplier')
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')

    await wrapper.get('[data-testid="stock-received-save"]').trigger('click')
    await flushPromises()
    await flushPromises()

    expect(wrapper.find('[data-testid="stock-received-error"]').exists()).toBe(false)
    const draft = captured.find((call) =>
      call.method === 'POST' && call.url.includes('/purchasing/receipts/drafts'))
    expect((draft?.body as { lines: Array<{ lotNo: string }> }).lines[0].lotNo).toBe('')
    wrapper.unmount()
  })

  it('loads the recent transactions from the receipt table for the FIND dropdown', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-received-find"]').trigger('click')
    await flushPromises()

    expect(captured.some((call) => call.url.includes('/purchasing/receipts/recent'))).toBe(true)
    wrapper.unmount()
  })

  it('runs the FIND lookup as soon as a recent transaction is picked', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-received-find"]').trigger('click')
    await flushPromises()
    const recentSelect = wrapper.findAllComponents({ name: 'VSelect' })
      .find((component) => component.props('label') === 'Recent transactions')
    expect(recentSelect).toBeDefined()
    recentSelect!.vm.$emit('update:modelValue', 'SR00000005')
    await flushPromises()
    await flushPromises()

    expect(captured.some((call) =>
      call.method === 'GET' && call.url.includes('/purchasing/receipts/SR00000005'))).toBe(true)
    wrapper.unmount()
  })

  it('lets the FIND dialog be dragged by its title', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })
    await flushPromises()

    await wrapper.get('[data-testid="stock-received-find"]').trigger('click')
    await flushPromises()
    const card = document.querySelector(
      '[data-testid="stock-received-find-dialog"]') as HTMLElement
    const handle = card.querySelector('.dialog-drag-handle') as HTMLElement
    handle.dispatchEvent(new MouseEvent('mousedown', {
      bubbles: true, clientX: 100, clientY: 100,
    }))
    document.dispatchEvent(new MouseEvent('mousemove', {
      bubbles: true, clientX: 130, clientY: 150,
    }))
    document.dispatchEvent(new MouseEvent('mouseup', { bubbles: true }))

    expect(card.style.transform).toBe('translate(30px, 50px)')
    wrapper.unmount()
  })

  it('focuses the SKU field of a newly added line', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })

    await wrapper.get('[data-testid="stock-received-add-line"]').trigger('click')
    await flushPromises()

    expect(document.activeElement).toBe(
      wrapper.get('[data-testid="line-sku-1"] input').element)
    wrapper.unmount()
  })

  it('pins the measure columns while the dimension columns scroll', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StockReceivedPage, { path: '/admin/stock-received' })

    // One of the two markdown columns is hidden, so 19 of the 20 headers show.
    const headers = wrapper.findAll('[data-testid="stock-received-lines"] thead th')
    expect(headers).toHaveLength(19)
    const frozen = headers.filter((cell) => cell.element.classList.contains('frozen'))
    expect(frozen).toHaveLength(6)
    const widths = frozen.map((cell) =>
      Number.parseFloat((cell.element as HTMLElement).style.width) || 0)
    // Every frozen column is offset by the widths of the columns to its right.
    frozen.forEach((cell, index) => {
      const expected = widths.slice(index + 1).reduce((sum, width) => sum + width, 0)
      expect((cell.element as HTMLElement).style.right).toBe(`${expected}px`)
    })
    wrapper.unmount()
  })
})
