import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import ReferenceAdminPage from '@/features/admin/ReferenceAdminPage.vue'
import { useSessionStore } from '@/stores/session'
import { mountInApp } from './support'
import {
  REFERENCE_PAGES,
  referencePageByLabel,
  referencePageByPath,
  referencePath,
} from '@/router/referencePages'

const page = {
  items: [{ kind: 'Brand', key: 'B1', name: 'Beta Brand', parent: null, detail: null, phoneCode: '416' }],
  nextCursor: null,
  totalCount: 1,
}

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function stubApi(handler: (url: string, method: string) => Response | undefined = () => undefined) {
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    if (url.includes('/api/v1/auth/csrf-token')) return json({ token: 'csrf' })
    const custom = handler(url, method)
    if (custom) return custom
    if (url.includes('/api/v1/admin/reference') && method === 'GET') return json(page)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

afterEach(() => {
  vi.unstubAllGlobals()
  localStorage.clear()
})

function dialogWrapper(): DOMWrapper<Element> {
  const element = document.body.querySelector(
    '[data-testid^="reference-form-"], [data-testid="reference-retire-form"]',
  )
  if (!element) throw new Error('Reference dialog was not rendered')
  return new DOMWrapper(element)
}

function authenticatedPinia() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'admin',
    displayName: 'Admin',
    permissions: ['master-data:maintain'],
  }
  return pinia
}

describe('ReferenceAdminPage', () => {
  it('loads the directory and exposes create/edit/retire actions', async () => {
    stubApi()
    const { wrapper } = await mountInApp(ReferenceAdminPage, { path: '/' })
    await flushPromises()

    expect(wrapper.find('[data-testid="grid-table"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="grid-row-B1"]').text()).toContain('Beta Brand')
    expect(wrapper.find('[data-testid="grid-link-B1"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('uses the page configuration for the route', async () => {
    const fetchMock = stubApi()
    const pinia = createPinia()
    setActivePinia(pinia)
    const session = useSessionStore(pinia)
    session.status = 'authenticated'
    session.identity = { username: 'admin', displayName: 'Admin', permissions: ['master-data:maintain'] }
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/countries',
      pinia,
    })
    await flushPromises()

    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toEqual(['Code', 'Country', 'Phone Code'])
    expect(wrapper.find('[data-testid="reference-kind"]').exists()).toBe(false)

    const urls: string[] = fetchMock.mock.calls.map(([input]) => {
      const request = input instanceof Request ? input : null
      return request ? request.url : String(input)
    })
    expect(urls.some((url) => url.includes('/api/v1/admin/reference/Country')), urls.join('\n')).toBe(true)
    wrapper.unmount()
  })

  it('shows the grid toolbar with the four customisation controls', async () => {
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/countries',
      pinia,
    })
    await flushPromises()

    for (const testId of [
      'grid-columns-button', 'grid-sort-button', 'grid-checkbox-button', 'grid-views-button',
    ]) {
      expect(wrapper.find(`[data-testid="${testId}"]`).exists(), testId).toBe(true)
    }
    expect(wrapper.find('[data-testid="grid-style-button"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="grid-color-button"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('exports report listings to Excel from the toolbar', async () => {
    const createObjectURL = vi.fn(() => 'blob:export')
    const revokeObjectURL = vi.fn()
    Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: createObjectURL })
    Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: revokeObjectURL })
    const anchorClick = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})

    const fetchMock = stubApi((url, method) => {
      if (method === 'GET' && url.includes('/api/v1/admin/reference/Brand/export')) {
        return new Response('xlsx-bytes', {
          status: 200,
          headers: {
            'content-type': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
            'content-disposition': "attachment; filename=Brand.xlsx; filename*=UTF-8''Brand.xlsx",
          },
        })
      }
      return undefined
    })
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/brand-code-listings',
      pinia,
    })
    await flushPromises()

    const exportButton = wrapper.get('[data-testid="reference-export"]')
    expect(exportButton.text()).toContain('Export')
    await exportButton.trigger('click')
    await flushPromises()

    const exportUrl = fetchMock.mock.calls
      .map(([input]) => (input instanceof Request ? input.url : String(input)))
      .find((url) => url.includes('/api/v1/admin/reference/Brand/export'))
    expect(exportUrl).toContain('includeRetired=false')
    expect(exportUrl).toContain('sortBy=key')
    expect(createObjectURL).toHaveBeenCalled()
    expect(revokeObjectURL).toHaveBeenCalled()

    anchorClick.mockRestore()
    delete (URL as unknown as Record<string, unknown>).createObjectURL
    delete (URL as unknown as Record<string, unknown>).revokeObjectURL
    wrapper.unmount()
  })

  it('hides the Excel export on coding maintenance pages', async () => {
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/brands',
      pinia,
    })
    await flushPromises()

    expect(wrapper.find('[data-testid="reference-export"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('clears the search when navigating to another reference page', async () => {
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper, router } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/countries',
      pinia,
    })
    await flushPromises()

    const searchInput = wrapper.get('[data-testid="grid-search"] input')
    await searchInput.setValue('FRANCE')
    expect((searchInput.element as HTMLInputElement).value).toBe('FRANCE')

    await router.push('/admin/reference/branches')
    await flushPromises()

    const nextSearchInput = wrapper.get('[data-testid="grid-search"] input')
    expect((nextSearchInput.element as HTMLInputElement).value).toBe('')
    wrapper.unmount()
  })

  it('sorts by clicking a table header', async () => {
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/countries',
      pinia,
    })
    await flushPromises()

    const header = wrapper.findAll('thead th')[1]!
    await header.trigger('click')
    await flushPromises()
    let stored = JSON.parse(localStorage.getItem('xopti.grid.view.countries') ?? '{}')
    expect(stored.sortKey).toBe('name')
    expect(stored.sortDirection).toBe('asc')

    await header.trigger('click')
    await flushPromises()
    stored = JSON.parse(localStorage.getItem('xopti.grid.view.countries') ?? '{}')
    expect(stored.sortDirection).toBe('desc')
    wrapper.unmount()
  })

  it('persists checkbox mode and the selected view', async () => {
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/countries',
      pinia,
    })
    await flushPromises()

    expect(wrapper.find('[data-testid="grid-reset-button"]').exists()).toBe(false)
    await wrapper.get('[data-testid="grid-checkbox-button"]').trigger('click')
    await flushPromises()
    expect(document.querySelector('[data-testid="grid-row-checkbox"]')).not.toBeNull()

    await wrapper.get('[data-testid="grid-views-button"]').trigger('click')
    await flushPromises()
    const resetOption = document.querySelector('[data-testid="grid-reset-button"]')
    expect(resetOption).not.toBeNull()
    const cardOption = document.querySelector('[data-testid="grid-view-card"]')
    expect(cardOption).not.toBeNull()
    cardOption!.dispatchEvent(new MouseEvent('click', { bubbles: true }))
    await flushPromises()
    expect(document.querySelector('[data-testid="grid-card-B1"]')).not.toBeNull()
    expect(document.querySelector('[data-testid="grid-card-edit-B1"]')).not.toBeNull()

    const stored = JSON.parse(localStorage.getItem('xopti.grid.view.countries') ?? '{}')
    expect(stored.checkboxMode).toBe(true)
    expect(stored.viewMode).toBe('card')
    wrapper.unmount()
  })

  it('opens a dialog with the complete record when Edit is clicked', async () => {
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/countries',
      pinia,
    })
    await flushPromises()

    await wrapper.get('[data-testid="grid-link-B1"]').trigger('click')
    await flushPromises()

    const dialog = dialogWrapper()
    expect(dialog.find('[data-testid="reference-key"]').exists()).toBe(true)
    expect(dialog.find('[data-testid="reference-name"]').exists()).toBe(true)
    expect(dialog.text()).toContain('Countries')
    wrapper.unmount()
  })

  it('shows kind-specific headers and subtitle for doctors', async () => {
    stubApi()
    const pinia = createPinia()
    setActivePinia(pinia)
    const session = useSessionStore(pinia)
    session.status = 'authenticated'
    session.identity = { username: 'admin', displayName: 'Admin', permissions: ['master-data:maintain'] }
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/doctors',
      pinia,
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text()))
      .toEqual(['Doctor No.', 'Doctor Name', 'Phone', 'Fax', 'Emergency', 'Address'])
    wrapper.unmount()
  })

  it('shows the forbidden state without the master-data permission', async () => {
    vi.stubGlobal('fetch', vi.fn(async () =>
      json({ type: 'https://errors.xopti/authorization', title: 'Forbidden', status: 403 }, 403)))
    const { wrapper } = await mountInApp(ReferenceAdminPage, { path: '/' })
    await flushPromises()

    expect(wrapper.find('[data-testid="reference-forbidden"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="grid-table"]').exists()).toBe(false)
    wrapper.unmount()
  })

  it('renders a field error for a duplicate key and keeps the form open', async () => {
    stubApi((_url, method) =>
      method === 'POST'
        ? json({
            type: 'https://errors.xopti/validation',
            title: 'Validation failed',
            status: 400,
            errors: [{ field: 'Key', code: 'duplicate', message: "Brand key 'B1' already exists." }],
          }, 400)
        : undefined)

    const { wrapper } = await mountInApp(ReferenceAdminPage, { path: '/' })
    await flushPromises()

    await wrapper.find('[data-testid="reference-create-open"]').trigger('click')
    await dialogWrapper().find('[data-testid="reference-key"] input').setValue('B1')
    await dialogWrapper().find('[data-testid="reference-name"] input').setValue('Duplicate')
    await dialogWrapper().find('[data-testid="reference-reason"] input').setValue('duplicate probe')
    await dialogWrapper().find('[data-testid="reference-submit"]').trigger('click')
    await flushPromises()

    const form = dialogWrapper()
    expect(form.exists()).toBe(true)
    expect(form.text()).toContain("Brand key 'B1' already exists.")
    wrapper.unmount()
  })

  it('creates a reference record and reloads the directory', async () => {
    const fetchMock = stubApi((_url, method) =>
      method === 'POST'
        ? json({ kind: 'Brand', key: 'B1', name: 'Duplicate', parent: null, detail: null }, 201)
        : undefined)

    const { wrapper } = await mountInApp(ReferenceAdminPage, { path: '/' })
    await flushPromises()

    await wrapper.find('[data-testid="reference-create-open"]').trigger('click')
    await dialogWrapper().find('[data-testid="reference-key"] input').setValue('B1')
    await dialogWrapper().find('[data-testid="reference-name"] input').setValue('Created Brand')
    await dialogWrapper().find('[data-testid="reference-reason"] input').setValue('new brand')
    await dialogWrapper().find('[data-testid="reference-submit"]').trigger('click')
    await flushPromises()

    expect(wrapper.find('[data-testid="reference-notice"]').text()).toContain("'B1' created")
    expect(fetchMock.mock.calls.filter(([input]) => {
      const request = input instanceof Request ? input : null
      return request?.method === 'GET' && request.url.includes('/admin/reference')
    }).length).toBeGreaterThan(1)
    wrapper.unmount()
  })

  it('requires explicit confirmation before retiring a referenced record', async () => {
    stubApi((_url, method) =>
      method === 'POST'
        ? json({
            type: 'https://errors.xopti/validation',
            title: 'Validation failed',
            status: 400,
            errors: [{
              field: 'ConfirmReferenced',
              code: 'referenced',
              message: "Brand 'B1' is referenced by 2 record(s); confirm retirement explicitly.",
            }],
          }, 400)
        : undefined)

    const { wrapper } = await mountInApp(ReferenceAdminPage, { path: '/' })
    await flushPromises()

    await wrapper.get('[data-testid="grid-link-B1"]').trigger('click')
    await dialogWrapper().get('[data-testid="reference-retire"]').trigger('click')
    await dialogWrapper().find('[data-testid="reference-reason"] input').setValue('obsolete')
    await dialogWrapper().find('[data-testid="reference-submit"]').trigger('click')
    await flushPromises()

    expect(dialogWrapper().find('[data-testid="reference-referenced-hint"]').exists()).toBe(true)
    expect(dialogWrapper().text()).toContain('referenced by 2 record')
    wrapper.unmount()
  })

  it('shows category relationships in separate columns', async () => {
    stubApi((url, method) => {
      if (url.includes('/admin/reference/Category') && method === 'GET') {
        return json({
          items: [{
            kind: 'Category', key: 'Z1/Z2/Z3', name: 'Zeta Category', parent: 'Z1/Z2',
            detail: null, phoneCode: null, retired: false,
            departmentName: 'Zeta Department', className: 'Zeta Class',
            costingMethod: 'FIFO', inventoryMethod: 'Periodic', taxMethod: 'GST/PST',
          }],
          nextCursor: null,
        })
      }
      return undefined
    })
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/categories',
      pinia,
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Code', 'Category', 'Department Name', 'Class Name',
      'Costing Method', 'Inventory Method', 'Tax Method',
    ])
    expect(wrapper.get('[data-testid="grid-row-Z1/Z2/Z3"]').text()).toContain('Zeta Department')
    wrapper.unmount()
  })

  it('edits category methods with named dropdowns', async () => {
    const fetchMock = stubApi((url, method) => {
      if (method !== 'GET') {
        return method === 'PUT'
          ? json({ kind: 'Category', key: 'Z1/Z2/Z3', name: 'Zeta Category' })
          : undefined
      }
      if (url.includes('/admin/reference/Category')) {
        return json({
          items: [{
            kind: 'Category', key: 'Z1/Z2/Z3', name: 'Zeta Category', parent: 'Z1/Z2',
            detail: null, phoneCode: null, retired: false,
            departmentName: 'Zeta Department', className: 'Zeta Class',
            costingMethod: 'FIFO', inventoryMethod: 'Periodic', taxMethod: 'GST/PST',
          }],
          nextCursor: null,
        })
      }
      if (url.includes('/admin/reference/Department')) {
        return json({ items: [{ kind: 'Department', key: 'Z1', name: 'Zeta Department' }], nextCursor: null })
      }
      if (url.includes('/admin/reference/Class')) {
        return json({
          items: [{ kind: 'Class', key: 'Z1/Z2', name: 'Zeta Class', parent: 'Z1' }],
          nextCursor: null,
        })
      }
      if (url.includes('/admin/reference/CostingMethod')) {
        return json({ items: [{ kind: 'CostingMethod', key: '1', name: 'FIFO' }], nextCursor: null })
      }
      if (url.includes('/admin/reference/InventoryMethod')) {
        return json({ items: [{ kind: 'InventoryMethod', key: '1', name: 'Periodic' }], nextCursor: null })
      }
      if (url.includes('/admin/reference/TaxMethod')) {
        return json({
          items: [
            { kind: 'TaxMethod', key: 'B', name: 'GST/PST' },
            { kind: 'TaxMethod', key: 'N', name: 'Non-Taxable' },
          ],
          nextCursor: null,
        })
      }
      return undefined
    })
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/categories',
      pinia,
    })
    await flushPromises()

    await wrapper.get('[data-testid="grid-link-Z1/Z2/Z3"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const dialog = dialogWrapper()
    expect(dialog.get('[data-testid="reference-department"]').text()).toContain('Zeta Department')
    expect(dialog.get('[data-testid="reference-class"]').text()).toContain('Zeta Class')
    expect(dialog.get('[data-testid="reference-costing-method"]').text()).toContain('FIFO')
    expect(dialog.get('[data-testid="reference-inventory-method"]').text()).toContain('Periodic')
    expect(dialog.get('[data-testid="reference-tax-method"]').text()).toContain('GST/PST')

    await dialog.get('[data-testid="reference-submit"]').trigger('click')
    await flushPromises()

    const putCall = fetchMock.mock.calls.find(([input, init]) => {
      const request = input instanceof Request ? input : null
      return (request ? request.method : init?.method) === 'PUT'
    })
    const putInput = putCall![0]
    const rawBody = putInput instanceof Request
      ? await putInput.clone().text()
      : String((putCall![1] as RequestInit).body)
    const body = JSON.parse(rawBody)
    expect(body.costingMethod).toBe('1')
    expect(body.inventoryMethod).toBe('1')
    expect(body.taxMethod).toBe('B')
    wrapper.unmount()
  })

  it('shows the phone code column on the city page', async () => {
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/cities',
      pinia,
    })
    await flushPromises()

    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toEqual(['Code', 'City', 'Province / Country', 'Phone Code'])
    expect(wrapper.get('[data-testid="grid-row-B1"]').text()).toContain('416')
    wrapper.unmount()
  })

  it('shows newly added columns for views saved before the column existed', async () => {
    localStorage.setItem('xopti.grid.view.cities', JSON.stringify({
      visibleColumns: ['key', 'name', 'parent'],
      sortKey: 'name',
      sortDirection: 'asc',
      checkboxMode: false,
      viewMode: 'table',
    }))
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/cities',
      pinia,
    })
    await flushPromises()

    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toEqual(['Code', 'City', 'Province / Country', 'Phone Code'])
    wrapper.unmount()
  })

  it('edits city phone code with country-filtered province options', async () => {
    const fetchMock = stubApi((url, method) => {
      if (url.includes('/admin/reference/City') && method === 'GET') {
        return json({
          items: [{
            kind: 'City', key: '1001', name: 'TORONTO', parent: 'ON/CA', detail: null, phoneCode: '416',
          }],
          nextCursor: null,
        })
      }
      if (url.includes('/admin/reference/Country') && method === 'GET') {
        return json({
          items: [
            { kind: 'Country', key: 'CA', name: 'Canada', parent: null, detail: null, phoneCode: null },
            { kind: 'Country', key: 'UR', name: 'United States', parent: null, detail: null, phoneCode: null },
          ],
          nextCursor: null,
        })
      }
      if (url.includes('/admin/reference/Province') && method === 'GET') {
        const country = new URL(url).searchParams.get('country')
        return json({
          items: country === 'CA'
            ? [{ kind: 'Province', key: 'ON', name: 'Ontario', parent: null, detail: null, phoneCode: null }]
            : [{ kind: 'Province', key: 'NY', name: 'New York', parent: null, detail: null, phoneCode: null }],
          nextCursor: null,
        })
      }
      if (method === 'PUT') {
        return json({ kind: 'City', key: '1001', name: 'TORONTO', parent: 'ON/CA', phoneCode: '905' })
      }
      return undefined
    })
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/cities',
      pinia,
    })
    await flushPromises()

    await wrapper.get('[data-testid="grid-link-1001"]').trigger('click')
    await flushPromises()
    await flushPromises()

    const dialog = dialogWrapper()
    expect((dialog.get('[data-testid="reference-phone-code"] input').element as HTMLInputElement).value)
      .toBe('416')
    expect(dialog.get('[data-testid="reference-country"]').text()).toContain('Canada')

    const calls = fetchMock.mock.calls.map(([input, init]) => {
      const request = input instanceof Request ? input : null
      return { url: request ? request.url : String(input), method: request ? request.method : (init?.method ?? 'GET') }
    })
    expect(calls.some((call) => call.url.includes('/Province') && call.url.includes('country=CA'))).toBe(true)

    await dialog.get('[data-testid="reference-phone-code"] input').setValue('905')
    await dialog.get('[data-testid="reference-submit"]').trigger('click')
    await flushPromises()

    const putCall = fetchMock.mock.calls.find(([input, init]) => {
      const request = input instanceof Request ? input : null
      return (request ? request.method : init?.method) === 'PUT'
    })
    const putInput = putCall![0]
    const rawBody = putInput instanceof Request
      ? await putInput.clone().text()
      : String((putCall![1] as RequestInit).body)
    const body = JSON.parse(rawBody)
    expect(body.phoneCode).toBe('905')
    expect(body.parent).toBe('ON/CA')
    expect(body.reason).toBe('')
    wrapper.unmount()
  })

  it('edits the country phone code', async () => {
    const fetchMock = stubApi((_url, method) => method === 'PUT'
      ? json({ kind: 'Country', key: 'B1', name: 'Beta Brand', phoneCode: '61' })
      : undefined)
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/countries',
      pinia,
    })
    await flushPromises()

    await wrapper.get('[data-testid="grid-link-B1"]').trigger('click')
    await flushPromises()

    const dialog = dialogWrapper()
    expect((dialog.get('[data-testid="reference-phone-code"] input').element as HTMLInputElement).value)
      .toBe('416')

    await dialog.get('[data-testid="reference-phone-code"] input').setValue('61')
    await dialog.get('[data-testid="reference-submit"]').trigger('click')
    await flushPromises()

    const putCall = fetchMock.mock.calls.find(([input, init]) => {
      const request = input instanceof Request ? input : null
      return (request ? request.method : init?.method) === 'PUT'
    })
    const putInput = putCall![0]
    const rawBody = putInput instanceof Request
      ? await putInput.clone().text()
      : String((putCall![1] as RequestInit).body)
    expect(JSON.parse(rawBody).phoneCode).toBe('61')
    wrapper.unmount()
  })

  it('shows retired records and restores them', async () => {
    const fetchMock = stubApi((url, method) => {
      if (url.includes('/admin/reference/Brand') && method === 'GET') {
        return json({
          items: [{ kind: 'Brand', key: 'B1', name: 'Beta Brand', parent: null, detail: null, phoneCode: null, retired: true }],
          nextCursor: null,
        })
      }
      if (method === 'POST' && url.includes('/unretire')) {
        return json({ kind: 'Brand', key: 'B1', name: 'Beta Brand', retired: false })
      }
      return undefined
    })
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, { path: '/admin/reference/brands', pinia })
    await flushPromises()

    await wrapper.get('[data-testid="reference-show-retired"]').trigger('click')
    await flushPromises()

    await wrapper.get('[data-testid="grid-link-B1"]').trigger('click')
    await flushPromises()

    const dialog = dialogWrapper()
    expect(dialog.find('[data-testid="reference-restore"]').exists()).toBe(true)

    await dialog.get('[data-testid="reference-restore"]').trigger('click')
    await flushPromises()

    expect(fetchMock.mock.calls.some(([input, init]) => {
      const request = input instanceof Request ? input : null
      const url = request ? request.url : String(input)
      return (request ? request.method : (init?.method ?? 'GET')) === 'POST'
        && url.includes('/unretire')
    })).toBe(true)
    wrapper.unmount()
  })

  it('requests paged and sorted reference data', async () => {
    const fetchMock = stubApi((url, method) =>
      url.includes('/admin/reference/Brand') && method === 'GET'
        ? json({ items: page.items, nextCursor: null, totalCount: 250 })
        : undefined)
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/brands',
      pinia,
    })
    await flushPromises()

    const urls = (): string[] => fetchMock.mock.calls.map(([input]) => {
      const request = input instanceof Request ? input : null
      return request ? request.url : String(input)
    })
    expect(urls().some((url) => url.includes('page=1') && url.includes('pageSize=50')
      && url.includes('sortBy=key') && url.includes('sortDirection=asc'))).toBe(true)
    expect(wrapper.get('[data-testid="grid-range"]').text()).toContain('250')

    ;(wrapper.findComponent('[data-testid="grid-pagination-pages"]') as any).vm.$emit('update:modelValue', 2)
    await flushPromises()
    expect(urls().some((url) => url.includes('page=2'))).toBe(true)
    wrapper.unmount()
  })

  it('persists the selected rows-per-page and reloads with it', async () => {
    const fetchMock = stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/brands',
      pinia,
    })
    await flushPromises()

    ;(wrapper.findComponent('[data-testid="grid-page-size"]') as any).vm.$emit('update:modelValue', 10)
    await flushPromises()

    const stored = JSON.parse(localStorage.getItem('xopti.grid.view.brands') ?? '{}')
    expect(stored.pageSize).toBe(10)
    const urls: string[] = fetchMock.mock.calls.map(([input]) => {
      const request = input instanceof Request ? input : null
      return request ? request.url : String(input)
    })
    expect(urls.some((url) => url.includes('pageSize=10'))).toBe(true)
    wrapper.unmount()
  })

  it('reloads with the search filter and clears it when reset', async () => {
    const fetchMock = stubApi((url, method) =>
      url.includes('/admin/reference/Brand') && method === 'GET'
        ? json({ items: page.items, nextCursor: null, totalCount: 12 })
        : undefined)
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/brands',
      pinia,
    })
    await flushPromises()

    const urls = (): string[] => fetchMock.mock.calls.map(([input]) => {
      const request = input instanceof Request ? input : null
      return request ? request.url : String(input)
    })

    ;(wrapper.findComponent('[data-testid="grid-pagination-pages"]') as any).vm.$emit('update:modelValue', 2)
    await flushPromises()
    expect(urls().some((url) => url.includes('page=2'))).toBe(true)

    await wrapper.get('[data-testid="grid-search"] input').setValue('Zeta')
    await wrapper.get('[data-testid="grid-search-button"]').trigger('click')
    await flushPromises()
    expect(urls().some((url) => url.includes('search=Zeta') && url.includes('page=1'))).toBe(true)

    await wrapper.get('[data-testid="grid-search"] input').setValue('')
    await flushPromises()
    const last = urls().at(-1) ?? ''
    expect(last).not.toContain('search=Zeta')
    expect((wrapper.get('[data-testid="grid-search"] input').element as HTMLInputElement).value).toBe('')
    wrapper.unmount()
  })

  it('closes the sorting menu after choosing a direction', async () => {
    stubApi()
    const pinia = authenticatedPinia()
    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/countries',
      pinia,
    })
    await flushPromises()

    await wrapper.get('[data-testid="grid-sort-button"]').trigger('click')
    await flushPromises()

    const directionButtons = Array.from(
      document.body.querySelectorAll('[data-testid="grid-sort-direction"] .v-btn'),
    ) as HTMLElement[]
    const ascending = directionButtons.find((button) => button.textContent?.includes('Ascending'))
    expect(ascending).toBeDefined()

    ascending!.click()
    await flushPromises()

    const overlay = document.body
      .querySelector('[data-testid="grid-sort-direction"]')
      ?.closest('.v-overlay') as HTMLElement | null
    expect(overlay === null || !overlay.classList.contains('v-overlay--active')).toBe(true)
    wrapper.unmount()
  })
})

describe('Doctor coding editor', () => {
  const doctor = {
    id: 9, name: 'ALICE MI HWA CHUN', address: '1220-2929 BARNET HWY',
    cityCode: 1, province: 'BC', country: 'CA', phone: '9423273',
    postalCode: 'V3B5R5', fax: '9423274', emergency: '9423275', retired: false,
  }
  const options = {
    cities: [{ key: '1', name: 'COQUITLAM', parent: 'BC/CA', phoneCode: '604' }],
    provinces: [{ key: 'BC', name: 'BRITISH COLUMBIA' }],
    countries: [{ key: 'CA', name: 'CANADA', phoneCode: '1' }],
  }

  it('shows and edits all legacy doctor fields', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const request = input instanceof Request ? input : null
      const url = request ? request.url : String(input)
      const method = request ? request.method : (init?.method ?? 'GET')
      const text = request ? await request.clone().text() : null
      const body = text ? JSON.parse(text) : init?.body ? JSON.parse(String(init.body)) : undefined
      if (url.includes('/api/v1/auth/csrf-token')) return json({ token: 'csrf' })
      if (url.includes('/api/v1/admin/doctors/coding-options')) return json(options)
      if (url.includes('/api/v1/admin/doctors/9') && method === 'GET') return json(doctor)
      if (url.includes('/api/v1/admin/doctors/9') && method === 'PUT') return json(body)
      if (url.includes('/api/v1/admin/doctors') && method === 'GET') {
        return json({ items: [doctor], nextCursor: null, totalCount: 1 })
      }
      return json({}, 404)
    })
    vi.stubGlobal('fetch', fetchMock)

    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/doctors',
      pinia: authenticatedPinia(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Doctor No.', 'Doctor Name', 'Phone', 'Fax', 'Emergency', 'Address',
    ])
    expect(wrapper.get('[data-testid="reference-create-open"]').text()).toContain('NEW DOCTOR')
    await wrapper.get('[data-testid="grid-link-9"]').trigger('click')
    await flushPromises()

    const dialog = new DOMWrapper(document.body.querySelector('[data-testid="doctor-record-dialog"]')!)
    expect(document.querySelector('[data-testid^="reference-form-"]')).toBeNull()
    expect((dialog.get('[data-testid="doctor-name"] input').element as HTMLInputElement).value)
      .toBe('ALICE MI HWA CHUN')
    expect((dialog.get('[data-testid="doctor-address"] textarea').element as HTMLTextAreaElement).value)
      .toBe('1220-2929 BARNET HWY')
    expect(dialog.get('[data-testid="doctor-city"]').text()).toContain('COQUITLAM')
    expect((dialog.get('[data-testid="doctor-province"] input').element as HTMLInputElement).value)
      .toBe('BRITISH COLUMBIA')
    expect((dialog.get('[data-testid="doctor-country"] input').element as HTMLInputElement).value)
      .toBe('CANADA')
    expect((dialog.get('[data-testid="doctor-country-phone-code"] input').element as HTMLInputElement).value)
      .toBe('1')
    expect((dialog.get('[data-testid="doctor-city-phone-code"] input').element as HTMLInputElement).value)
      .toBe('604')
    expect((dialog.get('[data-testid="doctor-phone"] input').element as HTMLInputElement).value)
      .toBe('9423273')
    expect((dialog.get('[data-testid="doctor-fax"] input').element as HTMLInputElement).value)
      .toBe('9423274')
    expect((dialog.get('[data-testid="doctor-emergency"] input').element as HTMLInputElement).value)
      .toBe('9423275')

    await dialog.get('[data-testid="doctor-emergency"] input').setValue('9999999')
    await dialog.get('[data-testid="doctor-record-save"]').trigger('click')
    await flushPromises()

    const put = fetchMock.mock.calls.find(([input]) => {
      const request = input instanceof Request ? input : null
      return request?.method === 'PUT' && request.url.includes('/api/v1/admin/doctors/9')
    })
    expect(put).toBeDefined()
    const request = put![0] as Request
    const payload = JSON.parse(await request.clone().text())
    expect(payload).toMatchObject({
      name: 'ALICE MI HWA CHUN', cityCode: 1, province: 'BC', country: 'CA',
      phone: '9423273', fax: '9423274', emergency: '9999999',
    })
    wrapper.unmount()
  })
})

describe('Payment coding editor', () => {
  const payment = {
    code: 'A', nameLong: 'Cash', nameShort: 'CND',
    exchangeRate: 1, alertLevel: 0, retired: false,
  }

  it('shows and edits all legacy payment fields', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const request = input instanceof Request ? input : null
      const url = request ? request.url : String(input)
      const method = request ? request.method : (init?.method ?? 'GET')
      const text = request ? await request.clone().text() : null
      const body = text ? JSON.parse(text) : init?.body ? JSON.parse(String(init.body)) : undefined
      if (url.includes('/api/v1/auth/csrf-token')) return json({ token: 'csrf' })
      if (url.includes('/api/v1/admin/payment-methods/A') && method === 'GET') return json(payment)
      if (url.includes('/api/v1/admin/payment-methods/A') && method === 'PUT') return json(body)
      if (url.includes('/api/v1/admin/payment-methods') && method === 'GET') {
        return json({ items: [payment], nextCursor: null, totalCount: 1 })
      }
      return json({}, 404)
    })
    vi.stubGlobal('fetch', fetchMock)

    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/payment-methods',
      pinia: authenticatedPinia(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Payment', 'Long Name', 'Short', 'Exchange', 'Alert Level',
    ])
    expect(wrapper.get('[data-testid="reference-create-open"]').text()).toContain('NEW PAYMENT')
    await wrapper.get('[data-testid="grid-link-A"]').trigger('click')
    await flushPromises()

    const dialog = new DOMWrapper(document.body.querySelector('[data-testid="payment-record-dialog"]')!)
    expect(document.querySelector('[data-testid^="reference-form-"]')).toBeNull()
    expect((dialog.get('[data-testid="payment-code"] input').element as HTMLInputElement).value).toBe('A')
    expect((dialog.get('[data-testid="payment-name-long"] input').element as HTMLInputElement).value)
      .toBe('Cash')
    expect((dialog.get('[data-testid="payment-name-short"] input').element as HTMLInputElement).value)
      .toBe('CND')
    expect((dialog.get('[data-testid="payment-exchange-rate"] input').element as HTMLInputElement).value)
      .toBe('1')
    expect((dialog.get('[data-testid="payment-alert-level"] input').element as HTMLInputElement).value)
      .toBe('0')

    await dialog.get('[data-testid="payment-alert-level"] input').setValue('25')
    await dialog.get('[data-testid="payment-record-save"]').trigger('click')
    await flushPromises()

    const put = fetchMock.mock.calls.find(([input]) => {
      const request = input instanceof Request ? input : null
      return request?.method === 'PUT' && request.url.includes('/api/v1/admin/payment-methods/A')
    })
    expect(put).toBeDefined()
    const request = put![0] as Request
    const payload = JSON.parse(await request.clone().text())
    expect(payload).toMatchObject({ nameLong: 'Cash', nameShort: 'CND', exchangeRate: 1, alertLevel: 25 })
    wrapper.unmount()
  })
})

describe('Branch coding editor', () => {
  const branch = {
    branchCode: '604', branchName: 'The Optical Centre (Richmond)',
    contactPerson: 'Sunny Lai', jobTitle: 'General Manager',
    address1: '105 - 4231 Hazelbridge Way', address2: '', city: 'Richmond',
    province: 'BC', postalCode: 'V6X 3L7', country: 'Canada',
    phone: '604.271-6016', fax: '604.270-9016', retired: false,
  }

  it('shows and edits all legacy branch fields', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const request = input instanceof Request ? input : null
      const url = request ? request.url : String(input)
      const method = request ? request.method : (init?.method ?? 'GET')
      const text = request ? await request.clone().text() : null
      const body = text ? JSON.parse(text) : init?.body ? JSON.parse(String(init.body)) : undefined
      if (url.includes('/api/v1/auth/csrf-token')) return json({ token: 'csrf' })
      if (url.includes('/api/v1/admin/branches/604') && method === 'GET') return json(branch)
      if (url.includes('/api/v1/admin/branches/604') && method === 'PUT') return json(body)
      if (url.includes('/api/v1/admin/branches') && method === 'GET') {
        return json({ items: [branch], nextCursor: null, totalCount: 1 })
      }
      return json({}, 404)
    })
    vi.stubGlobal('fetch', fetchMock)

    const { wrapper } = await mountInApp(ReferenceAdminPage, {
      path: '/admin/reference/branches',
      pinia: authenticatedPinia(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'Branch', 'Branch Name', 'Contact Person', 'Job Title', 'Phone', 'Fax',
    ])
    expect(wrapper.get('[data-testid="reference-create-open"]').text()).toContain('NEW BRANCH')
    await wrapper.get('[data-testid="grid-link-604"]').trigger('click')
    await flushPromises()

    const dialog = new DOMWrapper(document.body.querySelector('[data-testid="branch-record-dialog"]')!)
    expect(document.querySelector('[data-testid^="reference-form-"]')).toBeNull()
    expect((dialog.get('[data-testid="branch-code"] input').element as HTMLInputElement).value).toBe('604')
    expect((dialog.get('[data-testid="branch-name"] input').element as HTMLInputElement).value)
      .toBe('The Optical Centre (Richmond)')
    expect((dialog.get('[data-testid="branch-contact-person"] input').element as HTMLInputElement).value)
      .toBe('Sunny Lai')
    expect((dialog.get('[data-testid="branch-address1"] input').element as HTMLInputElement).value)
      .toBe('105 - 4231 Hazelbridge Way')
    expect((dialog.get('[data-testid="branch-postal-code"] input').element as HTMLInputElement).value)
      .toBe('V6X 3L7')
    expect((dialog.get('[data-testid="branch-country"] input').element as HTMLInputElement).value)
      .toBe('Canada')

    await dialog.get('[data-testid="branch-phone"] input').setValue('604.271-9999')
    await dialog.get('[data-testid="branch-record-save"]').trigger('click')
    await flushPromises()

    const put = fetchMock.mock.calls.find(([input]) => {
      const request = input instanceof Request ? input : null
      return request?.method === 'PUT' && request.url.includes('/api/v1/admin/branches/604')
    })
    expect(put).toBeDefined()
    const request = put![0] as Request
    const payload = JSON.parse(await request.clone().text())
    expect(payload).toMatchObject({ phone: '604.271-9999', fax: '604.270-9016', city: 'Richmond' })
    wrapper.unmount()
  })
})

describe('reference pages', () => {
  it('gives every legacy menu label its own page', () => {
    const labels = REFERENCE_PAGES.map((page) => page.label)
    expect(new Set(labels).size).toBe(labels.length)
  })

  it('uses unique paths and route ids', () => {
    const ids = REFERENCE_PAGES.map((page) => page.id)
    const paths = REFERENCE_PAGES.map(referencePath)
    expect(new Set(ids).size).toBe(ids.length)
    expect(new Set(paths).size).toBe(paths.length)
  })

  it('provides a title, subtitle and column labels for every page', () => {
    for (const page of REFERENCE_PAGES) {
      expect(page.title.length, page.id).toBeGreaterThan(0)
      expect(page.subtitle.length, page.id).toBeGreaterThan(0)
      expect(page.keyLabel.length, page.id).toBeGreaterThan(0)
      expect(page.nameLabel.length, page.id).toBeGreaterThan(0)
      expect(referencePageByLabel(page.label)).toBe(page)
      expect(referencePageByPath(referencePath(page))).toBe(page)
    }
  })
})
