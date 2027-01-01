import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import StaffInfoDialog from '@/features/admin/StaffInfoDialog.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const options = {
  jobTitles: [{ code: '101', name: 'GENERAL MANAG' }],
  jobNatures: [{ code: '1', name: 'Full Time' }],
  sexes: [{ code: 'M', name: 'M' }],
  maritalStatuses: [{ code: 'M', name: 'Married' }],
  payPers: [{ code: 'A', name: 'Annual' }],
  payPeriods: [{ code: 'S', name: 'Semi-Monthly' }],
  cities: [{ code: '1', name: 'VANCOUVER', parent: 'BC/CA', phoneCode: '778' }],
  provinces: [{ code: 'BC', name: 'BRITISH COLUMBIA' }],
  countries: [{ code: 'CA', name: 'CANADA', phoneCode: '1' }],
}

const detail = {
  code: '103', fullName: 'SUNNY LAI', firstName: 'SUNNY', initial: '', lastName: 'LAI',
  jobTitle: '101', jobTitleName: 'GENERAL MANAG', jobNature: '1', jobNatureName: 'Full Time',
  securityLevel: 1, password: 'SL', dateHired: '1996-07-01T00:00:00Z', dateLeaved: null,
  salaryBasic: 0, salaryPer: 'A', salaryPerName: 'Annual', salaryPayPeriod: '',
  commissionRate: 0, commissionBonus: 0, commissionGeneral: 0,
  sin: '721 520 062', sex: 'M', sexName: 'M', maritalStatus: 'M', maritalStatusName: 'Married',
  birthday: '1961-08-25T00:00:00Z', homeAddress: '', homeCity: 1, homeCityName: 'VANCOUVER',
  homeProvince: 'BC', homeProvinceName: 'BRITISH COLUMBIA', homePostalCode: '',
  homeCountry: 'CA', homeCountryName: 'CANADA', homeCountryPhoneCode: '1', homeCityPhoneCode: '778',
  homePhone: '285 2622', homeFax: '882 2128',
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
    if (url.includes('/api/v1/admin/staff/options')) return json(options)
    if (url.includes('/api/v1/admin/staff/legacy/103') && method === 'GET') return json(detail)
    if (url.includes('/api/v1/admin/staff/legacy/103') && method === 'PUT') return json(detail)
    if (url.includes('/api/v1/admin/roles')) return json({ roles: [{ role: 'manager', permissions: [] }] })
    if (url.includes('/api/v1/branches')) return json({ items: [{ branchCode: '01', name: 'Main' }], nextCursor: null })
    if (url.includes('/api/v1/admin/staff') && method === 'GET') return json({
      items: [{ id: 'u103', userName: '103', roles: ['manager'], branchCode: '01', legacyLevel: 1,
        resetRequired: false, disabled: false }],
      nextCursor: null,
    })
    return json({}, 404)
  }))
  return calls
}

function piniaWithMasterData() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager',
    permissions: [PermissionNames.MasterDataMaintain],
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  document.body.innerHTML = ''
})

describe('StaffInfoDialog', () => {
  it('uses dropdowns and Stock Received calendars across both tabs', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(StaffInfoDialog, {
      path: '/admin/staff',
      props: { code: '103', modelValue: true },
      pinia: piniaWithMasterData(),
    })
    await flushPromises()

    const dialog = new DOMWrapper(document.body.querySelector('[data-testid="staff-dialog-view"]')!)
    expect(dialog.find('.staff-coding-window').classes()).toContain('staff-coding-window')
    for (const testId of [
      'staff-security-level',
      'staff-salary-basic',
      'staff-commission-rate',
      'staff-commission-bonus',
      'staff-commission-general',
    ]) {
      const field = dialog.get(`[data-testid="${testId}"]`)
      expect(field.classes()).toContain('staff-no-number-spin')
      expect((field.get('input').element as HTMLInputElement).type).toBe('number')
    }
    expect(dialog.get('[data-testid="staff-job-title"]').text()).toContain('GENERAL MANAG')
    expect(dialog.get('[data-testid="staff-job-nature"]').text()).toContain('Full Time')
    expect(dialog.get('[data-testid="staff-salary-per"]').text()).toContain('Annual')
    expect(dialog.get('[data-testid="staff-salary-pay-period"]').find('.v-field').exists()).toBe(true)

    const dateHired = dialog.get('[data-testid="staff-date-hired"]')
    expect((dateHired.get('input').element as HTMLInputElement).value).toBe('1996-07-01')
    expect((dateHired.get('input').element as HTMLInputElement).type).not.toBe('date')
    ;(dateHired.get('.v-field').element as HTMLElement).click()
    await flushPromises()
    expect(document.body.querySelector('[data-testid="staff-date-hired-picker"]')).not.toBeNull()

    await dialog.get('[data-testid="staff-tab-personal"]').trigger('click')
    await flushPromises()
    expect(dialog.get('[data-testid="staff-sex"]').text()).toContain('M')
    expect(dialog.get('[data-testid="staff-marital-status"]').text()).toContain('Married')
    expect(dialog.get('[data-testid="staff-home-city"]').text()).toContain('VANCOUVER')
    expect((dialog.get('[data-testid="staff-home-province"] input').element as HTMLInputElement).value)
      .toBe('BRITISH COLUMBIA')
    expect((dialog.get('[data-testid="staff-home-country"] input').element as HTMLInputElement).value)
      .toBe('CANADA')
    expect((dialog.get('[data-testid="staff-home-country-phone-code"] input').element as HTMLInputElement).value)
      .toBe('1')
    expect((dialog.get('[data-testid="staff-home-city-phone-code"] input').element as HTMLInputElement).value)
      .toBe('778')

    const birthday = dialog.get('[data-testid="staff-birthday"]')
    expect((birthday.get('input').element as HTMLInputElement).value).toBe('1961-08-25')
    ;(birthday.get('.v-field').element as HTMLElement).click()
    await flushPromises()
    expect(document.body.querySelector('[data-testid="staff-birthday-picker"]')).not.toBeNull()

    await dialog.get('[data-testid="staff-save-details"]').trigger('click')
    await flushPromises()

    const put = calls.find((call) => call.method === 'PUT'
      && call.url.includes('/api/v1/admin/staff/legacy/103'))
    expect(put).toBeDefined()
    expect((put!.body as Record<string, unknown>)).toMatchObject({
      jobTitle: '101', jobNature: '1', salaryPer: 'A',
      sex: 'M', maritalStatus: 'M', homeCity: 1,
      homeProvince: 'BC', homeCountry: 'CA', dateHired: '1996-07-01', birthday: '1961-08-25',
    })
    wrapper.unmount()
  })
})
