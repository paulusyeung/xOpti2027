import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import SupplierCodingPage from '@/features/admin/SupplierCodingPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

const detail = {
  supplierCode: '0001', name: 'Acme Optical', cityCode: 1, province: 'PQ', country: 'CA',
  phone: '514 555 0100', contactPerson: 'Michael Zedd', creditLimit: 250, paymentTerms: '30',
  address: 'B360 Mayrand', postCode: 'H4P2C9', phoneGenFax: '514 555 0199',
  phoneSaleExt: 'ext 2', phoneSaleFax: '514 555 0299',
  accountNo: '02710', dateStarted: '1901-03-06T00:00:00Z', remarks: 'HOME# 5380624',
  tollFreePhone1: '1 800 353 2371 ext 920', tollFreePhone2: '1 800 346 2664 ext',
  tollFreeFax1: '514 555 0399', tollFreeFax2: '514 555 0499',
  cityName: 'MONTREAL', provinceName: 'QUEBEC', countryName: 'CANADA',
  countryPhoneCode: '1', cityPhoneCode: '514',
}
const row = {
  supplierCode: '0001', name: 'Acme Optical',
  mainPhoneFax: '514 555 0100 / 514 555 0199',
  tollFreeNumbers: '1 800 353 2371 ext 920 / 1 800 346 2664 ext / 514 555 0399 / 514 555 0499',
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
    if (url.includes('/admin/suppliers/0001/retire') && method === 'POST') return new Response(null, { status: 204 })
    if (url.includes('/admin/suppliers/0001') && method === 'GET') return json(detail)
    if (url.includes('/admin/suppliers/0001') && method === 'PUT') return json(detail)
    if (url.includes('/api/v1/admin/suppliers') && method === 'GET') {
      return json({ items: [row], nextCursor: null, totalCount: 1 })
    }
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
    username: 'manager', displayName: 'Manager', permissions: [PermissionNames.MasterDataMaintain],
  }
  return pinia
}

async function openSupplier(wrapper: Awaited<ReturnType<typeof mountInApp>>['wrapper']): Promise<DOMWrapper<Element>> {
  await wrapper.get('[data-testid="grid-link-0001"]').trigger('click')
  await flushPromises()
  const element = document.body.querySelector('[data-testid="supplier-coding-dialog"]')
  if (!element) throw new Error('Supplier dialog was not rendered')
  return new DOMWrapper(element)
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('SupplierCodingPage', () => {
  it('shows the supplier columns and edits the record in a two-tab dialog', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(SupplierCodingPage, {
      path: '/admin/coding/suppliers',
      pinia: piniaWithMasterData(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Supplier No.', 'Supplier Name', 'Main Phone/Fax', 'Toll Free numbers',
    ])
    expect(wrapper.get('[data-testid="supplier-coding-row-0001"]').text()).toContain('1 800 353 2371')

    const dialog = await openSupplier(wrapper)
    expect(dialog.find('.dialog-drag-handle').exists()).toBe(true)
    expect((dialog.get('[data-testid="supplier-coding-city-name"] input').element as HTMLInputElement).value)
      .toBe('MONTREAL')
    expect((dialog.get('[data-testid="supplier-coding-country-phone-code"] input').element as HTMLInputElement).value)
      .toBe('1')
    expect((dialog.get('[data-testid="supplier-coding-city-phone-code"] input').element as HTMLInputElement).value)
      .toBe('514')

    await dialog.get('[data-testid="supplier-coding-tab-confidential"]').trigger('click')
    await flushPromises()
    expect((dialog.get('[data-testid="supplier-coding-date-started"] input').element as HTMLInputElement).value)
      .toBe('1901-03-06')

    await dialog.get('[data-testid="supplier-coding-retire"]').trigger('click')
    await flushPromises()
    const retireDialog = document.body.querySelector('[data-testid="supplier-coding-retire-dialog"]')
    expect(retireDialog).not.toBeNull()
    await new DOMWrapper(retireDialog!).get('[data-testid="supplier-coding-retire-confirm"]').trigger('click')
    await flushPromises()
    expect(calls.some((call) => call.method === 'POST' && call.url.includes('/admin/suppliers/0001/retire'))).toBe(true)

    const edit = await openSupplier(wrapper)
    await edit.get('[data-testid="supplier-coding-tab-general"]').trigger('click')
    await flushPromises()
    await edit.get('[data-testid="supplier-coding-name"] input').setValue('Acme Optical Co')
    await edit.get('[data-testid="supplier-coding-save"]').trigger('click')
    await flushPromises()

    const put = calls.find((call) => call.method === 'PUT' && call.url.includes('/admin/suppliers/0001'))
    expect(put).toBeDefined()
    expect((put!.body as { input: Record<string, unknown> }).input.name).toBe('Acme Optical Co')
    wrapper.unmount()
  })
})
