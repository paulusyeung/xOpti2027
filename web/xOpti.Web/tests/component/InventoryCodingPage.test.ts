import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises, type VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import InventoryCodingPage from '@/features/admin/InventoryCodingPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

function setSelect(wrapper: VueWrapper, testId: string, value: string): void {
  const select = wrapper.findAllComponents({ name: 'VSelect' })
    .find((component) => component.attributes('data-testid') === testId)
  if (!select) throw new Error(`Select ${testId} was not rendered`)
  select.vm.$emit('update:modelValue', value)
}

const sku = 'RX000001'
const row = {
  sku, departmentCode: 'AC', classCode: 'CL', categoryCode: '01',
  supplierCode: 'S001', brandCode: 'B001', model: 'Frame 1', materialCode: 'Zyl',
  color: 'BLK', size: '52', bridge: 18, temple: 145,
  sphere: -2.5, cylinder: -0.75, diameter: 42, baseCurve: 8.6,
}
const detail = {
  ...row, name: 'Frame One', remarks: 'test remarks', reorderLevel: 5, reorderQty: 10,
  lotTracked: false, retailPriceFlag: true, wholesalePriceFlag: true,
}
const prices = {
  sku, retailPrice: 120, leastSellingPrice: 90, retailMarkdownAmount: 10,
  suggestedRetailPrice: 0, gradeA: 0, gradeB: 0, gradeC: 0,
}

interface Call { url: string; method: string; body: unknown }

function stubApi(classNames: string | string[] = 'Clips') {
  const calls: Call[] = []
  let generatedSkuCount = 0
  const classes = (Array.isArray(classNames) ? classNames : [classNames]).map((name) => {
    const code = ({ Frame: 'FR', Lens: 'LN', 'Contact Lens': 'CT', Service: 'SV', Clips: 'CL' } as Record<string, string>)[name]
      ?? 'CL'
    return { kind: 'Class', key: `AC/${code}`, name, parent: 'AC' }
  })
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : null
    const url = request ? request.url : String(input)
    const method = request ? request.method : (init?.method ?? 'GET')
    const text = request ? await request.clone().text() : null
    const body = text ? JSON.parse(text) : init?.body ? JSON.parse(String(init.body)) : undefined
    calls.push({ url, method, body })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.endsWith('/api/v1/admin/skus/generate') && method === 'POST') {
      const sku = generatedSkuCount++ === 0 ? '12000425' : '12000432'
      return json({ sku })
    }
    if (url.includes('/admin/skus/RX000001/retire') && method === 'POST') return json(detail)
    if (url.includes('/api/v1/admin/skus') && method === 'POST') return json(body, 201)
    if (url.includes('/api/v1/admin/skus/') && url.endsWith('/prices') && method === 'PUT') return json(prices)
    if (url.includes('/admin/skus/RX000001/prices') && method === 'PUT') return json(prices)
    if (url.includes('/admin/skus/RX000001/prices')) return json(prices)
    if (url.includes('/admin/skus/RX000001') && method === 'GET') return json(detail)
    if (url.includes('/admin/skus/RX000001') && method === 'PUT') return json(detail)
    if (url.includes('/api/v1/admin/suppliers') && method === 'GET') {
      return json({ items: [{ supplierCode: 'S001', name: 'Acme Optical' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Department')) {
      return json({ items: [{ kind: 'Department', key: 'AC', name: 'Accessories' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Class')) {
      return json({ items: classes, nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Category')) {
      return json({ items: [{ kind: 'Category', key: 'AC/CL/01', name: 'Category 1', parent: 'AC/CL' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Brand')) {
      return json({ items: [{ kind: 'Brand', key: 'B001', name: 'Brand One' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/reference/Material')) {
      return json({ items: [{ kind: 'Material', key: 'Zyl', name: 'Zyl' }], nextCursor: null })
    }
    if (url.includes('/api/v1/admin/skus') && method === 'GET') {
      return json({ items: [row], nextCursor: null, totalCount: 1 })
    }
    return json({}, 404)
  }))
  return calls
}

function piniaWithInventory() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager', permissions: [PermissionNames.InventoryAdjust],
  }
  return pinia
}

async function openSku(wrapper: Awaited<ReturnType<typeof mountInApp>>['wrapper']): Promise<DOMWrapper<Element>> {
  await wrapper.get('[data-testid="grid-link-RX000001"]').trigger('click')
  await flushPromises()
  await flushPromises()
  const element = document.body.querySelector('[data-testid="inventory-coding-dialog"]')
  if (!element) throw new Error('Inventory dialog was not rendered')
  return new DOMWrapper(element)
}

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
  localStorage.clear()
})

describe('InventoryCodingPage', () => {
  it('shows the requested columns and edits the SKU', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventoryCodingPage, {
      path: '/admin/coding/inventory',
      pinia: piniaWithInventory(),
    })
    await flushPromises()

    expect(wrapper.findAll('thead th').map((th) => th.text())).toEqual([
      'SKU', 'Department Code', 'Class Code', 'Category Code', 'Supplier Code', 'Brand Code',
      'Model', 'Material', 'Color', 'Size', 'Bridge', 'Temple', 'Sphere',
      'Cylinder', 'Diameter', 'Base Curve',
    ])
    expect(wrapper.get('[data-testid="inventory-create-open"]').text()).toContain('NEW INVENTORY')
    for (const filter of ['department', 'class', 'category', 'supplier', 'brand', 'model']) {
      expect(wrapper.find(`[data-testid="inventory-filter-${filter}"]`).exists()).toBe(true)
    }

    const dialog = await openSku(wrapper)
    expect(dialog.find('.dialog-drag-handle').exists()).toBe(true)
    expect((dialog.get('[data-testid="inventory-coding-model"] input').element as HTMLInputElement).value)
      .toBe('Frame 1')
    expect((dialog.get('[data-testid="inventory-coding-sku"] input').element as HTMLInputElement).value)
      .toBe(sku)
    expect((dialog.get('[data-testid="inventory-coding-sku"] input').element as HTMLInputElement).disabled)
      .toBe(true)

    await dialog.get('[data-testid="inventory-coding-model"] input').setValue('Frame 2')
    await dialog.get('[data-testid="inventory-coding-save"]').trigger('click')
    await flushPromises()

    const put = calls.find((call) => call.method === 'PUT' && call.url.includes('/admin/skus/RX000001'))
    expect(put).toBeDefined()
    expect((put!.body as { model: string }).model).toBe('Frame 2')
    expect((put!.body as { baseCurve: number }).baseCurve).toBe(8.6)

    const pricesPut = calls.find((call) => call.method === 'PUT' && call.url.includes('/prices'))
    expect(pricesPut).toBeDefined()
    expect((pricesPut!.body as { retailPrice: number }).retailPrice).toBe(120)
    expect((pricesPut!.body as { retailMarkdownAmount: number }).retailMarkdownAmount).toBe(10)
    expect((pricesPut!.body as { retailMarkdownPercent: number }).retailMarkdownPercent).toBe(0)

    const edit = await openSku(wrapper)
    await edit.get('[data-testid="inventory-coding-retire"]').trigger('click')
    await flushPromises()
    const retireDialog = document.body.querySelector('[data-testid="inventory-coding-retire-dialog"]')
    expect(retireDialog).not.toBeNull()
    await new DOMWrapper(retireDialog!).get('[data-testid="inventory-coding-retire-confirm"]').trigger('click')
    await flushPromises()
    expect(calls.some((call) => call.method === 'POST' && call.url.includes('/admin/skus/RX000001/retire'))).toBe(true)
    wrapper.unmount()
  })

  it('applies each legacy class mode to the protected editor fields', async () => {
    const cases = [
      { title: 'Standard', code: '', enabled: ['brand', 'material', 'model', 'color', 'size', 'bridge', 'temple', 'sphere', 'cylinder', 'diameter', 'base-curve'] },
      { title: 'Frame', code: 'FR', enabled: ['brand', 'material', 'model', 'color', 'size', 'bridge', 'temple'] },
      { title: 'Lens', code: 'LN', enabled: ['brand', 'material', 'model', 'color', 'sphere', 'cylinder', 'diameter'] },
      { title: 'Contact Lens', code: 'CT', enabled: ['brand', 'material', 'model', 'color', 'sphere', 'cylinder', 'diameter', 'base-curve'] },
      { title: 'Service', code: 'SV', enabled: [] },
      { title: 'Else', code: 'CL', enabled: ['brand', 'material', 'model', 'color', 'size'] },
    ]
    const fields = ['brand', 'material', 'model', 'color', 'size', 'bridge', 'temple',
      'sphere', 'cylinder', 'diameter', 'base-curve']

    stubApi(['Frame', 'Lens', 'Contact Lens', 'Service', 'Clips'])
    const { wrapper } = await mountInApp(InventoryCodingPage, {
      path: '/admin/coding/inventory',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    const dialog = await openSku(wrapper)
    for (const testCase of cases) {
      setSelect(wrapper, 'inventory-coding-class', testCase.code)
      await flushPromises()
      for (const field of fields) {
        const element = dialog.get(`[data-testid="inventory-coding-${field}"] input`)
          .element as HTMLInputElement
        expect(element.disabled, `${testCase.title}: ${field}`)
          .toBe(!testCase.enabled.includes(field))
      }
    }
    wrapper.unmount()
  })

  it('filters inventory by the legacy lookup and Model/Style criteria', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventoryCodingPage, {
      path: '/admin/coding/inventory',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    setSelect(wrapper, 'inventory-filter-department', 'AC')
    await flushPromises()
    setSelect(wrapper, 'inventory-filter-class', 'CL')
    await flushPromises()
    setSelect(wrapper, 'inventory-filter-category', '01')
    setSelect(wrapper, 'inventory-filter-supplier', 'S001')
    setSelect(wrapper, 'inventory-filter-brand', 'B001')
    await wrapper.get('[data-testid="inventory-filter-model"] input').setValue('Frame')
    await wrapper.get('[data-testid="inventory-filter-search"]').trigger('click')
    await flushPromises()

    const listing = calls.filter((call) => call.method === 'GET' && call.url.includes('/api/v1/admin/skus?')).at(-1)
    expect(listing?.url).toContain('departmentCode=AC')
    expect(listing?.url).toContain('classCode=CL')
    expect(listing?.url).toContain('categoryCode=01')
    expect(listing?.url).toContain('supplierCode=S001')
    expect(listing?.url).toContain('brandCode=B001')
    expect(listing?.url).toContain('model=Frame')
    wrapper.unmount()
  })

  it('creates an inventory SKU and persists its prices', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(InventoryCodingPage, {
      path: '/admin/coding/inventory',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await wrapper.get('[data-testid="inventory-create-open"]').trigger('click')
    await flushPromises()
    const dialogElement = document.body.querySelector('[data-testid="inventory-coding-dialog"]')
    if (!dialogElement) throw new Error('Inventory dialog was not rendered')
    const dialog = new DOMWrapper(dialogElement)

    expect((dialog.get('[data-testid="inventory-coding-sku"] input').element as HTMLInputElement).disabled)
      .toBe(false)
    await dialog.get('[data-testid="inventory-coding-sku"] input').setValue('NEW000001')
    setSelect(wrapper, 'inventory-coding-department', 'AC')
    await flushPromises()
    setSelect(wrapper, 'inventory-coding-class', 'CL')
    await flushPromises()
    setSelect(wrapper, 'inventory-coding-category', '01')
    setSelect(wrapper, 'inventory-coding-supplier', 'S001')
    setSelect(wrapper, 'inventory-coding-brand', 'B001')
    await dialog.get('[data-testid="inventory-coding-model"] input').setValue('New Model')
    await dialog.get('[data-testid="inventory-coding-save"]').trigger('click')
    await flushPromises()

    const create = calls.find((call) => call.method === 'POST' && call.url.endsWith('/admin/skus'))
    expect(create).toBeDefined()
    expect(create!.body).toMatchObject({
      sku: 'NEW000001', name: 'New Model', departmentCode: 'AC',
      classCode: 'CL', categoryCode: '01', supplierCode: 'S001', brandCode: 'B001',
    })
    expect(calls.some((call) => call.method === 'PUT' && call.url.endsWith('/NEW000001/prices'))).toBe(true)
    wrapper.unmount()
  })

  it('generates a SKU from the button and prompts to generate when saving blank', async () => {
    const calls = stubApi()
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(true)
    const { wrapper } = await mountInApp(InventoryCodingPage, {
      path: '/admin/coding/inventory',
      pinia: piniaWithInventory(),
    })
    await flushPromises()
    await wrapper.get('[data-testid="inventory-create-open"]').trigger('click')
    await flushPromises()
    const dialog = new DOMWrapper(document.body.querySelector('[data-testid="inventory-coding-dialog"]')!)

    await dialog.get('[data-testid="inventory-coding-generate-sku"]').trigger('click')
    await flushPromises()
    expect((dialog.get('[data-testid="inventory-coding-sku"] input').element as HTMLInputElement).value)
      .toBe('12000425')

    setSelect(wrapper, 'inventory-coding-department', 'AC')
    await flushPromises()
    setSelect(wrapper, 'inventory-coding-class', 'CL')
    await flushPromises()
    setSelect(wrapper, 'inventory-coding-category', '01')
    setSelect(wrapper, 'inventory-coding-supplier', 'S001')
    setSelect(wrapper, 'inventory-coding-brand', 'B001')
    await dialog.get('[data-testid="inventory-coding-model"] input').setValue('Generated SKU')
    await dialog.get('[data-testid="inventory-coding-sku"] input').setValue('')
    await dialog.get('[data-testid="inventory-coding-save"]').trigger('click')
    await flushPromises()

    expect(confirm).toHaveBeenCalledOnce()
    expect(calls.filter((call) => call.url.endsWith('/api/v1/admin/skus/generate'))).toHaveLength(2)
    const create = calls.find((call) => call.method === 'POST' && call.url.endsWith('/admin/skus'))
    expect(create?.body).toMatchObject({ sku: '12000432' })
    wrapper.unmount()
  })
})
