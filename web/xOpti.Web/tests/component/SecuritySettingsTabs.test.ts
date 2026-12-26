import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import AppChatBubble from '@/components/AppChatBubble.vue'
import PreferencesTab from '@/features/admin/PreferencesTab.vue'
import TransactionNumbersTab from '@/features/admin/TransactionNumbersTab.vue'
import { PermissionNames } from '@/security/permissions'
import { useSessionStore } from '@/stores/session'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function piniaWithSettingsPermission() {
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

const preferences = {
  serialNumber: '0000000001',
  platform: 'Windows',
  productName: 'Opti',
  userName: 'Shop',
  userAddress: '1 Main St',
  ownerName: 'Owner',
  ownerAddress: '2 Main St',
  gstNumber: 'GST',
  pstNumber: 'PST',
  taxARate: 5,
  taxBRate: 7,
  nextInvoiceNumber: 20,
  nextInvtControlNumber: 30,
  userPhone: null,
  userFax: null,
  ownerPhone: null,
  ownerFax: null,
  userCityCode: 501,
  userCityName: 'Richmond',
  userProvince: 'BC',
  userPostalCode: null,
  userCountryCode: 'CA',
  userCountryName: 'Canada',
  userContactPerson: null,
  ownerCityCode: null,
  ownerCityName: null,
  ownerProvince: null,
  ownerPostalCode: null,
  ownerCountry: null,
  ownerCountryName: null,
  ownerContactPerson: null,
  numberOfUser: 1,
  branchNumber: '0001',
  dateOfInstallation: null,
  countryCode: 'CA',
  fiscalPeriod: null,
  currentMonth: null,
  nextInvtSku: 0,
  nextSalesOrderNumber: 0,
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('Security settings tabs', () => {
  it('updates preferences with name-based location choices and no reason input', async () => {
    let updateBody: Record<string, unknown> | null = null
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = new URL(input instanceof Request ? input.url : String(input), 'http://localhost')
      const method = input instanceof Request ? input.method : init?.method ?? 'GET'
      if (url.pathname.endsWith('/csrf-token')) return json({ token: 'csrf-token' })
      if (url.pathname === '/api/v1/admin/preferences' && method === 'GET') {
        return json({
          preferences,
          counters: [],
          requiredFamilies: [],
          missingFamilies: [],
        })
      }
      if (url.pathname.startsWith('/api/v1/admin/reference/')) {
        const kind = url.pathname.split('/').pop()
        const items = kind === 'City'
          ? [{ key: '501', name: 'Richmond' }]
          : kind === 'Province'
            ? [{ key: 'BC', name: 'British Columbia' }]
            : [{ key: 'CA', name: 'Canada' }]
        return json({ items, nextCursor: null, totalCount: items.length })
      }
      if (url.pathname === '/api/v1/admin/preferences' && method === 'PUT') {
        updateBody = (input instanceof Request
          ? await input.clone().json()
          : JSON.parse(String(init?.body))) as Record<string, unknown>
        return json({ ...preferences, productName: updateBody.productName })
      }
      return json({}, 404)
    }))

    const { wrapper } = await mountInApp(PreferencesTab, {
      path: '/admin/security',
      pinia: piniaWithSettingsPermission(),
    })
    await vi.waitFor(() => expect(
      wrapper.get('[data-testid="preference-product-name"] input').element.getAttribute('value'),
    ).toBe('Opti'))

    expect(wrapper.find('[data-testid="preference-tab"] .v-alert').exists()).toBe(false)
    await wrapper.get('.v-expansion-panel-title').trigger('click')
    await flushPromises()
    expect(wrapper.get('input[readonly]').element).toBeTruthy()
    expect(wrapper.find('[data-testid="preference-reason"]').exists()).toBe(false)
    const cityAutocomplete = wrapper.findComponent({ name: 'VAutocomplete' })
    expect(cityAutocomplete.props('items')).toEqual([{ code: 501, title: 'Richmond' }])
    expect(cityAutocomplete.props('itemTitle')).toBe('title')
    expect(wrapper.get('[data-testid="preference-city"] .v-autocomplete__selection-text').text())
      .toBe('Richmond')
    expect(wrapper.get('[data-testid="preference-province"] .v-select__selection-text').text())
      .toBe('British Columbia')
    expect(wrapper.get('[data-testid="preference-country"] .v-select__selection-text').text())
      .toBe('Canada')
    await wrapper.get('[data-testid="preference-product-name"] input').setValue('Updated Opti')
    await wrapper.get('[data-testid="preference-save"]').trigger('click')
    await flushPromises()

    expect(updateBody).toMatchObject({
      productName: 'Updated Opti',
      userCityCode: 501,
      userProvince: 'BC',
      userCountryCode: 'CA',
      reason: 'Updated from the Preference tab',
    })
    const bubble = wrapper.findComponent(AppChatBubble)
    expect(bubble.exists()).toBe(true)
    expect(bubble.props('message')).toBe('Preference settings were saved.')
    expect(bubble.props('tone')).toBe('success')
    const feedback = wrapper.findComponent({ name: 'VSnackbar' })
    expect(feedback.exists()).toBe(true)
    expect(feedback.props('modelValue')).toBe(true)
    expect(feedback.props('location')).toBe('top right')
    expect(feedback.props('variant')).toBe('elevated')
    expect(feedback.props('timeout')).toBe(3500)
    wrapper.unmount()
  })

  it('edits existing transaction-number rows without create or delete controls', async () => {
    let updateBody: Record<string, unknown> | null = null
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = new URL(input instanceof Request ? input.url : String(input), 'http://localhost')
      const method = input instanceof Request ? input.method : init?.method ?? 'GET'
      if (url.pathname.endsWith('/csrf-token')) return json({ token: 'csrf-token' })
      if (url.pathname === '/api/v1/admin/preferences' && method === 'GET') {
        return json({
          preferences,
          counters: [
            {
              prefix: 'RC', nextNumber: 10, description: 'Retail invoice',
              value: '+ve', remarks: 'old note',
            },
            {
              prefix: 'SA', nextNumber: 3, description: 'Sales order',
              value: '+ve', remarks: null,
            },
          ],
          requiredFamilies: ['RC', 'SA'],
          missingFamilies: [],
        })
      }
      if (url.pathname.endsWith('/transaction-numbers/RC') && method === 'PUT') {
        updateBody = (input instanceof Request
          ? await input.clone().json()
          : JSON.parse(String(init?.body))) as Record<string, unknown>
        return json({
          prefix: 'RC',
          nextNumber: updateBody.nextNumber,
          description: updateBody.description,
          value: updateBody.value,
          remarks: updateBody.remarks,
        })
      }
      return json({}, 404)
    }))

    const { wrapper } = await mountInApp(TransactionNumbersTab, {
      path: '/admin/security',
      pinia: piniaWithSettingsPermission(),
    })
    await vi.waitFor(() => expect(wrapper.find('[data-testid="transaction-number-row-RC"]').exists()).toBe(true))
    expect(wrapper.find('[data-testid="transaction-numbers-tab"] .v-alert').text())
      .toContain('Enter sale order numbers (SA) manually')
    await wrapper.get('[data-testid="transaction-number-sort-nextNumber"]').trigger('click')
    expect(wrapper.findAll('tbody tr[data-testid^="transaction-number-row-"]')
      .map((row) => row.attributes('data-testid')))
      .toEqual(['transaction-number-row-SA', 'transaction-number-row-RC'])
    await wrapper.get('[data-testid="transaction-number-edit-RC"]').trigger('click')
    await wrapper.get('[data-testid="transaction-number-next-RC"] input').setValue('25')
    await wrapper.get('input[aria-label="RC description"]').setValue('Retail invoices')
    await wrapper.get('input[aria-label="RC value"]').setValue('+')
    await wrapper.get('input[aria-label="RC remarks"]').setValue('new note')
    await wrapper.get('[data-testid="transaction-number-save"]').trigger('click')
    await flushPromises()

    expect(updateBody).toMatchObject({
      nextNumber: 25,
      description: 'Retail invoices',
      value: '+',
      remarks: 'new note',
      reason: 'Updated from the Transaction Numbers tab',
    })
    expect(wrapper.find('[data-testid="transaction-number-add"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="transaction-number-delete"]').exists()).toBe(false)
    await vi.waitFor(() => expect(
      wrapper.get('[data-testid="transaction-number-row-RC"]').text(),
    ).toContain('25'))
    expect(wrapper.get('[data-testid="transaction-number-row-RC"]').text())
      .toContain('Retail invoices')
    wrapper.unmount()
  })
})
