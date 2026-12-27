import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import StaffAdminPage from '@/features/admin/StaffAdminPage.vue'
import { mountInApp } from './support'

const staffPage = {
  items: [
    {
      id: 'u-manager',
      userName: 'manager',
      displayName: 'Manager',
      legacyLevel: 5,
      roles: ['manager'],
      branchCode: '01',
      resetRequired: false,
      disabled: false,
    },
  ],
  nextCursor: null,
}

const legacyDirectory = {
  items: [
    {
      code: 'manager',
      firstName: 'Application',
      lastName: 'Manager',
      jobTitle: '101',
      jobTitleName: 'OWNER',
    },
  ],
  nextCursor: null,
}

const roles = {
  version: '1.0.0-provisional.1',
  signed: false,
  signedBy: null,
  approvedOn: null,
  levelRules: [{ minLevel: 1, role: 'clerk' }],
  roles: [
    { role: 'clerk', permissions: ['sales:order-create'] },
    { role: 'manager', permissions: ['cost:view', 'master-data:maintain'] },
  ],
  unassignedPermissions: ['customer:pii'],
  parityGaps: ['PERM-008 cost visibility'],
}

const branches = {
  items: [
    { branchCode: '01', name: 'Branch 1', city: 'Richmond' },
    { branchCode: '02', name: 'Branch 2', city: 'Richmond' },
  ],
  nextCursor: null,
}

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function stubApi() {
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    const text = request ? await request.clone().text() : null
    const body = text ? JSON.parse(text) : init?.body ? JSON.parse(String(init.body)) : undefined

    if (url.includes('/api/v1/auth/csrf-token')) return json({ token: 'csrf-token' })
    if (url.includes('/api/v1/admin/staff/directory')) return json(legacyDirectory)
    if (url.includes('/api/v1/admin/staff/options')) return json({
      jobTitles: [], jobNatures: [], sexes: [], maritalStatuses: [], payPers: [],
      payPeriods: [], cities: [], provinces: [], countries: [],
    })
    if (url.includes('/api/v1/admin/staff/legacy') && method === 'POST') {
      return json(body, 201)
    }
    if (url.includes('/api/v1/admin/roles')) return json(roles)
    if (url.includes('/api/v1/admin/staff') && method === 'GET') return json(staffPage)
    if (url.includes('/api/v1/branches')) return json(branches)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

afterEach(() => {
  vi.unstubAllGlobals()
})

function dialogWrapper(): DOMWrapper<Element> {
  const element = document.body.querySelector('[data-testid^="staff-dialog-"]')
  if (!element) throw new Error('Staff dialog was not rendered')
  return new DOMWrapper(element)
}

describe('StaffAdminPage', () => {
  it('loads the staff table', async () => {
    stubApi()
    const { wrapper } = await mountInApp(StaffAdminPage, { path: '/' })
    await flushPromises()

    expect(wrapper.find('[data-testid="grid-table"]').exists()).toBe(true)
    expect(wrapper.findAll('thead th').map((th) => th.text()))
      .toEqual(['Code', 'First name', 'Last name', 'Job title (role)'])
    expect(wrapper.find('[data-testid="staff-row-manager"]').text()).toContain('OWNER')
    expect(wrapper.find('[data-testid="staff-account-create-open"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('shows a forbidden state instead of the table when the API denies access', async () => {
    vi.stubGlobal('fetch', vi.fn(async () =>
      json({ type: 'https://errors.xopti/authorization', title: 'Forbidden', status: 403 }, 403)))
    const { wrapper } = await mountInApp(StaffAdminPage, { path: '/' })
    await flushPromises()

    expect(wrapper.find('[data-testid="staff-forbidden"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="grid-table"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('opens the two-tab Staff record editor from NEW STAFF and creates a legacy record', async () => {
    const fetchMock = stubApi()

    const { wrapper } = await mountInApp(StaffAdminPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="staff-create-open"]').trigger('click')
    await flushPromises()
    const dialog = dialogWrapper()
    expect(dialog.text()).toContain('New Staff — General / Personal')
    expect(dialog.find('[data-testid="staff-tab-general"]').exists()).toBe(true)
    expect(dialog.find('[data-testid="staff-tab-personal"]').exists()).toBe(true)
    expect((dialog.get('[data-testid="staff-code"] input').element as HTMLInputElement).disabled).toBe(false)

    await dialog.get('[data-testid="staff-code"] input').setValue('1099')
    await dialog.get('[data-testid="staff-save-details"]').trigger('click')
    await flushPromises()

    expect(fetchMock.mock.calls.some(([input]) => {
      const request = input instanceof Request ? input : null
      return request?.method === 'POST'
        && request.url.includes('/api/v1/admin/staff/legacy')
    })).toBe(true)
    expect(dialogWrapper().find('[data-testid="staff-dialog-notice"]').text())
      .toContain('Staff 1099 was created')
    wrapper.unmount()
  })

  it('disables an account with a mandatory reason and reloads the table', async () => {
    const fetchMock = stubApi()
    fetchMock.mockImplementation(async (input: RequestInfo | URL, init?: RequestInit) => {
      const request = input instanceof Request ? input : null
      const url = request ? request.url : String(input)
      const method = request ? request.method : (init?.method ?? 'GET')
      if (url.includes('/api/v1/auth/csrf-token')) return json({ token: 'csrf-token' })
      if (url.includes('/api/v1/admin/roles')) return json(roles)
      if (url.includes('/api/v1/branches')) return json(branches)
      if (url.includes('/api/v1/admin/staff') && method === 'GET') return json(staffPage)
      if (url.includes('/disable')) return json({ ...staffPage.items[0], disabled: true })
      return json({}, 404)
    })

    const { wrapper } = await mountInApp(StaffAdminPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="grid-link-manager"]').trigger('click')
    await flushPromises()
    await dialogWrapper().get('[data-testid="staff-disable-manager"]').trigger('click')
    await flushPromises()
    const disableDialog = new DOMWrapper(document.body.querySelector('[data-testid="staff-dialog-disable"]')!)
    await disableDialog.find('[data-testid="staff-reason"] input').setValue('left company')
    await disableDialog.find('[data-testid="staff-dialog-submit"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="staff-notice"]').text()).toContain('disabled')
    expect(fetchMock.mock.calls.some(([input]) => {
      const request = input instanceof Request ? input : null
      return request?.method === 'POST' && request.url.includes('/disable')
    })).toBe(true)
    wrapper.unmount()
  })
})
