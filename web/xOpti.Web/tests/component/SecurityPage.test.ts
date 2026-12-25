import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SecurityPage from '@/features/admin/SecurityPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function piniaWithSecurityPermission() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager',
    displayName: 'Manager',
    permissions: [PermissionNames.MasterDataMaintain],
    menuAccess: null,
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('SecurityPage', () => {
  it('loads Job Titles and staff, and opens an allow-all editor for an unconfigured title', async () => {
    const calls: string[] = []
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const url = input instanceof Request ? input.url : String(input)
      calls.push(url)
      if (url.includes('/admin/staff/options')) {
        return json({
          jobTitles: [{ code: '101', name: 'Owner' }],
          jobNatures: [], sexes: [], maritalStatuses: [], payPers: [],
          payPeriods: [], cities: [], provinces: [], countries: [],
        })
      }
      if (url.includes('/admin/staff/directory')) {
        return json({
          items: [{
            code: 'T211', firstName: 'Test', lastName: 'Staff',
            jobTitle: '101', jobTitleName: 'Owner',
          }],
          nextCursor: null,
          totalCount: 1,
        })
      }
      if (url.includes('/admin/security/menu-access/job-title/101')) {
        return json({
          subjectType: 'job-title', subjectKey: '101',
          configured: false, values: {}, updatedAt: null, updatedBy: null,
        })
      }
      return json({}, 404)
    }))

    const { wrapper } = await mountInApp(SecurityPage, {
      path: '/admin/security',
      pinia: piniaWithSecurityPermission(),
    })
    await flushPromises()
    await flushPromises()

    expect(wrapper.find('[data-testid="security-rbac-page"]').exists()).toBe(true)
    expect(wrapper.get('[data-testid="security-access-guidance"]').text())
      .toContain('Staff-specific access overrides Job Title access')
    expect(wrapper.find('[data-testid="security-rbac-page"] .v-alert').exists()).toBe(false)
    expect(wrapper.find('[data-testid="security-tab-rbac"]').text()).toContain('RBAC')
    expect(wrapper.find('[data-testid="security-tab-transaction-numbers"]').text())
      .toContain('Transaction Numbers')
    expect(wrapper.find('[data-testid="security-tab-preference"]').text()).toContain('Preference')
    expect(calls.some((url) => url.includes('/admin/staff/options'))).toBe(true)
    expect(calls.some((url) => url.includes('/admin/staff/directory'))).toBe(true)

    const roleSelector = wrapper.findComponent({ name: 'VSelect' })
    expect(roleSelector.exists()).toBe(true)
    roleSelector.vm.$emit('update:modelValue', '101')
    await flushPromises()
    await wrapper.get('[data-testid="security-edit-job-title"]').trigger('click')
    await flushPromises()
    await flushPromises()

    expect(calls.some((url) => url.includes('/admin/security/menu-access/job-title/101'))).toBe(true)
    expect(wrapper.find('[data-testid="security-menu-tree"]').exists()).toBe(true)
    expect(wrapper.get('[data-testid="security-toggle-all"]').text()).toContain('Deselect all')
    wrapper.unmount()
  })
})
