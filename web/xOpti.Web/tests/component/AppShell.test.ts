import { afterEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import { flushPromises } from '@vue/test-utils'
import AppShell from '@/layout/AppShell.vue'
import { api } from '@/api/client'
import { useSessionStore } from '@/stores/session'
import { useShellStore } from '@/stores/shell'
import { useThemeStore } from '@/stores/theme'
import { setRuntimeConfigForTests } from '@/runtime/config'
import {
  buildMenuAccessTree,
  isNavItemVisible,
  NAV_GROUPS,
  NAV_ITEMS,
  SHORTCUT_ITEMS,
} from '@/router/nav'
import { mountInApp } from './support'
import { createPinia, setActivePinia } from 'pinia'

afterEach(() => {
  vi.restoreAllMocks()
  setRuntimeConfigForTests({ analyticsEnabled: false, wptLicenseKey: null })
  localStorage.clear()
})

function signedInSession(permissions: string[]) {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = { username: 'clerk', displayName: 'Clerk One', permissions }
  return { pinia, session }
}

describe('navigation visibility', () => {
  const withPermission = { hasPermission: (p: string) => p === 'report:financial' }
  const without = { hasPermission: () => false }

  it('shows the OLAP placeholders with the permission regardless of the analytics feature', () => {
    for (const title of ['Sales by Cost', 'Sales by LSP']) {
      const item = NAV_ITEMS.find((i) => i.title === title)!
      expect(isNavItemVisible(item, withPermission, { analyticsEnabled: true, wptLicenseKey: 'k' })).toBe(true)
      expect(isNavItemVisible(item, withPermission, { analyticsEnabled: false, wptLicenseKey: null })).toBe(true)
      expect(isNavItemVisible(item, without, { analyticsEnabled: true, wptLicenseKey: 'k' })).toBe(false)
    }
  })

  it('gives each reference-backed legacy item a unique destination', () => {
    const links = NAV_ITEMS
      .map((item) => item.to)
      .filter((to): to is string => to?.startsWith('/admin/reference') === true)
    expect(links.length).toBeGreaterThan(1)
    expect(new Set(links).size).toBe(links.length)
  })

  it('always shows the home entry', () => {
    const home = NAV_ITEMS.find((i) => i.to === '/')!
    expect(isNavItemVisible(home, without, { analyticsEnabled: false, wptLicenseKey: null })).toBe(true)
  })

  it('hides a menu item when its saved menu policy denies the route', () => {
    const item = NAV_ITEMS.find((entry) => entry.to === '/admin/pos/cash')!
    const denied = {
      hasPermission: (permission: string) => permission === 'report:financial',
      hasMenuAccess: (key: string) => key !== '/admin/pos/cash',
    }
    expect(isNavItemVisible(
      item,
      denied,
      { analyticsEnabled: true, wptLicenseKey: 'k' },
    )).toBe(false)
  })

  it('builds group and route-keyed leaves for the RBAC editor', () => {
    const tree = buildMenuAccessTree()
    expect(tree[0]).toEqual({ id: '/', title: 'Home' })
    const pos = tree.find((group) => group.title === 'Point-of-Sale')!
    expect(pos.id).toBe('group:point-of-sale')
    expect(pos.children?.some((item) => item.id === '/admin/pos/cash')).toBe(true)
  })

  it('points Preference > Security at the RBAC editor', () => {
    const security = NAV_ITEMS.find((item) => item.title === 'Security')!
    expect(security.to).toBe('/admin/security')
  })
})

describe('AppShell', () => {
  it('lists only the navigation entries the user may open', async () => {
    const { pinia } = signedInSession([])
    setRuntimeConfigForTests({ analyticsEnabled: true, wptLicenseKey: 'k' })
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const text = wrapper.find('[data-testid="nav-menu"]').text()
    expect(text).toContain('Home')
    expect(text).not.toContain('Analytics')
    wrapper.unmount()
  })

  it('shows the OLAP placeholders to a user with the permission', async () => {
    const { pinia } = signedInSession(['report:financial'])
    setRuntimeConfigForTests({ analyticsEnabled: false, wptLicenseKey: null })
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    expect(wrapper.find('[data-testid="nav-sales-by-cost"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="nav-sales-by-lsp"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="nav-order-in-progress"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('groups navigation like the legacy top-level menus', async () => {
    const { pinia } = signedInSession([
      'sales:order-create', 'sales:invoice-post', 'inventory:adjust',
      'inventory:receive', 'wholesale:invoice-post', 'master-data:maintain',
      'report:financial', 'prescription:view',
    ])
    setRuntimeConfigForTests({ analyticsEnabled: true, wptLicenseKey: 'k' })
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const text = wrapper.find('[data-testid="nav-menu"]').text()
    for (const group of [
      'Point-of-Sale', 'Inventory Control', 'OLAP', 'Information Centre',
      'Coding', 'Report', 'Preference',
    ]) {
      expect(text).toContain(group)
    }
    expect(wrapper.find('[data-testid="nav-group-point-of-sale"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="nav-group-inventory-control"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('orders the Report section like the legacy switchboard', () => {
    const report = NAV_GROUPS.find((group) => group.title === 'Report')!
    expect(report.items.map((item) => item.title)).toEqual([
      'Coding',
      'Customer',
      'Employee',
      'Inventory',
      'Sales',
      'Special Report',
      'WholeSales',
    ])
  })

  it('mirrors the legacy Report Centre tree', async () => {
    const { pinia } = signedInSession([
      'sales:order-create', 'sales:invoice-post', 'inventory:adjust',
      'inventory:receive', 'wholesale:invoice-post', 'master-data:maintain',
      'report:financial', 'cost:view',
    ])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const text = wrapper.find('[data-testid="nav-menu"]').text()
    for (const label of [
      'Sales', 'Customer', 'Inventory', 'Employee',
      'Coding', 'WholeSales', 'Special Report',
    ]) {
      expect(text).toContain(label)
    }

    for (const testId of [
      'nav-report-sales', 'nav-report-customer', 'nav-report-inventory',
      'nav-report-employee', 'nav-report-coding', 'nav-report-wholesales',
      'nav-report-special',
      'nav-cost-and-margin-of-goods-sold', 'nav-birthday-reminder',
      'nav-insufficient-stock-listing', 'nav-employee-listing',
      'nav-wholesales-summary-by-date',
    ]) {
      expect(wrapper.find(`[data-testid="${testId}"]`).exists(), testId).toBe(true)
    }
    wrapper.unmount()
  })

  it('collapses the sidebar into a rail from the topbar', async () => {
    const { pinia } = signedInSession([])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    expect(wrapper.find('.v-navigation-drawer').classes())
      .not.toContain('v-navigation-drawer--rail')

    await wrapper.get('button[aria-label="Collapse navigation"]').trigger('click')
    await nextTick()

    expect(wrapper.find('.v-navigation-drawer').classes())
      .toContain('v-navigation-drawer--rail')
    expect(wrapper.find('button[aria-label="Expand navigation"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('opens only Point-of-Sale by default', async () => {
    const { pinia } = signedInSession([
      'sales:order-create', 'sales:invoice-post', 'inventory:adjust',
      'inventory:receive', 'wholesale:invoice-post', 'master-data:maintain',
      'report:financial',
    ])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const expanded = (slug: string) =>
      wrapper.get(`[data-testid="nav-group-${slug}"]`).attributes('aria-expanded')

    expect(expanded('point-of-sale')).toBe('true')
    expect(expanded('inventory-control')).toBe('false')
    expect(expanded('coding')).toBe('false')
    expect(expanded('report')).toBe('false')
    wrapper.unmount()
  })

  it('closes the open group when another group is opened', async () => {
    const { pinia } = signedInSession([
      'sales:order-create', 'sales:invoice-post', 'inventory:adjust',
      'report:financial',
    ])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const expanded = (slug: string) =>
      wrapper.get(`[data-testid="nav-group-${slug}"]`).attributes('aria-expanded')

    expect(expanded('point-of-sale')).toBe('true')

    await wrapper.get('[data-testid="nav-group-inventory-control"]').trigger('click')
    await nextTick()

    expect(expanded('point-of-sale')).toBe('false')
    expect(expanded('inventory-control')).toBe('true')

    await wrapper.get('[data-testid="nav-group-report"]').trigger('click')
    await nextTick()

    expect(expanded('inventory-control')).toBe('false')
    expect(expanded('report')).toBe('true')
    wrapper.unmount()
  })

  it('collapses and reopens a legacy menu group', async () => {
    const { pinia } = signedInSession(['sales:order-create'])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const activator = wrapper.get('[data-testid="nav-group-point-of-sale"]')
    expect(activator.attributes('aria-expanded')).toBe('true')

    await activator.trigger('click')
    await nextTick()
    expect(activator.attributes('aria-expanded')).toBe('false')

    await activator.trigger('click')
    await nextTick()
    expect(activator.attributes('aria-expanded')).toBe('true')
    wrapper.unmount()
  })

  it('offers a resize handle on the desktop sidebar', async () => {
    const { pinia } = signedInSession([])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const handle = wrapper.get('.sidebar-resize-handle')
    expect(handle.attributes('role')).toBe('separator')
    expect(handle.attributes('aria-valuemin')).toBe('220')
    wrapper.unmount()
  })

  it('keeps reprint actions out of the Point-of-Sale sidebar group', async () => {
    const { pinia } = signedInSession([
      'sales:order-create', 'sales:invoice-post', 'report:financial',
    ])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const group = NAV_GROUPS.find((entry) => entry.title === 'Point-of-Sale')!
    expect(group.items.map((item) => item.title)).toEqual(['Order Entry', 'Daily Closing'])

    const text = wrapper.find('[data-testid="nav-menu"]').text()
    for (const label of ['Re-Print Order', 'Re-Print Invoice', 'Re-Print Claim Form']) {
      expect(text).not.toContain(label)
    }
    wrapper.unmount()
  })

  it('opens the topbar shortcut flyout with the print actions', async () => {
    const { pinia } = signedInSession([])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const toggle = wrapper.get('[data-testid="shortcut-toggle"]')
    expect(toggle.attributes('aria-label')).toBe('Shortcut')
    await toggle.trigger('click')
    await flushPromises()

    const menu = document.body.querySelector('[data-testid="shortcut-menu"]')
    expect(menu).not.toBeNull()
    expect(SHORTCUT_ITEMS.map((item) => item.title)).toEqual([
      'Re-print Order', 'Re-print Invoice', 'Print Claim Form',
    ])
    for (const item of SHORTCUT_ITEMS) {
      expect(menu!.querySelector(`[data-testid="${item.testId}"]`)?.textContent)
        .toContain(item.title)
    }
    wrapper.unmount()
  })

  it('opens the matching special report print prompt for each shortcut', async () => {
    const { pinia } = signedInSession([])
    const { wrapper, router } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    const cases = [
      ['shortcut-reprint-order', 'order-print-dialog', 'order-print-cancel'],
      ['shortcut-reprint-invoice', 'invoice-print-dialog', 'invoice-print-cancel'],
      ['shortcut-print-claim-form', 'claim-receipt-dialog', 'claim-print-cancel'],
    ] as const

    for (const [shortcutId, dialogId, cancelId] of cases) {
      await wrapper.get('[data-testid="shortcut-toggle"]').trigger('click')
      await flushPromises()
      const item = document.body
        .querySelector(`[data-testid="${shortcutId}"]`) as HTMLElement | null
      expect(item, shortcutId).not.toBeNull()
      item!.click()
      await flushPromises()

      expect(document.body.querySelector(`[data-testid="${dialogId}"]`), dialogId).not.toBeNull()
      expect(push).not.toHaveBeenCalled()

      const cancel = document.body.querySelector(`[data-testid="${cancelId}"]`) as HTMLElement
      cancel.click()
      await flushPromises()
    }
    wrapper.unmount()
  })

  it('prints from the shortcut dialog using the special report endpoint', async () => {
    vi.spyOn(api, 'request').mockResolvedValue(new Response(new Uint8Array([1, 2, 3]), { status: 200 }))
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { pinia } = signedInSession([])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    await wrapper.get('[data-testid="shortcut-toggle"]').trigger('click')
    await flushPromises()
    ;(document.body.querySelector('[data-testid="shortcut-reprint-order"]') as HTMLElement).click()
    await flushPromises()

    const field = document.body
      .querySelector('[data-testid="order-number"]')
      ?.querySelector('input') as HTMLInputElement
    field.value = 'SA370151B'
    field.dispatchEvent(new Event('input', { bubbles: true }))
    await flushPromises()

    ;(document.body.querySelector('[data-testid="order-print-submit"]') as HTMLElement).click()
    await flushPromises()

    expect(api.request).toHaveBeenCalledWith(
      '/api/v1/special-reports/order/print',
      expect.objectContaining({ method: 'POST' }),
    )
    expect(open).toHaveBeenCalledWith(
      '/api/v1/special-reports/order/preview?orderNumber=SA370151B',
      '_blank',
    )
    wrapper.unmount()
  })

  it('lets the shortcut print dialog be dragged by its title bar', async () => {
    const { pinia } = signedInSession([])
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    await wrapper.get('[data-testid="shortcut-toggle"]').trigger('click')
    await flushPromises()
    ;(document.body.querySelector('[data-testid="shortcut-reprint-order"]') as HTMLElement).click()
    await flushPromises()

    const card = document.body.querySelector('[data-testid="order-print-dialog"]') as HTMLElement
    expect(card.classList.contains('draggable-dialog')).toBe(true)
    const handle = card.querySelector('.dialog-drag-handle') as HTMLElement
    expect(handle).not.toBeNull()
    handle.dispatchEvent(new MouseEvent('mousedown', {
      bubbles: true, clientX: 100, clientY: 100,
    }))
    document.dispatchEvent(new MouseEvent('mousemove', {
      bubbles: true, clientX: 130, clientY: 150,
    }))
    document.dispatchEvent(new MouseEvent('mouseup', { bubbles: true }))

    expect(card.style.transform).toBe('translate(30px, 50px)')
    wrapper.unmount()
  })

  it('exposes light and dark theme switching from the topbar', async () => {
    const { pinia } = signedInSession([])
    useThemeStore(pinia).setMode('light')
    const { wrapper } = await mountInApp(AppShell, { path: '/', pinia })
    await flushPromises()

    const toggle = () => wrapper.get('[data-testid="theme-toggle"]')
    const icon = () => toggle().find('.v-icon')
    expect(toggle().attributes('aria-label')).toBe('Theme settings')
    expect(icon().classes()).toContain('mdi-white-balance-sunny')

    const theme = useThemeStore(pinia)
    theme.setMode('dark')
    await nextTick()

    expect(icon().classes()).toContain('mdi-weather-night')
    wrapper.unmount()
  })

  it('offers a retry for a failed lazy route and navigates to it', async () => {
    const { pinia } = signedInSession([])
    const { wrapper, router } = await mountInApp(AppShell, { path: '/', pinia })
    const shell = useShellStore(pinia)
    shell.setChunkError('/')
    await nextTick()

    expect(wrapper.find('[data-testid="chunk-error"]').exists()).toBe(true)
    const push = vi.spyOn(router, 'push')
    await wrapper.find('[data-testid="chunk-retry"]').trigger('click')
    await flushPromises()

    expect(push).toHaveBeenCalledWith('/')
    expect(shell.chunkErrorPath).toBeNull()
    wrapper.unmount()
  })

  it('signs out through the session store and returns to sign-in', async () => {
    const { pinia, session } = signedInSession([])
    const signOut = vi.spyOn(session, 'signOut').mockImplementation(async () => {
      session.status = 'anonymous'
      session.identity = null
    })
    const { wrapper, router } = await mountInApp(AppShell, { path: '/', pinia })

    await wrapper.find('[data-testid="sign-out"]').trigger('click')
    await flushPromises()

    expect(signOut).toHaveBeenCalledTimes(1)
    // The sign-in page is a lazy chunk; wait for the navigation rather than the microtask queue.
    await vi.waitFor(() => expect(router.currentRoute.value.name).toBe('sign-in'))
    wrapper.unmount()
  })
})
