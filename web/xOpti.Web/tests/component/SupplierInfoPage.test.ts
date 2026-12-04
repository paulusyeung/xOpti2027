import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SupplierInfoPage from '@/features/admin/SupplierInfoPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const detail = {
  supplierCode: 'S001', name: 'Acme Optical', address: 'B360 Mayrand', postCode: 'H4P2C9',
  cityName: 'MONTREAL', provinceName: 'QUEBEC', countryName: 'CANADA',
  countryPhoneCode: '1', cityPhoneCode: '514',
  phone: '514 555 0100', phoneGenFax: '514 555 0199',
  tollFreePhone1: '1 800 111 2222', tollFreePhone2: '1 800 333 4444',
  accountNo: '02710', dateStarted: '1901-03-06T00:00:00Z', creditLimit: 250,
  paymentTerms: 'NET30', pstNumber: 'P1', gstNumber: 'G1',
  contactPerson: 'Michael Zedd', remarks: 'HOME# 5380624',
}
const row = {
  supplierCode: 'S001', name: 'Acme Optical', address: 'B360 Mayrand',
  phone: '514 555 0100', accountNo: '02710', contactPerson: 'Michael Zedd',
  toolFreePhone: '1 800 111 2222 / 1 800 333 4444',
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
    if (url.includes('/admin/suppliers/S001') && method === 'GET') return json(detail)
    if (url.includes('/api/v1/admin/suppliers') && method === 'GET') {
      return json({ items: [row], nextCursor: null, totalCount: 1 })
    }
    return json({}, 404)
  }))
  return calls
}

function piniaWithInventoryReceive() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager', permissions: [PermissionNames.InventoryReceive],
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('SupplierInfoPage', () => {
  it('shows the requested columns and a read-only General/Summary dialog', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SupplierInfoPage, {
      path: '/admin/supplier-activity',
      pinia: piniaWithInventoryReceive(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Supplier Code', 'Supplier Name', 'Address', 'Phone (Main)',
      'Account No.', 'Contact Person', 'Tool Free Phone',
    ])
    expect(wrapper.get('[data-testid="supplier-info-row-S001"]').text()).toContain('1 800 111 2222')

    await wrapper.get('[data-testid="grid-link-S001"]').trigger('click')
    await flushPromises()
    const element = document.body.querySelector('[data-testid="supplier-info-dialog"]')
    if (!element) throw new Error('Supplier info dialog was not rendered')
    const dialog = new DOMWrapper(element)

    expect(dialog.find('.dialog-drag-handle').exists()).toBe(true)
    const generalValues = dialog.findAll('input').map((el) => (el.element as HTMLInputElement).value)
    expect(generalValues).toContain('MONTREAL')
    expect(generalValues).toContain('1 800 111 2222')

    await dialog.get('[data-testid="supplier-info-tab-summary"]').trigger('click')
    await flushPromises()
    expect(dialog.text()).toContain('PST Number')
    const summaryValues = dialog.findAll('input').map((el) => (el.element as HTMLInputElement).value)
    expect(summaryValues).toContain('Michael Zedd')
    expect(summaryValues).toContain('1901-03-06')
    expect(summaryValues.every((value) => !value.includes('T00:00:00'))).toBe(true)

    const firstInput = dialog.find('input').element as HTMLInputElement
    expect(firstInput.readOnly).toBe(true)
    expect(document.body.querySelector('[data-testid="supplier-info-save"]')).toBeNull()
    expect(calls.some((call) => call.method === 'PUT' || call.method === 'POST')).toBe(false)
    wrapper.unmount()
  })
})
