import { afterEach, describe, expect, it, vi } from 'vitest'
import { DOMWrapper, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { api } from '@/api/client'
import SpecialReportsPage from '@/features/admin/SpecialReportsPage.vue'
import { useSessionStore } from '@/stores/session'
import { mountInApp } from './support'

afterEach(() => vi.restoreAllMocks())

function dialogField(testId: string): DOMWrapper<Element> {
  const root = document.body.querySelector(`[data-testid="${testId}"]`)
  const element = root?.querySelector('input') ?? root?.querySelector('button') ?? root
  if (!element) throw new Error(`Barcode dialog field not rendered: ${testId}`)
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
    permissions: ['report:financial'],
  }
  return pinia
}

describe('SpecialReportsPage', () => {
  it('offers the ten legacy special report items', async () => {
    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()

    const options = wrapper.findComponent({ name: 'VSelect' }).props('items') as string[]
    expect(options).toEqual([
      'Bar Code Tag',
      'Claims Receipt',
      'Invoice',
      'Order',
      'Prescription - By Customer',
      'Prescription - By Order/Invoice Number',
      'Stock Adjustment',
      'Stock Received',
      'Stock Rejected',
      'Stock Take Report',
    ])
    wrapper.unmount()
  })

  it('opens the stock received prompt for Bar Code Tag', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="barcode-print-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('opens the PDF in a new tab and keeps the spinner until it arrives', async () => {
    let resolveResponse!: (response: Response) => void
    const pending = new Promise<Response>((resolve) => { resolveResponse = resolve })
    vi.spyOn(api, 'request').mockReturnValue(pending)
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    await dialogField('barcode-from-number').setValue('34203')
    await dialogField('barcode-to-number').setValue('34215')
    await dialogField('barcode-print-submit').trigger('click')
    await flushPromises()

    expect(document.body.querySelector('[data-testid="barcode-printing"]')).not.toBeNull()
    expect(open).not.toHaveBeenCalled()

    resolveResponse(new Response(new Uint8Array([1, 2, 3]), { status: 200 }))
    await flushPromises()

    expect(open).toHaveBeenCalledWith(
      '/api/v1/special-reports/bar-code-tag/preview?fromNumber=34203&toNumber=34215',
      '_blank',
    )
    expect(document.body.querySelector('[data-testid="barcode-printing"]')).toBeNull()
    wrapper.unmount()
  })

  it('opens the Order/Invoice Number prompt for Claims Receipt', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.findComponent({ name: 'VSelect' }).setValue('Claims Receipt')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="claim-receipt-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('opens the claims receipt in a new tab with the order number in the URL', async () => {
    let resolveResponse!: (response: Response) => void
    const pending = new Promise<Response>((resolve) => { resolveResponse = resolve })
    vi.spyOn(api, 'request').mockReturnValue(pending)
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    await wrapper.findComponent({ name: 'VSelect' }).setValue('Claims Receipt')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    await dialogField('claim-order-invoice-number').setValue('RC00023372')
    await dialogField('claim-print-submit').trigger('click')
    await flushPromises()

    expect(document.body.querySelector('[data-testid="claim-printing"]')).not.toBeNull()
    expect(open).not.toHaveBeenCalled()

    resolveResponse(new Response(new Uint8Array([1, 2, 3]), { status: 200 }))
    await flushPromises()

    expect(open).toHaveBeenCalledWith(
      '/api/v1/special-reports/claim-receipt/preview?orderInvoiceNumber=RC00023372',
      '_blank',
    )
    expect(document.body.querySelector('[data-testid="claim-printing"]')).toBeNull()
    wrapper.unmount()
  })

  it('opens the Invoice Number prompt for Invoice', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.findComponent({ name: 'VSelect' }).setValue('Invoice')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="invoice-print-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('opens the invoice in a new tab with the invoice number in the URL', async () => {
    let resolveResponse!: (response: Response) => void
    const pending = new Promise<Response>((resolve) => { resolveResponse = resolve })
    vi.spyOn(api, 'request').mockReturnValue(pending)
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    await wrapper.findComponent({ name: 'VSelect' }).setValue('Invoice')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    await dialogField('invoice-number').setValue('RC00038263')
    await dialogField('invoice-print-submit').trigger('click')
    await flushPromises()

    expect(document.body.querySelector('[data-testid="invoice-printing"]')).not.toBeNull()
    expect(open).not.toHaveBeenCalled()

    resolveResponse(new Response(new Uint8Array([1, 2, 3]), { status: 200 }))
    await flushPromises()

    expect(open).toHaveBeenCalledWith(
      '/api/v1/special-reports/invoice/preview?invoiceNumber=RC00038263',
      '_blank',
    )
    expect(document.body.querySelector('[data-testid="invoice-printing"]')).toBeNull()
    wrapper.unmount()
  })
  it('opens the Order Number prompt for Order', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.findComponent({ name: 'VSelect' }).setValue('Order')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="order-print-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('opens the order in a new tab with the order number in the URL', async () => {
    let resolveResponse!: (response: Response) => void
    const pending = new Promise<Response>((resolve) => { resolveResponse = resolve })
    vi.spyOn(api, 'request').mockReturnValue(pending)
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    await wrapper.findComponent({ name: 'VSelect' }).setValue('Order')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    await dialogField('order-number').setValue('SA370151B')
    await dialogField('order-print-submit').trigger('click')
    await flushPromises()

    expect(document.body.querySelector('[data-testid="order-printing"]')).not.toBeNull()
    expect(open).not.toHaveBeenCalled()

    resolveResponse(new Response(new Uint8Array([1, 2, 3]), { status: 200 }))
    await flushPromises()

    expect(open).toHaveBeenCalledWith(
      '/api/v1/special-reports/order/preview?orderNumber=SA370151B',
      '_blank',
    )
    expect(document.body.querySelector('[data-testid="order-printing"]')).toBeNull()
    wrapper.unmount()
  })

  it('opens the Rx Customer lookup for Prescription - By Customer', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.findComponent({ name: 'VSelect' }).setValue('Prescription - By Customer')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="rx-customer-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('searches customers by phone and prints their prescription', async () => {
    const customers = [
      {
        id: 1156,
        fullName: 'TESSA LEUNG',
        lastName: 'LEUNG',
        firstName: 'TESSA',
        homePhone: '',
        bizPhone: '4393113',
      },
    ]
    vi.spyOn(api, 'request').mockImplementation(async (path: string) => {
      if (path.includes('/prescription/customers')) {
        return new Response(JSON.stringify(customers), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        })
      }
      return new Response(new Uint8Array([1, 2, 3]), { status: 200 })
    })
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    await wrapper.findComponent({ name: 'VSelect' }).setValue('Prescription - By Customer')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    await dialogField('rx-phone').setValue('4393113')
    await dialogField('rx-find-phone').trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-testid="rx-customer-1156"]')).not.toBeNull()
    await dialogField('rx-customer-1156').trigger('click')

    await dialogField('rx-print').trigger('click')
    await flushPromises()

    expect(open).toHaveBeenCalledWith(
      '/api/v1/special-reports/prescription/preview?customerId=1156',
      '_blank',
    )
    wrapper.unmount()
  })

  it('opens the Reference Number prompt for Prescription - By Order/Invoice Number', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.findComponent({ name: 'VSelect' }).setValue('Prescription - By Order/Invoice Number')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="rx-tx-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('opens the by-reference prescription in a new tab', async () => {
    let resolveResponse!: (response: Response) => void
    const pending = new Promise<Response>((resolve) => { resolveResponse = resolve })
    vi.spyOn(api, 'request').mockReturnValue(pending)
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    await wrapper.findComponent({ name: 'VSelect' }).setValue('Prescription - By Order/Invoice Number')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    await dialogField('rx-tx-number').setValue('SA18075')
    await dialogField('rx-tx-print').trigger('click')
    await flushPromises()

    expect(document.body.querySelector('[data-testid="rx-tx-printing"]')).not.toBeNull()

    resolveResponse(new Response(new Uint8Array([1, 2, 3]), { status: 200 }))
    await flushPromises()

    expect(open).toHaveBeenCalledWith(
      '/api/v1/special-reports/prescription-by-tx/preview?referenceNumber=SA18075',
      '_blank',
    )
    expect(document.body.querySelector('[data-testid="rx-tx-printing"]')).toBeNull()
    wrapper.unmount()
  })

  it('opens the Stock Rejected Reference Number prompt', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.findComponent({ name: 'VSelect' }).setValue('Stock Rejected')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="stock-rejected-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('opens the Stock Received Reference Number prompt', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.findComponent({ name: 'VSelect' }).setValue('Stock Received')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="stock-received-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('opens the Stock Adjustment Reference Number prompt', async () => {
    const { wrapper, router } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    const push = vi.spyOn(router, 'push')

    await wrapper.findComponent({ name: 'VSelect' }).setValue('Stock Adjustment')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    expect(document.body.querySelector('[data-testid="stock-adjustment-dialog"]')).not.toBeNull()
    expect(push).not.toHaveBeenCalled()

    wrapper.unmount()
  })

  it('opens the stock adjustment in a new tab', async () => {
    let resolveResponse!: (response: Response) => void
    const pending = new Promise<Response>((resolve) => { resolveResponse = resolve })
    vi.spyOn(api, 'request').mockReturnValue(pending)
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    await wrapper.findComponent({ name: 'VSelect' }).setValue('Stock Adjustment')
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    await dialogField('stock-adjustment-number').setValue('00003136')
    await dialogField('stock-adjustment-print').trigger('click')
    await flushPromises()

    expect(document.body.querySelector('[data-testid="stock-adjustment-printing"]')).not.toBeNull()

    resolveResponse(new Response(new Uint8Array([1, 2, 3]), { status: 200 }))
    await flushPromises()

    expect(open).toHaveBeenCalledWith(
      '/api/v1/special-reports/stock-adjustment/preview?txNumber=00003136',
      '_blank',
    )
    expect(document.body.querySelector('[data-testid="stock-adjustment-printing"]')).toBeNull()
    wrapper.unmount()
  })


  it.each([
    ['Bar Code Tag', ['barcode-from-number', 'barcode-to-number'], ['34203', '34215'],
      '/api/v1/special-reports/bar-code-tag/print',
      '/api/v1/special-reports/bar-code-tag/preview?fromNumber=34203&toNumber=34215'],
    ['Claims Receipt', ['claim-order-invoice-number'], ['RC00023372'],
      '/api/v1/special-reports/claim-receipt/print',
      '/api/v1/special-reports/claim-receipt/preview?orderInvoiceNumber=RC00023372'],
    ['Invoice', ['invoice-number'], ['RC00038263'],
      '/api/v1/special-reports/invoice/print',
      '/api/v1/special-reports/invoice/preview?invoiceNumber=RC00038263'],
    ['Order', ['order-number'], ['SA370151B'],
      '/api/v1/special-reports/order/print',
      '/api/v1/special-reports/order/preview?orderNumber=SA370151B'],
    ['Prescription - By Order/Invoice Number', ['rx-tx-number'], ['SA18075'],
      '/api/v1/special-reports/prescription-by-tx/print',
      '/api/v1/special-reports/prescription-by-tx/preview?referenceNumber=SA18075'],
    ['Stock Adjustment', ['stock-adjustment-number'], ['3163'],
      '/api/v1/special-reports/stock-adjustment/print',
      '/api/v1/special-reports/stock-adjustment/preview?txNumber=3163'],
    ['Stock Received', ['stock-received-number'], ['114996'],
      '/api/v1/special-reports/stock-received/print',
      '/api/v1/special-reports/stock-received/preview?txNumber=114996'],
    ['Stock Rejected', ['stock-rejected-number'], ['1549'],
      '/api/v1/special-reports/stock-rejected/print',
      '/api/v1/special-reports/stock-rejected/preview?txNumber=1549'],
  ])('prints %s when Enter is pressed in the prompt', async (
    report, fields, values, printUrl, previewUrl,
  ) => {
    vi.spyOn(api, 'request').mockResolvedValue(
      new Response(new Uint8Array([1, 2, 3]), { status: 200 }))
    const preview = { opener: window, focus: vi.fn() } as unknown as Window
    const open = vi.spyOn(window, 'open').mockReturnValue(preview)

    const { wrapper } = await mountInApp(SpecialReportsPage, {
      path: '/admin/special-reports',
      pinia: authenticatedPinia(),
    })
    await flushPromises()
    await wrapper.findComponent({ name: 'VSelect' }).setValue(report)
    await wrapper.get('[data-testid="special-report-ok"]').trigger('click')
    for (let index = 0; index < fields.length; index += 1) {
      await dialogField(fields[index]).setValue(values[index])
    }
    await dialogField(fields[fields.length - 1]).trigger('keyup.enter')
    await flushPromises()

    expect(api.request).toHaveBeenCalledWith(printUrl, expect.objectContaining({ method: 'POST' }))
    expect(open).toHaveBeenCalledWith(previewUrl, '_blank')
    wrapper.unmount()
  })

})
