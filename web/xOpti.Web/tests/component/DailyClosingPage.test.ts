import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import DailyClosingPage from '@/features/pos/DailyClosingPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

const reportIds = [
  'daily-cash-receipts',
  'sales-return-journal',
  'receipts-report',
  'orders-by-date',
]

function piniaWithFinancialReport() {
  const pinia = createPinia()
  setActivePinia(pinia)
  const session = useSessionStore(pinia)
  session.status = 'authenticated'
  session.identity = {
    username: 'manager', displayName: 'Manager', permissions: [PermissionNames.ReportFinancial],
  }
  return pinia
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('DailyClosingPage', () => {
  it('defaults to today and requests all four PDFs for the selected date', async () => {
    const calls: string[] = []
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const url = input instanceof Request ? input.url : String(input)
      calls.push(url)
      return new Response('%PDF-test', {
        status: 200,
        headers: { 'content-type': 'application/pdf' },
      })
    }))
    vi.stubGlobal('URL', Object.assign(class extends URL {}, {
      createObjectURL: vi.fn(() => 'blob:daily-closing'),
      revokeObjectURL: vi.fn(),
    }))

    const { wrapper } = await mountInApp(DailyClosingPage, {
      path: '/admin/pos/cash',
      pinia: piniaWithFinancialReport(),
    })
    const today = new Date()
    const expectedToday = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, '0')}-${String(today.getDate()).padStart(2, '0')}`
    expect((wrapper.get('[data-testid="daily-closing-date"] input')
      .element as HTMLInputElement).value).toBe(expectedToday)

    await wrapper.get('[data-testid="daily-closing-date"] input').setValue('2021-06-15')
    await wrapper.get('[data-testid="daily-closing-go"]').trigger('click')
    await flushPromises()
    await flushPromises()

    expect(wrapper.findAll('[data-testid^="daily-closing-tab-"]')).toHaveLength(4)
    expect(wrapper.findAll('[data-testid^="daily-closing-preview-"]')).toHaveLength(1)
    expect(wrapper.find('[data-testid="daily-closing-preview-daily-cash-receipts"]').exists())
      .toBe(true)
    for (const id of reportIds.slice(1)) {
      expect(calls.some((url) => url.includes(`/daily-closing/${id}/pdf`)
        && url.includes('date=2021-06-15'))).toBe(true)
      await wrapper.get(`[data-testid="daily-closing-tab-${id}"]`).trigger('click')
      await flushPromises()
      expect(wrapper.find(`[data-testid="daily-closing-preview-${id}"]`).exists()).toBe(true)
      expect(wrapper.findAll('[data-testid^="daily-closing-preview-"]')).toHaveLength(1)
    }
    expect(wrapper.get('[data-testid="daily-closing-notice"]').text())
      .toContain('All four reports are ready for 2021-06-15')
    wrapper.unmount()
  })
})
