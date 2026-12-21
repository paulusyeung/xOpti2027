import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import WholesaleReturnPage from '@/features/wholesale/WholesaleReturnPage.vue'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const skuDetail = {
  sku: '30110359', name: 'Frame', categoryName: 'Designer', supplierCode: '0001',
  supplierName: 'Seed Supplier', brandDescription: 'ACME', materialDescription: 'Titanium',
  model: 'MODEL-X', color: 'RED', size: '54', sphere: -1.25, cylinder: 0, baseCurve: 7.5,
  bridge: 18, temple: 135, averageCost: 40, leastSellingPrice: 100,
}

const doc = (overrides: Record<string, unknown> = {}) => ({
  txNumber: 'WR00001234', originalInvoiceNumber: 'WC00000001',
  customerId: 0, customerName: null, supplierCode: '0001', supplierName: 'Seed Supplier',
  supplierAccountNo: '11', refNumber: 'WC00000001', particulars: 'Test return', freight: 2,
  staffCode: 'S1', status: 'draft', dateOfEntry: '2024-11-17T00:00:00Z',
  totalSale: -72, taxA: 0, taxB: 0, totalAmount: -70, refunded: 0,
  lines: [{ rowNo: 1, originalRowNo: 1, sku: '30110359', quantity: -2,
    unitAmount: 40, unitCost: 40, discountAmount: 8, amount: -72, taxA: 0, taxB: 0,
    taxCode: 'N', restock: true, dispositionReason: null }],
  tenders: [{ method: 'C', amount: 0, reference: null }],
  ...overrides,
})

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
    if (url.includes('/purchasing/staff')) return json([{ code: 'S1', fullName: 'Handled Staff' }])
    if (url.includes('/purchasing/suppliers')) return json([{ code: '0001', name: 'Seed Supplier' }])
    if (url.includes('/purchasing/branches')) return json({ defaultBranchCode: '01', branches: [{ code: '01', name: 'Main' }] })
    if (url.includes('/sales/payment-methods')) return json([{ code: 'C', nameShort: 'Cash' }])
    if (url.includes('/wholesale/tax-rates')) return json({ gstRate: 5, pstRate: 7 })
    if (url.includes('/purchasing/skus/')) return json(skuDetail)
    if (url.includes('/wholesale/returns/recent')) return json([{ txNumber: 'WR00000005', status: 'posted', customerName: 'Buyer', dateOfEntry: '2024-11-01' }])
    if (/\/wholesale\/returns\/[^/]+\/post/.test(url)) return json(doc({ status: 'posted' }))
    if (/\/wholesale\/returns\/[^/]+\/prints/.test(url)) return new Response(new Blob(['%PDF-1.4']), { status: 200, headers: { 'content-type': 'application/pdf' } })
    if (/\/wholesale\/returns\/WR/.test(url) && method === 'GET') {
      const number = /returns\/(WR[^/?]+)/.exec(url)?.[1]
      return json(doc({ txNumber: number ?? 'WR00001234' }))
    }
    if (url.includes('/wholesale/returns') && method === 'POST') return json(doc(), 201)
    if (url.includes('/wholesale/returns') && method === 'PUT') return json(doc())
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

describe('WholesaleReturnPage', () => {
  it('loads a return and pins the measure columns', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(WholesaleReturnPage, { path: '/admin/wholesale/returns' })
    await flushPromises()

    await wrapper.get('[data-testid="return-find"]').trigger('click')
    await flushPromises()
    const select = wrapper.findAllComponents({ name: 'VSelect' })
      .find((c) => c.props('label') === 'Recent returns')
    select!.vm.$emit('update:modelValue', 'WR00000005')
    await flushPromises()
    await flushPromises()

    expect(captured.some((c) => c.method === 'GET' && c.url.includes('/wholesale/returns/WR00000005'))).toBe(true)
    // One of the two markdown columns is hidden, so 19 of the 20 headers show.
    const headers = wrapper.findAll('[data-testid="return-lines"] thead th')
    expect(headers).toHaveLength(19)
    expect(headers.filter((h) => h.element.classList.contains('frozen'))).toHaveLength(6)
    wrapper.unmount()
  })

  it('switches the markdown entry column and remembers the choice', async () => {
    stubApi()
    const { wrapper } = await mountInApp(WholesaleReturnPage, { path: '/admin/wholesale/returns' })

    expect(wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(false)

    await wrapper.get('[data-testid="return-markdown"]').trigger('click')
    await flushPromises()

    const percent = document.querySelector(
      '[data-testid="return-markdown-percent"] input') as HTMLInputElement
    percent.click()
    await flushPromises()
    ;(document.querySelector('[data-testid="return-markdown-ok"]') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(true)
    expect(localStorage.getItem('xopti.wholesale-return.markdown-mode')).toBe('percent')
    wrapper.unmount()

    // The saved choice is restored on the next mount.
    const again = await mountInApp(WholesaleReturnPage, { path: '/admin/wholesale/returns' })
    expect(again.wrapper.find('[data-testid="line-markdown-percent-0"]').exists()).toBe(true)
    expect(again.wrapper.find('[data-testid="line-markdown-amount-0"]').exists()).toBe(false)
    again.wrapper.unmount()
  })

  it('saves a manual-entry return with the legacy header then posts it', async () => {
    const captured = stubApi()
    const { wrapper } = await mountInApp(WholesaleReturnPage, { path: '/admin/wholesale/returns' })
    await flushPromises()

    await wrapper.get('[data-testid="return-date"] input').setValue('2024-11-17')
    await wrapper.get('[data-testid="return-staff"] input').setValue('Handled Staff')
    await wrapper.get('[data-testid="return-customer"] input').setValue('Seed Supplier')
    await wrapper.get('[data-testid="return-ref"] input').setValue('WC00000001')
    await wrapper.get('[data-testid="line-sku-0"] input').setValue('30110359')
    await wrapper.get('[data-testid="line-qty-0"] input').setValue('2')
    await wrapper.get('[data-testid="line-unit-cost-0"] input').setValue('40')

    await wrapper.get('[data-testid="return-save"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const draft = captured.find((c) => c.method === 'POST' && c.url.endsWith('/wholesale/returns'))
    expect(draft?.body).toMatchObject({
      supplierCode: '0001',
      originalInvoiceNumber: 'WC00000001',
      returnedOn: '2024-11-17',
      manualEntry: true,
      lines: [{ sku: '30110359', quantity: 2, unitAmount: 40 }],
    })

    await wrapper.get('[data-testid="return-post"]').trigger('click')
    await flushPromises()
    await flushPromises()
    expect(captured.some((c) => c.url.includes('/wholesale/returns/WR00001234/post'))).toBe(true)
    wrapper.unmount()
  })

  it('opens the return PDF from the print button', async () => {
    stubApi()
    const open = vi.spyOn(window, 'open').mockImplementation(() => null)
    const { wrapper } = await mountInApp(WholesaleReturnPage, { path: '/admin/wholesale/returns' })
    await flushPromises()

    await wrapper.get('[data-testid="return-find"]').trigger('click')
    await flushPromises()
    const select = wrapper.findAllComponents({ name: 'VSelect' })
      .find((c) => c.props('label') === 'Recent returns')
    select!.vm.$emit('update:modelValue', 'WR00000005')
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="return-print"]').trigger('click')
    await flushPromises()

    expect(open).toHaveBeenCalledWith('/api/v1/wholesale/returns/WR00000005/preview', '_blank')
    wrapper.unmount()
  })
})
