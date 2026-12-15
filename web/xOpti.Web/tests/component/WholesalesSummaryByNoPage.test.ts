import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import WholesalesSummaryByNoPage from '@/features/reports/WholesalesSummaryByNoPage.vue'
import { useSessionStore } from '@/stores/session'
import { PermissionNames } from '@/security/permissions'
import { mountInApp } from './support'

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } })
}

interface Call { url: string }

function stubApi() {
  const calls: Call[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = input instanceof Request ? input.url : String(input)
    calls.push({ url })
    if (url.includes('/auth/csrf-token')) return json({ token: 'csrf' })
    if (url.includes('/wholesales-summary-by-no/export')) {
      return new Response('xlsx', { status: 200,
        headers: { 'content-disposition':
          "attachment; filename*=UTF-8''Wholesales%20Summary%20(By%20No.).xlsx" } })
    }
    if (url.includes('/wholesales-summary-by-no?')) return json({
      txNumberFrom: 'WC00000790',
      txNumberTo: 'WR00000791',
      rows: [
        { rowKind: 'detail', sortOrder: '000001', date: '2019-12-19',
          wholesalesNumber: 'WC00000792',
          staffCode: '104', referenceNumber: '',
          particulars: '30882751/OAKLEY-OO9410 EVZERO SWIFT (A)-94100138',
          skus: ['30882751'],
          salesAmount: 102, totalTax: 0, freight: 0, totalAmount: 102 },
        { rowKind: 'detail', sortOrder: '000002', date: '2020-01-10',
          wholesalesNumber: 'WR00000052\n  * Return *',
          staffCode: '103', referenceNumber: '000000945',
          particulars: '30885042/DITA EYEWEAR-MACH-SIX ROSE GOLD-MED GRY',
          skus: ['30885042'],
          salesAmount: -520, totalTax: 0, freight: 0, totalAmount: -520 },
        { rowKind: 'total', sortOrder: '000003', date: '', wholesalesNumber: '',
          staffCode: '', referenceNumber: '', particulars: 'Grand Total:', skus: [],
          salesAmount: 300, totalTax: 0, freight: 31, totalAmount: 331 },
      ],
      totalSalesAmount: 300,
      totalTax: 0,
      totalFreight: 31,
      totalAmount: 331,
      invoiceCount: 4,
      refundCount: 1,
      averageGrossSalesPerInvoice: 82.75,
    })
    return json({}, 404)
  }))
  return calls
}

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
  localStorage.clear()
})

describe('WholesalesSummaryByNoPage', () => {
  it('shows the WC/WR number range with tax and freight columns and the return row', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(WholesalesSummaryByNoPage, {
      path: '/admin/reports/wholesale/wholesales-summary-by-no',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    expect((wrapper.get('[data-testid="wholesales-summary-by-no-prefix-from"] input')
      .element as HTMLInputElement).value).toBe('WC')
    expect((wrapper.get('[data-testid="wholesales-summary-by-no-prefix-to"] input')
      .element as HTMLInputElement).value).toBe('WR')
    expect((wrapper.get('[data-testid="wholesales-summary-by-no-from"] input')
      .element as HTMLInputElement).value).toBe('00000790')
    expect((wrapper.get('[data-testid="wholesales-summary-by-no-to"] input')
      .element as HTMLInputElement).value).toBe('00000791')
    const headers = wrapper.findAll('thead th').map((th) => th.text())
    expect(headers).toContain('Wholesales Number')
    expect(headers).toContain('Total Tax')
    expect(headers).toContain('Freight')
    expect(headers).not.toContain('GST')
    expect(headers).not.toContain('HST')
    expect(wrapper.text()).toContain('WC00000792')
    expect(wrapper.text()).toContain('WR00000052')
    expect(wrapper.text()).toContain('* Return *')
    expect(wrapper.text()).toContain('000000945')
    expect(wrapper.get('[data-testid="wholesales-summary-by-no-sku-30882751-000001"]').text())
      .toBe('30882751')
    expect(wrapper.text()).toContain('Grand Total:')
    // Record count excludes the Grand Total row (2 rows shown).
    expect(wrapper.text()).toContain('2 records')
    expect(calls.some((call) => call.url.includes('/wholesales-summary-by-no?')
      && call.url.includes('txNumberFrom=WC00000790')
      && call.url.includes('txNumberTo=WR00000791'))).toBe(true)
    wrapper.unmount()
  })

  it('passes the selected number range to the report and export', async () => {
    const calls = stubApi()
    const { wrapper } = await mountInApp(WholesalesSummaryByNoPage, {
      path: '/admin/reports/wholesale/wholesales-summary-by-no',
      pinia: piniaWithFinancialReport(),
    })
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()

    await wrapper.get('[data-testid="wholesales-summary-by-no-to"] input').setValue('94000099')
    await wrapper.get('[data-testid="wholesales-summary-by-no-from"] input').setValue('93000100')
    const toPrefix = wrapper.findAllComponents({ name: 'VSelect' })
      .find((select) => select.attributes('data-testid')
        === 'wholesales-summary-by-no-prefix-to')
    expect(toPrefix).toBeDefined()
    await toPrefix!.vm.$emit('update:modelValue', 'WC')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('txNumberFrom=WC93000100'))).toBe(false)
    await new Promise((resolve) => setTimeout(resolve, 600))
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/wholesales-summary-by-no?')
      && call.url.includes('txNumberFrom=WC93000100')
      && call.url.includes('txNumberTo=WC94000099'))).toBe(true)
    expect(JSON.parse(localStorage.getItem(
      'xopti.report.wholesale.wholesales-summary-by-no.filters') ?? '{}'))
      .toEqual({
        txPrefixFrom: 'WC', txNumberFrom: '93000100',
        txPrefixTo: 'WC', txNumberTo: '94000099',
      })

    await wrapper.get('[data-testid="wholesales-summary-by-no-export"]').trigger('click')
    await flushPromises()
    await flushPromises()
    await flushPromises()
    await flushPromises()
    expect(calls.some((call) => call.url.includes('/wholesales-summary-by-no/export?')
      && call.url.includes('txNumberFrom=WC93000100')
      && call.url.includes('txNumberTo=WC94000099'))).toBe(true)
    expect(wrapper.get('[data-testid="wholesales-summary-by-no-notice"]').text())
      .toContain('Excel export generated')
    wrapper.unmount()
  })
})
