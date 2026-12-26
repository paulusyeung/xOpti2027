import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import CustomerCodingPage from '@/features/customers/CustomerCodingPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'
import { routes } from '@/router'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const summary = {
  id: 1, vipCode: 'V1', displayName: 'LESLY CHEUNG', homePhone: '323 8652',
  email: null, homeCity: '1', accountNumber: 'V1', firstName: 'LESLY',
  lastName: 'CHEUNG', bizPhone: '604 555 0100',
}
const detail = {
  id: 1, vipCode: 'V1', salutation: 'MR', firstName: 'LESLY', initial: null,
  lastName: 'CHEUNG', fullName: 'LESLY CHEUNG', birthday: null, homeAddress: '718 W 69TH AVE',
  homeCity: 1, homeProvince: 'BC', homePostalCode: 'V6P2W3', homeCountry: 'CA',
  homePhone: '323 8652', homeFax: null, cellular: null, email: null,
  bizCompanyName: 'Lens Co', bizJobTitle: 'Manager', bizAddress: '1 Work St', bizCity: 2,
  bizProvince: 'BC', bizPostalCode: 'V6B0A0', bizCountry: 'CA',
  bizPhone: '604 555 0100', bizFax: null, creditLimit: 250, paymentTerms: '30',
  vipMarkDownPct: 0, summaryFlag: false, accountingFlag: false, remarks: '1261',
  jointDate: '1996-10-30T00:00:00Z',
  homeCityName: 'VANCOUVER', homeProvinceName: 'BRITISH COLUMBIA',
  homeCountryName: 'CANADA', homeCountryPhoneCode: '1', homeCityPhoneCode: '604',
  bizCityName: 'BURNABY', bizProvinceName: 'BRITISH COLUMBIA',
  bizCountryName: 'CANADA', bizCountryPhoneCode: '1', bizCityPhoneCode: '778',
}
const history = {
  customerId: 1,
  medical: {
    insMaturityDate: '2027-03-15T00:00:00Z', careCardNo: 'CC1', careCardValidPeriod: '2026/27', careCardType: 'P',
  },
  spectacle: [{
    id: 1, customerId: 1, versionNumber: 1, source: 'legacy',
    issuedOn: '2021-09-11T00:00:00Z', prescriberId: 9, prescriberName: 'THOMAS LEUNG',
    right: { sphere: -8.25, cylinder: -0.5, axis: 180, add: 0, prism: 0, base: null, pd: 35.5 },
    left: { sphere: -8.5, cylinder: -0.75, axis: 180, add: 0, prism: 0, base: null, pd: 34.5 },
    rightPdNear: 0, leftPdNear: 0, rightPupil: 0, leftPupil: 0,
    notes: null, reason: 'legacy', isCurrent: true,
    verifiedAt: null, verifiedBy: null, verificationNote: null,
  }],
  contact: [{
    id: 2, customerId: 1, versionNumber: 1, source: 'legacy',
    issuedOn: '2005-05-03T00:00:00Z', prescriberId: 9, prescriberName: 'FRAN',
    brand: null, baseCurve: null, diameter: null,
    rightPower: -7.5, rightCylinder: 0, rightAxis: 0,
    leftPower: -7.5, leftCylinder: 0, leftAxis: 0,
    replacementSchedule: null, notes: 'medical note', reason: 'legacy',
    isCurrent: true, verifiedAt: null, verifiedBy: null, verificationNote: null,
    rightKReadingV: 42.25, rightKReadingH: 43, leftKReadingV: 42.25, leftKReadingH: 43.25,
    rightPalp: 0, leftPalp: 0, rightCorn: 0, leftCorn: 0, rightPupil: 0, leftPupil: 0,
    history: 'hist', allergy: 'none', clinicalReason: 'routine', evaluation: 'ok', test: 't',
  }],
}

const prescriptionCoding = {
  contact: {
    issuedOn: '2005-05-03T00:00:00Z', issuedByDr: 9, prescriberName: 'FRAN',
    rightPower: -7.5, rightCylinder: 0, rightAxis: 0,
    rightKReadingV: 42.25, rightKReadingH: 43, rightPalp: 0, rightCorn: 0, rightPupil: 0,
    leftPower: -7.5, leftCylinder: 0, leftAxis: 0,
    leftKReadingV: 42.25, leftKReadingH: 43.25, leftPalp: 0, leftCorn: 0, leftPupil: 0,
    history: 'hist', medical: 'medical note', allergy: 'none',
    reason: 'routine', evaluation: 'ok', test: 't',
  },
  lens: {
    issuedOn: '2021-09-11T00:00:00Z', issuedByDr: 10, prescriberName: 'THOMAS LEUNG',
    rightSphere: -8.25, rightCylinder: -0.5, rightAxis: 180,
    rightPdDist: 35.5, rightPdNear: 0, rightPrism: 0, rightAdd: 0, rightPupil: 0,
    leftSphere: -8.5, leftCylinder: -0.75, leftAxis: 180,
    leftPdDist: 34.5, leftPdNear: 0, leftPrism: 0, leftAdd: 0, leftPupil: 0,
  },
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
    if (url.includes('/api/v1/customers/coding-options')) {
      return json({
        cities: [
          { key: '1', name: 'VANCOUVER', parent: 'BC/CA', phoneCode: '604' },
          { key: '2', name: 'BURNABY', parent: 'BC/CA', phoneCode: '778' },
        ],
        provinces: [
          { key: 'BC', name: 'BRITISH COLUMBIA' },
          { key: 'AB', name: 'ALBERTA' },
        ],
        countries: [
          { key: 'CA', name: 'CANADA' },
          { key: 'US', name: 'UNITED STATES' },
        ],
        doctors: [
          { key: '9', name: 'FRAN' },
          { key: '10', name: 'THOMAS LEUNG' },
        ],
      })
    }
    if (url.includes('/api/v1/customers') && method === 'POST') {
      const input = (body as { input: Record<string, unknown> }).input
      if (input.firstName === 'DUPLICATE') {
        return json({
          type: 'https://errors.xopti/validation', title: 'Validation failed', status: 400,
          errors: { Duplicate: ['Possible duplicate customer(s): 1.'] },
        }, 400)
      }
      const id = 2
      return json({ customer: { ...detail, ...input, id, fullName: `${input.firstName} ${input.lastName}` },
        resolvedFrom: null }, 201)
    }
    if (url.includes('/customers/1/retire') && method === 'POST') return new Response(null, { status: 204 })
    if (url.includes('/customers/1/prescriptions')) return json(history)
    if (url.includes('/customers/1/prescription-coding')) return json(prescriptionCoding)
    if (url.includes('/customers/1') && method === 'GET') return json({ customer: detail, resolvedFrom: null })
    if (url.includes('/customers/1') && method === 'PUT') return json({ customer: detail, resolvedFrom: null })
    if (url.includes('/api/v1/customers') && method === 'GET') {
      return json({ items: [summary], nextCursor: null, totalCount: 1 })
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
    username: 'manager', displayName: 'Manager',
    permissions: [PermissionNames.SalesOrderCreate, PermissionNames.PrescriptionView],
  }
  return pinia
}

async function openCustomerDialog(wrapper: Awaited<ReturnType<typeof mountInApp>>['wrapper']): Promise<DOMWrapper<Element>> {
  await wrapper.get('[data-testid="grid-link-1"]').trigger('click')
  await flushPromises()
  await flushPromises()
  const element = document.body.querySelector('[data-testid="customer-coding-dialog"]')
  if (!element) throw new Error('Customer dialog was not rendered')
  return new DOMWrapper(element)
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('CustomerCodingPage', () => {
  it('uses the Coding > Customer route title', () => {
    expect(routes.find((route) => route.name === 'customer-coding')?.meta?.title).toBe('Customer')
  })

  it('shows the coding columns and edits the customer in a five-tab dialog', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(CustomerCodingPage, {
      path: '/admin/coding/customers',
      pinia: piniaWithSales(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Customer No.', 'VIP No.', 'First Name', 'Last Name', 'Home Phone', 'Work Phone',
    ])

    const dialog = await openCustomerDialog(wrapper)
    expect(dialog.find('.dialog-drag-handle').exists()).toBe(true)
    expect(dialog.find('.customer-coding-window').classes())
      .toContain('customer-coding-window')
    await dialog.get('[data-testid="customer-coding-tab-work"]').trigger('click')
    await flushPromises()
    expect((dialog.get('[data-testid="customer-coding-first-name"] input').element as HTMLInputElement).value)
      .toBe('LESLY')
    expect(dialog.get('[data-testid="customer-coding-home-city"]').find('.v-field').exists()).toBe(true)
    expect(dialog.get('[data-testid="customer-coding-home-province"]').find('.v-field').exists()).toBe(true)
    expect(dialog.get('[data-testid="customer-coding-home-country"]').find('.v-field').exists()).toBe(true)
    expect(calls.some((call) => call.method === 'GET'
      && call.url.includes('/api/v1/customers/coding-options'))).toBe(true)
    expect((dialog.get('[data-testid="customer-coding-home-country-phone-code"] input').element as HTMLInputElement).value)
      .toBe('1')
    expect((dialog.get('[data-testid="customer-coding-home-city-phone-code"] input').element as HTMLInputElement).value)
      .toBe('604')

    await dialog.get('[data-testid="customer-coding-tab-work"]').trigger('click')
    await flushPromises()
    expect(dialog.get('[data-testid="customer-coding-work-city"]').find('.v-field').exists()).toBe(true)
    expect(dialog.get('[data-testid="customer-coding-work-province"]').find('.v-field').exists()).toBe(true)
    expect(dialog.get('[data-testid="customer-coding-work-country"]').find('.v-field').exists()).toBe(true)
    expect((dialog.get('[data-testid="customer-coding-work-country-phone-code"] input').element as HTMLInputElement).value)
      .toBe('1')
    expect((dialog.get('[data-testid="customer-coding-work-city-phone-code"] input').element as HTMLInputElement).value)
      .toBe('778')

    await dialog.get('[data-testid="customer-coding-tab-personal"]').trigger('click')
    await flushPromises()
    expect((dialog.get('[data-testid="customer-coding-joint-date"] input').element as HTMLInputElement).value)
      .toBe('1996-10-30')
    expect((dialog.get('[data-testid="customer-coding-ins-maturity-date"] input').element as HTMLInputElement).value)
      .toBe('2027-03-15')

    await dialog.get('[data-testid="customer-coding-tab-contact"]').trigger('click')
    await flushPromises()
    expect((dialog.get('[data-testid="customer-coding-contact-issued-on"] input').element as HTMLInputElement).value)
      .toBe('2005-05-03')
    expect(dialog.get('[data-testid="customer-coding-contact-doctor"]').text()).toContain('FRAN')
    expect((dialog.get('[data-testid="customer-coding-contact-rightPower"] input').element as HTMLInputElement).value)
      .toBe('-7.5')

    await dialog.get('[data-testid="customer-coding-tab-lens"]').trigger('click')
    await flushPromises()
    expect((dialog.get('[data-testid="customer-coding-lens-issued-on"] input').element as HTMLInputElement).value)
      .toBe('2021-09-11')
    expect(dialog.get('[data-testid="customer-coding-lens-doctor"]').text()).toContain('THOMAS LEUNG')
    expect((dialog.get('[data-testid="customer-coding-lens-rightSphere"] input').element as HTMLInputElement).value)
      .toBe('-8.25')

    await dialog.get('[data-testid="customer-coding-retire"]').trigger('click')
    await flushPromises()
    const retireDialog = document.body.querySelector('[data-testid="customer-coding-retire-dialog"]')
    expect(retireDialog).not.toBeNull()
    await new DOMWrapper(retireDialog!).get('[data-testid="customer-coding-retire-confirm"]').trigger('click')
    await flushPromises()
    expect(calls.some((call) => call.method === 'POST' && call.url.includes('/customers/1/retire'))).toBe(true)

    const edit = await openCustomerDialog(wrapper)
    await edit.get('[data-testid="customer-coding-tab-home"]').trigger('click')
    await flushPromises()
    await edit.get('[data-testid="customer-coding-first-name"] input').setValue('LESLY J')
    await edit.get('[data-testid="customer-coding-ins-maturity-date"] input').setValue('2028-04-20')
    await edit.get('[data-testid="customer-coding-tab-contact"]').trigger('click')
    await flushPromises()
    await edit.get('[data-testid="customer-coding-contact-rightPower"] input').setValue('-7.25')
    const historyInput = edit.findAll('input').find((input) =>
      (input.element as HTMLInputElement).value === 'hist')
    expect(historyInput).toBeDefined()
    await historyInput!.setValue('updated history')
    await edit.get('[data-testid="customer-coding-tab-lens"]').trigger('click')
    await flushPromises()
    await edit.get('[data-testid="customer-coding-lens-rightSphere"] input').setValue('-8.5')
    await edit.get('[data-testid="customer-coding-save"]').trigger('click')
    await flushPromises()

    const put = calls.find((call) => call.method === 'PUT' && call.url.includes('/customers/1'))
    expect(put).toBeDefined()
    const body = put!.body as {
      input: Record<string, unknown>
      prescriptionCoding: { contact: Record<string, unknown>; lens: Record<string, unknown> }
    }
    expect(body.input.firstName).toBe('LESLY J')
    expect(body.input.jointDate).toBe('1996-10-30')
    expect(body.input.insMaturityDate).toBe('2028-04-20T00:00:00Z')
    expect(body.prescriptionCoding.contact.rightPower).toBe(-7.25)
    expect(body.prescriptionCoding.contact.history).toBe('updated history')
    expect(body.prescriptionCoding.lens.rightSphere).toBe(-8.5)
    wrapper.unmount()
  })

  it('uses the Stock Received date-picker menu for date fields', async () => {
    stubApi()
    const { wrapper } = await mountInApp(CustomerCodingPage, {
      path: '/admin/coding/customers',
      pinia: piniaWithSales(),
    })
    await flushPromises()

    const dialog = await openCustomerDialog(wrapper)
    await dialog.get('[data-testid="customer-coding-tab-personal"]').trigger('click')
    await flushPromises()
    for (const field of ['birthday', 'joint-date', 'ins-maturity-date']) {
      const input = dialog.get(`[data-testid="customer-coding-${field}"]`)
      expect((input.get('input').element as HTMLInputElement).type).not.toBe('date')
      ;(input.get('.v-field').element as HTMLElement).click()
      await flushPromises()
      expect(document.body.querySelector(`[data-testid="customer-coding-${field}-picker"]`))
        .not.toBeNull()
    }
    ;(document.body.querySelector('[data-testid="customer-coding-joint-date-picker"] .v-date-picker-month__day-btn') as HTMLElement).click()
    await flushPromises()
    expect((dialog.get('[data-testid="customer-coding-joint-date"] input').element as HTMLInputElement).value)
      .toMatch(/^\d{4}-\d{2}-\d{2}$/)

    await dialog.get('[data-testid="customer-coding-tab-contact"]').trigger('click')
    await flushPromises()

    const issuedOn = dialog.get('[data-testid="customer-coding-contact-issued-on"]')
    expect((issuedOn.get('input').element as HTMLInputElement).type).not.toBe('date')
    ;(issuedOn.get('.v-field').element as HTMLElement).click()
    await flushPromises()
    expect(document.body.querySelector('[data-testid="customer-coding-contact-issued-on-picker"]'))
      .not.toBeNull()
    ;(document.body.querySelector('[data-testid="customer-coding-contact-issued-on-picker"] .v-date-picker-month__day-btn') as HTMLElement).click()
    await flushPromises()
    expect((issuedOn.get('input').element as HTMLInputElement).value)
      .toMatch(/^\d{4}-\d{2}-\d{2}$/)

    await dialog.get('[data-testid="customer-coding-tab-lens"]').trigger('click')
    await flushPromises()
    const lensIssuedOn = dialog.get('[data-testid="customer-coding-lens-issued-on"]')
    ;(lensIssuedOn.get('.v-field').element as HTMLElement).click()
    await flushPromises()
    expect(document.body.querySelector('[data-testid="customer-coding-lens-issued-on-picker"]'))
      .not.toBeNull()
    wrapper.unmount()
  })

  it('adds a new customer from the toolbar using the customer record editor', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(CustomerCodingPage, {
      path: '/admin/coding/customers',
      pinia: piniaWithSales(),
    })
    await flushPromises()

    expect(wrapper.get('[data-testid="customer-coding-add"]').text()).toContain('ADD CUSTOMER')
    await wrapper.get('[data-testid="customer-coding-add"]').trigger('click')
    await flushPromises()

    const dialog = document.body.querySelector('[data-testid="customer-coding-dialog"]')
    expect(dialog).not.toBeNull()
    const editor = new DOMWrapper(dialog!)
    expect(editor.text()).toContain('New Customer')
    expect((editor.get('[data-testid="customer-coding-first-name"] input').element as HTMLInputElement).value)
      .toBe('')
    expect(editor.find('[data-testid="customer-coding-retire"]').exists()).toBe(false)
    expect(editor.find('[data-testid="customer-coding-tab-contact"]').exists()).toBe(true)

    await editor.get('[data-testid="customer-coding-first-name"] input').setValue('JANE')
    await editor.get('[data-testid="customer-coding-last-name"] input').setValue('DOE')
    await editor.get('[data-testid="customer-coding-save"]').trigger('click')
    await flushPromises()

    const post = calls.find((call) => call.method === 'POST' && call.url.endsWith('/api/v1/customers'))
    expect(post).toBeDefined()
    expect((post!.body as { input: Record<string, unknown>; reason: string }))
      .toMatchObject({ reason: 'customer create', input: { firstName: 'JANE', lastName: 'DOE' } })
    expect(wrapper.text()).toContain('Customer 2 created.')
    wrapper.unmount()
  })

  it('asks to confirm a possible duplicate before creating a customer', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(CustomerCodingPage, {
      path: '/admin/coding/customers',
      pinia: piniaWithSales(),
    })
    await flushPromises()

    await wrapper.get('[data-testid="customer-coding-add"]').trigger('click')
    await flushPromises()
    const editor = new DOMWrapper(document.body.querySelector('[data-testid="customer-coding-dialog"]')!)
    await editor.get('[data-testid="customer-coding-first-name"] input').setValue('DUPLICATE')
    await editor.get('[data-testid="customer-coding-save"]').trigger('click')
    await flushPromises()

    expect(editor.find('[data-testid="customer-coding-duplicate-confirm"]').exists()).toBe(true)
    expect(calls.filter((call) => call.method === 'POST' && call.url.endsWith('/api/v1/customers'))).toHaveLength(1)

    await editor.get('[data-testid="customer-coding-duplicate-confirm"] input').setValue(true)
    await editor.get('[data-testid="customer-coding-save"]').trigger('click')
    await flushPromises()

    const posts = calls.filter((call) => call.method === 'POST' && call.url.endsWith('/api/v1/customers'))
    expect(posts).toHaveLength(2)
    expect((posts[1].body as { confirmDuplicate: boolean }).confirmDuplicate).toBe(true)
    wrapper.unmount()
  })
})
