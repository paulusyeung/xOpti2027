import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import CustomerInfoPage from '@/features/customers/CustomerInfoPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const detail = {
  id: 1156, vipCode: 'V1', salutation: 'MR', firstName: 'LESLY', initial: null,
  lastName: 'CHEUNG', fullName: 'LESLY CHEUNG', birthday: '1960-01-02T00:00:00Z',
  jointDate: '1996-10-30T00:00:00Z', homeAddress: '718 W 69TH AVE',
  homeCityName: 'VANCOUVER', homeProvinceName: 'BRITISH COLUMBIA', homeCountryName: 'CANADA',
  homePostalCode: 'V6P2W3', homeCountryPhoneCode: '1', homeCityPhoneCode: '604',
  homePhone: '323 8652', homeFax: null, cellular: '604 555 0100', email: 'lesly@example.test',
  bizCompanyName: 'Lens Co', bizJobTitle: 'Manager', bizAddress: '1 Work St',
  bizCityName: 'BURNABY', bizProvinceName: 'BRITISH COLUMBIA', bizCountryName: 'CANADA',
  bizPostalCode: 'V6B0A0', bizCountryPhoneCode: '1', bizCityPhoneCode: '778',
  bizPhone: '604 555 0100', bizFax: null, vipMarkDownPct: 10, remarks: 'note',
}
const rx = {
  customerId: 1156,
  medical: { insMaturityDate: null, careCardNo: 'CC1', careCardValidPeriod: '2026/27', careCardType: 'P' },
  spectacle: [{
    id: 1, customerId: 1156, versionNumber: 1, source: 'legacy',
    issuedOn: '2021-09-11T00:00:00Z', prescriberName: 'THOMAS LEUNG',
    right: { sphere: -8.25, cylinder: -0.5, axis: 180, add: 0, prism: 0, base: null, pd: 35.5 },
    left: { sphere: -8.5, cylinder: -0.75, axis: 180, add: 0, prism: 0, base: null, pd: 34.5 },
    isCurrent: true,
  }],
  contact: [{
    id: 2, customerId: 1156, versionNumber: 1, source: 'legacy',
    issuedOn: '1996-10-30T00:00:00Z', prescriberName: 'FRAN',
    rightPower: -7.5, rightCylinder: 0, rightAxis: 0,
    leftPower: -7.5, leftCylinder: 0, leftAxis: 0,
    rightKReadingV: 42.25, history: 'hist', medical: 'med', allergy: 'none',
    clinicalReason: 'routine', evaluation: 'ok', test: 't', isCurrent: true,
  }],
}
const orderHistory = {
  customerId: 1156,
  items: [
    {
      txNumber: 'SO00000001', txType: 'SA', status: '1', statusText: 'Confirmed',
      dateOfEntry: '2026-11-17T10:00:00Z', refNumber: 'INV1',
      salesPerson: 'virginia cheung', particulars: '1 PAIR TRIAL LENS',
    },
    {
      txNumber: 'RC00000002', txType: 'RC', status: '0', statusText: 'Normal',
      dateOfEntry: '2026-11-18T10:00:00Z', refNumber: null,
    },
  ],
}
const row = {
  id: 1156, vipCode: 'V1', firstName: 'LESLY', lastName: 'CHEUNG',
  homePhone: '323 8652', bizPhone: '604 555 0100', cellular: '604 555 0100',
  homeAddress: '718 W 69TH AVE',
}

interface Call { url: string; method: string; body: unknown }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    const text = request ? await request.clone().text() : null
    const body = text ? JSON.parse(text) : init?.body ? JSON.parse(String(init.body)) : undefined
    calls.push({ url, method, body })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/customers/1156/history')) return json(orderHistory)
    if (url.includes('/customers/1156/prescriptions')) return json(rx)
    if (url.includes('/customers/1156') && method === 'GET') return json({ customer: detail, resolvedFrom: null })
    if (url.includes('/api/v1/customers') && method === 'GET') {
      return json({ items: [row], nextCursor: null, totalCount: 1 })
    }
    return json({}, 404)
  }))
  return calls
}

function piniaWithSales() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager', permissions: [PermissionNames.SalesOrderCreate],
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('CustomerInfoPage', () => {
  it('shows the requested columns and a read-only five-tab dialog', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(CustomerInfoPage, {
      path: '/admin/customers',
      pinia: piniaWithSales(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'VIP Code', 'Customer No.', 'First Name', 'Last Name',
      'Hme Phone', 'Biz Phone', 'Cellular', 'Home Address',
    ])
    expect(wrapper.get('[data-testid="customer-info-row-1156"]').text()).toContain('718 W 69TH AVE')

    await wrapper.get('[data-testid="grid-link-1156"]').trigger('click')
    await flushPromises()
    const element = document.body.querySelector('[data-testid="customer-info-dialog"]')
    if (!element) throw new Error('Customer info dialog was not rendered')
    const dialog = new DOMWrapper(element)

    expect(dialog.find('.dialog-drag-handle').exists()).toBe(true)
    expect(dialog.findAll('input').map((el) => (el.element as HTMLInputElement).value)).toContain('VANCOUVER')

    for (const name of ['general', 'personal', 'contact', 'lens', 'orders']) {
      expect(dialog.find(`[data-testid="customer-info-tab-${name}"]`).exists()).toBe(true)
    }

    await dialog.get('[data-testid="customer-info-tab-personal"]').trigger('click')
    await flushPromises()
    expect(dialog.findAll('input').map((el) => (el.element as HTMLInputElement).value)).toContain('1996-10-30')

    await dialog.get('[data-testid="customer-info-tab-contact"]').trigger('click')
    await flushPromises()
    expect(dialog.findAll('input').map((el) => (el.element as HTMLInputElement).value)).toContain('FRAN')

    await dialog.get('[data-testid="customer-info-tab-lens"]').trigger('click')
    await flushPromises()
    expect(dialog.findAll('input').map((el) => (el.element as HTMLInputElement).value)).toContain('THOMAS LEUNG')

    await dialog.get('[data-testid="customer-info-tab-orders"]').trigger('click')
    await flushPromises()
    const orders = dialog.get('[data-testid="customer-info-orders"]')
    expect(orders.text()).toContain('SO00000001')
    expect(orders.text()).toContain('Confirmed')
    expect(orders.text()).toContain('Normal')
    expect(orders.text()).toContain('virginia cheung')
    expect(orders.text()).toContain('1 PAIR TRIAL LENS')

    const orderLink = dialog.get('[data-testid="customer-info-order-link-SO00000001"]')
    expect(orderLink.attributes('href')).toContain('/special-reports/order/preview?orderNumber=SO00000001')
    expect(orderLink.attributes('target')).toBe('_blank')
    const invoiceLink = dialog.get('[data-testid="customer-info-invoice-link-RC00000002"]')
    expect(invoiceLink.attributes('href')).toContain('/special-reports/invoice/preview?invoiceNumber=RC00000002')
    expect(orders.text()).toContain('Action')
    const prescription = dialog.get('[data-testid="customer-info-prescription-SO00000001"]')
    expect(prescription.attributes('href'))
      .toContain('/special-reports/prescription-by-tx/preview?referenceNumber=SO00000001')
    const claim = dialog.get('[data-testid="customer-info-claim-SO00000001"]')
    expect(claim.attributes('href'))
      .toContain('/special-reports/claim-receipt/preview?orderInvoiceNumber=SO00000001')

    const headers = orders.findAll('th')
    await headers[0].trigger('click')
    await flushPromises()
    expect(orders.findAll('tbody tr')[0]!.text()).toContain('RC00000002')

    expect(dialog.find('input').element.hasAttribute('readonly')).toBe(true)
    expect(document.body.querySelector('[data-testid="customer-info-save"]')).toBeNull()
    expect(calls.some((call) => call.method === 'PUT' || call.method === 'POST')).toBe(false)
    wrapper.unmount()
  })
})
