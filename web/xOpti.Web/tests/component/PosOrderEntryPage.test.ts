import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import OrderEntryPage from '@/features/pos/OrderEntryPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const catalogueSku = {
  sku: '99000001',
  name: 'POS Frame',
  categoryName: 'Frame',
  supplierCode: 'SUP1',
  supplierName: 'Acme Optical',
  brandCode: 'BR1',
  brandDescription: 'RayLine',
  model: 'RL-52',
  qtyOnHand: 12,
  materialCode: 'M1',
  materialDescription: 'Acetate',
  color: 'Black',
  size: '52',
  sphere: null,
  cylinder: null,
  baseCurve: null,
  retailPrice: 50,
  retailMarkdownAmount: 5,
  leastSellingPrice: 30,
  taxCode: 'B',
}

const customer = {
  id: 700001,
  displayName: 'POS Customer',
  fullName: 'POS Customer',
  vipCode: 'V1',
  homePhone: '12345678',
  bizPhone: '87654321',
  homeAddress: '1 Main St',
  remarks: 'Prefers blue frames',
}

const openOrder = {
  txNumber: 'SA00001001',
  controlNumber: '00001001',
  kind: 'Order',
  status: '0',
  statusLabel: 'Open',
  customerId: 700001,
  customerName: 'POS Customer',
  refNumber: null,
  dateOfEntry: '2026-12-23',
  totalSale: 45,
  taxA: 2.25,
  taxB: 3.15,
  grossSale: 50.4,
  totalAmount: 50.4,
  totalQty: 1,
  paid: 0,
  balance: 50.4,
  lines: [{
    rowNo: 1, sku: '99000001', qty: 1, unitAmount: 50, discountAmount: 5,
    unitCost: null, amount: 45, taxCode: 'B',
  }],
  payments: [],
}

interface Call {
  url: string
  method: string
  body: unknown
  headers?: HeadersInit
}

function stubApi(handler: (call: Call) => Response | undefined = () => undefined) {
  const calls: Call[] = []
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    const requestText = request ? await request.clone().text() : null
    const body = requestText
      ? JSON.parse(requestText)
      : init?.body ? JSON.parse(String(init.body)) : undefined
    const call = { url, method, body, headers: request?.headers ?? init?.headers }
    calls.push(call)
    const customized = handler(call)
    if (customized) return customized
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/api/v1/sales/order-entry/context')) return json({ taxARate: 5, taxBRate: 7 })
    if (url.includes('/api/v1/sales/order-entry/staff')) {
      return json([{ code: '0001', name: 'Clerk One' }])
    }
    if (url.includes('/api/v1/admin/reference/Doctor')) return json({ items: [{ kind: 'Doctor', key: '1', name: 'DR. LIU' }], nextCursor: null })
    if (url.includes('/api/v1/admin/reference/Category')) return json({ items: [{ kind: 'Category', key: '01', name: 'Single Vision' }], nextCursor: null })
    if (url.includes('/api/v1/admin/reference/Add')) return json({ items: [{ kind: 'Add', key: 'AR', name: 'AR Coating' }], nextCursor: null })
    if (url.includes('/api/v1/customers/') && url.includes('/prescription-coding')) {
      if (method === 'PUT') return new Response(null, { status: 204 })
      return json({
        lens: {
          issuedOn: '2024-08-19T00:00:00Z', issuedByDr: 1, prescriberName: 'DR. LIU',
          rightSphere: -8.25, rightCylinder: -0.5, rightAxis: 180,
          rightPdDist: 31.5, rightPdNear: 30, rightPrism: 0.25, rightAdd: 1,
          rightPupil: 0,
          leftSphere: -8.5, leftCylinder: -0.75, leftAxis: 175,
          leftPdDist: 31, leftPdNear: 29.5, leftPrism: 0, leftAdd: 1,
          leftPupil: 0,
        },
        contact: {
          issuedOn: '2024-03-21T00:00:00Z', issuedByDr: 1, prescriberName: 'DR. LIU',
          rightPower: -2.25, rightCylinder: -0.5, rightAxis: 90,
          rightKReadingV: 42, rightKReadingH: 43, rightPalp: 1, rightCorn: 2,
          rightPupil: 3,
          leftPower: -2.5, leftCylinder: -0.75, leftAxis: 85,
          leftKReadingV: 42.5, leftKReadingH: 43.5, leftPalp: 1.5, leftCorn: 2.5,
          leftPupil: 3.5,
          history: 'WEARER', medical: 'DRY EYE', allergy: 'NONE',
          reason: 'CHECK', evaluation: 'PASS', test: 'FIT',
        },
      })
    }
    if (url.includes('/api/v1/sales/payment-methods')) {
      return json([{ code: 'VI', nameShort: 'VI', nameLong: 'Visa', exchangeRate: 1 },
        { code: 'CA', nameShort: 'CA', nameLong: 'Cash', exchangeRate: 1 }])
    }
    if (url.includes('/api/v1/admin/skus/')) return json(catalogueSku)
    if (url.includes('/api/v1/admin/skus')) return json({ items: [catalogueSku], nextCursor: null })
    if (url.includes('/api/v1/customers/')) {
      return json({
        customer: {
          ...customer, firstName: 'POS', lastName: 'Customer', homeCity: 1,
          bizCity: 1, creditLimit: 0, vipMarkDownPct: 0,
          summaryFlag: false, accountingFlag: false, remarks: 'Prefers blue frames',
        },
        resolvedFrom: customer.id,
      })
    }
    if (url.includes('/api/v1/customers/coding-options')) {
      return json({ cities: [], provinces: [], countries: [], doctors: [] })
    }
    if (url.includes('/api/v1/customers') && method === 'POST') {
      const input = (body as { input: Record<string, unknown> }).input
      return json({
        customer: {
          ...customer, ...input, id: 700002,
          fullName: `${input.firstName} ${input.lastName}`,
        },
        resolvedFrom: null,
      }, 201)
    }
    if (url.includes('/api/v1/customers')) return json({ items: [customer], nextCursor: null, totalCount: 1 })
    if (url.includes('/api/v1/sales/customers')) return json([customer])
    if (url.includes('/api/v1/sales/items/filter-options')) {
      return json({
        suppliers: [
          { code: 'SUP2', name: 'Zeta Optical' },
          { code: 'CARTIA', name: 'CARTIA' },
          { code: 'SUP1', name: 'Acme Optical' },
          { code: 'SUP3', name: 'HONG KONG OPTI. CEN. CO. LTD.' },
        ],
        brands: [
          { code: 'BR2', name: 'RayLine' },
          { code: 'BR1', name: 'Acme' },
        ],
      })
    }
    if (url.includes('/api/v1/sales/items')) {
      return json([{
        sku: catalogueSku.sku, name: catalogueSku.name, retailPrice: 50, taxCode: 'B',
        qtyOnHand: 12, supplierCode: catalogueSku.supplierCode, supplierName: catalogueSku.supplierName,
        brandCode: catalogueSku.brandCode, brandDescription: catalogueSku.brandDescription,
      }])
    }
    if (url.includes('/api/v1/sales/orders/recent')) {
      return json([
        { ...openOrder, txNumber: 'SA00001002', customerName: 'Zeta Customer',
          dateOfEntry: '2026-12-25T00:00:00Z', secondDate: '2026-12-24T00:00:00Z', totalAmount: 75 },
        { ...openOrder, secondDate: '2026-12-22T00:00:00Z' },
      ])
    }
    if (url.includes('/api/v1/sales/documents/')) {
      const requestedNumber = decodeURIComponent(url.split('/').at(-1) ?? '')
      return requestedNumber === openOrder.txNumber
        ? json(openOrder)
        : json({ type: 'https://errors.xopti/not-found', title: 'Not found', status: 404 }, 404)
    }
    if (url.includes('/api/v1/sales/orders/') && url.includes('/optical')) {
      return json({
        txNumber: 'SA00001001',
        frames: [{ lineNumber: 1, supply: true, color: 'Black', eyeSize: '52' }],
        lenses: [{
          lineNumber: 1, type: 'Single Vision', issuedOn: '2025-05-12T00:00:00Z',
          issuedByDoctorId: 1,
          issuedByDoctor: 'DR. LIU', right: { sphere: -5 },
        }],
        contacts: [{
          lineNumber: 1, issuedOn: '2025-03-20T00:00:00Z', issuedByDoctorId: 1,
          issuedByDoctor: 'DR. LIU',
          right: {
            sphere: -1.25, cylinder: -0.25, axis: 90, kReadingV: 41, kReadingH: 42,
            palp: 1, corn: 2, pupil: 3,
          },
          left: {
            sphere: -1.5, cylinder: -0.5, axis: 85, kReadingV: 41.5, kReadingH: 42.5,
            palp: 1.5, corn: 2.5, pupil: 3.5,
          },
          history: 'WEARER',
        }],
        events: [],
      })
    }
    if (url.includes('/api/v1/sales/orders/') && url.includes('/cancel') && method === 'POST') return json(true)
    if (url.includes('/api/v1/sales/orders') && method === 'GET') {
      return json({ items: [openOrder], nextCursor: null })
    }
    if (url.includes('/api/v1/special-reports/order/print')) return new Response(new Uint8Array([1, 2, 3]), { status: 200 })
    if (url.includes('/api/v1/special-reports/invoice/print')) return new Response(new Uint8Array([1, 2, 3]), { status: 200 })
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetchMock)
  return { fetchMock, calls }
}

function loggedInClerkPinia() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: '0001',
    displayName: 'Clerk One',
    permissions: [PermissionNames.SalesOrderCreate],
    menuAccess: null,
  }
  return pinia
}

/** Queries a teleported dialog element (Vuetify dialogs render on document.body). */
function dialogElement(testId: string): Element | null {
  return document.body.querySelector(`[data-testid="${testId}"]`)
}

function dialogOpen(testId: string): boolean {
  const overlay = dialogElement(testId)?.closest('.v-overlay')
  return Boolean(overlay?.classList.contains('v-overlay--active'))
}

function noticeText(): string {
  return document.body.querySelector('[data-testid="pos-notice"]')?.textContent?.trim() ?? ''
}

function dialogField(testId: string): DOMWrapper<Element> {
  const root = dialogElement(testId)
  const element = root?.querySelector('input') ?? root?.querySelector('button') ?? root
  if (!element) throw new Error(`Dialog field not rendered: ${testId}`)
  return new DOMWrapper(element)
}

async function closeDialogWithIcon(testId: string, dialogTestId: string): Promise<void> {
  const closeButton = dialogElement(testId)
  expect(closeButton?.getAttribute('aria-label'), testId).toBe('Close')
  ;(closeButton as HTMLElement).click()
  await flushPromises()
  expect(dialogOpen(dialogTestId), dialogTestId).toBe(false)
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  document.body.innerHTML = ''
})

describe('OrderEntryPage (legacy Sale Order Entry)', () => {
  it('renders the eight-button ribbon, split details grid, tender grid and total fields', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/', pinia: loggedInClerkPinia() })
    await flushPromises()

    expect(wrapper.get('[data-testid="pos-keyboard-hint"]').text())
      .toContain('Idle — Arrow keys move between detail cells.')
    expect(wrapper.find('[data-testid="order-mode"]').exists()).toBe(false)
    for (const id of [
      'order-add', 'order-lookup', 'order-change', 'pos-save', 'order-void',
      'order-bill', 'order-undo', 'order-print',
    ]) {
      expect(wrapper.find(`[data-testid="${id}"]`).exists(), id).toBe(true)
    }
    expect(wrapper.get('[data-testid="sales-person"]').text()).toContain('Clerk One')
    for (const id of [
      'order-number', 'next-order-number', 'sales-person', 'customer-name', 'ordered-on', 'deliver-on',
      'particular', 'service-mail', 'service-msd', 'service-redo', 'service-warranty',
      'original-order-number', 'order-details-scrollable', 'order-details-fixed',
      'order-tenders', 'order-total-sale', 'order-total-tax', 'order-total-gross',
      'order-total-deposit', 'order-total-balance', 'order-last-change',
    ]) {
      expect(wrapper.find(`[data-testid="${id}"]`).exists(), id).toBe(true)
    }

    const scrollableHeader = wrapper.get('[data-testid="order-details-scrollable"] thead').text()
    const fixedHeader = wrapper.get('[data-testid="order-details-fixed"] thead').text()
    for (const column of ['#', 'SKU', 'Supplier', 'Brand', 'Model / Style', 'OH',
      'Material', 'Color', 'Size', 'Sphere', 'Cylinder', 'Base Curve']) {
      expect(scrollableHeader).toContain(column)
    }
    for (const column of ['Tax', 'Qty', 'Unit Price', 'Markdown', 'Amount']) {
      expect(fixedHeader).toContain(column)
    }
    expect(wrapper.get('[data-testid="order-tenders"] thead').text()).toContain('Approval / Reference')
    expect(wrapper.find('[data-testid="order-exit"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="mini-calculator"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="mini-price-wizard"] .v-icon').classes())
      .toContain('mdi-lightbulb-on-outline')
    wrapper.unmount()
  })

  it('looks up an order by number and populates header, details, tender and totals', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.get('[data-testid="order-number"] input').element)
      .toHaveProperty('value', '00001001')
    expect(wrapper.get('[data-testid="customer-name"] input').element)
      .toHaveProperty('value', 'POS Customer')
    expect(wrapper.find('[data-testid="order-mode"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="order-line-0-sku"]').text())
      .toContain('99000001')
    expect(wrapper.get('[data-testid="order-line-0"]').text()).toContain('Acme Optical')
    expect(wrapper.get('[data-testid="pos-line-0-amount"]').text()).toBe('45.00')
    expect(wrapper.get('[data-testid="order-total-gross"]').text()).toBe('50.40')
    await wrapper.get('[data-testid="details-lens"]').trigger('click')
    await flushPromises()
    ;(dialogElement('lens-refresh') as HTMLElement).click()
    await flushPromises()
    expect(dialogField('lens-issued-on').element).toHaveProperty('value', '2025-05-12')
    expect(dialogElement('lens-dialog')?.textContent).toContain('DR. LIU')
    ;(dialogElement('lens-retrieve') as HTMLElement).click()
    await flushPromises()
    expect(dialogField('lens-issued-on').element).toHaveProperty('value', '2024-08-19')
    expect(dialogField('lens-right-sphere').element).toHaveProperty('value', '-8.25')
    expect(dialogElement('lens-dialog')?.textContent).toContain('DR. LIU')
    ;(dialogElement('lens-store') as HTMLElement).click()
    await flushPromises()
    const stored = calls.find((call) =>
      call.method === 'PUT' && call.url.includes('/prescription-coding'))
    expect(stored?.body).toMatchObject({
      issuedByDr: 1, rightSphere: -8.25, leftSphere: -8.5,
    })
    ;(dialogElement('lens-ok') as HTMLElement).click()
    await flushPromises()
    expect(calls.filter((call) =>
      call.method === 'PUT' && call.url.includes('/prescription-coding'))).toHaveLength(2)
    expect(calls.some((call) => call.method === 'PUT' && call.url.includes('/optical'))).toBe(true)
    wrapper.unmount()
  })

  it('retrieves and stores Contact Lens prescription fields and order details', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()

    await wrapper.get('[data-testid="details-contact"]').trigger('click')
    await flushPromises()
    ;(dialogElement('contact-refresh') as HTMLElement).click()
    await flushPromises()
    expect(dialogField('contact-issued-on').element).toHaveProperty('value', '2025-03-20')
    expect(dialogField('contact-right-kReadingV').element).toHaveProperty('value', '41')
    expect(dialogField('contact-left-pupil').element).toHaveProperty('value', '3.5')

    ;(dialogElement('contact-retrieve') as HTMLElement).click()
    await flushPromises()
    expect(dialogField('contact-issued-on').element).toHaveProperty('value', '2024-03-21')
    expect(dialogField('contact-right-sphere').element).toHaveProperty('value', '-2.25')
    expect(dialogField('contact-left-kReadingH').element).toHaveProperty('value', '43.5')
    expect(dialogField('contact-history').element).toHaveProperty('value', 'WEARER')
    expect(dialogElement('contact-lens-dialog')?.textContent).toContain('DR. LIU')

    ;(dialogElement('contact-store') as HTMLElement).click()
    await flushPromises()
    const stored = calls.find((call) =>
      call.method === 'PUT' && call.url.includes('/prescription-coding/contact'))
    expect(stored?.body).toMatchObject({
      issuedByDr: 1, rightPower: -2.25, rightKReadingV: 42, leftPupil: 3.5,
      history: 'WEARER', evaluation: 'PASS',
    })

    ;(dialogElement('contact-ok') as HTMLElement).click()
    await flushPromises()
    expect(noticeText()).toContain('Contact lens details saved.')
    wrapper.unmount()
  })

  it('fills the next available order number from the sales-order endpoint', async () => {
    const { calls } = stubApi((call) =>
      call.url.includes('/api/v1/sales/orders/next-number')
        ? json({ orderNumber: '00001002' })
        : undefined)
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="next-order-number"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="order-number"] input').element)
      .toHaveProperty('value', '00001002')
    expect(calls.some((call) => call.method === 'POST'
      && call.url.includes('/api/v1/sales/orders/next-number'))).toBe(true)
    wrapper.unmount()
  })

  it('clears the Sales Person selection safely', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, {
      path: '/', pinia: loggedInClerkPinia(),
    })
    await flushPromises()

    const salesPerson = wrapper.findComponent('[data-testid="sales-person"]') as unknown as {
      vm: { $emit: (event: string, value?: unknown) => void }
      props: (key: string) => unknown
    }
    expect(salesPerson.props('modelValue')).toBe('Clerk One')
    salesPerson.vm.$emit('update:modelValue', null)
    await flushPromises()

    expect(salesPerson.props('modelValue')).toBeNull()
    expect(wrapper.text()).not.toContain('Cannot read properties of null')
    wrapper.unmount()
  })

  it('copies a customer from Lookup Customer and selects a SKU from Lookup SKU, then saves', async () => {
    const { calls } = stubApi((call) =>
      call.method === 'POST' && call.url.endsWith('/api/v1/sales/orders')
        ? json({ ...openOrder, txNumber: `SA${(call.body as { orderNumber: string }).orderNumber}`,
          totalSale: 95, taxA: 4.75, taxB: 6.65, grossSale: 106.4,
          totalAmount: 106.4, balance: 86.4 }, 201)
        : undefined)

    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await flushPromises()
    await wrapper.get('[data-testid="lookup-customer"]').trigger('click')
    await flushPromises()
    await dialogField('customer-lookup-search').setValue('POS')
    ;(dialogElement('customer-lookup-find') as HTMLElement).click()
    await flushPromises()
    ;(dialogElement('customer-lookup-action-700001') as HTMLElement).click()
    await flushPromises()
    expect(wrapper.get('[data-testid="customer-name"] input').element)
      .toHaveProperty('value', 'POS Customer')

    await wrapper.get('[data-testid="mini-lookup-sku"]').trigger('click')
    await flushPromises()
    expect(dialogElement('sku-lookup-dialog')?.textContent).toContain('Lookup SKU')
    expect(dialogElement('sku-lookup-copy')).toBeNull()
    ;(dialogElement('sku-lookup-find') as HTMLElement).click()
    await flushPromises()
    expect(dialogElement('sku-lookup-pagination')).not.toBeNull()
    expect(dialogElement('sku-lookup-page-size')).not.toBeNull()
    expect(dialogElement('sku-lookup-info-99000001')).not.toBeNull()
    ;(dialogElement('sku-lookup-select-99000001') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.get('[data-testid="order-line-0"]').text()).toContain('Acme Optical')
    expect(wrapper.get('[data-testid="order-line-0"]').text()).toContain('RayLine')
    expect(wrapper.get('[data-testid="order-line-0"]').text()).toContain('12')
    expect(wrapper.get('[data-testid="pos-line-0-amount"]').text()).toBe('45.00')

    await wrapper.get('[data-testid="pos-line-0-qty"] input').setValue('2')
    await flushPromises()
    // Legacy formula: Amount = Qty * (Unit Price - Markdown) = 2 * (50 - 5) = 90, +12% tax.
    expect(wrapper.get('[data-testid="pos-line-0-amount"]').text()).toBe('90.00')
    expect(wrapper.get('[data-testid="order-total-gross"]').text()).toBe('100.80')

    await wrapper.get('[data-testid="tender-add"]').trigger('click')
    await wrapper.get('[data-testid="tender-line-0-tender"] input').setValue('20')
    await wrapper.get('[data-testid="order-number"] input').setValue('00001002')
    await flushPromises()
    await wrapper.get('[data-testid="pos-save"]').trigger('click')
    await flushPromises()
    expect(noticeText()).toContain('SA00001002')
    const posted = calls.find((call) => call.method === 'POST' && call.url.endsWith('/api/v1/sales/orders'))
    expect(posted?.body).toMatchObject({ orderNumber: '00001002', staffCode: '0001' })
    expect((posted?.body as { lines: Array<{ sku: string; quantity: number }> }).lines[0])
      .toMatchObject({ sku: '99000001', quantity: 2, taxCode: 'B', discountAmount: 5 })
    expect(posted?.body).toMatchObject({
      depositAmount: 0,
      fields: { tenders: [{ method: 'CA', tenderAmount: 20, exchangeRate: 1, localAmount: 20 }] },
    })
    expect(calls.some((call) => call.method === 'POST' && call.url.includes('/deposits'))).toBe(false)
    wrapper.unmount()
  })

  it('opens SKU Info and the New Inventory editor from Lookup SKU', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/', pinia: loggedInClerkPinia() })
    await flushPromises()
    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="mini-lookup-sku"]').trigger('click')
    await flushPromises()
    ;(dialogElement('sku-lookup-find') as HTMLElement).click()
    await flushPromises()

    ;(dialogElement('sku-lookup-info-99000001') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('sku-info-dialog')).toBe(true)
    expect(dialogElement('sku-info-dialog')?.textContent).toContain('SKU 99000001')
    expect(dialogElement('sku-info-dialog')?.querySelectorAll('input[type="number"]')).toHaveLength(0)
    ;(dialogElement('sku-info-close') as HTMLElement).click()
    await flushPromises()

    ;(dialogElement('sku-lookup-new-inventory') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('inventory-coding-dialog')).toBe(true)
    expect(dialogElement('inventory-coding-dialog')?.textContent).toContain('New Inventory')
    ;(dialogElement('inventory-coding-close') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('inventory-coding-dialog')).toBe(false)
    expect(dialogOpen('sku-lookup-dialog')).toBe(true)
    wrapper.unmount()
  })

  it('keeps supplier SKUs from other categories visible in Frame lookup mode', async () => {
    const cartiaSku = {
      ...catalogueSku,
      sku: '99000002',
      supplierCode: 'CARTIA',
      supplierName: 'CARTIA',
      categoryName: 'Lens',
    }
    const { calls } = stubApi((call) =>
      call.method === 'GET'
      && call.url.includes('/api/v1/admin/skus?')
      && call.url.includes('supplierCode=CARTIA')
        ? json({ items: [cartiaSku], totalCount: 1 })
        : undefined)
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/', pinia: loggedInClerkPinia() })
    await flushPromises()
    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="mini-lookup-sku"]').trigger('click')
    await flushPromises()

    const supplierSelect = wrapper.findComponent('[data-testid="sku-supplier"]') as unknown as {
      vm: { $emit: (event: string, value?: unknown) => void }
    }
    supplierSelect.vm.$emit('update:modelValue', 'CARTIA')
    await flushPromises()
    ;(dialogElement('sku-lookup-find') as HTMLElement).click()
    await flushPromises()

    expect(calls.some((call) =>
      call.url.includes('/api/v1/admin/skus?') && call.url.includes('supplierCode=CARTIA'))).toBe(true)
    expect(dialogElement('sku-lookup-row-99000002')?.textContent).toContain('CARTIA')
    wrapper.unmount()
  })

  it('hides Color for All Category and filters Frame Eye Size exactly', async () => {
    const sizeFour = { ...catalogueSku, sku: '99000004', model: 'SMALL-4', size: '4' }
    const sizeFortyFour = { ...catalogueSku, sku: '99000044', model: 'LARGE-44', size: '44' }
    const { calls } = stubApi((call) =>
      call.method === 'GET' && call.url.includes('/api/v1/admin/skus?')
        ? json({ items: [sizeFour, sizeFortyFour], totalCount: 2 })
        : undefined)
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/', pinia: loggedInClerkPinia() })
    await flushPromises()
    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="mini-lookup-sku"]').trigger('click')
    await flushPromises()

    dialogElement('sku-group-all')?.querySelector('input')?.click()
    await flushPromises()
    expect(dialogElement('sku-criteria-1')).toBeNull()

    dialogElement('sku-group-frame')?.querySelector('input')?.click()
    await flushPromises()
    await dialogField('sku-criteria-1').setValue('4')
    ;(dialogElement('sku-lookup-find') as HTMLElement).click()
    await flushPromises()

    const lookup = calls.find((call) =>
      call.method === 'GET' && call.url.includes('/api/v1/admin/skus?')
      && call.url.includes('size=4'))
    expect(lookup).toBeDefined()
    expect(document.body.querySelectorAll('[data-testid^="sku-lookup-row-"]')).toHaveLength(1)
    expect(dialogElement('sku-lookup-row-99000004')).not.toBeNull()
    expect(dialogElement('sku-lookup-row-99000044')).toBeNull()
    wrapper.unmount()
  })

  it('populates Supplier and Brand selectors for POS-only SKU lookup users', async () => {
    const { calls } = stubApi((call) => call.url.includes('/api/v1/admin/skus?') && call.method === 'GET'
      ? json({ title: 'Forbidden', status: 403 }, 403)
      : undefined)
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/', pinia: loggedInClerkPinia() })
    await flushPromises()
    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="mini-lookup-sku"]').trigger('click')
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/api/v1/admin/skus?')
      || call.url.includes('/api/v1/sales/items?'))).toBe(false)
    expect(dialogElement('sku-lookup-row-99000001')).toBeNull()

    const supplierSelect = wrapper.findComponent('[data-testid="sku-supplier"]')
    const brandSelect = wrapper.findComponent('[data-testid="sku-brand"]')
    const supplierOptions = (supplierSelect as unknown as { props: (key: string) => unknown }).props('items')
    const brandOptions = (brandSelect as unknown as { props: (key: string) => unknown }).props('items')
    expect(calls.some((call) => call.url.includes('/api/v1/sales/items/filter-options'))).toBe(true)
    expect((supplierSelect as unknown as { props: (key: string) => unknown }).props('clearable')).toBe(true)
    expect((brandSelect as unknown as { props: (key: string) => unknown }).props('clearable')).toBe(true)
    expect(supplierOptions).toEqual([
      { value: 'SUP1', title: 'Acme Optical' },
      { value: 'CARTIA', title: 'CARTIA' },
      { value: 'SUP3', title: 'HONG KONG OPTI. CEN. CO. LTD.' },
      { value: 'SUP2', title: 'Zeta Optical' },
    ])
    expect(brandOptions).toEqual([
      { value: 'BR1', title: 'Acme' },
      { value: 'BR2', title: 'RayLine' },
    ])
    const supplierSelectWrapper = supplierSelect as unknown as {
      vm: { $emit: (event: string, value?: unknown) => void }
      props: (key: string) => unknown
    }
    supplierSelectWrapper.vm.$emit('update:modelValue', 'SUP1')
    await flushPromises()
    expect(supplierSelectWrapper.props('modelValue')).toBe('SUP1')
    ;(dialogElement('sku-lookup-find') as HTMLElement).click()
    await flushPromises()
    expect(calls.some((call) =>
      call.url.includes('/api/v1/sales/items?') && call.url.includes('supplierCode=SUP1'))).toBe(true)
    expect(dialogElement('sku-lookup-row-99000001')?.textContent).toContain('99000001')
    const itemLookupCount = calls.filter((call) => call.url.includes('/api/v1/sales/items?')).length
    supplierSelectWrapper.vm.$emit('update:modelValue', null)
    await flushPromises()
    expect(supplierSelectWrapper.props('modelValue')).toBeNull()
    expect(calls.filter((call) => call.url.includes('/api/v1/sales/items?')).length)
      .toBe(itemLookupCount)
    wrapper.unmount()
  })

  it('uses stock-take paging, shows customer remarks, and returns customer with remarks into Particular', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="lookup-customer"]').trigger('click')
    await flushPromises()
    await dialogField('customer-lookup-search').setValue('POS')
    ;(dialogElement('customer-lookup-find') as HTMLElement).click()
    await flushPromises()

    const table = new DOMWrapper(document.body.querySelector('[data-testid="customer-lookup-results"]')!)
    const headings = table.findAll('thead th').map((th) => th.text())
    expect(headings).toContain('Remarks')
    expect(headings).toContain('Action')
    expect(table.text()).toContain('Prefers blue frames')
    expect(dialogElement('customer-lookup-search')).not.toBeNull()
    expect(dialogElement('customer-lookup-phone')).toBeNull()
    expect(dialogElement('customer-lookup-name')).toBeNull()
    expect(dialogElement('customer-lookup-page-size')).not.toBeNull()
    expect(dialogElement('customer-lookup-pages')).not.toBeNull()
    expect(dialogElement('customer-lookup-prev')).toBeNull()
    expect(dialogElement('customer-lookup-next')).toBeNull()

    expect(dialogElement('customer-lookup-action-700001')).not.toBeNull()
    expect(dialogElement('customer-lookup-action-remarks-700001')).not.toBeNull()
    expect(dialogElement('customer-lookup-action-700001')?.getAttribute('aria-label')).toBe('Customer')
    expect(dialogElement('customer-lookup-action-remarks-700001')?.getAttribute('aria-label'))
      .toBe('Customer + Remarks')
    expect(dialogElement('customer-lookup-action-details-700001')?.getAttribute('aria-label'))
      .toBe('Customer Details')

    ;(dialogElement('customer-lookup-action-details-700001') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('customer-info-dialog')).toBe(true)
    expect(dialogElement('customer-info-dialog')?.textContent).toContain('Customer 700001')
    ;(dialogElement('customer-info-close') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('customer-lookup-dialog')).toBe(true)

    ;(dialogElement('customer-lookup-action-remarks-700001') as HTMLElement).click()
    await flushPromises()
    expect(wrapper.get('[data-testid="customer-name"] input').element)
      .toHaveProperty('value', 'POS Customer')
    expect((wrapper.get('[data-testid="particular"] textarea').element as HTMLTextAreaElement).value)
      .toBe('Prefers blue frames')
    expect(calls.filter((call) => call.url.includes('/api/v1/customers?'))).toHaveLength(1)
    wrapper.unmount()
  })

  it('opens the Coding > Customer new-customer dialog from Lookup Customer', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="lookup-customer"]').trigger('click')
    await flushPromises()
    ;(dialogElement('customer-lookup-add') as HTMLElement).click()
    await flushPromises()

    const editor = new DOMWrapper(document.body.querySelector('[data-testid="customer-coding-dialog"]')!)
    expect(editor.text()).toContain('New Customer')
    await editor.get('[data-testid="customer-coding-first-name"] input').setValue('NEW')
    await editor.get('[data-testid="customer-coding-last-name"] input').setValue('CLIENT')
    await editor.get('[data-testid="customer-coding-save"]').trigger('click')
    await flushPromises()

    expect((dialogElement('customer-lookup-row-700002') as HTMLElement).textContent).toContain('NEW CLIENT')
    expect(dialogElement('customer-lookup-action-700002')).not.toBeNull()
    expect(dialogElement('customer-lookup-action-remarks-700002')).not.toBeNull()
    wrapper.unmount()
  })

  it('shows customer lookup and new-customer tooltips and assigns a newly created customer', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()
    await wrapper.get('[data-testid="order-add"]').trigger('click')

    expect(dialogElement('lookup-customer')?.getAttribute('aria-label')).toBe('Lookup Customer')
    expect(dialogElement('customer-new')?.getAttribute('aria-label')).toBe('New Customer')
    ;(dialogElement('customer-new') as HTMLElement).click()
    await flushPromises()

    const editor = new DOMWrapper(document.body.querySelector('[data-testid="customer-coding-dialog"]')!)
    expect(editor.text()).toContain('New Customer')
    await editor.get('[data-testid="customer-coding-first-name"] input').setValue('FRESH')
    await editor.get('[data-testid="customer-coding-last-name"] input').setValue('CLIENT')
    await editor.get('[data-testid="customer-coding-save"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="customer-name"] input').element)
      .toHaveProperty('value', 'FRESH CLIENT')
    wrapper.unmount()
  })

  it('shows a working top-right close icon in all Order Entry dialogs', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await closeDialogWithIcon('order-lookup-close-icon', 'order-lookup-dialog')

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()

    const dialogs = [
      { open: 'lookup-customer', close: 'customer-lookup-close-icon', dialog: 'customer-lookup-dialog' },
      { open: 'mini-lookup-sku', close: 'sku-lookup-close-icon', dialog: 'sku-lookup-dialog' },
      { open: 'mini-price-wizard', close: 'price-wizard-close-icon', dialog: 'price-wizard-dialog' },
      { open: 'details-frame', close: 'frame-close-icon', dialog: 'frame-dialog' },
      { open: 'details-lens', close: 'lens-close-icon', dialog: 'lens-dialog' },
      { open: 'details-contact', close: 'contact-close-icon', dialog: 'contact-lens-dialog' },
      { open: 'details-remarks', close: 'remarks-close-icon', dialog: 'remarks-dialog' },
    ]

    for (const item of dialogs) {
      await wrapper.get(`[data-testid="${item.open}"]`).trigger('click')
      await flushPromises()
      await closeDialogWithIcon(item.close, item.dialog)
    }

    wrapper.unmount()
  })

  it('computes tender deposit, balance and last change', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="order-add-line"]').trigger('click')
    await wrapper.get('[data-testid="order-line-0"]').trigger('click')
    await wrapper.get('[data-testid="pos-line-0-price"] input').setValue('100')
    await flushPromises()
    expect(wrapper.get('[data-testid="order-total-gross"]').text()).toBe('112.00')

    await wrapper.get('[data-testid="tender-add"]').trigger('click')
    await wrapper.get('[data-testid="tender-line-0-tender"] input').setValue('120')
    await flushPromises()

    expect(wrapper.find('[data-testid="tender-line-0-exchange"]').exists()).toBe(false)
    expect(wrapper.get('[data-testid="order-total-deposit"]').text()).toBe('112.00')
    expect(wrapper.get('[data-testid="order-total-balance"]').text()).toBe('0.00')
    expect(wrapper.get('[data-testid="order-last-change"]').text()).toBe('8.00')
    wrapper.unmount()
  })

  it('reprices lines from the Price Wizard dialog', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="mini-price-wizard"]').trigger('click')
    await flushPromises()
    await dialogField('price-wanted').setValue('100')
    ;(dialogElement('price-wizard-ok') as HTMLElement).click()
    await flushPromises()

    expect(dialogOpen('price-wizard-dialog')).toBe(false)
    expect(noticeText()).toContain('Repriced all lines to 100.00')
    wrapper.unmount()
  })

  it('opens and applies the Frame, Lens and Contact Lens dialogs', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="details-frame"]').trigger('click')
    await flushPromises()
    expect((dialogElement('frame-ok') as HTMLButtonElement).disabled).toBe(true)
    ;(dialogElement('frame-refresh') as HTMLElement).click()
    await flushPromises()
    await dialogField('frame-color').setValue('Black')
    ;(dialogElement('frame-ok') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('frame-dialog')).toBe(false)

    await wrapper.get('[data-testid="details-lens"]').trigger('click')
    await flushPromises()
    ;(dialogElement('lens-refresh') as HTMLElement).click()
    await flushPromises()
    await dialogField('lens-right-sphere').setValue('-5')
    ;(dialogElement('lens-ok') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('lens-dialog')).toBe(false)

    await wrapper.get('[data-testid="details-contact"]').trigger('click')
    await flushPromises()
    ;(dialogElement('contact-refresh') as HTMLElement).click()
    await flushPromises()
    await dialogField('contact-history').setValue('TRYING')
    ;(dialogElement('contact-ok') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('contact-lens-dialog')).toBe(false)
    expect(noticeText()).toContain('Contact lens details saved')
    wrapper.unmount()
  })

  it('uses a date picker and reference dropdowns in the Lens dialog', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="details-lens"]').trigger('click')
    await flushPromises()
    ;(dialogElement('lens-refresh') as HTMLElement).click()
    await flushPromises()

    ;(dialogElement('lens-doctor')?.querySelector('.v-field') as HTMLElement)
      .dispatchEvent(new MouseEvent('mousedown', { bubbles: true }))
    await flushPromises()
    expect(document.body.textContent).toContain('DR. LIU')

    ;(dialogElement('lens-issued-on')?.querySelector('.v-field') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('lens-issued-on-picker')).toBe(true)

    for (const testId of ['lens-doctor', 'lens-type', 'lens-hardening', 'lens-coating']) {
      expect(dialogElement(testId)?.classList.contains('v-select'), testId).toBe(true)
    }
    wrapper.unmount()
  })

  it('uses a date picker and doctor dropdown in the Contact Lens dialog', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="details-contact"]').trigger('click')
    await flushPromises()
    ;(dialogElement('contact-refresh') as HTMLElement).click()
    await flushPromises()

    ;(dialogElement('contact-doctor')?.querySelector('.v-field') as HTMLElement)
      .dispatchEvent(new MouseEvent('mousedown', { bubbles: true }))
    await flushPromises()
    expect(document.body.textContent).toContain('DR. LIU')

    ;(dialogElement('contact-issued-on')?.querySelector('.v-field') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('contact-issued-on-picker')).toBe(true)
    wrapper.unmount()
  })

  it('edits and saves customer remarks from the Remarks dialog', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()

    await wrapper.get('[data-testid="details-remarks"]').trigger('click')
    await flushPromises()
    expect((dialogElement('remarks-text')?.querySelector('textarea') as HTMLTextAreaElement).value)
      .toBe('Prefers blue frames')

    const textarea = dialogElement('remarks-text')?.querySelector('textarea') as HTMLTextAreaElement
    textarea.value = 'Prefers gold frames'
    textarea.dispatchEvent(new Event('input', { bubbles: true }))
    await flushPromises()
    ;(dialogElement('remarks-save') as HTMLElement).click()
    await flushPromises()

    const saved = calls.find((call) => call.method === 'PUT' && call.url.includes('/api/v1/customers/700001'))
    expect((saved?.body as { input: { remarks: string }; reason: string }).input.remarks)
      .toBe('Prefers gold frames')
    expect(noticeText()).toContain('Customer remarks saved')
    expect(dialogOpen('remarks-dialog')).toBe(false)
    wrapper.unmount()
  })

  it('voids a looked-up order', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()

    await wrapper.get('[data-testid="order-void"]').trigger('click')
    await flushPromises()
    expect(dialogOpen('order-void-dialog')).toBe(true)
    ;(dialogElement('order-void-confirm') as HTMLElement).click()
    await flushPromises()

    expect(calls.some((call) => call.method === 'POST' && call.url.includes('/orders/SA00001001/cancel'))).toBe(true)
    expect(noticeText()).toContain('voided')
    wrapper.unmount()
  })

  it('converts a looked-up order to an invoice on Print after Bill', async () => {
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    vi.spyOn(window, 'open').mockReturnValue(preview)
    const { calls } = stubApi((call) =>
      call.method === 'POST' && call.url.endsWith('/convert')
        ? json({ ...openOrder, txNumber: 'RC00001001', kind: 'Invoice' }, 200)
        : undefined)

    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()

    await wrapper.get('[data-testid="order-bill"]').trigger('click')
    await wrapper.get('[data-testid="tender-add"]').trigger('click')
    await wrapper.get('[data-testid="tender-line-0-tender"] input').setValue('60')
    await flushPromises()
    await wrapper.get('[data-testid="order-print"]').trigger('click')
    await flushPromises()
    expect(dialogOpen('order-bill-print-confirm')).toBe(true)
    ;(dialogElement('order-bill-print-confirm-ok') as HTMLElement).click()
    await flushPromises()

    expect(calls.some((call) => call.method === 'POST' && call.url.includes('/orders/SA00001001/convert'))).toBe(true)
    expect(calls.some((call) => call.method === 'POST'
      && call.url.includes('/special-reports/invoice/print'))).toBe(true)
    expect(window.open).toHaveBeenCalledWith(
      '/api/v1/special-reports/invoice/preview?invoiceNumber=RC00001001', '_blank')
    expect(wrapper.get('[data-testid="order-number"] input').element)
      .toHaveProperty('value', '00001001')
    expect(wrapper.get('[data-testid="order-line-0-sku"]').text())
      .toContain('99000001')
    expect(noticeText()).toContain('Billed and printed invoice RC00001001')
    wrapper.unmount()
  })

  it('converts a fully prepaid confirmed order without requiring an extra tender', async () => {
    const prepaid = {
      ...openOrder,
      status: '1',
      statusLabel: 'Confirmed',
      paid: 50.4,
      balance: 0,
      payments: [{
        paymentLineNo: 1, type: 'C', amountTender: 50.4, appliedAmount: 50.4,
        reference: 'AUTH1', exchangeRate: 1,
      }],
    }
    const { calls } = stubApi((call) => {
      if (call.method === 'GET' && call.url.includes('/api/v1/sales/documents/')) return json(prepaid)
      if (call.method === 'POST' && call.url.endsWith('/convert')) {
        return json({ ...prepaid, txNumber: 'RC00001002', kind: 'Invoice' })
      }
      return undefined
    })
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()
    await wrapper.get('[data-testid="order-bill"]').trigger('click')
    await wrapper.get('[data-testid="order-print"]').trigger('click')
    await flushPromises()
    ;(dialogElement('order-bill-save-only') as HTMLElement).click()
    await flushPromises()

    const conversion = calls.find((call) => call.method === 'POST' && call.url.endsWith('/convert'))
    expect(conversion?.body).toMatchObject({ tenders: [], deliverOn: expect.any(String) })
    expect(calls.some((call) => call.url.includes('/special-reports/invoice/print'))).toBe(false)
    expect(noticeText()).toContain('Billed as RC00001002')
    wrapper.unmount()
  })

  it('voids a completed order by refunding and restocking the linked invoice', async () => {
    const completed = {
      ...openOrder,
      status: '3',
      statusLabel: 'Invoiced',
      refNumber: 'RC00001003',
    }
    const refundableInvoice = {
      txNumber: 'RC00001003',
      customerId: 700001,
      customerName: 'POS Customer',
      dateOfEntry: '2026-12-23',
      totalSale: 45,
      taxA: 2.25,
      taxB: 3.15,
      totalAmount: 50.4,
      refundedTaxA: 0,
      refundedTaxB: 0,
      lines: [{
        rowNo: 1, sku: '99000001', originalQuantity: 1, refundedQuantity: 0,
        refundableQuantity: 1, unitAmount: 50, discountAmount: 5, amount: 45,
        taxA: 2.25, taxB: 3.15, taxCode: 'B',
      }],
      tenders: [{
        paymentLineNo: 1, type: 'C', amount: 50.4, refundedAmount: 0,
        refundableAmount: 50.4, reference: 'AUTH1',
      }],
    }
    const { calls } = stubApi((call) => {
      if (call.method === 'GET' && call.url.includes('/api/v1/sales/documents/')) return json(completed)
      if (call.method === 'GET' && call.url.includes('/refundable')) return json(refundableInvoice)
      if (call.method === 'POST' && call.url.endsWith('/api/v1/sales/refunds')) {
        return json({ txNumber: 'RS00001001' }, 201)
      }
      return undefined
    })
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()
    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()
    await wrapper.get('[data-testid="order-void"]').trigger('click')
    ;(dialogElement('order-void-confirm') as HTMLElement).click()
    await flushPromises()

    const refundCall = calls.find((call) =>
      call.method === 'POST' && call.url.endsWith('/api/v1/sales/refunds'))
    expect(refundCall?.body).toMatchObject({
      originalTxNumber: 'RC00001003',
      lines: [{ originalRowNo: 1, quantity: 1, restock: true }],
      refundTenders: [{ method: 'C', amount: 50.4, originalPaymentLineNo: 1 }],
    })
    expect(calls.some((call) => call.method === 'POST'
      && call.url.includes('/orders/SA00001001/cancel'))).toBe(true)
    expect(noticeText()).toContain('refund RS00001001 posted')
    wrapper.unmount()
  })

  it('refunds a confirmed order deposit without restocking inventory', async () => {
    const confirmed = {
      ...openOrder,
      status: '1',
      statusLabel: 'Confirmed',
      refNumber: null,
      paid: 5,
      balance: 45.4,
      payments: [{
        paymentLineNo: 1, type: 'C', amountTender: 5, appliedAmount: 5,
        reference: 'AUTH2', exchangeRate: 1,
      }],
    }
    const refundableOrder = {
      txNumber: 'SA00001001', customerId: 700001, customerName: 'POS Customer',
      dateOfEntry: '2026-12-23', totalSale: 45, taxA: 2.25, taxB: 3.15,
      totalAmount: 50.4, refundedTaxA: 0, refundedTaxB: 0,
      lines: [{
        rowNo: 1, sku: '99000001', originalQuantity: 1, refundedQuantity: 0,
        refundableQuantity: 1, unitAmount: 50, discountAmount: 5, amount: 45,
        taxA: 2.25, taxB: 3.15, taxCode: 'B',
      }],
      tenders: [{
        paymentLineNo: 1, type: 'C', amount: 5, refundedAmount: 0,
        refundableAmount: 5, reference: 'AUTH2',
      }],
    }
    const { calls } = stubApi((call) => {
      if (call.method === 'GET' && call.url.includes('/api/v1/sales/documents/')) return json(confirmed)
      if (call.method === 'GET' && call.url.includes('/refundable')) return json(refundableOrder)
      if (call.method === 'POST' && call.url.endsWith('/api/v1/sales/refunds')) {
        return json({ txNumber: 'RS00001002' }, 201)
      }
      return undefined
    })
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()
    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()
    await wrapper.get('[data-testid="order-void"]').trigger('click')
    ;(dialogElement('order-void-confirm') as HTMLElement).click()
    await flushPromises()

    const refundCall = calls.find((call) =>
      call.method === 'POST' && call.url.endsWith('/api/v1/sales/refunds'))
    expect(refundCall?.body).toMatchObject({
      originalTxNumber: 'SA00001001',
      lines: [{ originalRowNo: 1, quantity: 1, restock: false }],
      refundTenders: [{ method: 'C', amount: 5, originalPaymentLineNo: 1 }],
    })
    expect(calls.some((call) => call.method === 'POST' && call.url.includes('/cancel'))).toBe(false)
    expect(noticeText()).toContain('deposit refund RS00001002 posted')
    wrapper.unmount()
  })

  it('keeps the looked-up order details on screen after Print', async () => {
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    vi.spyOn(window, 'open').mockReturnValue(preview)
    stubApi()

    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()

    await wrapper.get('[data-testid="order-print"]').trigger('click')
    await flushPromises()

    expect(window.open).toHaveBeenCalledWith(
      '/api/v1/special-reports/order/preview?orderNumber=SA00001001', '_blank')
    expect(wrapper.get('[data-testid="order-number"] input').element)
      .toHaveProperty('value', '00001001')
    expect(wrapper.get('[data-testid="customer-name"] input').element)
      .toHaveProperty('value', 'POS Customer')
    expect(wrapper.get('[data-testid="order-line-0-sku"]').text())
      .toContain('99000001')
    expect(wrapper.get('[data-testid="pos-line-0-amount"]').text()).toBe('45.00')
    expect(wrapper.get('[data-testid="order-total-gross"]').text()).toBe('50.40')
    expect(noticeText()).toContain('Printed SA00001001')
    wrapper.unmount()
  })

  it('uses the Stock Received calendar picker for Ordered On and Deliver On', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()
    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await flushPromises()

    expect(wrapper.get('[data-testid="ordered-on"] input').attributes('readonly')).toBeUndefined()
    expect(wrapper.get('[data-testid="ordered-on"] input').attributes('type')).not.toBe('date')
    ;(wrapper.get('[data-testid="ordered-on"] .v-field').element as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('ordered-on-picker')).toBe(true)
    ;(dialogElement('ordered-on-picker')?.querySelector('.v-date-picker-month__day-btn') as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('ordered-on-picker')).toBe(false)
    expect(wrapper.get('[data-testid="ordered-on"] input').element)
      .toHaveProperty('value', expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/))

    ;(wrapper.get('[data-testid="deliver-on"] .v-field').element as HTMLElement).click()
    await flushPromises()
    expect(dialogOpen('deliver-on-picker')).toBe(true)
    wrapper.unmount()
  })

  it('allows a manually entered order number and shows inline validation', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    expect(wrapper.find('[data-testid="order-mode"]').exists()).toBe(false)
    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await flushPromises()

    const numberInput = wrapper.get('[data-testid="order-number"] input')
    expect(numberInput.attributes('disabled')).toBeUndefined()
    await numberInput.setValue('00001001')
    await numberInput.trigger('blur')
    await flushPromises()
    expect(wrapper.get('[data-testid="order-number"]').text()).toContain('Order Number is used.')
    expect(document.activeElement).toBe(numberInput.element)

    await numberInput.setValue('12345678')
    await numberInput.trigger('blur')
    await flushPromises()
    expect(wrapper.get('[data-testid="order-number"]').text()).not.toContain('Order Number is used.')
    expect(calls.filter((call) => call.method === 'GET'
      && call.url.includes('/api/v1/sales/documents/SA')).length).toBe(2)
    expect(wrapper.get('[data-testid="order-mode"]').text()).toBe('Add order')
    expect(wrapper.get('[data-testid="customer-name"]').text()).toContain('Select a customer.')

    await wrapper.get('[data-testid="order-add-line"]').trigger('click')
    await wrapper.get('[data-testid="pos-line-0-qty"] input').setValue('0')
    await wrapper.get('[data-testid="pos-line-0-discount"] input').setValue('60')
    await flushPromises()
    expect(wrapper.get('[data-testid="pos-line-0-qty"]').text()).toContain('Qty must be greater than zero.')
    expect(wrapper.get('[data-testid="pos-line-0-discount"] .v-field').classes()).toContain('v-field--error')
    expect(wrapper.get('[data-testid="pos-line-0-discount"]').text())
      .not.toContain('Markdown must be between 0 and unit price.')
    expect((wrapper.get('[data-testid="pos-save"]').element as HTMLButtonElement).disabled).toBe(true)
    wrapper.unmount()
  })

  it('shows the full Markdown validation in the chat bubble when Save is attempted', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    const orderNumber = wrapper.get('[data-testid="order-number"] input')
    await orderNumber.setValue('00001002')
    await orderNumber.trigger('blur')
    await flushPromises()

    await wrapper.get('[data-testid="lookup-customer"]').trigger('click')
    await flushPromises()
    await dialogField('customer-lookup-search').setValue('POS')
    ;(dialogElement('customer-lookup-find') as HTMLElement).click()
    await flushPromises()
    ;(dialogElement('customer-lookup-action-700001') as HTMLElement).click()
    await flushPromises()

    await wrapper.get('[data-testid="order-add-line"]').trigger('click')
    const skuInput = wrapper.get('[data-testid="order-line-0-sku"] input')
    await skuInput.trigger('focus')
    await skuInput.setValue('9900')
    await new Promise((resolve) => window.setTimeout(resolve, 250))
    await flushPromises()
    const option = document.body.querySelector('.v-overlay--active .v-list-item') as HTMLElement | null
    option!.click()
    await flushPromises()

    await wrapper.get('[data-testid="pos-line-0-discount"] input').setValue('-1')
    await flushPromises()
    expect(wrapper.get('[data-testid="pos-line-0-discount"] .v-field').classes()).toContain('v-field--error')
    expect((wrapper.get('[data-testid="pos-save"]').element as HTMLButtonElement).disabled).toBe(false)

    await wrapper.get('[data-testid="pos-save"]').trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="pos-error"]')?.textContent)
      .toContain('Line 1: Markdown must be between 0 and unit price.')
    expect(calls.some((call) => call.method === 'POST'
      && call.url.endsWith('/api/v1/sales/orders'))).toBe(false)
    wrapper.unmount()
  })

  it('does not treat async lookup enrichment or optical details as unsaved edits', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    await dialogField('order-lookup-number').setValue('00001001')
    ;(dialogElement('order-lookup-ok') as HTMLElement).click()
    await flushPromises()

    await vi.waitFor(() =>
      expect(wrapper.get('[data-testid="order-line-0"]').text()).toContain('Acme Optical'))

    expect(wrapper.find('[data-testid="order-dirty"]').exists()).toBe(false)
    await wrapper.get('[data-testid="order-undo"]').trigger('click')
    await flushPromises()
    expect(dialogOpen('order-unsaved-dialog')).toBe(false)
    expect(wrapper.find('[data-testid="order-mode"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('warns about unsaved changes before Undo', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="particular"] textarea').setValue('Unsaved particular')
    await flushPromises()
    expect(wrapper.find('[data-testid="order-dirty"]').exists()).toBe(true)

    await wrapper.get('[data-testid="order-undo"]').trigger('click')
    await flushPromises()
    expect(dialogOpen('order-unsaved-dialog')).toBe(true)
    ;(dialogElement('order-unsaved-keep') as HTMLElement).click()
    await flushPromises()
    expect(wrapper.find('[data-testid="order-dirty"]').exists()).toBe(true)

    await wrapper.get('[data-testid="order-undo"]').trigger('click')
    await flushPromises()
    ;(dialogElement('order-unsaved-discard') as HTMLElement).click()
    await flushPromises()
    expect(wrapper.find('[data-testid="order-dirty"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="order-mode"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('discards unsaved edits and continues menu navigation', async () => {
    stubApi()
    const { wrapper, router } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="particular"] textarea').setValue('Unsaved particular')
    await flushPromises()

    const destination = '/sign-in?discard-test=1'
    await router.push(destination)
    await flushPromises()
    expect(dialogOpen('order-unsaved-dialog')).toBe(true)
    expect(router.currentRoute.value.fullPath).not.toBe(destination)

    ;(dialogElement('order-unsaved-discard') as HTMLElement).click()
    await flushPromises()
    await vi.waitFor(() => expect(router.currentRoute.value.fullPath).toBe(destination))
    expect(dialogOpen('order-unsaved-dialog')).toBe(false)
    wrapper.unmount()
  })

  it('searches SKUs inline in the detail grid autocomplete', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="order-add-line"]').trigger('click')
    const input = wrapper.get('[data-testid="order-line-0-sku"] input')
    for (const testId of [
      'pos-line-0-qty',
      'pos-line-0-price',
      'pos-line-0-discount',
    ]) {
      const field = wrapper.get(`[data-testid="${testId}"]`)
      expect(field.classes()).toContain('order-grid-numeric')
      expect(field.element.closest('td')?.classList.contains('text-right')).toBe(true)
    }
    await input.trigger('focus')
    await input.setValue('9900')
    await new Promise((resolve) => window.setTimeout(resolve, 250))
    await flushPromises()

    const option = document.body
      .querySelector('.v-overlay--active .v-list-item') as HTMLElement | null
    expect(option?.textContent ?? '').toContain('99000001')
    option!.click()
    await flushPromises()
    const skuField = wrapper.get('[data-testid="order-line-0-sku"]')
    expect(skuField.text()).toContain('99000001')
    expect(skuField.text()).not.toContain('POS Frame')
    expect(wrapper.get('[data-testid="pos-line-0-amount"]').text()).toBe('45.00')
    wrapper.unmount()
  })

  it('commits exact scanned SKUs on Enter and Tab and focuses Quantity', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()
    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="order-add-line"]').trigger('click')

    const skuInput = wrapper.get('[data-testid="order-line-0-sku"] input')
    await skuInput.setValue('99000001')
    await skuInput.trigger('keydown', { key: 'Enter' })
    await flushPromises()
    expect(wrapper.get('[data-testid="order-line-0"]').text()).toContain('Acme Optical')
    expect(document.activeElement).toBe(
      wrapper.get('[data-testid="pos-line-0-qty"] input').element,
    )

    await wrapper.get('[data-testid="order-add-line"]').trigger('click')
    const secondSkuInput = wrapper.get('[data-testid="order-line-1-sku"] input')
    await secondSkuInput.setValue('99000001')
    await secondSkuInput.trigger('keydown', { key: 'Tab' })
    await flushPromises()
    expect(wrapper.get('[data-testid="order-line-1"]').text()).toContain('Acme Optical')
    expect(document.activeElement).toBe(
      wrapper.get('[data-testid="pos-line-1-qty"] input').element,
    )
    expect(calls.filter((call) => call.method === 'GET'
      && call.url.includes('/api/v1/admin/skus?search=99000001'))).toHaveLength(2)
    wrapper.unmount()
  })

  it('does not auto-select the first partial SKU match on Enter', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()
    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="order-add-line"]').trigger('click')

    const skuInput = wrapper.get('[data-testid="order-line-0-sku"] input')
    await skuInput.setValue('9900')
    await skuInput.trigger('keydown', { key: 'Enter' })
    await flushPromises()

    expect(calls.some((call) => call.method === 'GET'
      && call.url.includes('/api/v1/admin/skus?search=9900'))).toBe(true)
    const line = wrapper.get('[data-testid="order-line-0"]')
    expect(line.text()).not.toContain('Acme Optical')
    wrapper.unmount()
  })

  it('browses recent orders in the Order Number Lookup dialog', async () => {
    const { calls } = stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()
    expect(dialogOpen('order-lookup-dialog')).toBe(true)
    expect(dialogElement('order-lookup-ok')?.classList.contains('order-lookup-action')).toBe(true)
    expect(dialogElement('order-lookup-cancel')?.classList.contains('order-lookup-action')).toBe(true)
    expect(dialogElement('order-lookup-loading')).toBeNull()
    const list = dialogElement('order-lookup-list')!
    expect(list.textContent).toContain('Ordered On')
    expect(list.textContent).toContain('2026-12-22')
    expect(list.textContent).toContain('SA00001001')
    expect(calls.some((call) => call.url.includes('/api/v1/sales/orders/recent?limit=50'))).toBe(true)
    expect((dialogElement('order-lookup-option-SA00001002') as HTMLElement)
      .compareDocumentPosition(dialogElement('order-lookup-option-SA00001001') as Node)
      & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    ;(dialogElement('order-lookup-sort-tx-number') as HTMLElement).click()
    await flushPromises()
    expect((dialogElement('order-lookup-option-SA00001001') as HTMLElement)
      .compareDocumentPosition(dialogElement('order-lookup-option-SA00001002') as Node)
      & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    ;(dialogElement('order-lookup-option-SA00001001') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.get('[data-testid="order-number"] input').element)
      .toHaveProperty('value', '00001001')
    expect(wrapper.get('[data-testid="order-total-gross"]').text()).toBe('50.40')
    wrapper.unmount()
  })

  it('shows a spinner while the recent-order list is loading', async () => {
    const { fetchMock } = stubApi()
    let finishRecentRequest!: (response: Response) => void
    const recentRequest = new Promise<Response>((resolve) => {
      finishRecentRequest = resolve
    })
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = input instanceof Request ? input.url : String(input)
      return url.includes('/api/v1/sales/orders/recent')
        ? recentRequest
        : fetchMock(input, init)
    }))

    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()
    await wrapper.get('[data-testid="order-lookup"]').trigger('click')
    await flushPromises()

    expect(dialogElement('order-lookup-loading')).not.toBeNull()
    expect(dialogElement('order-lookup-list')).toBeNull()
    finishRecentRequest(json([{ ...openOrder, secondDate: '2026-12-22T00:00:00Z' }]))
    await flushPromises()
    expect(dialogElement('order-lookup-loading')).toBeNull()
    expect(dialogElement('order-lookup-list')?.textContent).toContain('SA00001001')
    wrapper.unmount()
  })

  it('reprices only selected lines in the Price Wizard', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="order-add-line"]').trigger('click')
    await wrapper.get('[data-testid="order-add-line"]').trigger('click')
    for (const [index, price] of [[0, '100'], [1, '100']] as const) {
      await wrapper.get(`[data-testid="order-line-${index}-sku"] input`).setValue(`SKU${index}`)
      await wrapper.get(`[data-testid="pos-line-${index}-price"] input`).setValue(price)
    }
    await flushPromises()

    await wrapper.get('[data-testid="order-line-0-select"]').trigger('click')
    await wrapper.get('[data-testid="mini-price-wizard"]').trigger('click')
    await flushPromises()
    ;(dialogElement('price-select-some')?.querySelector('input') as HTMLInputElement).click()
    ;(dialogElement('price-tax-excluded')?.querySelector('input') as HTMLInputElement).click()
    await dialogField('price-wanted').setValue('50')
    ;(dialogElement('price-wizard-ok') as HTMLElement).click()
    await flushPromises()

    expect(wrapper.get('[data-testid="pos-line-0-amount"]').text()).toBe('50.00')
    expect(wrapper.get('[data-testid="pos-line-1-amount"]').text()).toBe('100.00')
    expect(noticeText()).toContain('1 selected line')
    wrapper.unmount()
  })

  it('shows exchange columns for non-cash tenders and masks the card number', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="tender-add"]').trigger('click')
    expect(wrapper.get('[data-testid="tender-line-0-card"] input').attributes('type')).toBe('password')
    expect(wrapper.find('[data-testid="tender-line-0-exchange"]').exists()).toBe(false)

    const typeSelect = wrapper.findComponent('[data-testid="tender-line-0-type"]') as unknown as {
      vm: { $emit: (event: string, value?: unknown) => void }
      props: (key: string) => unknown
    }
    expect(typeSelect.props('items')).toEqual(['Cash', 'Visa'])
    expect(typeSelect.props('modelValue')).toBe('Cash')
    typeSelect.vm.$emit('update:modelValue', 'Visa')
    await flushPromises()
    expect(wrapper.find('[data-testid="tender-line-0-exchange"]').exists()).toBe(true)
    expect(wrapper.get('[data-testid="tender-line-0-tender"]').classes())
      .toContain('tender-amount-no-spin')
    await wrapper.get('[data-testid="tender-line-0-tender"] input').setValue('100')
    await wrapper.get('[data-testid="tender-line-0-exchange"] input').setValue('1.2')
    await flushPromises()
    expect(wrapper.get('[data-testid="tender-line-0-local"]').text()).toBe('120.00')
    wrapper.unmount()
  })

  it('supports arrow navigation between detail cells', async () => {
    stubApi()
    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="order-add"]').trigger('click')
    await wrapper.get('[data-testid="order-add-line"]').trigger('click')
    const qtyInput = wrapper.get<HTMLInputElement>('[data-testid="pos-line-0-qty"] input')
    ;(qtyInput.element as HTMLInputElement).focus()
    await qtyInput.trigger('keydown', { key: 'ArrowRight' })
    expect(document.activeElement).toBe(
      wrapper.get('[data-testid="pos-line-0-price"] input').element,
    )
    wrapper.unmount()
  })

  it('shows forbidden when the API denies access', async () => {
    vi.stubGlobal('fetch', vi.fn(async () =>
      json({ type: 'https://errors.xopti/authorization', title: 'Forbidden', status: 403 }, 403)))

    const { wrapper } = await mountInApp(OrderEntryPage, { path: '/' })
    await flushPromises()

    expect(wrapper.find('[data-testid="pos-forbidden"]').exists()).toBe(true)
    wrapper.unmount()
  })
})
